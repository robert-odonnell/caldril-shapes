namespace Caldril.Shapes;

public enum Special { Undefined, Function, Symbol }
public sealed class Slot(object? value, Ty? declaration = null, Func<object?>? getter = null)
{
    public int Reads { get; private set; }
    public object? Data { get; } = value;
    public Ty? Declaration { get; } = declaration;
    public object? Read()
    {
        Reads++;
        return getter == null ? Data : getter();
    }
}
// Slot providers supply physical presence and construction order only.
// Visibility and reservations always come from the observation's view.
public interface IObjectSlots
{
    IEnumerable<Key> Keys { get; }
    Slot? Find(Key key);
    void Set(Key key, Slot slot);
}

public class Obj
{
    private sealed class OrderedSlots : IObjectSlots
    {
        private readonly Dictionary<Key, Slot> slots = [];
        private readonly List<Key> order = [];
        public IEnumerable<Key> Keys => order;
        public Slot? Find(Key key) => slots.GetValueOrDefault(key);
        public void Set(Key key, Slot slot)
        {
            if (slots.TryAdd(key, slot)) order.Add(key);
            else slots[key] = slot;
        }
    }

    public sealed override bool Equals(object? other) => ReferenceEquals(this, other);
    public sealed override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
    private readonly IObjectSlots storage;
    private readonly Dictionary<Key, Ty> inherited = [];
    private readonly HashSet<string> classes = [];
    public Obj() : this(new OrderedSlots()) { }
    protected Obj(IObjectSlots storage) => this.storage = storage;
    public IEnumerable<Key> Keys => storage.Keys;
    public Slot this[Key k] => storage.Find(k) ?? throw new KeyNotFoundException(k.ToString());
    public bool Has(Key k) => storage.Find(k) != null;
    public Obj Put(Key key, object? value) => Set(key, new(value));
    // What the object's class provides. It can be read through the object and is never listed.
    public Obj Inherit(Key key, Ty declared) { inherited[key] = declared; return this; }
    public Obj InstanceOf(params string[] names) { classes.UnionWith(names); return this; }
    public bool IsInstance(string name) => classes.Contains(name);
    internal bool HasInherited => inherited.Count != 0;
    public Ty? Inherited(Key key) => Has(key) ? null : inherited.GetValueOrDefault(key);
    public Obj Getter(Key key, Ty declared, Func<object?> read) => Set(key, new(null, declared, read));
    private Obj Set(Key k, Slot s)
    {
        storage.Set(k, s);
        return this;
    }
}
public sealed record Outcome<T>(T? Value, Issue? Error = null)
{
    public T Get() => Error == null ? Value! : throw new InvalidOperationException(Error.ToString());
}
public sealed record Entry(Key Key, Ty View, Slot Slot);
public sealed record Listing(IReadOnlyList<Entry> Entries, IReadOnlyList<Key> Positions)
{
    public IEnumerable<Key> Keys => Entries.Select(e => e.Key);
}
public sealed record Operand(Ty View, Obj Value);

public static partial class Runtime
{
    public static Ty Actual(object? value) => value switch
    {
        null => Ty.Null,
        Special.Undefined => Ty.Undefined,
        Special.Function => Ty.Function,
        Special.Symbol => Ty.Symbol,
        Obj => Ty.Object,
        object?[] => new Sequence(Ty.Unknown),
        int or double or string or bool => Ty.Lit(value),
        _ => Ty.Unknown
    };
    public static bool Fits(Ty t, object? value) => Failure(t, value) == null;
    public static Issue? Failure(Ty t, object? value, string path = "$") =>
        Inspect(t, value, path, new());

    private static Issue? Inspect(Ty t, object? value, string path, Trail trail, GraphCheck? graph = null)
    {
        if (t.Recursive && value is Obj or object?[])
            return graph == null ? new GraphCheck().Run(value, t, path, trail)
                : graph.Require(value, t, path);
        return InspectHead(t.Head, value, path, trail, graph);
    }

