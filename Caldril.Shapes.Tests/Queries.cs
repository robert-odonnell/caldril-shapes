using Caldril.Shapes.Model;
namespace Caldril.Shapes.Tests;

internal static partial class Tests
{
    static Resolved<T> Done<T>(Evaluation<T> evaluation) => evaluation as Resolved<T>
        ?? throw new InvalidOperationException($"Unexpected deferral {evaluation}");

    static void QueryChecks()
    {
        law = 0;
        Example(FieldUses);
        Example(CoverageChecks);
        CoveragePermutations();
        var evaluator = new Evaluator();
        var tag0 = new Field("tag", new Domain(0));
        var tag1 = new Field("tag", new Domain(1));
        var x = new Field("x", new Domain(0));
        var y = new Field("y", new Domain(1));
        var dictionary = new Contract([], Others: Images.Bits);
        Contract[][] sources = [
            [new([x,tag0]),new([y,tag1])],
            [new([x]),new([y]),new([tag0])],
            [dictionary with { Hidden = ["y"] }],
            [dictionary with { Missing = ["x"] },new([x,tag1])],
            [new([x,y with { Optional=true }],true)]
        ];
        Contract[][] additions = [
            [new([],true)],
            [new([x with { Values = new Domain(Token.Undefined),Optional=true }])],
            [new([x]),new([y])],
            [dictionary with { Missing = ["tag"] }]
        ];
        int members = 0, containment = 0, assignments = 0;
        var generic = Symbolic.Join(Symbolic.Remove(new Variable("A"), new Key("K", KeyKind.Variable)), new Variable("B"));
        Assert(evaluator.Contains(generic, new()) is Deferred<bool> { Reason: Pending.Arguments });
        foreach (var source in sources)
            foreach (var add in additions)
            {
                var types = new Dictionary<string, Ty>
                {
                    ["A"] = Ty.Or(source.Select(r => Translate(r))),
                    ["B"] = Ty.Or(add.Select(r => Translate(r)))
                };
                var keys = new Dictionary<string, Key> { { "K", "tag" } };
                var expr = Symbolic.Bind(Symbolic.Bind(generic, types), new Dictionary<string, Ty>(), keys);
                var eager = Algebra.Substitute(generic, types, keys);
                foreach (var target in new Ty[] { new View([],Tail.Dictionary(Ty.Number)),
                new View([new("x",Ty.Number),new("y",Ty.Number,true)]),
                new View([new("x",Ty.Number,true,false)]), Ty.Json })
                {
                    foreach (var fresh in new[] { true, false })
                    {
                        var evaluation = Done(evaluator.Assignable(expr, target, fresh));
                        Assert(evaluation.Value.Status == Safety.Assign(eager, target, fresh).Status, $"{expr} to {target}");
                        var retry = new Evaluator(evaluation.Work.Total - 1).Evaluate(evaluation.Question);
                        Assert(retry is Deferred<Answer> { Reason: Pending.Budget });
                        Assert(Done(evaluator.Evaluate(retry.Question)).Work == evaluation.Work);
                    }
                }
                var outputs = Images.RestThenSpread(source, add);
                Assert(expr is Formula && outputs.Count > 0);
                foreach (var bag in Images.Universe(true))
                {
                    bool reachable = outputs.Any(v => Images.Equal(v, bag));
                    var candidate = Translate(bag);
                    var answer = Done(evaluator.Contains(expr, candidate));
                    Assert(answer.Value == reachable && Runtime.Fits(eager, candidate) == reachable,
                        $"source={Array.IndexOf(sources, source)} add={Array.IndexOf(additions, add)} candidate={string.Join(',', bag)}");
                    containment++;
                    exhaustive++;
                }
                foreach (var key in new[] { "x", "y", "tag" })
                {
                    var col = new Witnesses.Column(outputs.Any(b => !b.ContainsKey(key)),
                        outputs.Where(b => b.ContainsKey(key)).Select(b => b[key]).Distinct().ToArray());
                    var summary = Done(evaluator.Member(expr, key));
                    Assert(summary.Work.Combinations == 0 && summary.Value.MayBeMissing == col.CanBeMissing);
                    var eagerFields = eager.Arms.Cast<View>().Select(v => v.Facts.Named(key)).ToArray();
                    Assert(eagerFields.Any(m => m == null || m.Optional) == col.CanBeMissing);
                    foreach (var value in new object[] { 0, 1, Token.Undefined, "bad" })
                    {
                        bool permitted = col.Values.Contains(value);
                        Assert(Runtime.Fits(summary.Value.Present, ConvertValue(value)) == permitted);
                        Assert(eagerFields.Any(m => m != null && Runtime.Fits(m.Type, ConvertValue(value))) == permitted);
                    }
                    members++;
                    exhaustive++;
                    foreach (bool optional in new[] { false, true })
                        foreach (var domain in new[] { Domain.Numeric, Domain.Text, new Domain(0), Domain.Any })
                        {
                            var target = Translate(new Contract([new(key, domain, optional)]));
                            var expected = Witnesses.ReadColumn(col, domain, !optional);
                            var symbolic = Done(evaluator.Assignable(expr, target, fresh: true));
                            var concrete = Safety.Assign(eager, target, fresh: true);
                            Assert(symbolic.Value.Status == concrete.Status && symbolic.Work.Combinations == 0);
                            Assert(symbolic.Value.Status.ToString() == expected.Verdict.ToString());
                            if (symbolic.Value.Status == Status.Check)
                                foreach (var output in outputs)
                                {
                                    var issue = symbolic.Value.Test!.Run(Translate(output));
                                    var ok = output.TryGetValue(key, out var v) ? domain.Accepts(v) : optional;
                                    Assert((issue == null) == ok && issue?.Path == concrete.Test!.Run(Translate(output))?.Path);
                                }
                            assignments++;
                            exhaustive++;
                        }
                }
            }
        Console.WriteLine($"Three-way composition membership={containment} member={members} assignment={assignments}");
        Example(BudgetChecks);
    }

