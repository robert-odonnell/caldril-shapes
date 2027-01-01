using System.Globalization;

namespace Caldril.Storage.Model;

// A list of definitions. Length is just another entry here.
public sealed record Entry(string Name, double Value, bool Write, bool List, bool Change, bool Getter = false);

public sealed class Row(bool array)
{
    private readonly List<Entry> entries = array ? [new("length", 0, true, false, false)] : [];
    public Row? Parent { get; private set; }
    public bool Open { get; private set; } = true;
    private static long Rank(string name) =>
        long.TryParse(name, out var n) && n >= 0 && n < uint.MaxValue && name == n.ToString(CultureInfo.InvariantCulture)
            ? n : name.StartsWith('@') ? long.MaxValue : uint.MaxValue;

    public IEnumerable<Entry> Ordered => entries.OrderBy(e => Rank(e.Name));
    private Entry? Own(string key) => entries.Find(e => e.Name == key);
    public Entry? Find(string key) => Own(key) ?? Parent?.Find(key);
    public bool Inherit(Row? row)
    {
        if (Parent == row) return true;
        if (!Open) return false;
        for (var p = row; p != null; p = p.Parent) if (p == this) return false;
        Parent = row;
        return true;
    }

    public void Close(bool seal, bool freeze)
    {
        Open = false;
        if (seal)
            for (int i = 0; i < entries.Count; i++)
                entries[i] = entries[i] with { Change = false, Write = !freeze && entries[i].Write };
    }

    public bool Delete(string name)
    {
        var old = Own(name);
        return old == null || old.Change && entries.Remove(old);
    }

    public bool Define(Entry e)
    {
        var old = Own(e.Name);
        if (old == null && !Open) return false;
        if (old is { Change: false } && (e.Change || old.List != e.List || old.Getter != e.Getter ||
            !old.Write && (e.Write || old.Value != e.Value))) return false;
        if (array && e.Name == "length")
        {
            var stop = entries.Where(p => !p.Change && Rank(p.Name) < uint.MaxValue)
                .Select(p => Rank(p.Name) + 1).DefaultIfEmpty().Max();
            double size = Math.Max(stop, e.Value);
            entries.RemoveAll(p => Rank(p.Name) < uint.MaxValue && Rank(p.Name) >= size);
            entries[0] = e with { Value = size };
            return size == e.Value;
        }
        if (array && Rank(e.Name) is var index && index < uint.MaxValue && index >= entries[0].Value)
        {
            if (!entries[0].Write) return false;
            entries[0] = entries[0] with { Value = index + 1 };
        }
        if (old != null) entries[entries.IndexOf(old)] = e;
        else entries.Add(e);
        return true;
    }
}
