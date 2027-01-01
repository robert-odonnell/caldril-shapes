namespace Caldril.Shapes;

public enum Status { Proven, Check, Refused }
public enum Reason { Visibility, SharedWrite, Incompatible, Missing, Unexpected, Unresolved, NoJson, Cycle, NoArm, Transient, Silent }
public sealed record Issue(Reason Reason, string Path, Ty Actual, Ty Expected, string Message)
{
    public string Explain() => $"{Reason} at {Path}. Expected {Expected}, received {Actual}. {Message}";
}
public enum TestKind { Fits, Project, Enumerate, Instance }
// Who else may hold the object: anyone, nobody for the object itself, or nobody for
// anything that can be reached from it.
public enum Ownership { Shared, Outer, Whole }
public sealed record Test(TestKind Kind, Ty Expected, string Failure)
{
    public Issue? Run(object? value) => Kind switch
    {
        TestKind.Enumerate => Runtime.Enumerate(Expected, value).Error,
        TestKind.Instance => value is Obj o && Expected is View named && (named.Lineage.FirstOrDefault() ?? named.ClassName) is string name && o.IsInstance(name) ? null
            : new(Reason.Incompatible, "$", Runtime.Actual(value), Expected, "The object is not an instance of the class."),
        TestKind.Project => JsonProjection.Project(Expected, value).Error,
        _ => Runtime.Failure(Expected, value)
    };
}
public sealed record Answer(Status Status, Ty Result, string Rule, Test? Test = null, Issue? Error = null)
{
    public static Answer Proof(Ty t, string rule) => new(Status.Proven, t, rule);
    public static Answer Check(Ty t, TestKind kind, string rule) => new(Status.Check, t, rule, new(kind, t, rule));
    public static Answer Refuse(Issue e) => new(Status.Refused, Ty.Never, e.Message, null, e);
}
public static class Safety
{
    public static Answer Dictionary(Ty source, Ty item, bool writable = false, bool fresh = false) =>
        Assign(source, new View([], Tail.Dictionary(item, writable)), fresh);

    public static Answer Assign(Ty source, Ty target, bool fresh = false) =>
        Assign(source, target, fresh ? Ownership.Outer : Ownership.Shared);

    public static Answer Assign(Ty source, Ty target, Ownership ownership) => AssignWhere(source, target, ownership, null);

    // The same where it is known what is written. `written` is given two types of one object, and a member of the second or
    // nothing for an item of an array or any other key of a dictionary, and says whether something writes there through the
    // second what does not belong in the first. Without it whatever may be written is. A source that says nothing of a write,
    // or forbids it, is refused either way.
    public static Answer AssignWhere(Ty source, Ty target, Ownership ownership, Func<Ty, Ty, Member?, bool>? written)
    {
        try { return Assign(source, target, ownership, new() { Written = written }); }
        // Running out of work establishes nothing, so nothing is allowed on the strength of it.
        catch (Pause pause) { return Answer.Refuse(new(Reason.Unresolved, "$", source, target, pause.Message)); }
    }

    internal static Answer Assign(Ty source, Ty target, Ownership own, Trail trail)
    {
        Issue Fail(Reason why, string msg) => new(why, "$", source, target, msg);
        if (Algebra.Unresolved(source) || Algebra.Unresolved(target))
            return Answer.Refuse(Fail(Reason.Unresolved, "Supply type and key arguments before checking."));
        if (Algebra.Observational(source, target, trail))
            return Answer.Proof(target, "Identity preserves every arm, write permission and exclusion.");
        if (Guard(source, target, "$", own, trail) is Issue deny) return Answer.Refuse(deny);
        if (Keeps(source, target, own, trail)) return Answer.Proof(target, "Every source arm satisfies the target constraints.");
        if (!Overlaps(source, target, trail))
            return Answer.Refuse(Conflict(source, target, "$", trail, []));
        if (Transient(source, target, "$", own, trail) is Issue passing) return Answer.Refuse(passing);
        return Answer.Check(target, TestKind.Fits, "Validate presence, types and exclusions against a target arm.");
    }

