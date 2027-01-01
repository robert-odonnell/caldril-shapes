using System.Globalization;
using Caldril.Shapes;

namespace Caldril.Storage;

// Gaps near the end cost a sentinel each. A distant index or a special descriptor
// goes in the table, so writing 4294967294 never allocates the intervening holes.
internal sealed class Elements
{
    private static readonly object hole = new();
    private readonly List<object?> dense = [];
    private Dictionary<uint, Property>? sparse;
    private bool writable = true;
    internal uint Length { get; private set; }
    internal Property Size => new((double)Length, writable ? Attributes.Writable : Attributes.None);
    internal Property? At(uint i) => i < dense.Count && dense[(int)i] != hole
        ? new(dense[(int)i]) : sparse?.GetValueOrDefault(i);

    private IEnumerable<uint> Indices()
    {
        for (int i = 0; i < dense.Count; i++) if (dense[i] != hole) yield return (uint)i;
        if (sparse != null) foreach (var i in sparse.Keys) yield return i;
    }

    internal IEnumerable<Key> Keys() => Indices().Select(i => new Key(i.ToString(CultureInfo.InvariantCulture)));

    internal void Remove(uint i)
    {
        if (i < dense.Count) dense[(int)i] = hole;
        sparse?.Remove(i);
    }

    internal bool Define(uint i, Property next)
    {
        if (i >= Length && !writable) return false;
        Remove(i);
        if (next.Flags == Attributes.Ordinary && i <= dense.Count + 32)
        {
            while (i >= dense.Count) dense.Add(hole);
            dense[(int)i] = next.Value;
        }
        else (sparse ??= [])[i] = next;
        Length = Math.Max(Length, i + 1);
        return true;
    }

    // ArraySetLength deletes backwards and commits the successful part even on failure.
    internal bool Resize(Property next)
    {
        if (next.Value is not double n || n != (uint)n) throw new ArgumentOutOfRangeException(nameof(next));
        writable = next.Writable;
        if (n < Length)
            foreach (uint i in Indices().Where(i => i >= n).OrderDescending())
            {
                if (!At(i)!.Configurable)
                {
                    Length = i + 1;
                    return false;
                }
                Remove(i);
            }
        Length = (uint)n;
        if (Length < dense.Count) dense.RemoveRange((int)Length, dense.Count - (int)Length);
        return true;
    }
}
