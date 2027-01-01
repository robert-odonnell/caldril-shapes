namespace Caldril.Shapes;

public static partial class Algebra
{
    // This is the explicit boundary for consumers that require every row.
    internal static Ty Describe(Ty expression, Meter meter)
    {
        if (expression is not (Formula or Union { HasFormula: true })) return expression;
        return Ty.Collect(Alternatives(expression, meter), meter);
    }

    internal static IEnumerable<Ty> Alternatives(Ty expression, Meter meter)
    {
        meter.Node();
        if (expression is Formula f)
        {
            if (f.Operation == Op.Rest)
            {
                foreach (var v in CopyRows(f.Left, meter))
                {
                    meter.Node();
                    yield return Filter(v, [.. f.Keys], true);
                }
                yield break;
            }
            if (f.Operation == Op.Join)
            {
                foreach (var x in CopyRows(f.Left, meter))
                    foreach (var y in CopyRows(f.Right!, meter))
                    {
                        meter.Combine();
                        foreach (var _ in x.Ordered) meter.Field();
                        foreach (var _ in y.Ordered) meter.Field();
                        yield return Merge(x, y);
                    }
                yield break;
            }
            if (f.Operation == Op.Common)
            {
                yield return Shared(Describe(f.Left, meter));
                yield break;
            }
            if (f.Operation == Op.Meet)
            {
                var trail = new Trail(meter);
                foreach (var x in Alternatives(f.Left, meter))
                    foreach (var y in Alternatives(f.Right!, meter))
                    {
                        meter.Combine();
                        foreach (var result in Meet(x, y, trail).Arms)
                            if (result != Ty.Never) yield return result;
                    }
                yield break;
            }
            // Selection, omission, mapping and modifiers distribute over arms.
            foreach (var arm in Alternatives(f.Left, meter))
            {
                meter.Node();
                if (arm is View v) foreach (var _ in v.Ordered) meter.Field();
                // Each nested formula in a template spends this request's allowance.
                // Preserve the inner $ binder when maps are nested.
                Ty Transform(Ty item) => Bind(f.Right!, new Dictionary<string, Ty> { ["$"] = item },
                    null, false, nested => Describe(nested, meter));
                var transformed = f.Operation == Op.Map && arm is View mapped
                    ? Modify(mapped, Op.Map, Transform)
                    : Apply(f.Operation, arm, f.Right, f.Keys);
                if (Unresolved(transformed, meter))
                    throw new Pause(Pending.Arguments, "Bind the remaining member types.");
                yield return transformed;
            }
            yield break;
        }
        foreach (var a in expression.Arms)
        {
            meter.Node();
            if (a is Formula nested)
            {
                foreach (var row in Alternatives(nested, meter)) yield return row;
            }
            else if (a != Ty.Never) yield return a;
        }
    }

    private static IEnumerable<View> CopyRows(Ty source, Meter meter)
    {
        if (source is Formula { Operation: Op.Join or Op.Rest })
        {
            foreach (var view in Alternatives(source, meter).OfType<View>()) yield return view;
            yield break;
        }

        // Singles first. Keep only partial arms for the subsequent search.
        var partial = new List<View>();
        var distinct = source is Formula or Union { HasFormula: true } ? new List<View>() : null;
        // Only a second distinct view changes the ordering rule. A transform
        // can collapse a union or create one, so inspect its actual rows.
        using var rows = Alternatives(source, meter).OfType<View>().GetEnumerator();
        if (!rows.MoveNext()) yield break;
        var first = rows.Current;
        bool several = false;
        while (rows.MoveNext())
        {
            meter.Compare();
            if (Observational(first, rows.Current, new(meter))) continue;
            several = true;
            break;
        }
        if (!several)
        {
            foreach (var _ in first.Ordered) meter.Field();
            yield return Materialize(first, false);
            yield break;
        }
        // Match the eager diagnostic priority. Fully accounted views precede
        // partial views when failures have equally specific paths.
        IEnumerable<View> Inputs()
        {
            yield return first;
            do { yield return rows.Current; } while (rows.MoveNext());
        }
        foreach (var row in Inputs())
        {
            if (distinct != null)
            {
                if (distinct.Any(previous => { meter.Compare(); return Written(previous, row); })) continue;
                distinct.Add(row);
            }
            foreach (var _ in row.Ordered) meter.Field();
            if (row.Tail == Tail.Open || row.Facts.Exclusions.Values.Contains(Exclusion.Unstated))
                partial.Add(row);
            else yield return Materialize(row, true);
        }
        foreach (var row in partial) yield return Materialize(row, true);

        // Iterative DFS visits only viable prefixes. Every attempted intersection,
        // including a failed one, consumes the same request's allowance.
        var todo = new Stack<(View Prefix, int Next)>();
        for (int i = 0; i + 1 < partial.Count; i++)
        {
            todo.Push((partial[i], i + 1));
            while (todo.TryPop(out var step))
            {
                if (step.Next >= partial.Count) continue;
                todo.Push((step.Prefix, step.Next + 1));
                var next = partial[step.Next];
                meter.Combine();
                foreach (var _ in step.Prefix.Ordered) meter.Field();
                foreach (var _ in next.Ordered) meter.Field();
                if (Intersect(step.Prefix, next, new(meter), true) is not View joint) continue;
                yield return Materialize(joint, true);
                todo.Push((joint, step.Next + 1));
            }
        }
    }
}
