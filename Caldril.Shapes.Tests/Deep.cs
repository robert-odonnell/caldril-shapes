using Caldril.Shapes.Model;
using static Caldril.Shapes.Algebra;
using Step = Caldril.Shapes.Model.FiniteRow.Action;
namespace Caldril.Shapes.Tests;

internal static partial class Tests
{
    static int deepSteps, deepProbes, nestedCases;

    static void Deep(int[] data)
    {
        law = 2;
        var model = new FiniteRow();
        Ty bit = Ty.Or(Ty.Lit(0), Ty.Lit(1));
        Ty original = new View([new("id", Ty.Lit(0)), new("x", bit), new("y", bit, true)], Tail.Exact);
        Ty actual = original, late = new Variable("T");
        var types = new Dictionary<string, Ty> { { "T", original } };
        var names = new Dictionary<string, Key> { { "X", "x" }, { "Y", "y" } };
        // Every block contains all seven operations, in a generated permutation.
        for (int start = 0; start <= 7; start += 7)
            foreach (var action in Enum.GetValues<Step>().OrderBy(a => data[start + (int)a]))
            {
                string name = (data[start + (int)action] & 1) == 0 ? "x" : "y";
                Ty ApplyTo(Ty source, Key key) => action switch
                {
                    Step.Spread => Join(source, new View([new(key, bit)], Tail.Exact)),
                    Step.Select => Keep(source, "id", key),
                    Step.Omit => Remove(source, false, key),
                    Step.Rest => Remove(source, true, key),
                    Step.Partial => Mark(source, Op.Optional),
                    Step.AddUndefined => Map(source, Ty.Or(new Variable("$"), Ty.Undefined)),
                    Step.Intersect => Meet(source, new View([new(key, Ty.Or(Ty.Lit(0), Ty.Undefined), true)])),
                    _ => throw new ArgumentOutOfRangeException()
                };
                model.Step(action, name);
                actual = ApplyTo(actual, name);
                late = ApplyTo(late, new(name.ToUpperInvariant(), KeyKind.Variable));
                var reduced = Substitute(late, types, names);
                var expression = Symbolic.Bind(late, types, names);
                var evaluator = new Evaluator();
                var described = Done(evaluator.Describe(expression));
                Assert(expression is Formula && Observational(described.Value, actual), action.ToString());
                Assert(Observational(actual, reduced), action.ToString());
                Assert(actual is View v && v.Keys.Select(k => k.Name).SequenceEqual(model.Names), action.ToString());
                int probeIndex = 0;
                foreach (var probe in model.Probes())
                {
                    Assert(Runtime.Fits(actual, Translate(probe)) == model.Accepts(probe), action.ToString());
                    if (probeIndex++ == data[start + (int)action] % 20)
                        Assert(Done(evaluator.Contains(expression, Translate(probe))).Value == model.Accepts(probe), action.ToString());
                    deepProbes++;
                }
                deepSteps++;
            }
        Assert(Observational(actual, Substitute(Substitute(late, types), types, names)));
        Assert(Observational(actual, Substitute(Substitute(late, new Dictionary<string, Ty>(), names), types)));
    }

    static void NestedDictionaries(bool extended)
    {
        law = 0;
        Contract[] sources = [
            new([new("x",Domain.Numeric)],true), new([new("x",Domain.Numeric)]),
            new([],Others:Domain.Numeric), new([],Others:Domain.Numeric,Hidden:["x"]),
            new([],Others:Domain.Numeric,Missing:["x"]), new([new("x",Domain.Any,true)],true)
        ];
        foreach (var from in sources)
            foreach (var target in new[] { Domain.Numeric, new Domain(0), Domain.Text, Domain.Any })
            {
                var to = new Contract([], Others: target);
                var expected = Search.Classify(from, to);
                var witnesses = Search.Objects([from, to]).Where(b => Interpreter.Reject(from, b) == null).ToArray();
                foreach (int depth in Enumerable.Range(1, extended ? 5 : 2))
                    foreach (bool asDictionary in new[] { false, true })
                    {
                        // A required singleton source preserves the leaf verdict at each level.
                        var source = from;
                        var dest = to;
                        Ty formula = new Variable("D");
                        for (int i = 0; i < depth; i++)
                        {
                            source = new([new("item", new Domain(source))], true);
                            dest = asDictionary ? new([], Others: new Domain(dest)) : new([new("item", new Domain(dest))]);
                            formula = asDictionary ? new View([], Tail.Dictionary(formula)) :
                                new View([new(new Key("K", KeyKind.Variable), formula, Readonly: true)]);
                        }
                        var targetType = Substitute(formula, new Dictionary<string, Ty> { { "D", Translate(to) } },
                            new Dictionary<string, Key> { { "K", "item" } });
                        Assert(Observational(targetType, Translate(dest)));
                        var answer = Safety.Assign(Translate(source), targetType);
                        // A fresh outer object cannot confer ownership of its nested dictionaries.
                        if (expected.Reason is null or "Transient")
                        {
                            var writable = Substitute(formula, new Dictionary<string, Ty> { { "D", Translate(to, true) } },
                                new Dictionary<string, Key> { { "K", "item" } });
                            var denied = Safety.Assign(Translate(source), writable, fresh: true);
                            Compare(Search.Classify(from, to, writableDictionary: true), denied);
                            Assert(denied.Error!.Path == "$" + string.Concat(Enumerable.Repeat(".item", depth)));
                            nestedCases++;
                        }
                        Compare(expected, answer);
                        nestedCases++;
                        if (expected.Verdict == Verdict.Refused)
                        {
                            if (expected.Reason == "Visibility")
                                Assert(answer.Error!.Path == "$" + string.Concat(Enumerable.Repeat(".item", depth)));
                            continue;
                        }
                        foreach (var leaf in witnesses)
                        {
                            var bag = leaf;
                            for (int i = 0; i < depth; i++) bag = new Bag().Set("item", bag);
                            var error = Interpreter.Reject(dest, bag);
                            Observe(answer, Translate(bag), error?.Path, error?.Reason);
                        }
                    }
            }
    }
}
