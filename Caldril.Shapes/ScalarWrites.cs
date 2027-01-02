namespace Caldril.Shapes;

// The possible scalar writes to one family of aliased records. The
// caller determines which writes can reach it and which keys can be
// absent. A computed write with no known key can reach every column.
public sealed class ScalarWrites
{
    private const int LiteralLimit = 16;
    private readonly Dictionary<Key, Column> named = [];
    private readonly Column computed = new(), all = new();

    public Ty Values => all.Summary;
    public Ty At(Key key) => Join(named.GetValueOrDefault(key)?.Summary ?? Ty.Never, computed.Summary, out _);

    // A destination is another sound upper bound only when every actual
    // write fits it. Never rebuild a large union from the history.
    public Ty ValuesFor(Ty place) => all.Exact == null ? Values : Bound(place, Values, all);

    public Ty At(Key key, Ty place)
    {
        var direct = named.GetValueOrDefault(key);
        var summary = Join(direct?.Summary ?? Ty.Never, computed.Summary, out var widened);
        return widened || direct?.Exact != null || computed.Exact != null
            ? Bound(place, summary, computed, direct) : summary;
    }

    public void Include(Key key, Ty value)
    {
        if (!named.TryGetValue(key, out var column)) named[key] = column = new();
        column.Include(value);
        all.Include(value);
    }

    public void IncludeUnknownKey(Ty value)
    {
        computed.Include(value);
        all.Include(value);
    }

    // Only overflowing columns pay for a set. Keep broad inputs as broad,
    // including a real string write after a summary has reached string.
    private sealed class Column
    {
        internal Ty Summary = Ty.Never;
        internal HashSet<(Kind Tag, object? Literal)>? Exact;

        internal void Include(Ty value)
        {
            var previous = Summary;
            Summary = Join(previous, value, out var widened);
            if (Summary == Ty.Unknown) { Exact = null; return; }
            if (widened) Exact ??= [.. Atoms(previous)];
            Exact?.UnionWith(Atoms(value));
        }

        internal IEnumerable<(Kind Tag, object? Literal)> Writes => Exact ?? Atoms(Summary);

        private static IEnumerable<(Kind Tag, object? Literal)> Atoms(Ty type) =>
            type.Arms.OfType<Atom>().Where(a => a.Tag != Kind.Never).Select(a => (a.Tag, a.Literal));
    }

    private static Ty Bound(Ty place, Ty summary, Column first, Column? second = null)
    {
        if (summary == Ty.Unknown || place is not Union) return summary;
        HashSet<(Kind Tag, object? Literal)> allowed = [];
        foreach (var arm in place.Arms)
        {
            if (arm is not Atom a) return summary;
            allowed.Add((a.Tag, a.Literal));
        }
        bool Fits((Kind Tag, object? Literal) write) =>
            allowed.Contains(write) || allowed.Contains((write.Tag, null));
        return first.Writes.All(Fits) && (second == null || second.Writes.All(Fits)) ? place : summary;
    }

    // Retain small literal unions. Widen only the overflowing kind,
    // and never add its literals back once the whole kind is present.
    private static Ty Join(Ty earlier, Ty later, out bool widened)
    {
        widened = false;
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
                widened |= atom.Literal != null;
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
