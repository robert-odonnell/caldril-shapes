using System.Collections.Immutable;
namespace Caldril.Shapes;

public static partial class Algebra
{
    public static Ty Each(Ty x, Func<Ty, Ty> operation) => Ty.Or(x.Arms.Select(operation));
    public static Ty Join(Ty a, Ty b) => Apply(Op.Join, a, b);
    public static Ty Meet(Ty a, Ty b) => Apply(Op.Meet, a, b);
    public static Ty Keep(Ty a, params Key[] keys) => Apply(Op.Keep, a, null, keys);
    public static Ty Remove(Ty a, bool rest, params Key[] keys) => Apply(rest ? Op.Rest : Op.Omit, a, null, keys);
    public static Ty Mark(Ty a, Op mark) => mark is Op.Required or Op.Optional or Op.Readonly or Op.Writable
        ? Apply(mark, a) : throw new ArgumentException("Expected a modifier.");
    public static Ty Map(Ty a, Ty template) => Apply(Op.Map, a, template);
    public static Ty Common(Ty a) => Apply(Op.Common, a);

    public static Ty Apply(Op op, Ty a, Ty? b = null, IEnumerable<Key>? names = null)
    {
        Key[] keys = [.. (names ?? []).Distinct()];
        if (Unresolved(a) || keys.Any(k => k.Kind == KeyKind.Variable) ||
            b != null && op != Op.Map && Unresolved(b))
        {
            if (a is Formula f && op == f.Operation && op is Op.Omit or Op.Rest)
                return new Formula(op, f.Left, null, f.Keys.Union(keys));
            return new Formula(op, a, b, keys);
        }
        if (op == Op.Common) return Shared(a);
        if (op == Op.Meet) return Meet(a, b!, new Trail());
        if (op == Op.Join)
            return Ty.Or(from x in Copies(a) from y in Copies(b!) select Merge(x, y));
        if (op == Op.Rest)
            return Ty.Or(Copies(a).Select(x => Filter(x, keys, true)));
        return Each(a, x =>
        {
            if (x is not View v) return x;
            if (op == Op.Omit) return Filter(v, keys, false);
            if (op == Op.Keep)
                return new View(v.Keys.Where(keys.Contains).Union(keys).Select(v.Facts.Named).OfType<Member>())
                    {
                        ConstructionOrder = v.ConstructionOrder,
                        ReservationOrders = [.. v.ReservationOrders.Select(row => row.Where(keys.Contains).ToImmutableArray())]
                    };
            return Modify(v, op, old => Substitute(b!, new Dictionary<string, Ty> { ["$"] = old }));
        });
    }

    private static View Modify(View v, Op op, Func<Ty, Ty> transform)
    {
        var tail = v.Tail;
        if (tail.Kind == TailKind.Dictionary)
            tail = Tail.Computed(op == Op.Map ? transform(tail.Value!) : tail.Value!,
                op == Op.Writable || op != Op.Readonly && tail.Writable);
        return new View(v.Ordered.Select(m => op switch
        {
            Op.Optional or Op.Required => m with { Optional = op == Op.Optional },
            Op.Readonly or Op.Writable => m with { Readonly = op == Op.Readonly },
            Op.Map => m with { Type = transform(m.Type) },
            _ => throw new ArgumentException("Unsupported modifier")
        }), tail, v.Facts.Exclusions, v.ClassName) { ConstructionOrder = v.ConstructionOrder, ReservationOrders = v.ReservationOrders, Frozen = v.Frozen, Lineage = v.Lineage, Erased = v.Erased };
    }

    private static View Filter(View v, Key[] keys, bool rest)
    {
        var tail = !rest && v.Tail == Tail.Exact ? Tail.Open : v.Tail;
        var ex = v.Facts.Exclusions;
        if (tail != Tail.Exact)
            foreach (var k in keys) ex = ex.SetItem(k, rest ? Exclusion.Absent : Exclusion.Unstated);
        return new(v.Ordered.Where(m => !keys.Contains(m.Key)), tail, ex, rest ? null : v.ClassName)
        {
            ConstructionOrder = v.ConstructionOrder,
            ReservationOrders = [.. v.ReservationOrders.Select(row => row.Except(keys).ToImmutableArray())]
        };
    }

