namespace Caldril.Shapes.Model;

public static class JsonOracle
{
    public static Observation? Denial(Domain domain, string path = "$")
    {
        foreach (var choice in domain.Choices)
        {
            switch (choice)
            {
                case Type kind when kind == typeof(object):
                    return new(null, "Visibility", path);
                case Token.Function or Token.Symbol:
                    return new(null, "NoJson", path);
                case Contract row:
                    if (!row.Enumerable) return new(null, "Visibility", path);
                    foreach (var f in row.Fields.Where(f => !f.Method))
                        if (Denial(f.Values, path + "." + f.Name) is Observation denied) return denied;
                    if (row.Others != null && Denial(row.Others, path + ".*") is Observation error) return error;
                    break;
                case Domain items:
                    if (Denial(items, path + "[]") is Observation item) return item;
                    break;
            }
        }
        return path == "$" && domain.Choices is [Token.Undefined] ? new(null, "NoJson", "$") : null;
    }

    // A host JSON contract already names all data. Follow paths, with no global visited set.
    public static Observation? Inspect(object? value, string path = "$", List<object>? parents = null)
    {
        parents ??= [];
        if (value is null or bool or string or int) return null;
        if (parents.Contains(value)) return new(null, "Cycle", path);
        if (value is Bag bag)
        {
            foreach (var (name, item) in bag)
                if (Inspect(item, path + "." + name, [.. parents, value]) is Observation e) return e;
            return null;
        }
        if (value is object?[] sequence)
        {
            for (int i = 0; i < sequence.Length; i++)
                if (Inspect(sequence[i], $"{path}[{i}]", [.. parents, value]) is Observation e) return e;
            return null;
        }
        return new(null, "NoJson", path);
    }
}
