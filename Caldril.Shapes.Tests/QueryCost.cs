using System.Globalization;
namespace Caldril.Shapes.Tests;

internal static partial class Tests
{
    static void QueryCosts()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        const int pairs = 8;
        Console.WriteLine("family,arms,strategy,prepare_us,prepare_bytes,first_including_prepare_us,first_including_prepare_bytes,pairs,repeated_us,repeated_bytes,hit_work,miss_work");
        foreach (var family in Enum.GetValues<Family>())
        {
            int n = family switch { Family.Independent or Family.Overlap => 9, Family.Nested => 28, _ => 256 };
            var (source, hit, miss) = Workload(family, n);
            void Run<T>(string name, Func<T> prepare, Func<T, Obj, bool> contains, string work = ",")
            {
                int Pair(T plan) => (contains(plan, hit) ? 1 : 0) + (contains(plan, miss) ? 2 : 0);
                var plan = prepare();
                Assert(Pair(plan) == 1);
                var setup = Measure(prepare);
                var first = Measure(() => Pair(prepare()));
                var repeat = Measure(() =>
                {
                    int total = 0;
                    for (int i = 0; i < pairs; i++) total += Pair(plan);
                    return total;
                });
                Console.WriteLine($"{family},{n},{name},{setup.Us:F3},{setup.Bytes},{first.Us:F3},{first.Bytes},{pairs},{repeat.Us:F3},{repeat.Bytes},{work}");
            }
            Run("eager", () => Algebra.Remove(source, true), (t, o) => Runtime.Fits(t, o));
            Run("listing", () => new CopyImage(source), (p, o) => p.Contains(o));
            var evaluator = new Evaluator();
            var copy = Symbolic.Copy(source);
            var h = Done(evaluator.Contains(copy, hit));
            var m = Done(evaluator.Contains(copy, miss));
            Assert(h.Work.Combinations == 0 && m.Work.Combinations == 0);
            Run("coverage", () => Symbolic.Copy(source), (t, o) => Done(evaluator.Contains(t, o)).Value, $"{h.Work.Total},{m.Work.Total}");
        }
    }
}
