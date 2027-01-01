using System.Diagnostics;
using System.Globalization;
namespace Caldril.Shapes.Tests;

// Test-only symbolic membership query for plain shallow copies without removed keys.
// A candidate is reachable iff it can itself be a source and all its keys survive.
// This does not compute ordered result views or enumerate joint alternatives.
internal sealed class CopyImage
{
    readonly Ty source;
    public CopyImage(Ty source)
    {
        if (Runtime.CanEnumerate(source).Status == Status.Refused ||
            source.Arms.Any(a => a is not View v || v.Ordered.Any(m => m.Kind != MemberKind.Data)))
            throw new ArgumentException("Expected enumerable data arms.");
        this.source = source;
    }

    public bool Contains(Obj candidate)
    {
        var listing = Runtime.Enumerate(source, candidate);
        return listing.Error == null && listing.Get().Entries.Count == candidate.Keys.Count();
    }
}

internal static partial class Tests
{
    enum Family { Disjoint, Independent, Overlap, Dictionary, Nested }

    static (Ty Source, Obj Hit, Obj Miss) Workload(Family family, int n)
    {
        Ty Nested(int i) => new View([new("kind", Ty.Lit(i))]);
        View Arm(int i)
        {
            Member key = new($"k{i}", Ty.Number);
            return family switch
            {
                Family.Disjoint => new([new("tag", Ty.Lit(i)), key]),
                Family.Independent => new([key]),
                Family.Overlap => new([new("tag", Ty.Or(Ty.Lit(-1), Ty.Lit(i))), new("shared", Ty.Number), key]),
                Family.Dictionary => new([key], Tail.Dictionary(Ty.Number)),
                Family.Nested => new([new("node", Ty.Or(Nested(i % 4), Nested(i + 4))), key]),
                _ => throw new ArgumentOutOfRangeException()
            };
        }
        var source = Ty.Or(Enumerable.Range(0, n).Select(Arm));
        var hit = new Obj();
        if (family == Family.Disjoint) hit.Put("tag", n - 1);
        if (family == Family.Overlap) hit.Put("tag", -1).Put("shared", 1);
        if (family == Family.Nested) hit.Put("node", new Obj().Put("kind", 0));
        for (int i = 0; i < n; i++)
        {
            if (family == Family.Disjoint && i != n - 1 || family == Family.Nested && i % 4 != 0) continue;
            hit.Put($"k{i}", i);
        }
        var miss = new Obj();
        foreach (var k in hit.Keys) miss.Put(k, hit[k].Data);
        miss.Put("unexpected", "wrong");
        return (source, hit, miss);
    }

    readonly record struct Cost(double Us, long Bytes);
    static Cost Measure<T>(Func<T> work)
    {
        T result = work();
        var times = new double[5];
        var bytes = new long[5];
        int iterations = 1;
        for (int i = -1; i < 5; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            for (int j = 0; j < iterations; j++) result = work();
            var elapsed = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            var used = GC.GetAllocatedBytesForCurrentThread() - before;
            GC.KeepAlive(result);
            if (i < 0)
            {
                iterations = (int)Math.Clamp(Math.Min(2000 / Math.Max(elapsed, 0.01), 4_000_000d / Math.Max(1, used)), 1, 1024);
                continue;
            }
            times[i] = elapsed / iterations;
            bytes[i] = used / iterations;
        }
        Array.Sort(times);
        Array.Sort(bytes);
        return new(times[2], bytes[2]);
    }

    static void UnionCosts()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Console.WriteLine("family,arms,alternatives,eager_build_us,eager_build_bytes,eager_pair_us,eager_pair_bytes,symbolic_build_us,symbolic_build_bytes,symbolic_pair_us,symbolic_pair_bytes");
        foreach (var family in Enum.GetValues<Family>())
        {
            bool eager = true;
            int[] sizes = family switch
            {
                Family.Independent or Family.Overlap => [2, 4, 6, 7, 8, 9, 10, 11, 12, 16, 32, 64, 128, 256],
                Family.Nested => [2, 4, 8, 12, 16, 20, 24, 28, 32, 64, 128, 256],
                _ => [2, 4, 8, 16, 32, 64, 128, 256]
            };
            foreach (var n in sizes)
            {
                var (source, hit, miss) = Workload(family, n);
                CopyImage Index() => new(source);
                var index = Index();
                int SymbolicPair() => (index.Contains(hit) ? 1 : 0) + (index.Contains(miss) ? 2 : 0);
                Assert(SymbolicPair() == 1);
                var prepare = Measure(Index);
                var check = Measure(SymbolicPair);
                string baseline = ",,,,";
                if (eager)
                {
                    Ty Expand() => Algebra.Remove(source, true);
                    var copy = Expand();
                    int EagerPair() => (Runtime.Fits(copy, hit) ? 1 : 0) + (Runtime.Fits(copy, miss) ? 2 : 0);
                    Assert(EagerPair() == 1);
                    var build = Measure(Expand);
                    var query = Measure(EagerPair);
                    baseline = $"{copy.Arms.Count()},{build.Us:F3},{build.Bytes},{query.Us:F3},{query.Bytes}";
                    eager = build.Us < 100_000 && build.Bytes < 64 * 1024 * 1024 &&
                        (family is Family.Disjoint or Family.Dictionary ||
                         (family == Family.Nested ? n < 32 : n < 12));
                }
                Console.WriteLine($"{family},{n},{baseline},{prepare.Us:F3},{prepare.Bytes},{check.Us:F3},{check.Bytes}");
            }
        }
    }
}
