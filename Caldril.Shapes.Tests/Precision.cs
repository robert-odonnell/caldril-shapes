using Caldril.Shapes.Model;
using static Caldril.Shapes.Algebra;

namespace Caldril.Shapes.Tests;

internal static partial class Tests
{
    static void Precision(bool extended)
    {
        law = 0;
        // Compare the whole image of projection, not just containment of each copy.
        var field = new Domain(1);
        Contract Arm(string key, Domain tags) => new([new("tag", tags), new(key, field)]);
        var cases = new List<Contract[]> {
            new[]{ Arm("a",new(0,1)), Arm("b",new(1,2)), Arm("c",new(0,2)) },
            new[]{ Arm("a",new(0,1)), Arm("b",new(1,2)), Arm("c",new(1,2)) }
        };
        if (extended)
        {
            var regions = Enumerable.Range(1, 7).Select(mask =>
                new Domain(Enumerable.Range(0, 3).Where(i => (mask & (1 << i)) != 0).Cast<object>().ToArray())).ToArray();
            foreach (var x in regions)
                foreach (var y in regions)
                    foreach (var z in regions)
                        cases.Add([Arm("a", x), Arm("b", y), Arm("c", z)]);
        }
        int checkedBags = 0, allFit = 0, incompatible = 0;
        foreach (var rules in cases)
        {
            var type = Ty.Or(rules.Select(r => Translate(r)));
            var result = Remove(type, true);
            var symbolic = Symbolic.Copy(type);
            var inputs = new List<Bag>();
            string[] keys = ["a", "b", "c"];
            foreach (var tag in Enumerable.Range(0, 3))
                foreach (var mask in Enumerable.Range(0, 8))
                {
                    var bag = new Bag().Set("tag", tag);
                    for (int i = 0; i < 3; i++) if ((mask & (1 << i)) != 0) bag.Add(keys[i], 1);
                    inputs.Add(bag);
                }
            var possible = new HashSet<string>();
            static string Signature(Bag b) => string.Join(",", b.Select(p => $"{p.Key}={p.Value}"));
            foreach (var bag in inputs)
            {
                var shown = Interpreter.See(rules, bag).Data;
                var value = Translate(bag);
                var copy = Runtime.Copy(type, value);
                Assert((shown == null) == (copy.Error != null));
                if (shown == null) continue;
                Assert(Same(copy.Get(), shown));
                Assert(Equal(copy.Get(), Runtime.Copy(type, copy.Get()).Get()));
                if (rules.All(r => Interpreter.Reject(r, bag) == null)) allFit++;
                possible.Add(Signature(shown));
            }
            foreach (var candidate in inputs)
            {
                var reachable = possible.Contains(Signature(candidate));
                Assert(Done(new Evaluator().Contains(symbolic, Translate(candidate))).Value == reachable);
                if (!reachable && candidate.Count == 4) incompatible++;
                Assert(Runtime.Fits(result, Translate(candidate)) == reachable,
                    $"{type} -> {result}, {Signature(candidate)}, reachable={reachable}");
                checkedBags++;
                exhaustive++;
            }
        }
        Assert(allFit > 0 && incompatible > 0);
        Console.WriteLine($"Projection image: domains={cases.Count} bags={checkedBags} three-fit={allFit} unreachable-full={incompatible}");
    }

