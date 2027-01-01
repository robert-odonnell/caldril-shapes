namespace Caldril.Shapes.Model;

// A choice that names another domain of the same system.
public sealed record Link(string Name);

// Membership for domains that mention each other, over values that may contain themselves.
// Start by accepting every pair of a domain and a container, and strike out pairs until
// none changes. No path is followed, so there is no recursion to detect.
public sealed class Fixpoint(IReadOnlyDictionary<string, Domain> names)
{
    private sealed class Pairs : IEqualityComparer<(Domain, object)>
    {
        public bool Equals((Domain, object) x, (Domain, object) y) =>
            ReferenceEquals(x.Item1, y.Item1) && ReferenceEquals(x.Item2, y.Item2);
        public int GetHashCode((Domain, object) p) => HashCode.Combine(
            System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(p.Item1),
            System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(p.Item2));
    }

    public bool Accepts(Domain domain, object? value)
    {
        var table = new Dictionary<(Domain, object), bool>(new Pairs());
        bool Look(Domain d, object? v)
        {
            if (v is not Bag and not object?[]) return Holds(d, v);
            if (table.TryGetValue((d, v), out bool known)) return known;
            return table[(d, v)] = true;
        }
        bool Holds(Domain d, object? v) => d.Choices.Any(c => c switch
        {
            Link link => Look(names[link.Name], v),
            Type t => t == typeof(object) || t.IsInstanceOfType(v),
            Contract row => v is Bag bag && Row(row, bag),
            Domain item => v is object?[] array && array.All(x => Look(item, x)),
            _ => Equals(c, v)
        });
        bool Row(Contract row, Bag bag)
        {
            if (row.Fields.Any(f => !f.Optional && !bag.ContainsKey(f.Name))) return false;
            foreach (var (name, item) in bag)
            {
                if ((row.Hidden ?? []).Contains(name)) continue;
                var limit = row.Find(name)?.Values ?? row.Others;
                if (limit == null ? row.Closed || (row.Missing ?? []).Contains(name) : !Look(limit, item)) return false;
            }
            return true;
        }
        bool root = Look(domain, value);
        if (table.Count == 0) return root;
        while (true)
        {
            int size = table.Count;
            bool changed = false;
            foreach (var (d, v) in table.Keys.ToArray())
                if (table[(d, v)] && !Holds(d, v)) { table[(d, v)] = false; changed = true; }
            if (!changed && table.Count == size) return table[(domain, value!)];
        }
    }
}
