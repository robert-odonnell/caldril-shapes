using System.Text.Json;
namespace Caldril.Shapes.Model;

public enum Token { Undefined, Function, Symbol }
public enum Verdict { Proven, Check, Refused, Unexamined }
public record Decision(Verdict Verdict, string? Reason = null, bool Bounded = false);
public record Field(string Name, Domain Values, bool Optional = false, bool Writable = false, bool Method = false);
public record Contract(Field[] Fields, bool Closed = false, Domain? Others = null,
    string[]? Missing = null, string[]? Hidden = null)
{
    public Field? Find(string name) => Fields.FirstOrDefault(f => f.Name == name);
    public bool Names(string name) => Find(name) is { Method: false } ||
        Others != null && !(Hidden ?? []).Contains(name) && !(Missing ?? []).Contains(name);
    public bool Enumerable => Closed || Others != null || Fields.Length != 0;
}

public record Domain(params object?[] Choices)
{
    public static readonly Domain Any = new(typeof(object)), Numeric = new(typeof(int)), Text = new(typeof(string));
    public bool Accepts(object? value) => Choices.Any(c => c switch
    {
        Type t => t == typeof(object) || t.IsInstanceOfType(value),
        Contract row => value is Bag bag && Interpreter.Reject(row, bag) == null,
        Domain element => value is object?[] array && array.All(element.Accepts),
        _ => Equals(c, value)
    });
}
public sealed class Bag : Dictionary<string, object?>
{
    public Bag Set(string name, object? value) { this[name] = value; return this; }
}
public record Observation(Bag? Data, string? Reason = null, string? Path = null);

public static class Interpreter
{
    public static Observation? Reject(Contract rule, Bag data)
    {
        foreach (var f in rule.Fields)
            if (!f.Optional && !f.Method && !data.ContainsKey(f.Name)) return new(null, "Missing", "$." + f.Name);
        foreach (var (key, value) in data)
        {
            var field = rule.Find(key);
            if ((rule.Missing ?? []).Contains(key) || field == null && rule.Closed)
                return new(null, "Unexpected", "$." + key);
            if ((rule.Hidden ?? []).Contains(key)) continue;
            var limit = field?.Values ?? rule.Others;
            if (limit != null && !limit.Accepts(value))
            {
                if (value is Bag child && limit.Choices is [Contract nested] && Reject(nested, child) is Observation bad)
                    return bad with { Path = "$." + key + bad.Path![1..] };
                return new(null, "Incompatible", "$." + key);
            }
        }
        return null;
    }

    public static Observation See(Contract[] rules, Bag bag, params string[] exclude)
    {
        if (rules.Any(r => !r.Enumerable)) return new(null, "Visibility", "$");
        var winners = rules.DistinctBy(Description).Where(r => Reject(r, bag) == null).ToList();
        if (winners.Count == 0) return rules.Select(r => Reject(r, bag)!).MaxBy(o => o.Path!.Length)!;
        Bag result = new();
        foreach (var item in bag)
            if (!exclude.Contains(item.Key) && winners.Exists(w => w.Names(item.Key))) result.Add(item.Key, item.Value);
        if (winners is [{ Others: null } single])
        {
            Bag sorted = new();
            foreach (var f in single.Fields)
                if (result.TryGetValue(f.Name, out var value)) sorted.Add(f.Name, value);
            result = sorted;
        }
        return new(result);
    }

    private static string Description(Contract c) =>
        JsonSerializer.Serialize(new
        {
            Fields = c.Fields.Select(f => new
            {
                f.Name,
                f.Optional,
                f.Writable,
                f.Method,
                Type = Label(f.Values)
            }),
            c.Closed,
            Others = Label(c.Others),
            c.Missing,
            c.Hidden
        });
    private static string? Label(Domain? d) => d == null ? null : string.Join(",", d.Choices.Select(x => x switch
    {
        Type t => t.FullName,
        Contract c => Description(c),
        Domain s => "[" + Label(s) + "]",
        _ => JsonSerializer.Serialize(x, x?.GetType() ?? typeof(object)) + x?.GetType()
    }));

    // Compute each answer from its last contributor, then sort by its first possible position.
    public static Bag Spread(params (Contract Rule, Bag Data)[] operands)
    {
        return SpreadViews(operands.Select(o => (new[] { o.Rule }, o.Data)).ToArray());
    }

    public static Bag SpreadViews(params (Contract[] Rules, Bag Data)[] operands)
    {
        return Materialization.Make(operands.Select(Materialization.Read).ToArray()).Data;
    }

    public static object? Project(Domain view, object? value, HashSet<object>? stack = null)
    {
        stack ??= [];
        if (value is not Bag and not object?[]) return value;
        if (!stack.Add(value)) throw new InvalidOperationException("Cycle");
        try
        {
            if (value is object?[] list)
                return list.Select(x => Project(view.Choices.OfType<Domain>().Single(), x, stack)).ToArray();
            var data = (Bag)value;
            var rows = view.Choices.OfType<Contract>().ToArray();
            var shown = See(rows, data);
            if (shown.Data == null) throw new InvalidOperationException(shown.Reason);
            Bag result = new();
            foreach (var (key, item) in shown.Data)
            {
                if (item is Token.Undefined) continue;
                var types = rows.Where(c => Reject(c, data) == null && c.Names(key))
                    .SelectMany(c => (c.Find(key)?.Values ?? c.Others!).Choices);
                result.Add(key, Project(new(types.ToArray()), item, stack));
            }
            return result;
        }
        finally { stack.Remove(value); }
    }
}
