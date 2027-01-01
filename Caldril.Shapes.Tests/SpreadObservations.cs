using Caldril.Shapes.Model;
using static Caldril.Shapes.Algebra;
namespace Caldril.Shapes.Tests;

internal static partial class Tests
{
    static int triples, regrouped, leftFlattened, rightFlattened, fused;

    // Test-only transformation. Buffer values, never build the intermediate Obj.
    // Preserve the inner boundary even though its allocation is elided.
    static Obj Elide(Operand a, Operand b, Operand c, bool left)
    {
        var order = new List<Key>();
        var values = new Dictionary<Key, object?>();
        void Read(Operand source)
        {
            var listing = Runtime.Enumerate(source.View, source.Value).Get();
            foreach (var k in listing.Positions) if (!order.Contains(k)) order.Add(k);
            foreach (var e in listing.Entries) values[e.Key] = e.Slot.Read();
        }
        Read(a);
        if (!left)
        {
            // Right grouping still evaluates a first, before the inner spread.
            var start = order.ToArray();
            var prefix = values.ToArray();
            order.Clear();
            values.Clear();
            Read(b);
            Read(c);
            Boundary(Join(b.View, c.View));
            var suffix = order.ToArray();
            order.Clear();
            order.AddRange(start.Union(suffix));
            foreach (var p in prefix) values.TryAdd(p.Key, p.Value);
        }
        else
        {
            Read(b);
            Boundary(Join(a.View, b.View));
            Read(c);
        }
        void Boundary(Ty result)
        {
            if (result.Arms.Cast<View>().All(v => v.Tail.Kind == TailKind.Dictionary))
                order.RemoveAll(k => !values.ContainsKey(k));
        }
        var output = new Obj();
        foreach (var k in order) if (values.TryGetValue(k, out var v)) output.Put(k, v);
        return output;
    }

    // A missing position can cease to be unanimous after a copy. The example
    // disproves a general optimisation even with dictionary boundaries intact.
    static void RefitAfterMaterialization()
    {
        Contract first = new([new("hole", Domain.Numeric, true), new("x", Domain.Numeric)]);
        Contract alternate = new([new("x", Domain.Numeric), new("z", Domain.Numeric, true)]);
        Contract[] rules = [first, alternate];
        var data = new Bag().Set("x", 1).Set("z", "wrong");
        var source = new Operand(Ty.Or(Translate(first), Translate(alternate)), Translate(data));
        var empty = new Operand(Empty, new());
        var fill = new Operand(new View([new("hole", Ty.Number)]), new Obj().Put("hole", 2));
        var intermediate = Runtime.Join(source, empty).Get();
        var copied = new Operand(Join(source.View, Empty), intermediate);
        var grouped = Runtime.Join(copied, fill).Get();
        var flattened = Runtime.Join(source, empty, fill).Get();
        var elided = Elide(source, empty, fill, true);

        var original = Materialization.Read((rules, data));
        var refitted = Materialization.Read((rules, original.Data));
        var supplied = Materialization.Read(([new([new("hole", Domain.Numeric)])], new Bag().Set("hole", 2)));
        Assert(Interpreter.Reject(alternate, data) != null && Interpreter.Reject(alternate, original.Data) == null);
        Assert(Same(intermediate, original.Data) && Same(intermediate, refitted.Data));
        Assert(Same(grouped, Materialization.Make(refitted, supplied).Data));
        Assert(Same(flattened, Materialization.Make(original, supplied).Data));
        Assert(grouped.Keys.SequenceEqual(new Key[] { "x", "hole" }));
        Assert(flattened.Keys.SequenceEqual(new Key[] { "hole", "x" }));
        Assert(Equal(grouped, elided, false) && !Equal(grouped, elided));
    }

    static void ObserveGrouping(Sample a, Sample b, Sample c, Obj l, Obj r, Obj flat)
    {
        var x = Materialization.Read(a.Model);
        var y = Materialization.Read(b.Model);
        var z = Materialization.Read(c.Model);
        var left = Materialization.Make(Materialization.Make(x, y), z).Data;
        var right = Materialization.Make(x, Materialization.Make(y, z)).Data;
        var straight = Materialization.Make(x, y, z).Data;
        void Check(Obj actual, Bag expected, string form) =>
            Assert(Same(actual, expected), $"{form} expected [{string.Join(",", expected.Keys)}], got [{string.Join(",", actual.Keys)}]");
        Check(l, left, "left");
        Check(r, right, "right");
        Check(flat, straight, "flat");
        Check(Elide(a.Input, b.Input, c.Input, true), left, "elide-left");
        Check(Elide(a.Input, b.Input, c.Input, false), right, "elide-right");
        triples++;
        fused += 2;
        if (!Equal(l, r)) regrouped++;
        if (!Equal(l, flat)) leftFlattened++;
        if (!Equal(r, flat)) rightFlattened++;
    }
}