    private static Issue Conflict(Ty a, Ty b, string path, Trail trail, HashSet<(Ty, Ty)> seen)
    {
        seen.Add((a, b));
        (a, b) = (a.Head, b.Head);
        if (a is View x && b is View y)
            foreach (var m in y.Ordered)
            {
                var n = x.Facts.Named(m.Key);
                if (!m.Optional && x.Facts.Absent(m.Key))
                    return new(Reason.Missing, path + "." + m.Key, Ty.Never, m.Type, "Supply the required member.");
                if (n != null && (!m.Optional || !n.Optional) && !seen.Contains((n.Type, m.Type)) && !Overlaps(n.Type, m.Type, trail))
                    return Conflict(n.Type, m.Type, path + "." + m.Key, trail, seen);
            }
        return new(Reason.Incompatible, path, a, b, "No value fits both types. Change the target or convert the value.");
    }

    private static bool Accounts(View v) => v.Tail == Tail.Exact ||
        v.Tail.Kind == TailKind.Dictionary && !v.Facts.Exclusions.Values.Contains(Exclusion.Unstated);

    private static Issue? Guard(Ty a, Ty b, string path, Ownership own, Trail trail)
    {
        // The first objection ends the walk, so a pair already visited has nothing to add.
        if ((a.Recursive || b.Recursive) && !trail.First(Relation.GuardShared + (int)own, a, b)) return null;
        (a, b) = (a.Head, b.Head);
        var inner = Inner(own);
        Issue Hidden() => new(Reason.Visibility, path, a, b, "Name the intended fields and copy through that view first.");
        // A primitive has nothing to show and nothing to write, and code that never runs has no value.
        if (a.Head is Atom plain && plain != Ty.Unknown && plain != Ty.Object && plain != Ty.Json) return null;
        const string quiet = "The source does not say who may write this. Use a readonly target, or keep the type that says it.";
        bool silent = a.Head == Ty.Unknown || a.Head == Ty.Object || Frozen(a.Head);
        Issue Write() => silent ? new(Reason.Silent, path, a, b, quiet) : new(Reason.SharedWrite, path, a, b, "Use a readonly target or make a fresh copy.");
        if (Algebra.Observational(a, b, trail)) return null;
        if (a is Union || b is Union)
        {
            foreach (var from in a.Arms)
                foreach (var to in b.Arms)
                    if (Overlaps(from, to, trail) && Guard(from, to, path, own, trail) is Issue e &&
                        // `T` into `T | T[]`: it stays what it was. Narrow keeps a later test from finding more to write.
                        !(e.Reason == Reason.Silent && b.Arms.Any(home => home != to && Keeps(from, home, own, trail) && Guard(from, home, path, own, trail.Fork()) == null)))
                        return e;
            return null;
        }
        // Nobody writes a JSON value once it is made, so nobody else may hold it before.
        if (Frozen(b) && !Frozen(a) && own == Ownership.Shared && a is Sequence or View)
            return new(Reason.SharedWrite, path, a, b, "Make a new object, or use Json.project.");
        if (b == Ty.Json)
        {
            if (a == Ty.Json) return null;
            if (a == Ty.Unknown || a == Ty.Object) return Hidden();
            if (a is Sequence seq) return Guard(seq.Item, Ty.Json, path + "[]", inner, trail);
            if (a is View obj)
            {
                if (!Accounts(obj)) return Hidden();
                foreach (var m in obj.Ordered)
                    if (Guard(m.Type, b, path + "." + m.Key, inner, trail) is Issue e) return e;
                if (obj.Tail.Value != null) return Guard(obj.Tail.Value, b, path + ".*", inner, trail);
            }
        }
        if (b is Sequence s)
        {
            // Anything the target may put in must still belong in the array it shares.
            if (!s.Readonly && own == Ownership.Shared && (silent || a is Sequence from &&
                (from.Readonly || !Algebra.Structural(from.Item, s.Item, trail) && trail.Written?.Invoke(a, s, null) != false))) return Write();
            return Guard((a as Sequence)?.Item ?? (a == Ty.Json ? Ty.Json : Ty.Unknown), s.Item, path + "[]", inner, trail);
        }
        if (b is not View y) return null;
        var x = a as View;
        // An implicit dictionary member has the same accessor constraints as a named one.
        Issue? GuardMember(Member? n, Member m)
        {
            if (!m.Readonly && n is { Readonly: true, Computed: true })
                return Write() with { Path = path + "." + m.Key, Actual = n.Type, Expected = m.Type };
            return Guard(n?.Type ?? (a == Ty.Json ? Ty.Json : Ty.Unknown), m.Type,
                path + "." + m.Key, Inner(own, n), trail);
        }
        if (y.Tail.Kind == TailKind.Dictionary)
        {
            if (a != Ty.Json && (x == null || !Accounts(x) &&
                (x.Tail == Tail.Open || x.Facts.Exclusions.Any(p => p.Value == Exclusion.Unstated && (!y.Facts.Exclusions.TryGetValue(p.Key, out var hide) || hide != Exclusion.Unstated)))))
                return Hidden();
            if (y.Tail.Writable && own == Ownership.Shared && (x == null || x.Frozen || x.Tail.Value != null && !x.Tail.Writable ||
                !(x.Tail.Writable && Algebra.Structural(x, y, trail)) && trail.Written?.Invoke(x, y, null) != false)) return Write();
            if (x?.Tail.Value is Ty v && Guard(v, y.Tail.Value!, path + ".*", inner, trail) is Issue g) return g;
            if (x != null)
                foreach (var m in x.Ordered)
                    if (!y.Facts.Members.ContainsKey(m.Key) && y.Facts.Named(m.Key) is Member target &&
                        GuardMember(m, target) is Issue e) return e;
        }
        if (y.Tail == Tail.Exact && a != Ty.Json && (x == null || !Accounts(x))) return Hidden();
        foreach (var m in y.Ordered)
        {
            var n = x?.Facts.Named(m.Key);
            if (x?.Facts.Absent(m.Key) == true && m.Optional && m.Readonly) continue;
            if (!m.Readonly && own == Ownership.Shared && (x != null || silent) && (Frozen(a) || silent || n?.Readonly == true ||
                (n == null || !Algebra.Structural(n.Type, m.Type, trail) || m.Optional && !n.Optional) && trail.Written?.Invoke(a, y, m) != false))
                return Write() with { Path = path + "." + m.Key, Actual = n?.Type ?? Ty.Unknown, Expected = m.Type };
            if (GuardMember(n, m) is Issue e)
                // A view that names other members has said what may be written, and this is not in it.
                return n == null && x != null && e.Reason == Reason.Silent ? e with { Reason = Reason.SharedWrite, Message = "Use a readonly target or make a fresh copy." } : e;
        }
        return null;
    }

