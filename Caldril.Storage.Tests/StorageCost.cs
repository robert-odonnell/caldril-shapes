using System.Diagnostics;
using System.Globalization;
using Caldril.Shapes;
using Caldril.Storage;

internal static class StorageCost
{
    public static void Measure(Store store)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Console.WriteLine("layout,occupied,operation,us,bytes,retained_bytes_per_instance");
        var keys = Enumerable.Range(0, 32).Select(i => new Key($"k{i}")).ToArray();
        var dense = store.Layout(keys);
        var view = new View(keys.Select(k => new Member(k, Ty.Number, true)));
        var expression = Symbolic.Copy(view);
        var plan = ((Resolved<MaterialisationPlan>)store.Prepare(expression)).Value;
        foreach (var layout in new[] { dense, store.FixedLayout(keys), store.DictionaryLayout })
            foreach (var count in new[] { 1, 16, 32 })
            {
                var kind = layout.IsDictionary ? "dictionary" : layout.IsFixed ? "fixed" : "slots";
                ObjectRef Make()
                {
                    var obj = store.Allocate(layout);
                    for (int i = 0; i < count; i++) obj.Put(keys[i], i);
                    return obj;
                }
                var input = Make();
                var specialised = store.Specialise(plan, layout);
                if (store.Execute(specialised, input).Get().Keys.Count() != count) throw new InvalidOperationException();
                const int sample = 2000;
                var keep = new ObjectRef[sample];
                long start = GC.GetTotalMemory(true);
                for (int i = 0; i < sample; i++) keep[i] = Make();
                var retained = (GC.GetTotalMemory(true) - start) / sample;
                GC.KeepAlive(keep);
                Console.WriteLine($"{kind},{count},live,,,{retained}");
                void Batch(string name, Func<object> run)
                {
                    const int n = 128;
                    var times = new double[5];
                    var bytes = new long[5];
                    object last = run();
                    for (int i = 0; i < 5; i++)
                    {
                        long before = GC.GetAllocatedBytesForCurrentThread();
                        long then = Stopwatch.GetTimestamp();
                        for (int j = 0; j < n; j++) last = run();
                        times[i] = Stopwatch.GetElapsedTime(then).TotalMicroseconds / n;
                        bytes[i] = (GC.GetAllocatedBytesForCurrentThread() - before) / n;
                    }
                    GC.KeepAlive(last);
                    Array.Sort(times);
                    Array.Sort(bytes);
                    Console.WriteLine($"{kind},{count},{name},{times[2]:F3},{bytes[2]},");
                }
                Batch("allocate", Make);
                Batch("specialise", () => store.Specialise(plan, layout));
                Batch("general", () => store.Execute(plan, input).Get());
                Batch("specialised", () => store.Execute(specialised, input).Get());
                Batch("relocate_pair", () =>
                {
                    store.Relocate(input, layout.IsDictionary ? dense : store.DictionaryLayout);
                    store.Relocate(input, layout);
                    return input;
                });
            }
    }
}
