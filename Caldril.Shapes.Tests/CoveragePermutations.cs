namespace Caldril.Shapes.Tests;

internal static partial class Tests
{
    // Exhaust every arm and every occupied key. Inherited declarations affect
    // fitting, but never add an occupied key or require reading a getter.
    static bool ReferenceCoverage(View[] arms, Obj value)
    {
        var fitting = arms.Where(row => Runtime.Fits(row, value)).ToArray();
        var visible = new HashSet<Key>();
        foreach (var row in fitting)
            foreach (var key in value.Keys)
            {
                if (row.Facts.Members.TryGetValue(key, out var named))
                {
                    if (named.Own) visible.Add(key);
                }
                else if (row.Tail.Kind == TailKind.Dictionary && !row.Facts.Exclusions.ContainsKey(key))
                    visible.Add(key);
            }
        return fitting.Length > 0 && visible.SetEquals(value.Keys);
    }

    static void CoveragePermutations()
    {
        law = 43;
        var e = new Evaluator();
        var numbers = Tail.Dictionary(Ty.Number);
        var a = new View([new("x", Ty.Number)], numbers);
        var b = new View([new("y", Ty.Number)], numbers);
        foreach (var source in new[] { Ty.Or(a, b), Ty.Or(b, a) })
        foreach (var inherited in new[] { Ty.String, Ty.Number })
        {
            var obj = new Obj().Put("y", 1).Inherit("x", inherited);
            Assert(Runtime.Covers(source, obj).Get(), $"inherited x={inherited}, source={source}");
            Assert(Done(e.Covers(source, obj)).Value);
            var copy = Symbolic.Copy(source);
            Assert(Done(e.Contains(copy, obj)).Value && Runtime.Fits(Algebra.Remove(source, true), obj));
            var plan = Done(e.Prepare(copy)).Value;
            if (inherited == Ty.Number)
            {
                Assert(Runtime.Enumerate(source, obj).Error is { Reason: Reason.Missing, Path: "$.x" });
                Assert(Done(e.Enumerate(source, obj)).Value.Error is { Reason: Reason.Missing, Path: "$.x" });
                Assert(plan.Execute(obj).Error is { Reason: Reason.Missing, Path: "$.x" });
            }
            else
            {
                Assert(Runtime.Enumerate(source, obj).Get().Entries.Single().Key == "y");
                Assert(plan.Execute(obj).Get().Keys.SequenceEqual([new Key("y")]));
            }
        }

        // Ty.Or normalises literal duplicates. These distinct expressions also
        // exercise duplicate rows reaching the streaming coverage evaluator.
        var exact = new View([new("x", Ty.Number)], Tail.Exact);
        var repeated = Ty.Or(exact, Symbolic.Copy(exact));
        foreach (var obj in new[] { new Obj().Put("x", 1), new Obj().Inherit("x", Ty.Number),
                     new Obj().Inherit("x", Ty.String), new Obj().Put("y", 1) })
            Assert(Done(e.Covers(repeated, obj)).Value == ReferenceCoverage([exact, exact], obj));

        var nominal = new View([new("y", Ty.Number)], numbers) { Lineage = ["Row"] };
        var plain = new Obj().Put("y", 1);
        Assert(!Runtime.Covers(nominal, plain).Get());
        Assert(Runtime.Fits(Algebra.Remove(nominal, true), plain));
        Assert(Done(e.Contains(Symbolic.Copy(nominal), plain)).Value);

        View[] pool = [a, b, new([new("z", Ty.Number, true)], numbers),
            new([new("x", Ty.Number)]), new([new("y", Ty.Number)], Tail.Exact),
            new([], numbers, new Dictionary<Key, Exclusion> { ["x"] = Exclusion.Unstated }),
            new([new("x", Ty.String, true)], Tail.Dictionary(Ty.String)),
            new([new("x", Ty.Number, Kind: MemberKind.Method), new("y", Ty.Number, true)]),
            nominal];
        var cases = 0;
        for (int i = 0; i < pool.Length; i++)
        for (int j = i + 1; j < pool.Length; j++)
        for (int k = j + 1; k < pool.Length; k++)
        {
            View[] original = [pool[i], pool[j], pool[k]];
            var orders = (from first in original
                          from second in original where second != first
                          let third = original.Single(v => v != first && v != second)
                          from rows in new View[][] { [first, second, third], [first, first, second, third, second] }
                          let union = Ty.Or(rows)
                          select (rows, union, copy: Symbolic.Copy(union), eager: Algebra.Remove(union, true))).ToArray();
            foreach (var inherited in new Ty?[] { null, Ty.Number, Ty.String })
            for (int mask = 0; mask < 8; mask++)
            {
                var obj = new Obj();
                if (inherited != null) obj.Inherit("x", inherited);
                if ((mask & 1) != 0) obj.Put("x", 1);
                if ((mask & 2) != 0) obj.Getter("y", Ty.Number, () => throw new Exception("read"));
                if ((mask & 4) != 0) obj.Put("z", "text");
                var expected = ReferenceCoverage(original, obj);
                foreach (var (rows, union, copy, eager) in orders)
                {
                    Assert(ReferenceCoverage(rows, obj) == expected);
                    Assert(Runtime.Covers(union, obj).Get() == expected);
                    Assert(Done(e.Covers(union, obj)).Value == expected);
                    Assert(Done(e.Contains(copy, obj)).Value == Runtime.Fits(eager, obj),
                        $"membership {i}/{j}/{k}, mask={mask}, inherited={inherited}");
                    cases++;
                }
            }
        }
        law = 0;
        Console.WriteLine($"Coverage permutations and duplicates={cases}");
    }
}
