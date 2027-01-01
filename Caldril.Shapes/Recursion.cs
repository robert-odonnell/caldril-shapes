using System.Collections.Immutable;
using System.Runtime.CompilerServices;
namespace Caldril.Shapes;

// A named description that may mention itself. The body is given once, after references to it exist.
public sealed class Definition(string name, params string[] parameters)
{
    // Arguments nested deeper than this come from an instantiation that keeps growing.
    internal const int DeepestArgument = 100;
    private readonly Dictionary<int, List<Reference>> instances = [];
    private Ty? body;
    private Func<Ty>? later;
    public string Name { get; } = name;
    public ImmutableArray<string> Parameters { get; } = [.. parameters];
    public bool Defined => body != null || later != null;
    internal Ty Body
    {
        get
        {
            if (body == null && later is { } make)
            {
                later = null;
                Be(make());
            }
            return body ?? throw new InvalidOperationException($"{Name} is used before it is defined.");
        }
    }

    // The description is asked for when something first looks inside.
    public static Reference OnDemand(string name, Func<Ty> description) => new Definition(name) { later = description }.Of();
    public int Instances { get { lock (instances) return instances.Values.Sum(l => l.Count); } }

    // One object for each instantiation, so a cycle of references comes back to the same object.
    public Reference Of(params Ty[] arguments)
    {
        if (arguments.Length != Parameters.Length)
            throw new ArgumentException($"{Name} takes {Parameters.Length} type arguments.");
        if (arguments.Any(a => a.Height > DeepestArgument))
            throw new Pause(Pending.Budget, $"{Name} keeps producing new instantiations.");
        var hash = new HashCode();
        foreach (var a in arguments) hash.Add(a.Mark);
        lock (instances)
        {
            if (!instances.TryGetValue(hash.ToHashCode(), out var row)) instances[hash.ToHashCode()] = row = [];
            foreach (var r in row)
                if (r.Arguments.Zip(arguments).All(p => Algebra.Written(p.First, p.Second))) return r;
            row.Add(new(this, [.. arguments]));
            return row[^1];
        }
    }

    public Definition Be(Ty description)
    {
        if (body != null) throw new InvalidOperationException($"{Name} is already defined.");
        var free = Recursion.Free(description);
        if (free.Except(Parameters).FirstOrDefault() is string stray)
            throw new ArgumentException($"{Name} does not declare {stray}.");
        int parts = 0;
        body = Recursion.Lift(description, true, () => $"{Name}#{++parts}");
        try { Recursion.CheckBounds(body); }
        catch { body = null; throw; }
        return this;
    }
    public override string ToString() => Name;
}

public sealed class Reference : Ty
{
    private Ty? unfolded;
    internal Reference(Definition target, ImmutableArray<Ty> arguments)
    {
        Target = target;
        Arguments = arguments;
        Height = 1 + arguments.Select(a => a.Height).DefaultIfEmpty().Max();
    }
    public Definition Target { get; }
    public ImmutableArray<Ty> Arguments { get; }
    internal override bool Recursive => true;
    internal override int Height { get; }
    protected override int Hash() => RuntimeHelpers.GetHashCode(this);

    // One level. References inside the result still name their own definitions.
    public Ty Unfold()
    {
        if (unfolded != null) return unfolded;
        var body = Target.Body;
        if (Arguments.IsEmpty && !Recursion.HasFormula(body)) return unfolded = body;
        return unfolded = Recursion.Guarded(this, () => Algebra.Bind(body,
            Target.Parameters.Zip(Arguments).ToDictionary(p => p.First, p => p.Second), null, true));
    }
    public override string ToString() => Arguments.IsEmpty ? Target.Name : $"{Target.Name}<{string.Join(", ", Arguments)}>";
}

internal static class Recursion
{
    [ThreadStatic] private static HashSet<Reference>? opening;

    internal static T Guarded<T>(Reference r, Func<T> work)
    {
        opening ??= [];
        if (!opening.Add(r)) throw new ArgumentException($"{r} refers to itself with no member in between.");
        try { return work(); }
        finally { opening.Remove(r); }
    }

    // The arms behind any references at the head, before equal arms are dropped.
    internal static IEnumerable<Ty> Flat(Ty t) => t switch
    {
        Reference r => Guarded(r, () => Flat(r.Unfold()).ToArray()),
        Union u => u.Flat,
        _ => t == Ty.Never ? [] : [t]
    };

    internal static bool HasFormula(Ty t) => t switch
    {
        Formula => true,
        Union u => u.Options.Any(HasFormula),
        Sequence s => HasFormula(s.Item),
        Reference r => r.Arguments.Any(HasFormula),
        View v => v.Ordered.Any(m => HasFormula(m.Type)) || v.Tail.Value is Ty item && HasFormula(item),
        _ => false
    };

    internal static HashSet<string> Free(Ty t)
    {
        HashSet<string> found = [];
        void Name(Key k)
        {
            if (k.Kind == KeyKind.Variable) throw new ArgumentException($"A definition cannot leave the key {k.Name} open.");
        }
        void Walk(Ty x, bool template)
        {
            switch (x)
            {
                case Variable v when !template || v.Name != "$": found.Add(v.Name); break;
                case Union u: foreach (var a in u.Options) Walk(a, template); break;
                case Sequence s: Walk(s.Item, template); break;
                case Reference r: foreach (var a in r.Arguments) Walk(a, template); break;
                case Formula f:
                    foreach (var k in f.Keys) Name(k);
                    Walk(f.Left, template);
                    if (f.Right != null) Walk(f.Right, template || f.Operation == Op.Map);
                    break;
                case View v:
                    foreach (var m in v.Ordered) { Name(m.Key); Walk(m.Type, template); }
                    foreach (var k in v.Facts.Exclusions.Keys) Name(k);
                    if (v.Tail.Value is Ty item) Walk(item, template);
                    break;
            }
        }
        Walk(t, false);
        return found;
    }