    private static bool Frozen(Ty t) => t == Ty.Json || t is View { Frozen: true } or Sequence { Frozen: true };

    private static Ownership Inner(Ownership own) => own == Ownership.Whole ? own : Ownership.Shared;
    // What a getter gives is not held by the object it is asked of, so anyone may hold it, and the next answer may differ.
    private static Ownership Inner(Ownership own, Member? m) => m is { Computed: true } ? Ownership.Shared : Inner(own);

    // A check looks at the object once, and another name for the object may write it later.
    // It can only settle what no such write can change: which arm of a union the object
    // belongs to, or anything about an object that nobody else holds. This gives the first
    // thing the check would find out that may stop being true.
    private static Issue? Transient(Ty a, Ty b, string path, Ownership own, Trail trail)
    {
        if ((a.Recursive || b.Recursive) && !trail.First(Relation.LastShared + (int)own, a, b)) return null;
        (a, b) = (a.Head, b.Head);
        // An arm that can never pass is ruled out for good. A JSON value and a primitive never change.
        if (Frozen(a) && own == Ownership.Shared) own = Ownership.Outer;
        if (Keeps(a, b, own, trail) || !Overlaps(a, b, trail) || a == Ty.Json) return null;
        // An arm that lies wholly in the target stays there, whatever else it may fit for now.
        if (a is Union) return a.Arms.Select(x => Transient(x, b, path, own, trail)).FirstOrDefault(e => e != null);
        if (b is Union) return b.Arms.Select(y => Transient(a, y, path, own, trail)).FirstOrDefault(e => e != null);
        // The class that made an object says all that its instances hold, and never changes.
        if (b is View { Lineage.IsEmpty: false } made && !(a is View by && by.Lineage.Contains(made.Lineage[0])))
            return !made.Erased ? null : new(Reason.Transient, path, a, b, "An object does not say which type arguments its class had. Keep the type that says it.");
        if (a is Atom && a != Ty.Unknown && a != Ty.Object || b is Atom) return null;

        Issue May(string at, Ty from, Ty to) => new(Reason.Transient, at, from, to,
            "This can change through another name for the object. Say it in the source's type, or make a new object.");
        bool shared = own == Ownership.Shared;
        Issue? Slot(Ty from, Ty to, string at) => !shared ? Transient(from, to, at, Inner(own), trail)
            : Keeps(from, to, own, trail) ? null : May(at, from, to);
        if (b is Sequence s) return Slot((a as Sequence)?.Item ?? Ty.Unknown, s.Item, path + "[]");
        if (b is not View y) return null;
        var x = a as View;
        if (shared && y.Tail == Tail.Exact && x?.Tail != Tail.Exact) return May(path, a, b);
        if (y.Tail.Kind == TailKind.Dictionary && x?.Tail != Tail.Exact &&
            Slot(x?.Tail.Value ?? Ty.Unknown, y.Tail.Value!, path + ".*") is Issue other) return other;
        foreach (var k in (x?.Keys ?? []).Union(y.Keys).Union(x?.Facts.Exclusions.Keys ?? []).Union(y.Facts.Exclusions.Keys))
        {
            bool gone = x?.Facts.Absent(k) == true;
            var from = x?.Facts.Named(k);
            if (y.Facts.Absent(k) && !gone && shared) return May(path + "." + k, from?.Type ?? Ty.Unknown, Ty.Never);
            if (y.Facts.Named(k) is not Member to) continue;
            if (shared && !to.Optional && from?.Optional != false) return May(path + "." + k, from?.Type ?? Ty.Unknown, to.Type);
            if (from is { Computed: true } && !Keeps(from.Type, to.Type, Ownership.Shared, trail)) return May(path + "." + k, from.Type, to.Type);
            if (!gone && Slot(from?.Type ?? Ty.Unknown, to.Type, path + "." + k) is Issue e) return e;
        }
        return null;
    }

