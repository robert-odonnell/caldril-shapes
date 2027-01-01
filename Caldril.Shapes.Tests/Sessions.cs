using System.Runtime.CompilerServices;
using System.Globalization;
using System.Diagnostics;
namespace Caldril.Shapes.Tests;

internal static partial class Tests
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference Retained(QuerySession session)
    {
        var source = new View([new("x", Ty.Number)]);
        Done(session.Evaluate(new MemberQuery(source, "x")));
        return new(source);
    }

    static void SessionChecks(int seed)
    {
        law = 41;
        var e = new Evaluator();
        var random = new Random(seed);
        var session = new QuerySession(16);
        var root = new View([new("x", Ty.Number), new("y", Ty.String, true)]);
        List<Ty> dag = [root, new View([new("x", Ty.String)]), new View([], Tail.Dictionary(Ty.Number))];
        Ty Pick() => dag[random.Next(dag.Count)];
        for (int i = 0; i < 128; i++)
        {
            var a = Pick();
            dag.Add(random.Next(6) switch
            {
                0 => Symbolic.Optional(a),
                1 => Symbolic.Remove(a, "y"),
                2 => Symbolic.Join(a, Pick()),
                3 => Symbolic.Readonly(a),
                4 => Symbolic.Map(a, Ty.Or(new Variable("$"), Ty.Undefined)),
                _ => Symbolic.Join(a, a)
            });
        }
        var questions = dag.Select(t => new MemberQuery(t, random.Next(2) == 0 ? "x" : "y")).ToArray();
        foreach (var q in questions.Concat(questions.Reverse()))
        {
            var direct = Done(e.Evaluate(q));
            var first = Done(session.Evaluate(q));
            var again = Done(session.Evaluate(q with { }));
            Assert(ReferenceEquals(first, again) && session.Count <= session.Capacity);
            Assert(first.Work == direct.Work && first.Value.MayBeMissing == direct.Value.MayBeMissing &&
                Algebra.Observational(first.Value.Present, direct.Value.Present));
            var limited = new QuerySession(1, first.Work.Total - 1);
            var pending = limited.Evaluate(q) as Deferred<ReadSummary>;
            Assert(pending is { Reason: Pending.Budget } && limited.Count == 0 && pending.Detail.Contains("MemberQuery"));
            var retry = pending!.Retry(first.Work.Total);
            Assert(retry is Resolved<ReadSummary> && retry.Work == first.Work);
        }

        var template = Symbolic.Copy(new Variable("T"));
        var bound = session.Bind(template, "T", root);
        Assert(ReferenceEquals(bound, session.Bind(template, "T", root)));
        Assert(!ReferenceEquals(bound, session.Bind(template, "T", dag[1])));
        var plan = Done(session.Evaluate(new PreparationQuery(bound))).Value;
        Assert(ReferenceEquals(plan, Done(session.Evaluate(new PreparationQuery(bound))).Value));
        var obj = new Obj().Put("x", 1);
        var check = new ContainsQuery(bound, obj);
        Assert(Done(session.Evaluate(check)).Value);
        obj.Put("x", "bad");
        Assert(!Done(session.Evaluate(check)).Value && plan.Execute(obj).Error != null);
        int reads = 0;
        obj.Getter("x", Ty.Number, () => ++reads);
        for (int i = 1; i <= 3; i++) Assert((int)plan.Execute(obj).Get()["x"].Data! == i);

        var left = new Definition("L", "T");
        var right = new Definition("R", "T");
        var t = new Variable("T");
        left.Be(new View([new("value", t), new("r", right.Of(t))]));
        right.Be(new View([new("l", left.Of(t))]));
        var cycle = new Obj().Put("value", 1);
        cycle.Put("r", new Obj().Put("l", cycle));
        foreach (var type in new[] { Ty.Number, Ty.String, Ty.Number })
            Assert(Done(session.Evaluate(new ContainsQuery(session.Bind(left.Of(t), "T", type), cycle))).Value == (type == Ty.Number));

        Ty Customer(Ty postcode) => new View([new("customer", new View([new("address",
            new View([new("postcode", postcode)]))]))]);
        var issue = Done(e.Assignable(Customer(Ty.Number), Customer(Ty.String), Ownership.Whole)).Value.Error;
        Assert(issue is { Path: "$.customer.address.postcode" } && issue.Explain().Contains("Expected String, received Number"));
        var small = new QuerySession(1);
        var evicted = Retained(small);
        var cleared = Retained(small);
        GC.Collect();
        Assert(!evicted.IsAlive && cleared.IsAlive);
        small.Clear();
        GC.Collect();
        Assert(!cleared.IsAlive && small.Count == 0);
        GC.KeepAlive(small);
        Console.WriteLine("Session comparisons and budget retries=" + 2 * questions.Length);
    }

    static void SessionCosts()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Console.WriteLine("family,mode,us,bytes,logical_work,deferred,cache_hits,peak_heap_delta_bytes");
        void Probe<T>(string name, Func<QuerySession, Evaluation<T>> query, long budget = 100000)
        {
            foreach (int capacity in new[] { 0, 32 })
            {
                var session = new QuerySession(capacity, budget);
                var result = query(session);
                var cost = Measure(() => query(session));
                long start = GC.GetTotalMemory(true), peak = start, hits = session.Hits;
                for (int i = 0; i < 32; i++)
                {
                    result = query(session);
                    peak = Math.Max(peak, GC.GetTotalMemory(false));
                }
                Console.WriteLine($"{name},{capacity},{cost.Us:F3},{cost.Bytes},{result.Work.Total},{result is Deferred<T>},{session.Hits - hits},{peak - start}");
            }
        }
        var messages = Ty.Or(Enumerable.Range(0, 256).Select(i => new View(
            [new("kind", Ty.Lit(i)), new("id", Ty.Number), new("payload", Ty.String)])));
        var expression = Symbolic.Copy(messages);
        Probe("messages", s => s.Evaluate(new MemberQuery(expression, "id")));
        Probe("plan", s => s.Evaluate(new PreparationQuery(expression)));
        Probe("limited", s => s.Evaluate(new MemberQuery(expression, "id")), 50);
        var row = new View([new("id", Ty.Number), new("temp", Ty.String, true)]);
        Ty generic = new Variable("T"), chain = row;
        for (int i = 0; i < 24; i++)
        {
            generic = Symbolic.Optional(Symbolic.Readonly(generic));
            chain = Symbolic.Join(Symbolic.Remove(chain, "temp"), row);
        }
        Probe("generic", s => s.Evaluate(new MemberQuery(s.Bind(generic, "T", row), "id")));
        Probe("overwrites", s => s.Evaluate(new MemberQuery(chain, "id")));
        var edits = Enumerable.Range(0, 8).Select(i => Symbolic.Join(chain, new View([new("id", Ty.Lit(i))]))).ToArray();
        int edit = 0;
        Probe("edits", s => s.Evaluate(new MemberQuery(edits[edit++ % edits.Length], "id")));
        Probe("new_edit", s => s.Evaluate(new MemberQuery(Symbolic.Join(chain, row), "id")));
        var map = new View([], Tail.Dictionary(Ty.Or(Ty.Number, Ty.String)));
        var data = new Obj();
        for (int i = 0; i < 1024; i++) data.Put($"k{i}", i % 2 == 0 ? i : "text");
        Probe("dictionary", s => s.Evaluate(new ContainsQuery(map, data)));
        var parent = new Definition("Parent");
        var child = new Definition("Child");
        parent.Be(new View([new("child", child.Of())]));
        child.Be(new View([new("parent", parent.Of())]));
        var graph = new Obj();
        graph.Put("child", new Obj().Put("parent", graph));
        Probe("mutual", s => s.Evaluate(new ContainsQuery(parent.Of(), graph)));
        Console.Error.WriteLine($"Process peak working set {Process.GetCurrentProcess().PeakWorkingSet64} bytes");
    }
}
