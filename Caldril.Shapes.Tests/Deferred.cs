using static Caldril.Shapes.Algebra;
namespace Caldril.Shapes.Tests;

internal static partial class Tests
{
    static void DeferredChecks()
    {
        law = 33;
        var e = new Evaluator();
        int cases = 0;
        var dollar = new Variable("$");
        foreach (var a in Operands(1))
            foreach (var b in Operands(2))
            {
                var union = Ty.Or(a.Type, b.Type);
                var value = a.Input.Value;
                var template = Ty.Or(dollar, Ty.Undefined);
                (Ty Expression, Ty Expected)[] pairs = [
                    (Symbolic.Keep(union, "x", "z"), Keep(union, "x", "z")),
                (Symbolic.Omit(union, "z"), Remove(union, false, "z")),
                (Symbolic.Remove(union, "x"), Remove(union, true, "x")),
                (Symbolic.Copy(union), Remove(union, true)),
                (Symbolic.Join(a.Type, b.Type), Join(a.Type, b.Type)),
                (Symbolic.Optional(union), Mark(union, Op.Optional)),
                (Symbolic.Required(union), Mark(union, Op.Required)),
                (Symbolic.Readonly(union), Mark(union, Op.Readonly)),
                (Symbolic.Writable(union), Mark(union, Op.Writable)),
                (Symbolic.Map(union, template), Map(union, template)),
                (Symbolic.Meet(a.Type, b.Type), Meet(a.Type, b.Type)),
                (Symbolic.Common(union), Common(union)),
                (Symbolic.Copy(Symbolic.Omit(union, "z")), Remove(Remove(union, false, "z"), true)),
                (Symbolic.Join(Symbolic.Optional(a.Type), Symbolic.Keep(b.Type, "x", "y")),
                    Join(Mark(a.Type, Op.Optional), Keep(b.Type, "x", "y")))
                ];
                foreach (var (expr, expected) in pairs)
                {
                    string label = $"{a.Name}/{b.Name}/{((Formula)expr).Operation}";
                    var result = Done(e.Describe(expr));
                    Assert(Observational(result.Value, expected), $"{label} {result.Value} vs {expected}");
                    var membership = Done(e.Contains(expr, value));
                    Assert(membership.Value == Runtime.Fits(expected, value), label);
                    foreach (var key in new Key[] { "x", "z", "other" })
                    {
                        var summary = Done(e.Member(expr, key)).Value;
                        var fields = expected.Arms.OfType<View>().Select(v => v.Facts.Named(key)).ToArray();
                        Assert(summary.MayBeMissing == (fields.Length == 0 || fields.Any(m => m == null || m.Optional)), label);
                        Assert(Observational(summary.Present, Ty.Or(fields.OfType<Member>().Select(m => m.Type))), label);
                    }
                    var check = Done(e.Assignable(expr, b.Type, Ownership.Outer)).Value;
                    Assert(check.Status == Safety.Assign(expected, b.Type, Ownership.Outer).Status, label);
                    var observed = Done(e.Enumerate(expr, value));
                    var listing = Runtime.Enumerate(expected, value);
                    if (Runtime.CanEnumerate(expected).Error is Issue refusal)
                        Assert(observed.Evidence.Error?.Reason == refusal.Reason, label);
                    else
                    {
                        Assert(observed.Value.Error?.Reason == listing.Error?.Reason, $"{label} {observed.Value.Error} vs {listing.Error}");
                        if (listing.Error == null)
                        {
                            Assert(observed.Value.Get().Positions.SequenceEqual(listing.Get().Positions), label);
                            Assert(observed.Value.Get().Keys.SequenceEqual(listing.Get().Keys), label);
                        }
                        Assert(Done(e.Covers(expr, value)).Value == Runtime.Covers(expected, value).Get(), label);
                    }
                    var projected = Done(e.Project(expr, value)).Value;
                    var direct = JsonProjection.Project(expected, value);
                    Assert(projected.Error?.Reason == direct.Error?.Reason, label);
                    if (direct.Value is Obj obj) Assert(projected.Value is Obj output && Equal(output, obj), label);
                    cases++;
                }
            }
        Console.WriteLine($"Deferred operation comparisons={cases}");
        var dict = Workload(Family.Dictionary, 32);
        var observedDict = Done(e.Enumerate(dict.Source, dict.Hit));
        Assert(observedDict.Work.Fits == 33 && observedDict.Value.Get().Keys.SequenceEqual(dict.Hit.Keys));
        Assert(observedDict.Value.Get().Entries.All(entry => entry.View == Ty.Number));
        var inherited = new Obj().Put("k0", 1).Inherit("k1", Ty.Number);
        Assert(Runtime.Enumerate(dict.Source, inherited).Error is { Reason: Reason.Missing, Path: "$.k1" });
        var other = new Obj().Put("k2", 1);
        Assert(Runtime.Enumerate(dict.Source, other).Get().Keys.SequenceEqual(other.Keys));
        var narrow = new View([new("k0", Ty.Lit(1))], Tail.Dictionary(Ty.Number));
        var mixed = Ty.Or(dict.Source, narrow);
        Assert(Runtime.Enumerate(mixed, new Obj().Put("k0", 1)).Get().Entries.Single().View is Union);
        law = 34;
        var keyArg = new Key("K", KeyKind.Variable);
        var parameter = new Variable("T");
        var source = new View([new("x", Ty.Number), new("y", Ty.String)]);
        var body = Symbolic.Map(Symbolic.Keep(parameter, keyArg), new Sequence(dollar));
        var types = new Dictionary<string, Ty> { ["T"] = source, ["$"] = Ty.String };
        var keys = new Dictionary<string, Key> { ["K"] = "x" };
        var partial = Symbolic.Bind(body, types);
        Assert(e.Describe(partial) is Deferred<Ty> { Reason: Pending.Arguments });
        var bound = Symbolic.Bind(partial, new Dictionary<string, Ty>(), keys);
        Assert(bound is Formula { Left: Formula } && Observational(Done(e.Describe(bound)).Value, Substitute(body, types, keys)));
        Assert(Done(e.Member(bound, "x")).Value.Present is Sequence { Item: var item } && item == Ty.Number);
        Assert(e.Contains(Symbolic.Map(source, parameter), new()) is Deferred<bool> { Reason: Pending.Arguments });
        Assert(Done(e.Assignable(source, Symbolic.Readonly(source))).Value.Status == Status.Proven);
        law = 35;
        var wide = Workload(Family.Independent, 32);
        var mapped = Symbolic.Map(Symbolic.Copy(wide.Source), Ty.Or(dollar, Ty.Undefined));
        var small = new Evaluator(1000);
        var first = Done(small.Member(mapped, "k1"));
        Assert(first.Work.Combinations == 0 && Runtime.Fits(first.Value.Present, Special.Undefined));
        Assert(small.Describe(mapped) is Deferred<Ty> { Reason: Pending.Budget });
        var nestedMap = Symbolic.Map(new View([new("items", wide.Source)]), Symbolic.Copy(dollar));
        Assert(small.Describe(nestedMap) is Deferred<Ty> { Reason: Pending.Budget });
        var common = Done(small.Member(Symbolic.Common(Symbolic.Copy(wide.Source)), "k1"));
        Assert(common.Value.Present == Ty.Never && common.Work.Combinations == 0);
        var repeated = Done(small.Member(mapped, "k1"));
        Assert(first.Work == repeated.Work && Observational(first.Value.Present, repeated.Value.Present));
        law = 36;
        var ready = Done(e.Prepare(Symbolic.Join(Symbolic.Copy(source), bound)));
        var cut = new Evaluator(ready.Work.Total - 1).Evaluate(ready.Question);
        Assert(cut is Deferred<MaterialisationPlan> { Reason: Pending.Budget } && cut.Question == ready.Question);
        Assert(Done(new Evaluator(ready.Work.Total).Evaluate(cut.Question)).Work == ready.Work);
        law = 0;
    }
}
