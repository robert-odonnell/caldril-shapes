using System.Collections.Immutable;
namespace Caldril.Shapes;

public enum Op { Join, Keep, Rest, Omit, Optional, Required, Readonly, Writable, Map, Meet, Common }
public sealed class Formula(Op operation, Ty left, Ty? right = null, IEnumerable<Key>? keys = null) : Ty
{
    public Op Operation { get; } = operation;
    public Ty Left { get; } = left;
    public Ty? Right { get; } = right;
    public ImmutableArray<Key> Keys { get; } = [.. keys ?? []];
    internal override bool Recursive { get; } = left.Recursive || right?.Recursive == true;
    internal override int Height { get; } = 1 + Math.Max(left.Height, right?.Height ?? 0);
    protected override int Hash() => HashCode.Combine(Operation, Left.Mark, Right?.Mark);
    public override string ToString() => $"{Operation}({Left}, {Right}, {string.Join(",", Keys)})";
}

public static partial class Algebra
{
    public static bool Structural(Ty a, Ty b) => Same(a, b, false, new());
    public static bool Observational(Ty a, Ty b) => Same(a, b, true, new());
    // Equal as written. A reference equals only itself, so nothing is opened.
    internal static bool Written(Ty a, Ty b) => Same(a, b, true, null);
    internal static bool Structural(Ty a, Ty b, Trail trail) => Same(a, b, false, trail);
    internal static bool Observational(Ty a, Ty b, Trail trail) => Same(a, b, true, trail);
    private static bool Same(Ty a, Ty b, bool ordered, Trail? trail)
    {
        if (a == b) return true;
        if (trail == null || !a.Recursive && !b.Recursive) return Alike(a, b, ordered, trail);
        return trail.Holds(ordered ? Relation.View : Relation.Shape, a, b, () =>
            a is Reference x && b is Reference y && x.Target == y.Target &&
                x.Arguments.Zip(y.Arguments).All(p => Same(p.First, p.Second, ordered, trail)) ||
            !Unresolved(a) && !Unresolved(b) && Alike(a.Head, b.Head, ordered, trail) ||
            a is not Reference && b is not Reference && Alike(a, b, ordered, trail));
    }
    private static bool Alike(Ty a, Ty b, bool ordered, Trail? trail)
    {
        if (a == b) return true;
        bool Eq(Ty? x, Ty? y) => x == y || x != null && y != null && Same(x, y, ordered, trail);
        IEnumerable<Ty> Each(Ty t) => t is not Union u ? [t] : trail == null || Unresolved(t) ? u.Options : u.Flat;
        bool Covers(Ty x, Ty y) => Each(x).All(i => Each(y).Any(j => Eq(i, j)));
        if (a is Union || b is Union) return Covers(a, b) && Covers(b, a);
        return (a, b) switch
        {
            (Atom x, Atom y) => x.Tag == y.Tag && Equals(x.Literal, y.Literal),
            (Sequence x, Sequence y) => x.Readonly == y.Readonly && x.Frozen == y.Frozen && Eq(x.Item, y.Item),
            (Variable x, Variable y) => x.Name == y.Name,
            (Formula x, Formula y) => x.Operation == y.Operation && Eq(x.Left, y.Left) &&
                Eq(x.Right, y.Right) && x.Keys.SequenceEqual(y.Keys),
            (View x, View y) => x.ClassName == y.ClassName && x.Frozen == y.Frozen && x.Lineage.SequenceEqual(y.Lineage) && x.Tail.Kind == y.Tail.Kind &&
                x.Tail.Writable == y.Tail.Writable && Eq(x.Tail.Value, y.Tail.Value) &&
                (!ordered || x.ConstructionOrder == y.ConstructionOrder && x.Keys.SequenceEqual(y.Keys) &&
                    x.ReservationOrders.Length == y.ReservationOrders.Length &&
                    x.ReservationOrders.Zip(y.ReservationOrders).All(p => p.First.SequenceEqual(p.Second))) &&
                x.Facts.Exclusions.Count == y.Facts.Exclusions.Count &&
                x.Facts.Exclusions.All(p => y.Facts.Exclusions.Contains(p)) &&
                x.Ordered.Length == y.Ordered.Length && x.Ordered.All(m =>
                    y.Facts.Members.TryGetValue(m.Key, out var n) &&
                    m == (n with { Type = m.Type }) && Eq(m.Type, n.Type)),
            _ => false
        };
    }

