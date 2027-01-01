using Caldril.Shapes.Model;
namespace Caldril.Shapes.Tests;

internal static partial class Tests
{
    static void Nested()
    {
        Domain[] leafTypes = [Domain.Numeric,Domain.Any,new(Token.Function),new(Token.Symbol),new(Token.Undefined),
            new(new Contract([])),new(new Contract([],true)),new(new Contract([],Others:Domain.Any))];
        foreach (var leaf in leafTypes)
            foreach (bool sequence in new[] { false, true })
                foreach (int level in Enumerable.Range(0, 4))
                {
                    var d = sequence ? new Domain(leaf) : leaf;
                    for (int i = 0; i < level; i++) d = new Domain(new Contract([new("item", d)]));
                    var denied = JsonOracle.Denial(d);
                    var answer = JsonProjection.CanProject(Translate(d));
                    Assert(answer.Error?.Reason.ToString() == denied?.Reason && answer.Error?.Path == denied?.Path);
                    exhaustive++;
                }

        foreach (var source in new[] { Domain.Any, new Domain(new Contract([new("x", Domain.Numeric)])) })
        {
            var from = new Contract([new("inner", source)], true);
            var to = new Contract([new("inner", new Domain(new Contract([], Others: Domain.Numeric)))]);
            Compare(Search.Classify(from, to), Safety.Assign(Translate(from), Translate(to)));
        }
        foreach (var literal in new[] { 0, 7, 42 })
        {
            var source = new Contract([new("inner", new(new Contract([new("x", Domain.Numeric)])))]);
            var target = new Contract([new("inner", new(new Contract([new("x", new Domain(literal))])))]);
            var expected = Search.Classify(source, target);
            // The object inside can change through another name, even when the one around it is new.
            Assert(expected.Bounded && expected.Reason == "Transient");
            Compare(expected, Safety.Assign(Translate(source), Translate(target)));
            Compare(Search.Classify(source, target, fresh: true), Safety.Assign(Translate(source), Translate(target), fresh: true));
            var answer = Safety.Assign(Translate(source), Translate(target), Ownership.Whole);
            Assert(answer.Status == Status.Check);
            foreach (var bag in Search.Objects([source, target]).Where(b => Interpreter.Reject(source, b) == null))
            {
                var failure = Interpreter.Reject(target, bag);
                Observe(answer, Translate(bag), failure?.Path, failure?.Reason);
            }
        }

        Example(() =>
        {
            var shared = new Bag().Set("x", 1);
            var inner = new Contract([new("x", Domain.Numeric)]);
            var pair = new Bag().Set("a", shared).Set("b", shared);
            Assert(JsonOracle.Inspect(pair) == null);
            var projected = (Bag)Interpreter.Project(new Domain(new Contract([new("a",new Domain(inner)),
                new("b",new Domain(inner))])), pair)!;
            Assert(projected["a"] != projected["b"]);
            shared.Add("loop", shared);
            var x = new Obj();
            x.Put("loop", x);
            var actual = Runtime.Failure(Ty.Json, new Obj().Put("a", x).Put("b", x));
            var expected = JsonOracle.Inspect(pair);
            Assert(actual?.Reason.ToString() == expected?.Reason && actual?.Path == expected?.Path);
        });
    }
}
