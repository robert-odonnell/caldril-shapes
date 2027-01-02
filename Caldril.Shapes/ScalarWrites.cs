namespace Caldril.Shapes;

// The possible scalar writes to one family of aliased records. The
// caller determines which writes can reach it and which keys can be
// absent. A computed write with no known key can reach every column.
public sealed class ScalarWrites
{
    private const int LiteralLimit = 16;
    private readonly Dictionary<Key, Ty> named = [];
    private Ty computed = Ty.Never;

    public Ty Values { get; private set; } = Ty.Never;
    public Ty At(Key key) => Join(named.GetValueOrDefault(key, Ty.Never), computed);

    public void Include(Key key, Ty value)
    {
        named[key] = Join(named.GetValueOrDefault(key, Ty.Never), value);
        Values = Join(Values, value);
    }

    public void IncludeUnknownKey(Ty value)
    {
        computed = Join(computed, value);
        Values = Join(Values, value);
    }

    // Retain small literal unions. Widen only the overflowing kind,
    // and never add its literals back once the whole kind is present.
    private static Ty Join(Ty earlier, Ty later)
    {
        if (earlier == Ty.Unknown || later == Ty.Never || earlier == later) return earlier;
        foreach (var arm in later.Arms)
        {
            if (arm == Ty.Never) continue;
            if (arm is not Atom atom || atom.Tag is not (Kind.Number or Kind.Boolean or Kind.String or
                    Kind.BigInt or Kind.Null or Kind.Undefined or Kind.Symbol)) return Ty.Unknown;
            if (earlier == Ty.Never) { earlier = atom; continue; }
            var count = 0;
            foreach (var prior in earlier.Arms.Cast<Atom>())
            {
                if (prior.Tag != atom.Tag) continue;
                if (prior.Literal == null || Equals(prior.Literal, atom.Literal)) { count = -1; break; }
                ++count;
            }
            if (count < 0) continue;
            if (count == 0 || atom.Literal != null && count < LiteralLimit)
                earlier = Ty.Or(earlier, atom);
            else
            {
                var general = atom.Tag switch
                {
                    Kind.String => Ty.String, Kind.Number => Ty.Number, Kind.BigInt => Ty.BigInt,
                    _ => atom,
                };
                earlier = Ty.Or(earlier.Arms.Cast<Atom>().Where(a => a.Tag != atom.Tag).Append(general));
            }
        }
        return earlier;
    }
}