    static void BudgetChecks()
    {
        var source = Workload(Family.Disjoint, 8).Source;
        var query = new ContainsQuery(Symbolic.Remove(source, "tag"), new Obj().Put("no", 1));
        var full = Done(new Evaluator().Evaluate(query));
        Assert(!full.Value && full.Work.Combinations == 28);
        foreach (long limit in new[] { 0, 1, full.Work.Total / 2, full.Work.Total - 1 })
        {
            var cut = new Evaluator(limit).Evaluate(query);
            Assert(cut is Deferred<bool> { Reason: Pending.Budget } && cut.Question == query && cut.Work.Total == limit);
            Assert(Done(new Evaluator(full.Work.Total).Evaluate(cut.Question)).Work == full.Work);
        }
        var unresolved = Symbolic.Copy(new Variable("T"));
        Assert(new Evaluator().Assignable(unresolved, Ty.Json) is Deferred<Answer> { Reason: Pending.Arguments });
        Assert(new Evaluator(0).Member(source, "tag") is Deferred<ReadSummary> { Reason: Pending.Budget });
        Assert(new Evaluator(0).Assignable(source, Ty.Unknown) is Deferred<Answer> { Reason: Pending.Budget });
        var hidden = Done(new Evaluator().Contains(Symbolic.Copy(Ty.Unknown), new()));
        Assert(hidden.Evidence.Status == Status.Refused && hidden.Evidence.Error?.Reason == Reason.Visibility);
    }

    static void CoverageChecks()
    {
        var e = new Evaluator();
        var dict = Workload(Family.Dictionary, 32);
        var hit = Done(e.Covers(dict.Source, dict.Hit));
        Assert(hit.Value && hit.Work.Fits == 33 && !Done(e.Covers(dict.Source, dict.Miss)).Value);
        var x = new View([new("x", Ty.Number)]);
        var y = new View([new("y", Ty.Number)]);
        var union = Ty.Or(Symbolic.Copy(x), y);
        var both = new Obj().Put("x", 1).Put("y", 2);
        Assert(!Done(e.Covers(union, both)).Value && Done(e.Contains(union, both)).Value);
        Assert(Done(e.Covers(Ty.Or(x, y), both)).Value);
        Assert(Done(e.Member(union, "x")).Value.MayBeMissing);
        var single = new Obj().Put("x", 1);
        Assert(Done(e.Contains(Symbolic.Copy(union), single)).Value);
        single.Put("x", "wrong");
        Assert(!Done(e.Contains(Symbolic.Copy(union), single)).Value);
        var wide = Workload(Family.Independent, 32);
        var result = Symbolic.Join(Symbolic.Remove(wide.Source, "k1"), y);
        Assert(Done(new Evaluator(1000).Member(result, "k0")).Work.Combinations == 0);
        Assert(new Evaluator(1000).Contains(result, new()) is Deferred<bool> { Reason: Pending.Budget });
        var restricted = new View([], Tail.Dictionary(Ty.Number), new Dictionary<Key, Exclusion> { { "x", Exclusion.Unstated } });
        var data = new Obj().Getter("x", Ty.Number, () => throw new Exception("read")).Put("y", 1);
        Assert(restricted.Facts.Named("x") == null);
        Assert(!Runtime.Covers(restricted, data).Get());
        Assert(Runtime.Covers(Ty.Or(restricted, new View([new("x", Ty.Number)])), data).Get());
        Assert(data["x"].Reads == 0);
        var different = Ty.Or(new View([], Tail.Dictionary(Ty.Number)), new View([], Tail.Dictionary(Ty.String)));
        Assert(Runtime.Covers(different, new Obj().Put("s", "value")).Get());
        Assert(Runtime.Covers(Empty, new()).Get() && !Runtime.Covers(Empty, data).Get());
    }
}