    private static Ty Shared(Ty t)
    {
        if (!t.Arms.Skip(1).Any()) return t;
        var vs = t.Arms.OfType<View>().ToArray();
        if (vs.Length != t.Arms.Count()) return new View([]);
        var keys = vs.SelectMany(v => v.Keys).Distinct().Where(k => vs.All(v => v.Facts.Named(k) != null));
        var ms = keys.Select(k =>
        {
            var all = vs.Select(v => v.Facts.Named(k)!).ToArray();
            return new Member(k, Ty.Or(all.Select(m => m.Type)), all.Any(m => m.Optional),
                all.Any(m => m.Readonly || !Structural(m.Type, all[0].Type)), all[0].Kind);
        });
        if (vs.Any(v => v.Tail.Kind != TailKind.Dictionary)) return new View(ms);
        var excluded = vs.SelectMany(v => v.Facts.Exclusions.Keys).Distinct().ToDictionary(k => k,
            k => vs.All(v => v.Facts.Absent(k)) ? Exclusion.Absent : Exclusion.Unstated);
        return new View(ms, Tail.Computed(Ty.Or(vs.Select(v => v.Tail.Value!)), false), excluded);
    }

    private static IEnumerable<View> Copies(Ty t)
    {
        var views = t.Arms.OfType<View>().ToArray();
        // A copy can contain the combined contributions of simultaneously
        // fitting arms. Retain their joint constraints, including discriminants.
        // A fully accounted arm alone already covers every copy in which it fits.
        var partial = new List<View>();
        foreach (var v in views)
        {
            if (v.Tail != Tail.Open && !v.Facts.Exclusions.Values.Contains(Exclusion.Unstated))
            {
                yield return Materialize(v, views.Length > 1);
                continue;
            }
            int prior = partial.Count;
            Add(v);
            for (int i = 0; i < prior; i++)
                if (Intersect(partial[i], v, new(), combining: true) is View both) Add(both);
        }
        foreach (var combination in partial) yield return Materialize(combination, views.Length > 1);

        void Add(View candidate)
        {
            if (!partial.Any(p => Observational(p, candidate))) partial.Add(candidate);
        }

    }

    private static View Materialize(View description, bool multiple)
    {
            var ms = description.Ordered.Where(m => m.Own)
                .Select(m => new Member(m.Key, m.Type, m.Optional));
            if (description.Tail.Kind != TailKind.Dictionary)
                return new View(ms, Tail.Exact)
                {
                    ConstructionOrder = multiple || description.ConstructionOrder,
                    ReservationOrders = description.ReservationOrders
                };
            var excluded = description.Facts.Exclusions.Keys.ToDictionary(k => k, _ => Exclusion.Absent);
            return new View(ms, Tail.Computed(description.Tail.Value!, true), excluded);
    }

    private static View Merge(View a, View b)
    {
        // A dynamic key excluded by only one operand has a narrower type than
        // the combined tail. Carry that exception forward as an optional field.
        var exceptions = a.Facts.Exclusions.Keys.Union(b.Facts.Exclusions.Keys)
            .Where(k => a.Facts.Named(k) != null || b.Facts.Named(k) != null)
            .OrderBy(k => k.Kind).ThenBy(k => k.Name, StringComparer.Ordinal);
        var ms = a.Keys.Union(b.Keys).Union(exceptions).Select(k =>
        {
            var x = a.Facts.Named(k);
            var y = b.Facts.Named(k);
            if (x == null || y is { Optional: false }) return y!;
            return y == null ? x : new Member(k, Ty.Or(x.Type, y.Type), x.Optional);
        }).ToArray();
        var bounds = new[] { a.Tail.Value, b.Tail.Value }.OfType<Ty>().ToArray();
        if (bounds.Length == 0) return new View(ms, Tail.Exact)
        {
            ConstructionOrder = a.ConstructionOrder || b.ConstructionOrder,
            ReservationOrders = a.ReservationOrders.IsEmpty && b.ReservationOrders.IsEmpty ? [] :
                [.. from x in a.Orders from y in b.Orders select x.Union(y).ToImmutableArray()]
        };
        var ex = a.Facts.Exclusions.Keys.Union(b.Facts.Exclusions.Keys)
            .Where(k => a.Facts.Absent(k) && b.Facts.Absent(k)).ToDictionary(k => k, _ => Exclusion.Absent);
        return new View(ms, Tail.Computed(Ty.Or(bounds), true), ex);
    }

    internal static Ty Meet(Ty a, Ty b, Trail trail)
    {
        if (b == Ty.Unknown) return a;
        if (a == Ty.Unknown) return b;
        Ty Pairs() => Each(a, x => Each(b, y => Intersect(x, y, trail)));
        return !a.Recursive && !b.Recursive ? Pairs() : a == b ? a : trail.Meet(a, b, Pairs);
    }

