namespace Caldril.Shapes.Model;

// Full product over x,y plus a removable tag. Concrete reachability ignores order.
public static class Images
{
    public static readonly Domain Bits = new(0, 1);
    public static IEnumerable<Bag> Universe(bool tagged)
    {
        object?[] values = [null, 0, 1, Token.Undefined, "bad"];
        foreach (var x in values)
            foreach (var y in values)
                foreach (var tag in tagged ? values : values[..1])
                {
                    var b = new Bag();
                    if (x != null) b.Add("x", x);
                    if (y != null) b.Add("y", y);
                    if (tag != null) b.Add("tag", tag);
                    yield return b;
                }
    }

    public static bool Equal(Bag x, Bag y) => x.Count == y.Count &&
        x.All(p => y.TryGetValue(p.Key, out var v) && Equals(v, p.Value));

    public static List<Bag> RestThenSpread(Contract[] source, Contract[] additions)
    {
        var left = Universe(true).Select(b => Interpreter.See(source, b, "tag").Data).OfType<Bag>();
        var right = Universe(false).Select(b => Interpreter.See(additions, b).Data).OfType<Bag>().ToArray();
        var image = new List<Bag>();
        foreach (var a in left)
            foreach (var b in right)
            {
                var result = new Bag();
                foreach (var pair in a.Concat(b)) result[pair.Key] = pair.Value;
                if (!image.Any(other => Equal(other, result))) image.Add(result);
            }
        return image;
    }
}
