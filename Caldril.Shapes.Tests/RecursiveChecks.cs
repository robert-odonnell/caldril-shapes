using Caldril.Shapes.Model;
namespace Caldril.Shapes.Tests;

internal static partial class Tests
{
    static void RecursiveChecks()
    {
        law = 28;
        Reference Define(string name, Func<Reference, View> body)
        {
            var definition = new Definition(name);
            var self = definition.Of();
            definition.Be(body(self));
            return self;
        }
        var list = new Definition("List", "T");
        var parameter = new Variable("T");
        list.Be(new View([new("next", list.Of(parameter), true, true),
            new("value", parameter, false, true)], Tail.Exact));
        Reference Node(string name, Ty type) => Define(name, self =>
            new([new("next", self, true, true), new("value", type, false, true)], Tail.Exact));
        var node = Node("Node", Ty.Number);
        var renamed = Node("Cell", Ty.Number);
        var bad = Node("Node", Ty.String);
        var generic = list.Of(parameter);
        var loop = new Obj();
        loop.Put("next", loop).Put("value", 1);
        Assert(Algebra.Structural(node, renamed) && Algebra.Observational(node, renamed));
        Assert(!Algebra.Structural(node, bad));
        Assert(Safety.Assign(node, renamed).Status == Status.Proven);
        Assert(Safety.Assign(node, bad).Status == Status.Refused);
        Assert(Safety.Assign(node, Node("Wide", Ty.Unknown)).Status == Status.Proven);
        Assert(Algebra.Meet(node, bad) == Ty.Never);
        Assert(Runtime.Fits(Algebra.Meet(node, renamed), loop));
        Assert(Runtime.Fits(node, loop) && !Runtime.Fits(bad, loop));
        Assert(new Evaluator().Contains(generic, loop) is Deferred<bool> { Reason: Pending.Arguments });
        var closed = Symbolic.Bind(generic, new Dictionary<string, Ty> { { "T", Ty.Number } });
        Assert(Algebra.Observational(closed, node) && Runtime.Fits(closed, loop));
        var query = new ContainsQuery(Symbolic.Copy(closed), loop);
        var done = Done(new Evaluator().Evaluate(query));
        Assert(done.Value && new Evaluator(done.Work.Total - 1).Evaluate(query) is Deferred<bool> { Reason: Pending.Budget });
        Assert(!Safety.Subset(node, Ty.Json));
        Assert(JsonProjection.Project(node, loop).Error is { Reason: Reason.Cycle, Path: "$.next" });
        var summary = new View([new("value", Ty.Number)]);
        var finite = new View([new("next", summary), new("value", Ty.Number)]);
        Assert(JsonProjection.Stringify(finite, loop).Value == """{"next":{"value":1},"value":1}""");
        Assert(JsonProjection.Stringify(summary, loop).Get() == """{"value":1}""");
        var different = new View([new("next", new View([new("value", Ty.String)]))]);
        Assert(!Runtime.Fits(different, loop));
        var cyclic = Define("Cycle", self => new([new("next", self), new("value", Ty.Number)]));
        var fork = Define("Fork", self => new([new("item", Ty.Or(cyclic, summary))]));
        var fallback = new Obj().Put("value", 1).Put("next", new Obj());
        Assert(!Runtime.Fits(cyclic, fallback));
        Assert(Runtime.Fits(fork, new Obj().Put("item", fallback)));
        var linked = Define("Linked", self => new([new("next", Ty.Or(self, Ty.Null))]));
        var head = new Obj();
        var last = head;
        for (int i = 0; i < 10000; i++)
        {
            var nextNode = new Obj();
            last.Put("next", nextNode);
            last = nextNode;
        }
        last.Put("next", head);
        Assert(Runtime.Fits(linked, head));
        Assert(Done(new Evaluator().Contains(linked, head)).Value);
        Assert(new Evaluator(100).Contains(linked, head) is Deferred<bool> { Reason: Pending.Budget });
        last.Put("next", null);
        Assert(Runtime.Fits(linked, head));
        last.Put("next", "invalid");
        Assert(Runtime.Failure(linked, head)?.Path.Length == 1 + 5 * 10001);
        try
        {
            Define("Invalid", self => new([new("self", self)], Tail.Dictionary(Ty.Number)));
            Assert(false);
        }
        catch (ArgumentException) { }
        var parentType = new Definition("Parent");
        var childType = new Definition("Child");
        parentType.Be(new View([new("children", new Sequence(childType.Of()))]));
        childType.Be(new View([new("parent", parentType.Of()), new("name", Ty.String)]));
        var parent = new Obj();
        var child = new Obj().Put("parent", parent).Put("name", "ok");
        parent.Put("children", new object?[] { child });
        Assert(Runtime.Fits(parentType.Of(), parent));
        Assert(JsonProjection.Project(parentType.Of(), parent).Error?.Reason == Reason.Cycle);
        child.Put("name", 0);
        Assert(!Runtime.Fits(parentType.Of(), parent));
        // Every three-node functional graph, including absent edges, and every
        // assignment of numeric or invalid labels. Inspect every possible root.
        int cases = 0;
        for (int edges = 0; edges < 64; edges++)
            for (int labels = 0; labels < 8; labels++)
            {
                var objects = new Obj[] { new(), new(), new() };
                var numeric = new bool[3];
                var next = new int?[3];
                for (int i = 0; i < 3; i++)
                {
                    var target = (edges >> (2 * i)) & 3;
                    if (target < 3) objects[i].Put("next", objects[(next[i] = target).Value]);
                    numeric[i] = (labels & (1 << i)) != 0;
                    objects[i].Put("value", numeric[i] ? 1 : "bad");
                }
                var expected = RecursiveGraphs.FitsNumbers(next, numeric);
                for (int i = 0; i < 3; i++)
                {
                    Assert(Runtime.Fits(node, objects[i]) == expected[i]);
                    Assert(Done(new Evaluator().Contains(Symbolic.Copy(node), objects[i])).Value == expected[i]);
                    cases++;
                }
            }
        Console.WriteLine($"Recursive graph roots={cases}");
        law = 0;
    }
}
