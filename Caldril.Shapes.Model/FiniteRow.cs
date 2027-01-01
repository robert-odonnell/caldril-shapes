namespace Caldril.Shapes.Model;

// Product of finite columns. Missing is an explicit witness, not a value in a bag.
public sealed class FiniteRow
{
    public enum Hole { Missing }
    public enum Action { Spread, Select, Omit, Rest, Partial, AddUndefined, Intersect }
    private static readonly object[] Region = [Hole.Missing, 0, 1, Token.Undefined, "other"];
    private readonly Dictionary<string, HashSet<object>> columns = new()
    {
        ["id"] = [0],
        ["x"] = [0, 1],
        ["y"] = [Hole.Missing, 0, 1]
    };
    private bool closed = true;
    private readonly List<string> order = ["id", "x", "y"];
    public IEnumerable<string> Names => order;
    private void Forget(string key)
    {
        columns.Remove(key);
        order.Remove(key);
    }
    public bool Accepts(Bag value) => columns.All(p => p.Value.Contains(value.GetValueOrDefault(p.Key, Hole.Missing)!))
        && (!closed || value.Keys.All(columns.ContainsKey));

    public void Step(Action op, string name)
    {
        switch (op)
        {
            case Action.Spread:
                if (!columns.ContainsKey(name)) order.Add(name);
                columns[name] = [0, 1];
                closed = true;
                break;
            case Action.Select:
                foreach (var k in Names.Where(k => k != "id" && k != name).ToArray()) Forget(k);
                closed = false;
                break;
            case Action.Omit:
            case Action.Rest:
                Forget(name);
                closed = op == Action.Rest;
                break;
            case Action.Partial:
                foreach (var choices in columns.Values) choices.Add(Hole.Missing);
                break;
            case Action.AddUndefined:
                foreach (var choices in columns.Values) choices.Add(Token.Undefined);
                break;
            case Action.Intersect:
                // An optional field allowing zero and undefined.
                if (columns.TryGetValue(name, out var col))
                    col.IntersectWith([Hole.Missing, 0, Token.Undefined]);
                else if (!closed)
                {
                    order.Add(name);
                    columns.Add(name, [Hole.Missing, 0, Token.Undefined]);
                }
                break;
        }
    }

    public IEnumerable<Bag> Probes()
    {
        // All columns are independent. Hold the others at a permitted value.
        foreach (var name in new[] { "id", "x", "y", "extra" })
            foreach (var value in Region)
            {
                var bag = new Bag();
                foreach (var other in Names.Where(k => k != name)) bag.Add(other, 0);
                if (value is not Hole) bag.Add(name, value);
                yield return bag;
            }
    }
}