    // What a JSON value can be, one level down.
    internal static readonly View JsonObject = new([], Tail.Dictionary(Ty.Json)) { Frozen = true };
    private static readonly Sequence JsonArray = new(Ty.Json, true) { Frozen = true };
    internal static readonly Ty JsonArms = Ty.Or(Ty.String, Ty.Number, Ty.Boolean, Ty.Null, JsonArray, JsonObject);

    private static Ty IntersectJson(Ty x, Trail trail)
    {
        if (x == Ty.Object) return Ty.Or(JsonArray, JsonObject);
        if (x is Sequence s) return new Sequence(Meet(s.Item, Ty.Json, trail), true) { Frozen = true };
        if (x is not View v) return Safety.Subset(x, Ty.Json) ? x : Ty.Never;
        if (!v.Lineage.IsEmpty || v.Ordered.Any(m => m.Key.Kind == KeyKind.Symbol && !m.Optional)) return Ty.Never;
        if (Intersect(v, JsonObject, trail) is not View met) return Ty.Never;
        var symbols = met.Ordered.Where(m => m.Key.Kind == KeyKind.Symbol).ToArray();
        if (met.Tail.Kind != TailKind.Dictionary) return met;
        return new View(met.Ordered.Except(symbols), Tail.Computed(met.Tail.Value!, false),
            met.Facts.Exclusions.SetItems(symbols.Select(m => KeyValuePair.Create(m.Key, Exclusion.Absent))), v.ClassName) { Frozen = true };
    }

    private static Ty Intersect(Ty x, Ty y, Trail trail, bool combining = false)
    {
        if (x == Ty.Unknown || x == y) return y;
        if (y == Ty.Unknown) return x;
        if (x == Ty.Json) return IntersectJson(y, trail);
        if (y == Ty.Json) return IntersectJson(x, trail);
        if (x is Sequence sx && y is Sequence sy) return new Sequence(Meet(sx.Item, sy.Item, trail), sx.Readonly || sy.Readonly) { Frozen = sx.Frozen || sy.Frozen };
        if (x is not View a || y is not View b)
            return Safety.Subset(x, y) ? x : Safety.Subset(y, x) ? y : Ty.Never;
        if (!a.Lineage.IsEmpty && !b.Lineage.IsEmpty && !a.Lineage.Contains(b.Lineage[0]) && !b.Lineage.Contains(a.Lineage[0])) return Ty.Never;
        var tail = a.Tail == Tail.Exact || b.Tail == Tail.Exact ? Tail.Exact :
            a.Tail == Tail.Open ? b.Tail : b.Tail == Tail.Open ? a.Tail :
            Tail.Dictionary(Meet(a.Tail.Value!, b.Tail.Value!, trail), a.Tail.Writable && b.Tail.Writable);
        List<Member> ms = [];
        Dictionary<Key, Exclusion> ex = [];
        foreach (var k in a.Keys.Union(b.Keys).Union(a.Facts.Exclusions.Keys).Union(b.Facts.Exclusions.Keys))
        {
            var l = a.Facts.Named(k);
            var r = b.Facts.Named(k);
            var required = l?.Optional == false || r?.Optional == false;
            var type = a.Facts.Absent(k) || b.Facts.Absent(k) ? Ty.Never :
                Meet(l?.Type ?? Ty.Unknown, r?.Type ?? Ty.Unknown, trail);
            if (type == Ty.Never && required) return Ty.Never;
            if (type == Ty.Never || l == null && r == null)
            {
                if (tail != Tail.Exact) ex[k] = type == Ty.Never ? Exclusion.Absent : Exclusion.Unstated;
            }
            else ms.Add(new(k, type, !required, l?.Readonly == true || r?.Readonly == true,
                l?.Kind ?? r!.Kind));
        }
        if (tail.Kind == TailKind.Dictionary) tail = Tail.Computed(tail.Value!, tail.Writable);
        return new View(ms, tail, ex)
        {
            Frozen = a.Frozen || b.Frozen,
            Lineage = a.Lineage.Length >= b.Lineage.Length ? a.Lineage : b.Lineage,
            Erased = a.Lineage.Length >= b.Lineage.Length ? a.Erased : b.Erased,
            ReservationOrders = combining && ms.Any(m => m.Optional) ? [.. a.Orders, .. b.Orders] : []
        };
    }
}