    static void FourArms()
    {
        var one = new Domain(1);
        string[] names = ["a", "b", "c", "d"];
        var named = names.Select(k => new Contract([new(k, one)])).ToArray();
        Contract[][] cases = [
            named,
            [named[0],named[1],new([],Others:one,Hidden:["a"]),new([],Others:one,Hidden:["b"])],
            [named[0],named[1],new([new("c",one,true)],Missing:["a"]),new([],Others:one,Missing:["d"])]
        ];
        int four = 0;
        foreach (var rules in cases)
        {
            var source = Ty.Or(rules.Select(r => Translate(r)));
            var produced = Remove(source, true);
            var symbolic = Symbolic.Copy(source);
            var outputs = new HashSet<int>();
            var accepted = new HashSet<int>();
            for (int i = 0; i < 81; i++)
            {
                Bag bag = new();
                int encoded = i;
                foreach (var name in names)
                {
                    int digit = encoded % 3;
                    if (digit > 0) bag.Add(name, digit - 1);
                    encoded /= 3;
                }
                if (rules.All(r => Interpreter.Reject(r, bag) == null)) four++;
                var value = Translate(bag);
                Assert(Done(new Evaluator().Contains(symbolic, value)).Value == Runtime.Fits(produced, value));
                if (Runtime.Fits(produced, value)) accepted.Add(i);
                var expected = Interpreter.See(rules, bag).Data;
                var actual = Runtime.Copy(source, value);
                Assert((actual.Error == null) == (expected != null));
                if (expected != null)
                {
                    Assert(Same(actual.Get(), expected));
                    Assert(Runtime.Keys(produced, actual.Get()).Get().SequenceEqual(actual.Get().Keys));
                    int code = 0;
                    foreach (var key in names.Reverse())
                        code = code * 3 + (expected.TryGetValue(key, out var item) ? (int)item! + 1 : 0);
                    outputs.Add(code);
                }
                exhaustive++;
            }
            Assert(accepted.SetEquals(outputs), $"spurious={string.Join(',', accepted.Except(outputs))} missing={string.Join(',', outputs.Except(accepted))}");
        }
        Assert(four > 0);
        Console.WriteLine($"Four-arm inputs={81 * cases.Length} four-fit={four}");
    }

    static void OptionalPositions()
    {
        law = 0;
        int tested = 0;
        var n = Domain.Numeric;
        foreach (var position in Enumerable.Range(0, 3))
            foreach (bool reverse in new[] { false, true })
                foreach (bool distinct in new[] { false, true })
                    foreach (bool fillFirst in new[] { false, true })
                    {
                        var fields = new List<Field> { new("x", n), new("y", n) };
                        fields.Insert(position, new("hole", n, true));
                        var first = new Contract(fields.ToArray());
                        var second = new Contract(fields.ToArray(), Closed: distinct);
                        Contract[] rules = [first, second];
                        var value = reverse ? new Bag().Set("y", 2).Set("x", 1) : new Bag().Set("x", 1).Set("y", 2);
                        var source = Ty.Or(rules.Select(r => Translate(r)));
                        var actual = Translate(value);
                        var model = Materialization.Read((rules, value));
                        var extra = new Contract([new("hole", n)]);
                        var fill = new Bag().Set("hole", 3);
                        var item = new Operand(Translate(extra), Translate(fill));
                        var supplied = Materialization.Read(([extra], fill));
                        for (int depth = 0; depth <= 5; depth++)
                        {
                            var input = new Operand(source, actual);
                            var observed = fillFirst ? Runtime.Join(item, input) : Runtime.Join(input, item);
                            var expected = fillFirst ? Materialization.Make(supplied, model) : Materialization.Make(model, supplied);
                            Assert(Same(observed.Get(), expected.Data),
                                $"position={position} reverse={reverse} distinct={distinct} fillFirst={fillFirst} depth={depth}");
                            actual = Runtime.Copy(source, actual).Get();
                            source = Remove(source, true);
                            source = depth switch
                            {
                                0 => Mark(source, Op.Readonly),
                                1 => Map(source, new Variable("$")),
                                2 => Keep(source, "x", "hole", "y"),
                                3 => Remove(source, false, "irrelevant"),
                                _ => Substitute(new Variable("T"), new Dictionary<string, Ty> { { "T", source } })
                            };
                            model = Materialization.Make(model);
                            tested++;
                            exhaustive++;
                        }
                    }
        Console.WriteLine($"Optional positions={tested}");
    }
}