    // An object keeps its class for good. The view it gets can write only what the old view could.
    internal static Ty AsInstance(Ty arm, View target)
    {
        arm = arm.Head;
        var v = arm as View;
        if (v == null && arm != Ty.Unknown && arm != Ty.Object) return Ty.Never;
        if (v != null && (v.ClassName != null && v.ClassName == target.ClassName || Subset(v, target))) return v;
        return v != null && !Overlaps(v, target) ? Ty.Never : Narrow(arm, target);
    }

    // What a variable of the first type shows once a test has found the second. A test finds out
    // what the object is, and nobody gains the right to write it. Where the declared type grants a
    // write, the view keeps it. Where that type is silent, nothing below can be written either.
    public static Ty Narrow(Ty declared, Ty shown) => Ty.Or(shown.Arms.Select(arm =>
    {
        if (arm is not View and not Sequence) return arm;
        // The object may have come as an arm that says nothing about writing: `unknown`, or `T` in `T | T[]`.
        if (declared.Arms.Any(d => d == Ty.Unknown || d == Ty.Object || Frozen(d))) return Silence(arm);
        if (declared.Arms.Any(d => Algebra.Structural(d, arm))) return arm;
        var known = declared.Arms.Where(d => d is View or Sequence && Overlaps(d, arm)).ToArray();
        if (known.Length == 0) return Silence(arm);
        // What was not said before is silent. What was said keeps its writes, narrowed in the same way.
        Ty Below(Ty type, IEnumerable<Ty?> before)
        {
            var old = before.ToArray();
            if (old.Contains(null)) return Silence(type);
            var said = Ty.Or(old.OfType<Ty>());
            return Algebra.Structural(said, type) ? type : type.Recursive ? Definition.OnDemand($"{type} found", () => Narrow(said, type)) : Narrow(said, type);
        }
        // Whatever may be written through the narrower type could be written through the wider one.
        if (arm is Sequence s)
        {
            var arrays = known.OfType<Sequence>().ToArray();
            return new Sequence(Below(s.Item, arrays.Select(a => a.Item)),
                s.Readonly || !arrays.All(a => !a.Readonly && Subset(s.Item, a.Item))) { Frozen = s.Frozen };
        }
        var v = (View)arm;
        var views = known.OfType<View>().ToArray();
        return Rebuild(v, m =>
        {
            var old = views.Select(o => o.Facts.Named(m.Key)).ToArray();
            bool writes = old.All(o => o is { Readonly: false } && Subset(m.Type, o.Type));
            return m with { Readonly = m.Readonly || !writes, Type = Below(m.Type, old.Select(o => o?.Type)) };
        }, bound => Below(bound, views.Select(o => o.Tail.Value)), v.Tail.Writable && views.All(o => o.Tail.Writable));
    }));