    public static bool Unresolved(Ty t) => Unresolved(t, null);

    internal static bool Unresolved(Ty t, Meter? meter)
    {
        meter?.Node();
        switch (t)
        {
            case Formula or Variable: return true;
            // A definition is closed, so only the arguments can be open.
            case Reference r:
                if (!r.Target.Defined) return true;
                foreach (var argument in r.Arguments)
                    if (Unresolved(argument, meter)) return true;
                return false;
            case Union u:
                foreach (var arm in u.Options)
                    if (Unresolved(arm, meter)) return true;
                return false;
            case Sequence s: return Unresolved(s.Item, meter);
            case View v:
                foreach (var m in v.Ordered)
                {
                    meter?.Field();
                    if (m.Key.Kind == KeyKind.Variable || Unresolved(m.Type, meter)) return true;
                }
                foreach (var key in v.Facts.Exclusions.Keys)
                {
                    meter?.Field();
                    if (key.Kind == KeyKind.Variable) return true;
                }
                return v.Tail.Value is Ty bound && Unresolved(bound, meter);
            default: return false;
        }
    }

    public static Ty Substitute(Ty t, IReadOnlyDictionary<string, Ty> types,
        IReadOnlyDictionary<string, Key>? keys = null) => Bind(t, types, keys, true);

    internal static Ty Bind(Ty t, IReadOnlyDictionary<string, Ty> types,
        IReadOnlyDictionary<string, Key>? keys, bool reduce, Func<Formula, Ty>? resolve = null)
    {
        Ty Sub(Ty x) => Bind(x, types, keys, reduce, resolve);
        Key Resolve(Key k) => k.Kind == KeyKind.Variable && keys != null ? keys.GetValueOrDefault(k.Name, k) : k;
        switch (t)
        {
            case Variable x: return types.GetValueOrDefault(x.Name, x);
            case Sequence s: return new Sequence(Sub(s.Item), s.Readonly) { Frozen = s.Frozen };
            case Reference r: return r.Arguments.IsEmpty ? r : r.Target.Of([.. r.Arguments.Select(Sub)]);
            case Union u: return Ty.Or(u.Options.Select(Sub));
            case Formula f:
                var rhs = f.Right;
                if (rhs != null)
                    rhs = f.Operation == Op.Map
                        ? Bind(rhs, types.Where(p => p.Key != "$").ToDictionary(), keys, reduce) : Sub(rhs);
                if (reduce) return Apply(f.Operation, Sub(f.Left), rhs, f.Keys.Select(Resolve));
                var retained = new Formula(f.Operation, Sub(f.Left), rhs, f.Keys.Select(Resolve));
                return resolve == null ? retained : resolve(retained);
            case View v:
                var ex = v.Facts.Exclusions.GroupBy(p => Resolve(p.Key)).ToDictionary(g => g.Key,
                    g => g.Any(p => p.Value == Exclusion.Absent) ? Exclusion.Absent : Exclusion.Unstated);
                var ms = v.Ordered.Select(m => m with { Key = Resolve(m.Key), Type = Sub(m.Type) })
                    .Where(m => !ex.ContainsKey(m.Key)).ToArray();
                var tail = v.Tail;
                if (tail.Kind == TailKind.Dictionary) tail = tail.Derived || t.Recursive
                    ? Tail.Computed(Sub(tail.Value!), tail.Writable) : Tail.Dictionary(Sub(tail.Value!), tail.Writable);
                if (tail.Kind != TailKind.Variable) return new View(ms, tail, ex, v.ClassName)
                { ConstructionOrder = v.ConstructionOrder, ReservationOrders = v.ReservationOrders, Frozen = v.Frozen, Lineage = v.Lineage, Erased = v.Erased };
                var actual = Sub(tail.Value!);
                if (actual is Variable variable) return new View(ms, Tail.Of(variable), ex, v.ClassName);
                return Each(actual, arm =>
                {
                    if (arm is not View a) throw new ArgumentException("A row variable needs a shape.");
                    var row = a.Ordered.Where(m => !ex.ContainsKey(m.Key) && !ms.Any(n => n.Key == m.Key));
                    var exclusions = a.Facts.Exclusions.SetItems(ex).RemoveRange(ms.Select(m => m.Key));
                    return new View(ms.Concat(row), a.Tail, a.Tail == Tail.Exact ? null : exclusions, v.ClassName);
                });
            default: return t;
        }
    }
}