    // An operation below the head may need the definition being opened. Give it a name
    // of its own, so it is worked out only when something looks inside it.
    internal static Ty Lift(Ty t, bool head, Func<string> name)
    {
        if (!t.Recursive) return t;
        switch (t)
        {
            case Formula f:
                var same = new Formula(f.Operation, Lift(f.Left, true, name),
                    f.Right == null ? null : Lift(f.Right, f.Operation != Op.Map, name), f.Keys);
                if (head) return same;
                string[] free = [.. Free(same)];
                return new Definition(name(), free).Be(same).Of([.. free.Select(n => new Variable(n))]);
            case Union u: return Ty.Or(u.Options.Select(a => Lift(a, head, name)));
            case Sequence s: return new Sequence(Lift(s.Item, false, name), s.Readonly) { Frozen = s.Frozen };
            case Reference r: return r.Arguments.IsEmpty ? r : r.Target.Of([.. r.Arguments.Select(a => Lift(a, false, name))]);
            case View v when HasFormula(v):
                var tail = v.Tail.Kind == TailKind.Dictionary ? Tail.Computed(Lift(v.Tail.Value!, false, name), v.Tail.Writable) : v.Tail;
                return new View(v.Ordered.Select(m => m with { Type = Lift(m.Type, false, name) }), tail, v.Facts.Exclusions, v.ClassName)
                { ConstructionOrder = v.ConstructionOrder, ReservationOrders = v.ReservationOrders, Frozen = v.Frozen, Lineage = v.Lineage, Erased = v.Erased };
            default: return t;
        }
    }

    // A dictionary written around an unfinished definition could not be checked when it was built.
    internal static void CheckBounds(Ty t)
    {
        switch (t)
        {
            case Union u: foreach (var a in u.Options) CheckBounds(a); break;
            case Sequence s: CheckBounds(s.Item); break;
            case View v:
                v.Facts.CheckBound();
                foreach (var m in v.Ordered) CheckBounds(m.Type);
                if (v.Tail.Value is Ty item) CheckBounds(item);
                break;
        }
    }
}

internal enum Relation
{
    Shape, View, Overlap,
    // One each for shared, new and wholly new objects, in the order of Ownership.
    KeepShared, KeepOuter, Subset, GuardShared, GuardOuter, GuardWhole, LastShared, LastOuter, LastWhole
}

// What one question has assumed so far. A pair met again while it is being compared is taken
// to hold. If the comparison then fails, everything that relied on it is dropped.
internal sealed class Trail(Meter? meter = null)
{
    private const int Allowance = 1_000_000;
    private int used, building;
    private ImmutableHashSet<(Relation, object, object)> settled = [];
    private readonly HashSet<(Relation, object, object)> open = [], failed = [];
    private readonly Dictionary<(Ty, Ty), Slot> meets = [];
    private sealed class Slot { internal Ty? Result; internal Definition? Loop; }
    internal Meter? Meter => meter;
    internal Func<Ty, Ty, Member?, bool>? Written { get; init; }
    internal HashSet<object> Active { get; } = new(ReferenceEqualityComparer.Instance);

    // To try something without what the attempt finds out staying behind.
    internal Trail Fork()
    {
        var fork = new Trail(meter) { settled = settled, used = used, Written = Written };
        fork.open.UnionWith(open);
        fork.failed.UnionWith(failed);
        return fork;
    }

    internal void Step()
    {
        if (meter != null) meter.Node();
        else if (++used > Allowance) throw new Pause(Pending.Budget, "Work limit reached. The question remains open.");
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw new Pause(Pending.Budget, "The description is nested too deeply.");
    }

    // With acyclic, a value may not contain itself, so meeting the pair again is a failure.
    internal bool Holds(Relation relation, Ty a, Ty b, Func<bool> test, bool acyclic = false)
    {
        var key = (relation, (object)a, (object)b);
        if (open.Contains(key)) return !acyclic;
        if (settled.Contains(key)) return true;
        if (failed.Contains(key)) return false;
        Step();
        var before = settled;
        open.Add(key);
        bool holds = test();
        open.Remove(key);
        settled = holds ? settled.Add(key) : before;
        if (!holds) failed.Add(key);
        return holds;
    }

    // For a walk that stops at its first objection, a pair needs only one visit.
    internal bool First(Relation relation, Ty a, Ty b)
    {
        if (!open.Add((relation, a, b))) return false;
        Step();
        return true;
    }

    internal Ty Meet(Ty a, Ty b, Func<Ty> build)
    {
        if (meets.TryGetValue((a, b), out var slot))
            return slot.Result ?? (slot.Loop ??= new($"{a} & {b}")).Of();
        meets[(a, b)] = slot = new();
        Step();
        building++;
        var result = build();
        building--;
        // Name what is nested in another result. Written out, shared parts would be walked
        // once for every path that leads to them.
        if (building > 0 && result.Recursive && result is not Reference) slot.Loop ??= new($"{a} & {b}");
        slot.Loop?.Be(result);
        return slot.Result = building > 0 && result.Recursive && slot.Loop != null ? slot.Loop.Of() : result;
    }
}
