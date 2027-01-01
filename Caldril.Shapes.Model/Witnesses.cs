namespace Caldril.Shapes.Model;

// Hold all other names fixed. Independent data fields let us explore a column
// without taking a product across unrelated fields.
public static class Witnesses
{
    public record Column(bool CanBeMissing, object?[] Values);

    public static Column SpreadColumn(string key, Domain probe, params (Contract Rule, Bag Data)[] inputs)
    {
        var regions = Search.Regions(inputs.Select(i => i.Rule.Find(key)?.Values ?? i.Rule.Others)
            .OfType<Domain>().Append(probe)).ToArray();
        var answers = new HashSet<object?>();
        bool missing = false;
        var current = inputs.ToArray();
        void Visit(int i)
        {
            if (i == inputs.Length)
            {
                var result = Interpreter.Spread(current);
                if (result.TryGetValue(key, out var v)) answers.Add(v);
                else missing = true;
                return;
            }
            var (rule, data) = inputs[i];
            var sample = new Bag();
            foreach (var p in data) if (p.Key != key) sample.Add(p.Key, p.Value);
            current[i] = (rule, sample);
            if (Interpreter.Reject(rule, sample) == null) Visit(i + 1);
            foreach (var v in regions)
            {
                sample[key] = v;
                if (Interpreter.Reject(rule, sample) == null) Visit(i + 1);
            }
        }
        Visit(0);
        return new(missing, answers.ToArray());
    }

    public static Decision ReadColumn(Column column, Domain target, bool required)
    {
        var outcomes = column.Values.Select(target.Accepts).ToList();
        if (column.CanBeMissing) outcomes.Add(!required);
        if (outcomes.Count == 0) return new(Verdict.Unexamined);
        if (outcomes.All(b => b)) return new(Verdict.Proven);
        if (!outcomes.Any(b => b)) return new(Verdict.Refused, column.Values.Length == 0 ? "Missing" : "Incompatible");
        return new(Verdict.Check);
    }
}
