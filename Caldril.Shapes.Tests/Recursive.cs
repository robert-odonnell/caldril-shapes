using static Caldril.Shapes.Flow;
using Caldril.Shapes.Model;
namespace Caldril.Shapes.Tests;

internal static partial class Tests
{
    static int recursiveSystems, recursiveValues, recursiveProven, recursiveChecks, recursiveRefusals, cyclicValues, lastingArms;
    static Member Field(string name, Ty type, bool optional = false) => new(name, type, optional, true);

    // employee: { name: string; manager?: Employee | undefined }
    static Definition Employees(string name = "Employee")
    {
        var d = new Definition(name);
        return d.Be(new View([Field("name", Ty.String), Field("manager", Ty.Or(d.Of(), Ty.Undefined), true)]));
    }

    static void RecursiveTypes()
    {
        var employee = Employees().Of();
        var manager = ((View)employee.Unfold()).Facts.Named("manager")!.Type;

        // Unfolding once, and the name of a definition, change nothing.
        Assert(Algebra.Structural(employee, employee.Unfold()) && Algebra.Observational(employee, employee.Unfold()));
        Assert(Algebra.Structural(employee, Employees("Person").Of()));
        Assert(Ty.Or(employee, Employees("Person").Of()).Arms.Count() == 1);
        var a = new Definition("A"); var b = new Definition("B");
        a.Be(new View([Field("next", b.Of(), true)]));
        b.Be(new View([Field("next", a.Of(), true)]));
        var one = new Definition("One"); one.Be(new View([Field("next", one.Of(), true)]));
        Assert(Algebra.Structural(a.Of(), one.Of()) && Algebra.Structural(a.Of(), b.Of()));
        var other = new Definition("Other");
        other.Be(new View([Field("next", new View([Field("next", other.Of(), true), Field("x", Ty.Number)]), true)]));
        Assert(!Algebra.Structural(one.Of(), other.Of()));

        // An operation on one level leaves the levels below as they were.
        foreach (var op in new[] { Op.Optional, Op.Required, Op.Readonly, Op.Writable })
            Assert(((View)Algebra.Mark(employee, op)).Facts.Named("manager")!.Type == manager);
        Assert(((View)Algebra.Remove(employee, false, "name")).Facts.Named("manager")!.Type == manager);
        Assert(((View)Algebra.Keep(employee, "manager")).Facts.Named("manager")!.Type == manager);
        Assert(((View)Algebra.Remove(employee, false, "manager")).Facts.Named("manager") == null);
        var partial = Algebra.Mark(employee, Op.Optional);
        Obj nameless = new Obj().Put("manager", new Obj());
        Assert(Runtime.Fits(partial, new Obj()) && !Runtime.Fits(partial, nameless));

        // DeepPartial asks for every level: { [K in keyof T]?: DeepPartial<T[K]> }
        var deep = new Definition("DeepPartial", "T");
        deep.Be(new Formula(Op.Optional, new Formula(Op.Map, new Variable("T"), deep.Of(new Variable("$")))));
        var deepEmployee = deep.Of(employee);
        Assert(Runtime.Fits(deepEmployee, nameless) && !Runtime.Fits(deepEmployee, new Obj().Put("manager", new Obj().Put("name", 1))));
        Assert(Safety.Assign(employee, deepEmployee).Status == Status.Proven && deep.Instances < 10);

        // Substitution comes back to the same instantiation.
        var list = new Definition("List", "T");
        list.Be(new View([Field("value", new Variable("T")), Field("next", list.Of(new Variable("T")), true)]));
        var open = new View([Field("items", list.Of(new Variable("U")))]);
        var bound = (View)Algebra.Substitute(open, new Dictionary<string, Ty> { ["U"] = Ty.Number });
        Assert(Algebra.Unresolved(open) && !Algebra.Unresolved(bound) && bound.Facts.Named("items")!.Type == list.Of(Ty.Number));
        Assert(((View)list.Of(Ty.Number).Unfold()).Facts.Named("next")!.Type == list.Of(Ty.Number));
        Assert(Safety.Assign(list.Of(Ty.Lit(1)), list.Of(Ty.Number)).Status == Status.Proven);
        Assert(Safety.Assign(list.Of(Ty.Number), list.Of(Ty.Lit(1)), Ownership.Whole).Status == Status.Check);
        Assert(Safety.Assign(list.Of(Ty.Number), list.Of(Ty.Lit(1))).Error?.Reason == Reason.Transient);
        var wrong = Safety.Assign(list.Of(Ty.String), list.Of(Ty.Number));
        Assert(wrong.Status == Status.Refused && wrong.Error?.Path == "$.value");
        Assert(list.Instances < 10);

        // A member that asks for part of the definition it sits in.
        var comment = new Definition("Comment");
        comment.Be(new View([Field("text", Ty.String), Field("parent", new Formula(Op.Omit, comment.Of(), null, ["parent"]), true)]));
        var parent = ((View)comment.Of().Unfold()).Facts.Named("parent")!.Type;
        Assert(parent.Arms.Single() is View { Ordered: [{ Key.Name: "text" }] });

        // Writes compare exactly at every level, and meeting a pair again never excuses a difference.
        Definition Tree(string name, Ty value, bool write)
        {
            var d = new Definition(name);
            return d.Be(new View([new("value", value, false, !write), new("next", d.Of(), true, !write)]));
        }
        Assert(Safety.Assign(Tree("N", Ty.Number, true).Of(), Tree("M", Ty.Number, true).Of()).Status == Status.Proven);
        Assert(Safety.Assign(Tree("N", Ty.Lit(1), true).Of(), Tree("M", Ty.Number, true).Of()).Error?.Reason == Reason.SharedWrite);
        Assert(Safety.Assign(Tree("N", Ty.Lit(1), true).Of(), Tree("M", Ty.Number, false).Of()).Status == Status.Proven);
        var late = new Definition("Late");
        late.Be(new View([Field("next", late.Of(), true), Field("z", Ty.Number)]));
        var late2 = new Definition("Late2");
        late2.Be(new View([Field("next", late2.Of(), true), Field("z", Ty.String)]));
        Assert(Safety.Assign(late.Of(), late2.Of()).Status == Status.Refused);

        // The first arm fails after its q member held on the strength of the pair around it.
        // The second arm asks about q again and must not inherit that answer.
        (Definition Outer, Definition Inner) Knot(string name, Ty z)
        {
            var outer = new Definition(name); var inner = new Definition(name + ".q");
            inner.Be(new View([Field("p", outer.Of(), true)]));
            outer.Be(new View([Field("q", inner.Of()), Field("z", z)]));
            return (outer, inner);
        }
        var from = Knot("From", Ty.Number); var to = Knot("To", Ty.String);
        var source = new View([Field("a", from.Outer.Of()), Field("r", from.Inner.Of())]);
        var arms = Ty.Or(new View([Field("a", to.Outer.Of())]), new View([Field("r", to.Inner.Of())]));
        Assert(Safety.Assign(source, arms, Ownership.Whole).Status == Status.Check && !Safety.Subset(source, arms));
        Obj p = new(), q = new();
        q.Put("p", p); p.Put("q", q).Put("z", 1);
        Assert(Runtime.Fits(source, new Obj().Put("a", p).Put("r", q)) && !Runtime.Fits(arms, new Obj().Put("a", p).Put("r", q)));
        Assert(Runtime.Fits(arms, new Obj().Put("a", p).Put("r", new Obj())));

        // The same object twice is not a cycle. JSON refuses only the cycle.
        var tree = new Definition("Json tree");
        tree.Be(new View([Field("left", tree.Of(), true), Field("right", tree.Of(), true)], Tail.Exact));
        var shared = new Obj();
        var twice = new Obj().Put("left", shared).Put("right", shared);
        var loop = new Obj(); loop.Put("left", loop);
        Assert(Runtime.Fits(tree.Of(), twice) && Runtime.Fits(tree.Of(), loop));
        Assert(JsonProjection.Stringify(tree.Of(), twice).Get() == "{\"left\":{},\"right\":{}}");
        Assert(JsonProjection.Project(tree.Of(), loop).Error?.Reason == Reason.Cycle);
        Assert(Safety.Assign(tree.Of(), Ty.Json).Error?.Reason == Reason.SharedWrite);
        var json = Safety.Assign(tree.Of(), Ty.Json, Ownership.Whole);
        Assert(json.Status == Status.Check && json.Test!.Run(twice) == null && json.Test.Run(loop)?.Reason == Reason.Cycle);

        // Growing<T> never comes back to an instantiation it has had. Nothing is concluded from it.
        var growing = new Definition("Growing", "T");
        growing.Be(new View([Field("next", growing.Of(new Sequence(new Variable("T"))), true)]));
        var grows = growing.Of(Ty.Number);
        var growing2 = new Definition("Growing2", "T");
        growing2.Be(new View([Field("next", growing2.Of(new Sequence(new Variable("T"))), true)]));
        Assert(Safety.Assign(grows, growing2.Of(Ty.String)).Error?.Reason == Reason.Unresolved);
        Assert(new Evaluator().Assignable(grows, growing2.Of(Ty.String)) is Deferred<Answer> { Reason: Pending.Budget });
        Assert(new Evaluator(20).Assignable(grows, growing2.Of(Ty.String)) is Deferred<Answer> { Reason: Pending.Budget });
        Assert(Runtime.Fits(grows, new Obj().Put("next", new Obj())) && !Runtime.Fits(grows, new Obj().Put("next", 1)));
        Assert(Algebra.Remove(grows, false, "next") is View);

        // A description can be made as it is looked into, and then has no last level.
        int opened = 0;
        Reference Level(int depth) => Definition.OnDemand($"L{depth}", () => { opened++; return new View([Field("next", Level(depth + 1), true)]); });
        Assert(Runtime.Fits(Level(0), new Obj().Put("next", new Obj())) && opened == 2);
        Assert(new Evaluator(500).Assignable(Level(0), Level(0)) is Deferred<Answer> { Reason: Pending.Budget });

        // A definition needs a member between itself and its next mention.
        var bad = new Definition("Bad");
        bad.Be(Ty.Or(bad.Of(), Ty.Number));
        try { _ = bad.Of().Arms.Count(); Assert(false, "accepted a definition without a member in between"); }
        catch (ArgumentException) { }

        // A dictionary written around an unfinished definition is still checked.
        var map = new Definition("Map");
        try
        {
            map.Be(new View([Field("a", Ty.Number)], Tail.Dictionary(map.Of())));
            Assert(false, "accepted a member outside the dictionary's bound");
        }
        catch (ArgumentException) { Assert(!map.Defined); }
    }