    // The same description with no right to write anything that can be reached through it.
    public static Ty Silence(Ty type) => Silence(type, new(ReferenceEqualityComparer.Instance));
    private static Ty Silence(Ty type, Dictionary<Ty, Definition> named)
    {
        switch (type)
        {
            case Union u: return Ty.Or(u.Options.Select(o => Silence(o, named)));
            case Sequence s: return new Sequence(Silence(s.Item, named), true) { Frozen = s.Frozen };
            case View v: return Rebuild(v, m => m with { Readonly = true, Type = Silence(m.Type, named) }, bound => Silence(bound, named), false);
            case Reference r:
                if (named.TryGetValue(r, out var made)) return made.Of();
                named[r] = made = new Definition($"readonly {r}");
                made.Be(Silence(r.Unfold(), named));
                return made.Of();
            default: return type;
        }
    }

    private static View Rebuild(View v, Func<Member, Member> member, Func<Ty, Ty> bound, bool writable) =>
        new(v.Ordered.Select(member), v.Tail.Kind == TailKind.Dictionary ? Tail.Computed(bound(v.Tail.Value!), writable) : v.Tail,
            v.Facts.Exclusions, v.ClassName)
        { ConstructionOrder = v.ConstructionOrder, ReservationOrders = v.ReservationOrders, Frozen = v.Frozen, Lineage = v.Lineage, Erased = v.Erased };

    internal static bool Overlaps(Ty a, Ty b) => Overlaps(a, b, new());
    internal static bool Overlaps(Ty a, Ty b, Trail trail) => !a.Recursive && !b.Recursive
        ? Touches(a, b, trail) : trail.Holds(Relation.Overlap, a, b, () => Touches(a.Head, b.Head, trail));

    private static bool Touches(Ty a, Ty b, Trail trail)
    {
        if (a == Ty.Never || b == Ty.Never) return false;
        if (a is Union || b is Union) return a.Arms.Any(x => b.Arms.Any(y => Overlaps(x, y, trail)));
        if (a == Ty.Unknown || b == Ty.Unknown) return true;
        if (a == Ty.Json || b == Ty.Json)
        {
            var other = a == Ty.Json ? b : a;
            return other is View v ? v.Lineage.IsEmpty && v.Ordered.All(m => m.Optional ||
                m.Key.Kind == KeyKind.Text && Overlaps(m.Type, Ty.Json, trail)) :
                other != Ty.Undefined && other != Ty.Function && other != Ty.Symbol && other != Ty.BigInt;
        }
        // The same answer as Algebra.Meet(a, b) != Never, without making the meet: of two large types that is a great deal.
        if (a == b || a is Sequence && b is Sequence) return true;
        if (a is not View x || b is not View y) return Subset(a, b) || Subset(b, a);
        if (!x.Lineage.IsEmpty && !y.Lineage.IsEmpty && !x.Lineage.Contains(y.Lineage[0]) && !y.Lineage.Contains(x.Lineage[0])) return false;
        // A member that both may leave out keeps no object from being in both.
        foreach (var k in x.Ordered.Where(static m => !m.Optional).Select(static m => m.Key).Union(y.Ordered.Where(static m => !m.Optional).Select(static m => m.Key)))
            if (x.Facts.Absent(k) || y.Facts.Absent(k) || !Overlaps(x.Facts.Named(k)?.Type ?? Ty.Unknown, y.Facts.Named(k)?.Type ?? Ty.Unknown, trail)) return false;
        return true;
    }

