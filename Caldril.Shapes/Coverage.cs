namespace Caldril.Shapes;

public static partial class Runtime
{
    private static bool Shows(View view, Key k) => view.Facts.Named(k) is { Own: true };

    public static Outcome<bool> Covers(Ty view, Obj value)
    {
        if (CanEnumerate(view).Error is Issue error) return new(false, error);
        return new(CoversValidated(view, value, new Meter(long.MaxValue)));
    }

    internal static bool CoversValidated(Ty view, Obj value, Meter meter) =>
        CoversRows(view.Arms, value, meter, view);

    internal static bool CoversRows(IEnumerable<Ty> rows, Obj value, Meter meter, Ty? view = null)
    {
        HashSet<Key>? covered = null;
        var trail = new Trail(meter);
        foreach (var arm in rows)
        {
            meter.Node();
            if (arm is not View row) continue;
            var failure = Inspect(row, value, "$", trail);
            if (failure != null)
            {
                // A present value violating a universal dictionary bound cannot
                // be rescued by a different required-key list. Missing fields can.
                // An inherited name can fail one arm without being a dictionary entry.
                if (!value.HasInherited && view != null && failure.Reason == Reason.Incompatible && row.Tail.Kind == TailKind.Dictionary &&
                    UniformDictionary(view, row.Tail.Value!, meter)) return false;
                continue;
            }
            if (value.Keys.Count() == 0) return true;
            if (row.Tail.Kind == TailKind.Dictionary || row.Tail == Tail.Exact)
            {
                if (!row.Facts.Exclusions.Values.Contains(Exclusion.Unstated) &&
                    !row.Ordered.Any(m => !m.Own)) return true;
                foreach (var k in value.Keys)
                {
                    meter.Field();
                    if (Shows(row, k)) (covered ??= []).Add(k);
                }
            }
            else
            {
                foreach (var m in row.Ordered)
                {
                    meter.Field();
                    if (value.Has(m.Key) && Shows(row, m.Key)) (covered ??= []).Add(m.Key);
                }
            }
            if (covered?.Count == value.Keys.Count()) return true;
        }
        return false;
    }

    private static bool UniformDictionary(Ty source, Ty bound, Meter? meter)
    {
        foreach (var arm in source.Arms)
        {
            meter?.Compare();
            if (arm is not View v || v.Tail.Kind != TailKind.Dictionary || v.Tail.Value != bound ||
                !v.Facts.Exclusions.IsEmpty || !v.Lineage.IsEmpty) return false;
            foreach (var m in v.Ordered)
            {
                meter?.Field();
                if (!m.Own || m.Type != bound) return false;
            }
        }
        return true;
    }

    internal static bool Matches(Ty t, Obj value, Meter meter) =>
        Inspect(t, value, "$", new(meter)) == null;
}
