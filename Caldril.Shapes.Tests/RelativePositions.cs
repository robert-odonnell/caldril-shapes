using Caldril.Shapes.Model;
namespace Caldril.Shapes.Tests;

internal static partial class Tests
{
    static void RelativePositions()
    {
        Contract Row(params string[] keys) => new(keys.Select(k =>
            new Field(k, Domain.Numeric, k is "hole" or "p")).ToArray());
        var x = new Bag().Set("x", 1);
        var xy = new Bag().Set("x", 1).Set("y", 2);
        int total = 0, beforeOnly = 0, afterOnly = 0, shifted = 0;
        void Probe(Contract a, Contract b, Bag input, string[]? exact = null)
        {
            var expected = Materialization.Read(([a, b], input));
            var source = Ty.Or(Translate(a), Translate(b));
            var value = Translate(input);
            var actual = Runtime.Enumerate(source, value).Get().Positions.Select(k => k.Name).ToArray();
            if (exact != null)
            {
                Assert(actual.SequenceEqual(exact), $"expected {string.Join(',', exact)}, got {string.Join(',', actual)}");
                var copied = Runtime.Copy(source, value).Get();
                var derived = Algebra.Remove(source, true);
                Assert(Runtime.Enumerate(derived, copied).Get().Positions.Select(k => k.Name).SequenceEqual(exact));
            }
            Assert(actual.SequenceEqual(expected.Positions));
            var reversed = Runtime.Enumerate(Ty.Or(Translate(b), Translate(a)), value).Get();
            Assert(actual.SequenceEqual(reversed.Positions.Select(k => k.Name)));
            var fill = Row("hole", "p");
            var supplied = new Bag().Set("hole", 3).Set("p", 4);
            var result = Runtime.Join(new(source, value), new(Translate(fill), Translate(supplied))).Get();
            Assert(Same(result, Materialization.Make(expected, Materialization.Read(([fill], supplied))).Data));

            // Compare against the previous ordinal rule on distinct arms.
            if (!a.Fields.SequenceEqual(b.Fields))
            {
                var old = input.Keys.ToList();
                for (int i = 0; i < Math.Min(a.Fields.Length, b.Fields.Length); i++)
                {
                    var k = a.Fields[i].Name;
                    if (!input.ContainsKey(k) && b.Fields[i].Name == k) old.Insert(Math.Min(i, old.Count), k);
                }
                if (old.Contains("hole") && !actual.Contains("hole")) beforeOnly++;
                if (!old.Contains("hole") && actual.Contains("hole")) afterOnly++;
                if (old.Contains("hole") && actual.Contains("hole") && old.IndexOf("hole") != Array.IndexOf(actual, "hole")) shifted++;
            }
            total++;
            exhaustive++;
        }
        Probe(Row("p", "hole", "x"), Row("hole", "x"), x, ["hole", "x"]);
        Probe(Row("x", "hole", "y"), Row("y", "hole", "x"), xy, ["x", "y"]);
        Probe(Row("p", "hole", "x"), Row("hole", "p", "x"), x, ["x"]);
        Probe(Row("x", "hole", "y"), Row("x", "hole", "y", "p"), new Bag().Set("y", 2).Set("x", 1), ["y", "x"]);
        Probe(Row("hole", "x"), Row("hole", "y"), xy, ["x", "y"]);
        static IEnumerable<string[]> Orders(string[] keys)
        {
            if (keys.Length == 0) yield return [];
            foreach (var k in keys)
                foreach (var rest in Orders(keys.Where(x => x != k).ToArray())) yield return [k, .. rest];
        }
        var rows = Orders(["x", "y", "hole"]).Concat(Orders(["x", "y", "hole", "p"])).Select(Row).ToArray();
        foreach (var a in rows)
            foreach (var b in rows)
                foreach (var input in new[] { xy, new Bag().Set("y", 2).Set("x", 1) })
                    Probe(a, b, input);
        Assert(beforeOnly > 0 && afterOnly > 0);
        Console.WriteLine($"Relative positions={total} ordinal-only={beforeOnly} relative-only={afterOnly} shifted={shifted}");
    }
}