    // Partition just one independent choice at a time. Recurse into object
    // fields, but never assume all elements of a sequence make the same choice.
    // A reference is not opened, so the choices are finite.
    // Nor is a member of a shared object, which can make another choice later.
    private static IEnumerable<Ty>? Partition(Ty t, Ownership own, Func<Member, bool>? useful = null)
    {
        if (t is Union u) return u.Options;
        if (t == Ty.Boolean) return [Ty.Lit(true), Ty.Lit(false)];
        if (own == Ownership.Shared) return null;
        if (t is not View v) return null;
        foreach (var m in v.Ordered)
        {
            // Nor does a getter settle a choice: its next answer can be another.
            if (m.Computed || useful?.Invoke(m) == false) continue;
            View Replace(Member n) => new(v.Ordered.Select(z => z == m ? n : z), v.Tail, v.Facts.Exclusions, v.ClassName);
            if (m.Optional)
            {
                var missing = new View(v.Ordered.Where(z => z != m), v.Tail, v.Tail == Tail.Exact ? null :
                    v.Facts.Exclusions.SetItem(m.Key, Exclusion.Absent), v.ClassName);
                return [missing, Replace(m with { Optional = false })];
            }
            if (Partition(m.Type, Inner(own)) is { } alternatives)
                return alternatives.Select(type => Replace(m with { Type = type }));
        }
        return null;
    }

    // Splitting a member helps only when some arm asks for less than all of it.
    private static bool Decides(Member m, Ty target, Trail trail) => target.Arms.Any(arm => arm is View y &&
        (y.Facts.Absent(m.Key) || y.Facts.Named(m.Key) is Member to &&
            (m.Optional && !to.Optional || !Subset(m.Type, to.Type, trail))));

    public static bool Subset(Ty a, Ty b) => Subset(a, b, new());
    internal static bool Subset(Ty a, Ty b, Trail trail) => Keeps(a, b, Ownership.Whole, trail);
    // Every value of the first fits the second, and stays in the arm it fits.
    // A JSON value has no cycles, and a recursive type can hold one. That is never proven.
    private static bool Keeps(Ty a, Ty b, Ownership own, Trail trail) => a == b || (!a.Recursive && !b.Recursive
        ? Within(a, b, own, trail) : trail.Holds(Relation.KeepShared + (int)own, a, b,
            () => Within(a.Head, b.Head, own, trail), b.Head == Ty.Json));

    private static bool Within(Ty a, Ty b, Ownership own, Trail trail)
    {
        bool Inside(Ty x, Ty y) => Keeps(x, y, Inner(own), trail);
        if (a == Ty.Never || b == Ty.Unknown || Algebra.Structural(a, b, trail)) return true;
        if (a is Union) return a.Arms.All(x => Keeps(x, b, own, trail));
        if (b is Union)
        {
            if (b.Arms.Any(y => Keeps(a, y, own, trail))) return true;
            return Partition(a, own, m => Decides(m, b, trail)) is { } parts && parts.All(part => Keeps(part, b, own, trail));
        }
        if (b == Ty.Object) return a is View or Sequence || a == Ty.Function;
        if (b == Ty.Json) return a switch
        {
            View obj => Accounts(obj) && obj.Ordered.All(m => m.Key.Kind == KeyKind.Text && Inside(m.Type, b)) &&
                (obj.Tail.Value == null || Inside(obj.Tail.Value, b)),
            Sequence seq => Inside(seq.Item, b),
            Atom atom => atom.Tag is Kind.String or Kind.Number or Kind.Boolean or Kind.Null,
            _ => false
        };
        if (a is Atom p && b is Atom q) return p.Tag == q.Tag && q.Literal == null;
        if (a is Sequence i && b is Sequence j) return Inside(i.Item, j.Item);
        if (a is not View x || b is not View y) return false;
        if (!y.Lineage.IsEmpty && !x.Lineage.Contains(y.Lineage[0])) return false;
        if (y.Tail == Tail.Exact && x.Tail != Tail.Exact) return false;
        if (y.Tail.Kind == TailKind.Dictionary && (x.Tail == Tail.Open ||
            x.Tail.Value != null && !Inside(x.Tail.Value, y.Tail.Value!))) return false;
        foreach (var k in x.Keys.Union(y.Keys).Union(x.Facts.Exclusions.Keys).Union(y.Facts.Exclusions.Keys))
        {
            if (y.Facts.Absent(k) && !x.Facts.Absent(k)) return false;
            if (y.Facts.Named(k) is not Member to) continue;
            var from = x.Facts.Named(k);
            if (!to.Optional && from?.Optional != false) return false;
            if (!x.Facts.Absent(k) && !Keeps(from?.Type ?? Ty.Unknown, to.Type, Inner(own, from), trail)) return false;
        }
        return true;
    }
}