    static void SharedArraysAndJson()
    {
        Ty either = Ty.Or(Ty.Number, Ty.String);
        Sequence numbers = new(Ty.Number), wide = new(either);
        Assert(Safety.Assign(numbers, wide).Error?.Reason == Reason.SharedWrite);
        Assert(Safety.Assign(numbers, wide, fresh: true).Status == Status.Proven);
        Assert(Safety.Assign(numbers, new Sequence(either, true)).Status == Status.Proven);
        Assert(Safety.Assign(new Sequence(Ty.Number, true), numbers).Error?.Reason == Reason.SharedWrite);
        Assert(Safety.Assign(numbers, new Sequence(Ty.Number)).Status == Status.Proven);

        // Nobody writes a JSON value, so a readonly schema keeps what its check found.
        View Schema(Ty t, bool write = false) => new([new("n", t, false, !write)]);
        Assert(Safety.Assign(Ty.Json, Schema(Ty.Number)).Status == Status.Check);
        Assert(Safety.Assign(Ty.Json, Schema(Ty.Number, true)).Error?.Reason == Reason.Silent);
        Assert(Safety.Assign(Ty.Json, Schema(Ty.Number, true), Ownership.Whole).Status == Status.Check);
        Assert(Safety.Assign(Ty.Json, new Sequence(Ty.Number, true)).Status == Status.Check);
        Assert(Safety.Assign(Ty.Json, new Sequence(Ty.Number)).Error?.Reason == Reason.Silent);
        // The other way, an object that somebody else holds does not become JSON.
        View point = new([new("x", Ty.Number)], Tail.Exact);
        Assert(Safety.Assign(point, Ty.Json).Error?.Reason == Reason.SharedWrite);
        Assert(Safety.Assign(point, Ty.Json, fresh: true).Status == Status.Proven);
        View around = new([new("p", point)], Tail.Exact);
        Assert(Safety.Assign(around, Ty.Json, fresh: true).Error is { Path: "$.p", Reason: Reason.SharedWrite });
        Assert(Safety.Assign(around, Ty.Json, Ownership.Whole).Status == Status.Proven);

        // After the check, the variable holds what both sides allow.
        var checkedValue = Binding.Annotate(Schema(Ty.Number)).CheckedAssignment(Binding.Annotate(Ty.Json), new Obj().Put("n", 1)).Get();
        Assert(checkedValue.Current != Ty.Never && Runtime.Fits(checkedValue.Current, new Obj().Put("n", 1)));

        // The same holds once a test has opened the JSON value, even if a view names a writable member.
        View inside = new([new("n", Ty.Number)]) { Frozen = true };
        Assert(Safety.Assign(inside, Schema(Ty.Number, true)).Error?.Reason == Reason.Silent);
        Assert(Safety.Assign(inside, Schema(Ty.Lit(1))).Status == Status.Check);

        // The usual walk over a JSON value.
        var any = Binding.Annotate(Ty.Json);
        var text = Split(any, new TypeOf(Kind.String));
        Assert(text.Yes.View == Ty.String && !text.No.View.Arms.Contains(Ty.String));
        var absent = Split(text.No, new EqualAbsent());
        var array = Split(absent.No, new IsArray());
        Assert(array.Yes.View is Sequence { Readonly: true } items && items.Item == Ty.Json);
        var rest = Split(array.No, new TypeOf(Kind.Object));
        Assert(rest.Yes.View is View { Tail.Kind: TailKind.Dictionary } && Safety.Assign(rest.Yes.View, Ty.Json).Status == Status.Proven);
        Assert(Algebra.Structural(rest.No.View, Ty.Or(Ty.Number, Ty.Boolean)));
        Assert(Split(Binding.Annotate(Ty.Object), new TypeOf(Kind.Function)).Yes.View == Ty.Function);
        Assert(Split(Binding.Annotate(Ty.Object), new TypeOf(Kind.Object)).No.View == Ty.Function);

        // Code that no path reaches keeps the declared type.
        View Row(string tag) => new([new("k", Ty.Lit(tag))]);
        var ab = Binding.Annotate(Ty.Or(Row("a"), Row("b")));
        var dead = Split(ab, new Or(new Tag("k", Ty.Lit("c")), new Tag("k", Ty.Lit("d")))).Yes;
        Assert(dead.View == Ty.Never && dead.Declared == ab.Declared && dead.CanAssign(Binding.Annotate(Row("a"))).Status == Status.Proven);

        // Members the target does not divide are not worth dividing.
        Member[] flags = [.. Enumerable.Range(0, 24).Select(i => new Member("f" + i, Ty.Boolean, false, true))];
        View Flagged(Ty ok) => new([.. flags, new("ok", ok, false, true)]);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert(Safety.Assign(Flagged(Ty.Boolean), Ty.Or(Flagged(Ty.Lit(true)), Flagged(Ty.Lit(false))), fresh: true).Status == Status.Proven);
        Assert(watch.ElapsedMilliseconds < 2000);
    }

