using System.Diagnostics;
using System.Runtime.CompilerServices;
using Caldril.Shapes.Model;
namespace Caldril.Shapes.Tests;

internal static partial class Tests
{
    static readonly int[] counts = new int[22], decisions = new int[3];
    static int exhaustive, deterministic, generated, passedChecks, failedChecks;
    static int law;
    static void Assert(bool ok, string? detail = null, [CallerArgumentExpression(nameof(ok))] string? expression = null)
    {
        if (!ok) throw new InvalidOperationException($"Law/group {law}: {expression} {detail}");
    }
    static void Law(int number, Func<bool> property)
    {
        law = number;
        Assert(property(), Names[number - 1]);
        counts[number]++;
    }
    static void Example(Action example)
    {
        law = 0;
        example();
        deterministic++;
    }
    static int Main(string[] args)
    {
        if (args.Contains("--session-cost"))
        {
            SessionCosts();
            return 0;
        }
        if (args.Contains("--deferred-cost"))
        {
            DeferredCosts();
            return 0;
        }
        if (args.Contains("--query-cost"))
        {
            QueryCosts();
            return 0;
        }
        if (args.Contains("--cost"))
        {
            UnionCosts();
            return 0;
        }
        var watch = Stopwatch.StartNew();
        bool extended = args.Contains("--extended");
        string? Option(string name) => Array.IndexOf(args, name) is var i && i >= 0 ? args[i + 1] : null;
        int seed = int.Parse(Option("--seed") ?? "24122026");
        int? replay = int.TryParse(Option("--case"), out int index) ? index : null;
        Console.WriteLine($"SDK target net10.0, extended={extended}, seed={seed}");
        if (args.Contains("--getters"))
        {
            GetterTargets();
            return 0;
        }
        if (args.Contains("--recursive"))
        {
            RecursiveChecks();
            Recursive(extended);
            return 0;
        }
        if (args.Contains("--deferred"))
        {
            DeferredChecks();
            SessionChecks(seed);
            return 0;
        }
        if (args.Contains("--queries"))
        {
            QueryChecks();
            return 0;
        }
        if (args.Contains("--precision"))
        {
            Precision(extended);
            FourArms();
            OptionalPositions();
            RelativePositions();
            return 0;
        }
        if (args.Contains("--composition"))
        {
            Composition();
            return 0;
        }
        if (Option("--mix") is string selection)
        {
            Composition(selection);
            return 0;
        }
        if (replay == null)
        {
            QueryChecks();
            RecursiveChecks();
            Example(Smoke);
            Example(Boundaries);
            Regressions();
            Example(RefitAfterMaterialization);
            Properties([2, 1, 3, 0, 4, 5, 2, 4, 0, 1, 2, 3, 1, 0, 3, 1]);
            deterministic += 21;
            Precision(extended);
            FourArms();
            OptionalPositions();
            RelativePositions();
            NestedDictionaries(extended);
            Differential(extended);
            Recursive(extended);
            Example(LastingChecks);
            GetterTargets();
            Example(SilentSources);
            Example(ClassContracts);
            Example(Lineages);
            DeferredChecks();
            SessionChecks(seed);
            if (extended) Composition();
        }
        for (int i = replay ?? 0; i < (replay + 1 ?? (extended ? 5000 : 150)); i++)
        {
            var random = new Random(unchecked(seed + 7919 * i));
            int[] data = Enumerable.Range(0, 16).Select(_ => random.Next(256)).ToArray();
            void CheckVector() { Properties(data); Deep(data); }
            try { CheckVector(); generated++; }
            catch (Exception e)
            {
                var group = law;
                for (int k = 0; k < data.Length; k++)
                {
                    int original = data[k];
                    for (int n = 0; n < original; n++)
                    {
                        data[k] = n;
                        try { CheckVector(); }
                        catch (Exception smaller) when (smaller.GetType() == e.GetType() && law == group && smaller.Message == e.Message)
                        { break; }
                        catch (Exception) { }
                        data[k] = original;
                    }
                }
                Console.Error.WriteLine($"Replay --seed {seed} --case {i}, shrunk [{string.Join(",", data)}]");
                throw;
            }
        }
        for (int n = 1; n <= 21; n++)
        {
            Assert(counts[n] == generated + (replay == null ? 1 : 0) + mixed[n]);
            Console.WriteLine($"{n,2} {counts[n],6} mixed={mixed[n],5} {Names[n - 1]}");
        }
        if (replay == null) Assert(decisions.All(n => n > 0) && passedChecks > 0 && failedChecks > 0);
        Console.WriteLine($"deterministic={deterministic} generated={generated} exhaustive={exhaustive} discarded=0");
        Console.WriteLine($"Proven={decisions[0]} Check={decisions[1]} Refused={decisions[2]} check-pass={passedChecks} check-fail={failedChecks}");
        Assert(deepSteps == generated * 14 && deepProbes == deepSteps * 20);
        Console.WriteLine($"Deep steps={deepSteps} probes={deepProbes} nested verdicts={nestedCases}");
        Console.WriteLine($"Elapsed {watch.Elapsed.TotalSeconds:F3}s");
        return 0;
    }

    static void Boundaries()
    {
        foreach (var assembly in new[] { typeof(Ty).Assembly, typeof(Bag).Assembly })
            Assert(!assembly.GetReferencedAssemblies().Any(n => n.Name!.StartsWith("Caldril.")));
    }
}
