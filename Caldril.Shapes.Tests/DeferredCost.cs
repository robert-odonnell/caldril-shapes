using System.Globalization;
namespace Caldril.Shapes.Tests;

internal static partial class Tests
{
    static void DeferredCosts()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        var e = new Evaluator();
        Console.WriteLine("family,size,operation,us,bytes,work,combinations");
        void Probe<T>(string family, int size, string operation, Func<Evaluation<T>> query)
        {
            var result = Done(query());
            Assert(result.Evidence.Status == Status.Proven);
            var cost = Measure(query);
            Console.WriteLine($"{family},{size},{operation},{cost.Us:F3},{cost.Bytes},{result.Work.Total},{result.Work.Combinations}");
        }
        foreach (var family in Enum.GetValues<Family>())
        {
            int n = family switch { Family.Independent or Family.Overlap => 32, Family.Nested => 28, _ => 256 };
            var (source, hit, miss) = Workload(family, n);
            var copy = Symbolic.Copy(source);
            var map = Symbolic.Map(copy, Ty.Or(new Variable("$"), Ty.Undefined));
            var name = family.ToString();
            Probe(name, n, "member", () => e.Member(map, "k0"));
            Probe(name, n, "prepare", () => e.Prepare(copy));
            Probe(name, n, "hit", () => e.Contains(copy, hit));
            Probe(name, n, "miss", () => e.Contains(copy, miss));
            var plan = Done(e.Prepare(copy)).Value;
            Assert(Done(e.Contains(copy, hit)).Value && !Done(e.Contains(copy, miss)).Value);
            Assert(plan.Execute(hit).Get().Keys.SequenceEqual(hit.Keys));
            var cost = Measure(() => plan.Execute(hit).Get());
            Console.WriteLine($"{name},{n},execute,{cost.Us:F3},{cost.Bytes},,");
        }
        var node = new Definition("Node", "T");
        var t = new Variable("T");
        node.Be(new View([Field("value", t), Field("left", node.Of(t), true), Field("right", node.Of(t), true)]));
        var graph = new Obj().Put("value", 1);
        foreach (var _ in Enumerable.Range(0, 64)) graph = new Obj().Put("value", 1).Put("left", graph).Put("right", graph);
        var closed = node.Of(Ty.Number);
        Probe("Sharing", 65, "contains", () => e.Contains(closed, graph));
        graph.Put("right", graph);
        Probe("Cyclic", 65, "contains", () => e.Contains(closed, graph));
        var open = Symbolic.Copy(node.Of(t));
        var arguments = new Dictionary<string, Ty> { { "T", Ty.Number } };
        var bind = Measure(() => Symbolic.Bind(open, arguments));
        Console.WriteLine($"Recursive,1,bind,{bind.Us:F3},{bind.Bytes},,");
        Ty deep = new View([new("x", Ty.Number)]);
        foreach (int depth in Enumerable.Range(1, 64))
        {
            deep = Symbolic.Optional(Symbolic.Readonly(deep));
            if (depth is 1 or 8 or 64) Probe("Deep", depth * 2, "member", () => e.Member(deep, "x"));
        }
    }
}