    private static Issue? InspectHead(Ty t, object? value, string path, Trail trail, GraphCheck? graph)
    {
        var (active, meter) = (trail.Active, trail.Meter);
        meter?.Fit();
        Issue Wrong() => new(Reason.Incompatible, path, Actual(value), t, "Value does not satisfy the expected type.");
        if (t == Ty.Unknown) return null;
        if (t is Union)
        {
            Issue? best = null;
            foreach (var arm in t.Arms)
            {
                var e = Inspect(arm, value, path, trail, graph);
                if (e == null) return null;
                if (best == null || best.Path.Length < e.Path.Length) best = e;
            }
            return best;
        }
        if (t == Ty.Json && value is Obj or object?[])
        {
            if (!active.Add(value)) return new(Reason.Cycle, path, Actual(value), t, "Cycle in JSON.");
            try
            {
                if (value is Obj obj && obj.Keys.Any(k => k.Kind != KeyKind.Text)) return Wrong();
                return Inspect(value is Obj ? new View([], Tail.Dictionary(t)) : new Sequence(t), value, path, trail, graph);
            }
            finally { active.Remove(value); }
        }
        if (t is Atom) return Safety.Subset(Actual(value), t) ? null : Wrong();
        if (t is Sequence seq && value is object?[] array)
        {
            for (int i = 0; i < array.Length; i++)
                if (Inspect(seq.Item, array[i], $"{path}[{i}]", trail, graph) is Issue e) return e;
            return null;
        }
        if (t is not View v || value is not Obj o) return Wrong();
        if (!v.Lineage.IsEmpty && !o.IsInstance(v.Lineage[0]))
            return new(Reason.Incompatible, path, Ty.Object, t, "The object is not an instance of the class.");
        foreach (var m in v.Ordered)
        {
            meter?.Field();
            if (o.Inherited(m.Key) is Ty provided)
            {
                if (!Safety.Subset(provided, m.Type))
                    return new(Reason.Incompatible, path + "." + m.Key, provided, m.Type, "The class provides another type.");
            }
            else if (!m.Optional && !o.Has(m.Key))
                return new(Reason.Missing, path + "." + m.Key, Ty.Never, m.Type, "Required member is missing.");
        }
        foreach (var k in o.Keys)
        {
            meter?.Field();
            if (v.Facts.Absent(k))
                return new(Reason.Unexpected, path + "." + k, Actual(o[k].Data), Ty.Never, "Unexpected member.");
            var expected = v.Facts.PresentType(k);
            if (expected == null) continue;
            if (o[k].Declaration is Ty d)
            {
                if (!Safety.Subset(d, expected)) return new(Reason.Incompatible, path + "." + k, d, expected, "Accessor declaration mismatch.");
            }
            else if (Inspect(expected, o[k].Data, path + "." + k, trail, graph) is Issue e) return e;
        }
        return null;
    }

    public static Answer CanEnumerate(Ty t) => CanEnumerate(t, null);
    internal static Answer CanEnumerate(Ty t, Meter? meter)
    {
        foreach (var a in t.Arms)
        {
            meter?.Node();
            if (a == Ty.Null || a == Ty.Undefined) continue;
            bool pending = Algebra.Unresolved(a, meter);
            if (pending || a is not View v || v.Tail == Tail.Open && !v.Keys.Any())
                return Answer.Refuse(new(pending ? Reason.Unresolved : Reason.Visibility,
                    "$", a, t, "Supply a concrete view naming members."));
        }
        return Answer.Check(t, TestKind.Enumerate, "Revalidate fitting arms before enumeration.");
    }

    public static Outcome<Listing> Visible(Ty t, Obj obj) => Enumerate(t, obj);
    public static Outcome<Listing> Enumerate(Ty t, object? value)
    {
        if (CanEnumerate(t).Error is Issue denied) return new(null, denied);
        if (value is not Obj o) return new(null, new(Reason.NoArm, "$", Actual(value), t, "An object is required."));
        if (UniformListing(t, o, null) is Listing listing) return new(listing);
        var arms = t.Arms.OfType<View>().Where(a => Fits(a, o)).ToArray();
        if (arms.Length == 0) return new(null, Failure(t, o) ?? new(Reason.NoArm, "$", Ty.Object, t, "No fitting arm."));
        return ListFitting(arms, o);
    }

    // A fitting total dictionary exposes every occupied key in insertion
    // order. Other fitting arms can add nothing if all supply the same bound.
    private static Listing? UniformListing(Ty source, Obj value, Meter? meter)
    {
        if (value.HasInherited || source is not Union { HasFormula: false } union ||
            union.Options[0] is not View { Tail.Kind: TailKind.Dictionary } first ||
            !UniformDictionary(source, first.Tail.Value!, meter) ||
            Inspect(first, value, "$", new(meter)) != null) return null;
        var keys = value.Keys.ToArray();
        var entries = keys.Select(k => new Entry(k, first.Tail.Value!, value[k])).ToArray();
        return new(entries, keys);
    }

    internal static Outcome<Listing> EnumerateRows(Ty source, IEnumerable<Ty> rows, Obj value, Meter meter)
    {
        Issue? best = null;
        if (UniformListing(source, value, meter) is Listing listing) return new(listing);
        var fitting = new List<View>();
        foreach (var arm in rows)
        {
            var failure = Inspect(arm, value, "$", new(meter));
            if (failure != null)
            {
                if (best == null || best.Path.Length < failure.Path.Length) best = failure;
            }
            else if (arm is View row && !fitting.Any(old =>
            {
                meter.Compare();
                return Algebra.Observational(old, row, new(meter));
            })) fitting.Add(row);
        }
        if (fitting.Count == 0) return new(null, best ?? new(Reason.NoArm, "$", Actual(value), source, "No fitting arm."));
        return ListFitting([.. fitting], value);
    }

