namespace Caldril.Storage.Model;

public readonly record struct Id(int Index);

// Node numbers and ordered association lists, independent of production slots.
public sealed class Graph
{
    private readonly List<List<(string Name, object? Value)>> nodes = [];
    public Id New()
    {
        nodes.Add([]);
        return new(nodes.Count - 1);
    }
    public void Write(Id id, string name, object? value)
    {
        var row = nodes[id.Index];
        int index = row.FindIndex(p => p.Name == name);
        if (index < 0) row.Add((name, value));
        else row[index] = (name, value);
    }
    public IEnumerable<string> Names(Id id) => nodes[id.Index].Select(p => p.Name);
    public object? Read(Id id, string key) => nodes[id.Index].Single(p => p.Name == key).Value;
    // A fixed declaration contributes positions even for missing fields.
    // Determine each winner by searching from the last operand backwards.
    public Id Spread(params (Id Source, string[] Positions)[] operands)
    {
        var result = New();
        foreach (var key in operands.SelectMany(p => p.Positions).Distinct())
            foreach (var (source, names) in operands.Reverse())
                if (names.Contains(key) && Names(source).Contains(key))
                {
                    Write(result, key, Read(source, key));
                    break;
                }
        return result;
    }

    public Id Copy(Id source, IEnumerable<string> visible)
    {
        var result = New();
        foreach (var key in visible)
            if (Names(source).Contains(key)) Write(result, key, Read(source, key));
        return result;
    }
}
