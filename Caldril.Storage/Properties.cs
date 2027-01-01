using System.Collections.Immutable;
using System.Globalization;
using Caldril.Shapes;

namespace Caldril.Storage;

[Flags]
public enum Attributes
{
    None = 0, Writable = 1, Enumerable = 2, Configurable = 4, Accessor = 8,
    Ordinary = Writable | Enumerable | Configurable
}

// The caller supplies a complete descriptor. A null pair member means no such function.
public sealed record Accessors(object? Get, object? Set);
public sealed record Property(object? Value, Attributes Flags = Attributes.Ordinary, Accessors? Accessors = null)
{
    public bool Writable => Flags.HasFlag(Attributes.Writable);
    public bool Enumerable => Flags.HasFlag(Attributes.Enumerable);
    public bool Configurable => Flags.HasFlag(Attributes.Configurable);
    public bool IsAccessor => Accessors != null;

    // Test a complete replacement without changing the object, as a proxy must.
    public bool Allows(Property next)
    {
        if (Configurable) return true;
        if (next.Configurable || Enumerable != next.Enumerable || IsAccessor != next.IsAccessor) return false;
        if (IsAccessor) return Accessors == next.Accessors;
        return Writable || !next.Writable && (Value is double a && next.Value is double b
            ? a.Equals(b) && (a != 0 || double.IsNegative(a) == double.IsNegative(b))
            : Equals(Value, next.Value));
    }
}

public sealed partial class Layout
{
    private ImmutableDictionary<Key, Attributes> flags = ImmutableDictionary<Key, Attributes>.Empty;
    private Dictionary<(Key, Attributes), WeakReference<Layout>>? transitions;
    private int sweepAt = 32;
    public Attributes Flags(Key key) => flags.GetValueOrDefault(key, Attributes.Ordinary);
    internal Layout Change(Key key, Attributes attributes)
    {
        // A symbol's name carries its identity. A cache key must not keep it alive.
        if (key.Kind == KeyKind.Symbol) return Extend();
        transitions ??= [];
        if (transitions.TryGetValue((key, attributes), out var edge) && edge.TryGetTarget(out var found)) return found;
        if (transitions.Count >= sweepAt)
        {
            foreach (var (name, target) in transitions)
                if (!target.TryGetTarget(out _)) transitions.Remove(name);
            sweepAt = 2 * transitions.Count + 32;
        }
        var next = Extend();
        transitions[(key, attributes)] = new(next);
        return next;

        Layout Extend() => new(this, key, Offset(key) < 0)
        {
            flags = attributes == Attributes.Ordinary ? flags.Remove(key) : flags.SetItem(key, attributes)
        };
    }
}

public sealed partial class ObjectRef
{
    private readonly Elements? items;
    public ObjectRef? Prototype { get; private set; }
    public bool Extensible { get; private set; } = true;
    public bool IsArray => items != null;
    public uint Length => items?.Length ?? throw new InvalidOperationException();

    public bool SetPrototype(ObjectRef? value)
    {
        if (Prototype == value) return true;
        if (!Extensible) return false;
        for (var p = value; p != null; p = p.Prototype)
            if (p == this) return false;
        Prototype = value;
        return true;
    }

    public static uint? Index(Key key) =>
        key.Kind == KeyKind.Text && key.Name.Length is > 0 and <= 10 &&
        (key.Name.Length == 1 || key.Name[0] != '0') && key.Name.All(char.IsAsciiDigit) &&
        uint.TryParse(key.Name, NumberStyles.None, CultureInfo.InvariantCulture, out uint i) && i < uint.MaxValue ? i : null;

    public Key[] OwnKeys()
    {
        IEnumerable<Key> names = Keys;
        if (items != null) names = items.Keys().Append("length").Concat(names);
        return [.. names.OrderBy(k => k.Kind == KeyKind.Symbol ? long.MaxValue : Index(k) ?? uint.MaxValue)];
    }

    public Property? Own(Key key)
    {
        if (items != null)
        {
            if (key == "length") return items.Size;
            if (Index(key) is uint i) return items.At(i);
        }
        if (Instance.Find(key) is not { } slot) return null;
        var flags = Instance.Flags(key);
        return flags.HasFlag(Attributes.Accessor) ? new(null, flags, (Accessors)slot.Data!) : new(slot.Data, flags);
    }

    public Property? Lookup(Key key)
    {
        for (var p = this; p != null; p = p.Prototype)
            if (p.Own(key) is { } property) return property;
        return null;
    }

    public bool Define(Key key, Property next)
    {
        if (next.IsAccessor != next.Flags.HasFlag(Attributes.Accessor) || next.IsAccessor && next.Writable)
            throw new ArgumentException("Invalid accessor descriptor.");
        if (Own(key) is { } old ? !old.Allows(next) : !Extensible) return false;
        if (items != null)
        {
            if (key == "length") return items.Resize(next);
            if (Index(key) is uint i) return items.Define(i, next);
        }
        Instance.Define(key, next);
        return true;
    }

    public bool Delete(Key key)
    {
        if (Own(key) is not { } old) return true;
        if (!old.Configurable) return false;
        if (items != null && Index(key) is uint i) items.Remove(i);
        else Instance.Remove(key);
        return true;
    }

    public void PreventExtensions() => Extensible = false;
    public void Freeze() => Seal(true);
    public void Seal(bool freeze = false)
    {
        PreventExtensions();
        foreach (var key in OwnKeys())
        {
            var old = Own(key)!;
            Define(key, old with { Flags = old.Flags & ~(Attributes.Configurable | (freeze ? Attributes.Writable : 0)) });
        }
    }
}
