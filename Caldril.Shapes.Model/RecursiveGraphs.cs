namespace Caldril.Shapes.Model;

// Greatest fixed point on a finite graph. Delete invalid nodes, then propagate
// the deletions backwards until the surviving set stops changing.
public static class RecursiveGraphs
{
    public static bool[] FitsNumbers(int?[] next, bool[] numeric)
    {
        var live = numeric.ToArray();
        bool changed;
        do
        {
            changed = false;
            for (int i = 0; i < next.Length; i++)
                if (live[i] && next[i] is int j && !live[j])
                {
                    live[i] = false;
                    changed = true;
                }
        } while (changed);
        return live;
    }
}