    private static Outcome<Listing> ListFitting(View[] arms, Obj o)
    {
        // A copy would be missing a required member that only the class provides.
        foreach (var m in arms.SelectMany(a => a.Ordered))
            if (m.Own && !m.Optional && o.Inherited(m.Key) != null)
                return new(null, new(Reason.Missing, "$." + m.Key, Ty.Never, m.Type, "The member belongs to the class. Name it in a new object."));
        var keys = Positions(arms, o);
        var entries = keys.Where(o.Has).Select(k => new Entry(k,
            Ty.Or(arms.Select(a => a.Facts.Named(k)).OfType<Member>()
                .Where(m => m.Own).Select(m => m.Type)), o[k])).ToArray();
        return new(new(entries, keys));
    }

    private static Key[] Positions(View[] arms, Obj o)
    {
        if (arms.Length == 1 && !arms[0].ConstructionOrder && arms[0].Tail.Kind != TailKind.Dictionary)
            return arms[0].Ordered.Where(m => m.Own).Select(m => m.Key).ToArray();

        var present = o.Keys.Where(k => arms.Any(a => Shows(a, k))).ToArray();
        if (arms.Any(a => a.Tail.Kind == TailKind.Dictionary) ||
            !arms[0].Ordered.Any(m => m.Optional && !o.Has(m.Key))) return present;

        // A reservation must partition the actual order into a prefix and suffix
        // which every arm places on the same side of the missing key.
        var ranks = arms.SelectMany(a => a.Orders).Select(row =>
            row.Select((k, i) => (k, i)).ToDictionary(p => p.k, p => p.i)).ToArray();
        if (ranks.Any(row => !present.All(row.ContainsKey))) return present;
        var gaps = new List<(Key Key, int Gap)>();
        foreach (var key in arms[0].Keys)
        {
            if (o.Has(key) || ranks.Any(row => !row.ContainsKey(key))) continue;
            int gap = 0;
            while (gap < present.Length && ranks[0][present[gap]] < ranks[0][key]) gap++;
            if (ranks.All(row => present.Select((k, i) => (row[k] < row[key]) == (i < gap)).All(ok => ok)))
                gaps.Add((key, gap));
        }
        // Two missing keys in the same gap need an unambiguous mutual order too.
        var positions = new List<Key>(present);
        foreach (var (key, gap) in gaps.AsEnumerable().Reverse())
        {
            if (gaps.Any(p => p.Key != key && p.Gap == gap && ranks.Any(row =>
                (row[key] < row[p.Key]) != (ranks[0][key] < ranks[0][p.Key])))) continue;
            positions.Insert(gap, key);
        }
        return positions.ToArray();
    }

    public static Outcome<Key[]> Keys(Ty t, Obj value)
    {
        var listing = Enumerate(t, value);
        return listing.Error == null ? new(listing.Get().Keys.Where(k => k.Kind == KeyKind.Text).ToArray()) : new(null, listing.Error);
    }
    public static Outcome<KeyValuePair<Key, object?>[]> Entries(Ty t, Obj value)
    {
        var listing = Enumerate(t, value);
        if (listing.Error != null) return new(null, listing.Error);
        return new(listing.Get().Entries.Where(e => e.Key.Kind == KeyKind.Text)
            .Select(e => KeyValuePair.Create(e.Key, e.Slot.Read())).ToArray());
    }
    public static Outcome<object?[]> Values(Ty t, Obj value)
    {
        var entries = Entries(t, value);
        return entries.Error == null ? new(entries.Get().Select(p => p.Value).ToArray()) : new(null, entries.Error);
    }
    public static Outcome<Obj> KeepVisible(Ty t, Obj value, params Key[] kept) =>
        Build([new(t, value)], [], kept);
    public static Outcome<Obj> Copy(Ty t, Obj value, params Key[] exclude) =>
        Build([new(t, value)], exclude);
    public static Outcome<Obj> Join(params Operand[] operands) => Build(operands, []);
    private static Outcome<Obj> Build(IEnumerable<Operand> operands, Key[] exclude, Key[]? keep = null)
    {
        var builder = new Builder();
        foreach (var input in operands)
            if (builder.Add(input, exclude, keep) is Issue failure) return new(null, failure);
        return new(builder.Finish());
    }

    internal sealed class Builder
    {
        private readonly List<Key> positions = [];
        private readonly Dictionary<Key, object?> values = [];
        internal Issue? Add(Operand input, Key[] exclude, Key[]? keep = null)
        {
            var result = Enumerate(input.View, input.Value);
            if (result.Error != null) return result.Error;
            var listing = result.Get();
            foreach (var k in listing.Positions)
                if (!exclude.Contains(k) && !positions.Contains(k)) positions.Add(k);
            foreach (var e in listing.Entries)
                if (!exclude.Contains(e.Key) && (keep == null || keep.Contains(e.Key))) values[e.Key] = e.Slot.Read();
            return null;
        }

        internal Obj Finish()
        {
            var copy = new Obj();
            foreach (var k in positions)
                if (values.TryGetValue(k, out var value)) copy.Put(k, value);
            return copy;
        }
    }
}
