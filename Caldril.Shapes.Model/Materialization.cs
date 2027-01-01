namespace Caldril.Shapes.Model;

// A concrete enumeration with holes for missing fields. No symbolic result
// type is needed to observe a materialisation boundary.
public sealed record Materialization(Bag Data, string[] Positions, bool Dictionary)
{
    public static Materialization Read((Contract[] Rules, Bag Data) operand)
    {
        var (rules, data) = operand;
        var shown = Interpreter.See(rules, data).Data ?? throw new ArgumentException("Invalid operand");
        var fitting = rules.Where(r => Interpreter.Reject(r, data) == null).ToArray();
        var dictionary = fitting.Any(r => r.Others != null);
        var positions = shown.Keys.ToList();
        if (!dictionary)
        {
            // Try each possible insertion, checking every relative comparison.
            var orders = fitting.Select(r => r.Fields.Where(f => !f.Method).Select(f => f.Name).ToList()).ToArray();
            var result = new List<string>();
            for (int gap = 0; gap <= positions.Count; gap++)
            {
                bool FitsHere(string name)
                {
                    foreach (var order in orders)
                    {
                        int index = order.IndexOf(name);
                        if (index < 0) return false;
                        for (int i = 0; i < positions.Count; i++)
                        {
                            int other = order.IndexOf(positions[i]);
                            if (other < 0 || (i < gap ? other > index : other < index)) return false;
                        }
                    }
                    return true;
                }
                var choices = orders[0].Where(k => !shown.ContainsKey(k) && FitsHere(k)).ToArray();
                foreach (var k in choices)
                {
                    var earlier = choices.TakeWhile(other => other != k).ToHashSet();
                    if (orders.All(order => earlier.SetEquals(order.TakeWhile(other => other != k).Intersect(choices))))
                        result.Add(k);
                }
                if (gap < positions.Count) result.Add(positions[gap]);
            }
            positions = result;
        }
        return new(shown, positions.ToArray(), dictionary);
    }

    public static Materialization Make(params Materialization[] sources)
    {
        var dictionary = sources.Any(s => s.Dictionary);
        var keys = sources.SelectMany(s => s.Positions).Distinct().ToArray();
        Bag output = new();
        foreach (var name in keys)
        {
            var last = sources.LastOrDefault(s => s.Data.ContainsKey(name));
            if (last != null) output.Add(name, last.Data[name]);
        }
        return new(output, dictionary ? output.Keys.ToArray() : keys, dictionary);
    }
}