    // Two or three definitions that mention each other, compared with the fixpoint model.
    static void RecursiveSystem(int seed)
    {
        var random = new Random(seed);
        string[] names = ["P", "Q", "R"], fields = ["a", "b", "n"];
        object?[] scalars = [0, 1, "s", null, Token.Undefined];
        Domain Item(int depth)
        {
            List<object?> choices = [];
            for (int i = random.Next(1, 3); i > 0; i--)
                choices.Add(random.Next(depth > 0 ? 8 : 6) switch
                {
                    0 => typeof(int),
                    1 => scalars[random.Next(scalars.Length)],
                    2 or 3 or 4 => new Link(names[random.Next(3)]),
                    5 => new Domain(new Link(names[random.Next(3)])),
                    _ => Row(depth - 1)
                });
            return new([.. choices]);
        }
        Contract Row(int depth)
        {
            var used = fields.Where(_ => random.Next(3) > 0).OrderBy(_ => random.Next()).ToArray();
            var rows = used.Select(f => new Field(f, Item(depth), random.Next(2) == 0)).ToArray();
            int tail = random.Next(4);
            return new(rows, tail == 0, tail == 1 && rows.Length == 0 ? Item(depth) : null);
        }
        var system = names.ToDictionary(n => n, _ => random.Next(4) == 0 ? new Domain(Row(1), Row(1)) : new Domain(Row(1)));
        var model = new Fixpoint(system);
        Dictionary<string, Definition> Build(string suffix)
        {
            var made = names.ToDictionary(n => n, n => new Definition(n + suffix));
            Ty Of(Domain d) => Ty.Or([.. d.Choices.Select(c => c switch
            {
                Link l => made[l.Name].Of(),
                Contract r => Shape(r),
                Domain item => new Sequence(Of(item), true),
                _ => Translate(new Domain(c))
            })]);
            View Shape(Contract r) => new(r.Fields.Select(f => new Member(f.Name, Of(f.Values), f.Optional, true)),
                r.Closed ? Tail.Exact : r.Others == null ? Tail.Open : Tail.Dictionary(Of(r.Others)));
            foreach (var n in names) made[n].Be(Of(system[n]));
            return made;
        }
        var types = Build(""); var again = Build("'");

        // Values made to fit, some closed into cycles, some damaged.
        List<Bag> made = [];
        object? Make(Domain d, int depth)
        {
            var c = d.Choices[random.Next(d.Choices.Length)];
            if (random.Next(20) == 0) return scalars[random.Next(scalars.Length)];
            if (c is Link l)
            {
                if (made.Count > 0 && (depth <= 0 || random.Next(4) == 0)) return made[random.Next(made.Count)];
                return depth <= -3 ? new Bag() : Make(system[l.Name], depth - 1);
            }
            if (c is Domain item) return Enumerable.Range(0, random.Next(3)).Select(_ => Make(item, depth - 1)).ToArray();
            if (c is not Contract row) return c is Type ? random.Next(3) : c;
            var bag = new Bag(); made.Add(bag);
            foreach (var f in row.Fields)
                if (!f.Optional || depth > 0 && random.Next(3) > 0) bag[f.Name] = Make(f.Values, depth - 1);
            if (row.Others != null && depth > 0 && random.Next(2) == 0) bag["m"] = Make(row.Others, depth - 1);
            if (!row.Closed && row.Others == null && random.Next(6) == 0) bag["extra"] = random.Next(2);
            return bag;
        }
        var converted = new Dictionary<object, object>(ReferenceEqualityComparer.Instance);
        object? Convert(object? v)
        {
            if (v is Token t) return Enum.Parse<Special>(t.ToString());
            if (v is not Bag and not object?[]) return v;
            if (converted.TryGetValue(v, out var done)) return done;
            if (v is object?[] array)
            {
                var copy = new object?[array.Length]; converted[v] = copy;
                for (int i = 0; i < copy.Length; i++) copy[i] = Convert(array[i]);
                return copy;
            }
            var obj = new Obj(); converted[v] = obj;
            foreach (var (k, x) in (Bag)v) obj.Put(k, Convert(x));
            return obj;
        }
        List<(object? Model, object? Value)> values = [];
        for (int i = 0; i < 24; i++)
        {
            made.Clear();
            var v = Make(system[names[i % 3]], 3);
            values.Add((v, Convert(v)));
        }
        recursiveSystems++;
        foreach (var n in names)
        {
            Ty type = types[n].Of();
            Assert(Algebra.Structural(type, again[n].Of()) && Algebra.Observational(type, types[n].Of().Unfold()));
            var asJson = Safety.Assign(type, Ty.Json, Ownership.Whole);
            var some = Algebra.Mark(type, Op.Optional);
            foreach (var (m, v) in values)
            {
                bool fits = model.Accepts(system[n], m);
                recursiveValues++;
                Assert(Runtime.Fits(type, v) == fits, $"{seed} {n} {type}");
                var cyclic = JsonOracle.Inspect(m) is { Reason: "Cycle" };
                if (cyclic) cyclicValues++;
                if (fits && asJson.Status == Status.Proven) Assert(JsonOracle.Inspect(m) == null, $"{seed} {n} is not JSON");
                // One level may lose members. The levels below still name whole definitions.
                if (fits && v is Obj o && random.Next(3) == 0)
                {
                    var fewer = new Obj();
                    foreach (var k in o.Keys.Where(_ => random.Next(2) == 0)) fewer.Put(k, o[k].Data);
                    Assert(Runtime.Fits(some, fewer), $"{seed} Partial {n}");
                }
            }
            foreach (var p in names)
            {
                Ty target = types[p].Of();
                var answer = Safety.Assign(type, target, Ownership.Whole);
                // What a check on a shared object found must be true of all the object can become.
                var shared = Safety.Assign(type, target);
                Assert(shared.Status == Status.Refused || answer.Status != Status.Refused);
                if (shared.Status != Status.Refused)
                    foreach (var arm in system[n].Choices)
                    {
                        var can = values.Where(v => model.Accepts(new Domain(arm), v.Model)).ToArray();
                        var results = can.Select(v => model.Accepts(system[p], v.Model)).Distinct().Count();
                        Assert(results < 2, $"{seed} {n} to {p} does not last");
                        if (can.Length > 1 && n != p) lastingArms++;
                    }
                var both = Algebra.Meet(type, target);
                if (answer.Status == Status.Proven) recursiveProven++;
                else if (answer.Status == Status.Check) recursiveChecks++;
                else recursiveRefusals++;
                foreach (var (m, v) in values)
                {
                    bool from = model.Accepts(system[n], m), to = model.Accepts(system[p], m);
                    if (from && answer.Status == Status.Proven) Assert(to, $"{seed} {n} to {p} proven");
                    if (from && to) Assert(answer.Error?.Reason is not (Reason.Incompatible or Reason.Missing), $"{seed} {n} to {p} refused");
                    if (from && answer.Status == Status.Check) Assert(answer.Test!.Run(v) == null == to, $"{seed} {n} to {p} checked");
                    Assert(Runtime.Fits(both, v) == (from && to), $"{seed} {n} & {p}");
                }
            }
        }
    }

    static void Recursive(bool extended)
    {
        Example(RecursiveTypes);
        Example(SharedArraysAndJson);
        for (int i = 0; i < (extended ? 6000 : 300); i++) RecursiveSystem(i);
        // These shared so much between nested results that walking them once took minutes.
        var watch = System.Diagnostics.Stopwatch.StartNew();
        RecursiveSystem(1988);
        RecursiveSystem(1507);
        Assert(watch.Elapsed.TotalSeconds < 10);
        Assert(recursiveProven > 0 && recursiveChecks > 0 && recursiveRefusals > 0 && cyclicValues > 0 && lastingArms > 0);
        Console.WriteLine($"Recursive systems={recursiveSystems} values={recursiveValues} cyclic={cyclicValues} Proven={recursiveProven} Check={recursiveChecks} Refused={recursiveRefusals} lasting={lastingArms}");
    }
}
