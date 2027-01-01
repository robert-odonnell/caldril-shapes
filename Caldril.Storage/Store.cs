using System.Collections.Immutable;
using Caldril.Shapes;
namespace Caldril.Storage;

// Shared physical locations. A layout has no authority to expose a field.
public sealed partial class Layout
{
    private readonly ImmutableDictionary<Key, int> offsets;
    private ImmutableArray<Key> fields;
    internal Layout(IEnumerable<Key> fields, bool dictionary = false, bool compact = false)
    {
        IsDictionary = dictionary;
        IsFixed = compact;
        this.fields = [.. fields];
        offsets = this.fields.Index().ToImmutableDictionary(p => p.Item, p => p.Index);
    }
    private Layout(Layout previous, Key key, bool add)
    {
        IsFixed = previous.IsFixed && !add;
        offsets = add ? previous.offsets.Add(key, previous.Count) : previous.offsets;
        if (!add) fields = previous.fields;
    }
    public bool IsFixed { get; }
    public bool IsDictionary { get; }
    internal int Count => offsets.Count;
    public ImmutableArray<Key> Fields
    {
        get
        {
            if (fields.IsDefault)
            {
                var names = new Key[Count];
                foreach (var (name, index) in offsets) names[index] = name;
                fields = [.. names];
            }
            return fields;
        }
    }
    public int Offset(Key key) => offsets.GetValueOrDefault(key, -1);
}

internal sealed class Instance(Layout layout) : IObjectSlots
{
    private Slot?[] slots = new Slot?[layout.Count];
    private Dictionary<Key, Slot>? dynamicSlots = layout.IsDictionary ? [] : null;
    private List<Key>? order = layout.IsFixed ? null : [];
    // Fixed layouts use one byte per position. A null slot already encodes absence.
    private byte[]? positions = layout.IsFixed ? new byte[layout.Count] : null;
    private int occupied;
    internal Layout Layout { get; private set; } = layout;
    public IEnumerable<Key> Keys => positions == null ? order!.AsReadOnly() : FixedKeys(Layout, positions, occupied);
    private static IEnumerable<Key> FixedKeys(Layout layout, byte[] positions, int count)
    {
        for (int i = 0; i < count; i++) yield return layout.Fields[positions[i]];
    }
    internal Slot? At(int index) => index < 0 ? null : slots[index];
    public Slot? Find(Key key) => dynamicSlots == null ? At(Layout.Offset(key)) : dynamicSlots.GetValueOrDefault(key);
    public void Set(Key key, Slot slot)
    {
        if (dynamicSlots != null)
        {
            if (dynamicSlots.TryAdd(key, slot)) order!.Add(key);
            else dynamicSlots[key] = slot;
            return;
        }
        int index = Layout.Offset(key);
        if (index < 0)
        {
            if (Layout.IsFixed)
            {
                order = [.. Keys];
                positions = null;
                occupied = 0;
            }
            index = Layout.Count;
            Layout = Layout.Change(key, Attributes.Ordinary);
            if (index == slots.Length) Array.Resize(ref slots, Math.Max(4, index * 2));
        }
        if (slots[index] == null)
        {
            if (positions != null) positions[occupied++] = (byte)index;
            else order!.Add(key);
        }
        slots[index] = slot;
    }
    private Dictionary<Key, Attributes>? attributes;
    internal Attributes Flags(Key key) => Layout.IsDictionary
        ? attributes?.GetValueOrDefault(key, Attributes.Ordinary) ?? Attributes.Ordinary : Layout.Flags(key);

    internal void Define(Key key, Property property)
    {
        Set(key, new Slot(property.IsAccessor ? property.Accessors : property.Value));
        if (Layout.IsDictionary) (attributes ??= [])[key] = property.Flags;
        else if (Flags(key) != property.Flags) Layout = Layout.Change(key, property.Flags);
    }

    internal void Remove(Key key)
    {
        if (dynamicSlots != null)
        {
            dynamicSlots.Remove(key);
            attributes?.Remove(key);
        }
        else slots[Layout.Offset(key)] = null;
        if (positions == null) order!.Remove(key);
        else
        {
            int i = Array.IndexOf(positions, (byte)Layout.Offset(key), 0, occupied);
            Array.Copy(positions, i + 1, positions, i, --occupied - i);
        }
    }

    internal void Relocate(Layout target)
    {
        if (target == Layout) return;
        // Validate and fill replacements before changing any alias. Indexed
        // and dictionary objects can reuse the same insertion history.
        var names = order ?? [.. Keys];
        var saved = names.ToDictionary(k => k, Flags);
        if (target.IsDictionary)
        {
            dynamicSlots = names.ToDictionary(k => k, k => Find(k)!);
            slots = [];
            positions = null;
        }
        else
        {
            var replacement = new Slot?[target.Count];
            var offsets = target.IsFixed ? new byte[target.Count] : null;
            int i = 0;
            foreach (var key in names)
            {
                int index = target.Offset(key);
                if (index < 0) throw new ArgumentException($"Layout drops occupied key {key}.");
                replacement[index] = Find(key);
                if (offsets != null) offsets[i++] = (byte)index;
            }
            slots = replacement;
            positions = offsets;
            dynamicSlots = null;
        }
        occupied = target.IsFixed ? names.Count : 0;
        order = target.IsFixed ? null : names;
        attributes = target.IsDictionary ? saved : null;
        if (!target.IsDictionary)
            foreach (var (key, flags) in saved)
                if (target.Flags(key) != flags) target = target.Change(key, flags);
        Layout = target;
    }
}

public sealed partial class ObjectRef : Obj
{
    internal ObjectRef(Instance instance, ObjectRef? prototype = null, bool array = false) : base(instance)
    {
        Instance = instance;
        Prototype = prototype;
        if (array) items = new();
    }
    internal Instance Instance { get; }
    public Layout Layout => Instance.Layout;
    // A cached offset is valid only for the layout that supplied it. A missing
    // slot still requires prototype lookup.
    public Slot? At(Layout expected, int offset) =>
        Layout == expected && (uint)offset < expected.Count ? Instance.At(offset) : null;
}

public sealed record Source(ObjectRef Value, Ty View);

public sealed class CopyPlan
{
    internal CopyPlan(Layout layout, Ty view)
    {
        Layout = layout;
        View = view;
        // A single fixed declaration determines every candidate position.
        // Other views require fitting arms and actual insertion order.
        if (!layout.IsDictionary && view is View row &&
            !row.ConstructionOrder && row.Tail.Kind != TailKind.Dictionary)
            Locations = [..row.Ordered.Where(m => m.Own)
                .Select(m => (m.Key,layout.Offset(m.Key)))];
    }
    public Layout Layout { get; }
    public Ty View { get; }
    internal (Key Key, int Index)[]? Locations { get; }
}

public sealed class Store
{
    public Layout DictionaryLayout { get; } = new([], dictionary: true);
    public Layout FixedLayout(params Key[] fields)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(fields.Length, 256);
        return new(fields, compact: true);
    }
    private readonly Layout empty = new([]);
    public Layout Layout(params Key[] fields) => fields.Aggregate(empty, (layout, key) =>
        layout.Offset(key) < 0 ? layout.Change(key, Attributes.Ordinary) : throw new ArgumentException("Duplicate key."));
    public ObjectRef Create(ObjectRef? prototype = null, bool array = false) =>
        new(new Instance(empty), prototype, array);
    public ObjectRef Allocate(Layout layout) => new(new Instance(layout));
    public void Put(ObjectRef value, Key key, object? data) => value.Put(key, data);
    public void Relocate(ObjectRef value, Layout target) => value.Instance.Relocate(target);
    public Outcome<Key[]> Keys(ObjectRef value, Ty view) => Runtime.Keys(view, value);
    public Outcome<object?> Project(ObjectRef value, Ty view) => JsonProjection.Project(view, value);
    public Evaluation<MaterialisationPlan> Prepare(Ty expression, long allowance = long.MaxValue) =>
        new Evaluator(allowance).Prepare(expression);

    public Outcome<ObjectRef> Execute(MaterialisationPlan plan, params ObjectRef[] operands) =>
        Materialize(plan.Execute(operands));

    public CopyPlan Specialise(MaterialisationPlan plan, Layout layout) =>
        new(layout, plan.SingleCopyView ?? throw new ArgumentException("Expected a single shallow copy.", nameof(plan)));

    public CopyPlan PlanCopy(Layout layout, Ty view) => new(layout, view);

    public Outcome<ObjectRef> Execute(CopyPlan plan, ObjectRef value)
    {
        // A required name provided only by a class can fit but cannot be copied.
        // Leave the distinction and the failure path to ordinary enumeration.
        if (plan.Layout != value.Layout || plan.Locations == null ||
            plan.Locations.Any(p => value.Inherited(p.Key) != null))
            return Copy(value, plan.View);
        if (Runtime.CanEnumerate(plan.View).Error is Issue denied) return new(null, denied);
        if (Runtime.Failure(plan.View, value) is Issue failure) return new(null, failure);
        // Snapshot slots before reading. An accessor can mutate another slot.
        var entries = plan.Locations.Select(p => (p.Key, Slot: value.Instance.At(p.Index)))
            .Where(p => p.Slot != null).ToArray();
        var result = Allocate(new Layout(entries.Select(p => p.Key)));
        foreach (var entry in entries) result.Put(entry.Key, entry.Slot!.Read());
        return new(result);
    }

    public Outcome<ObjectRef> Copy(ObjectRef value, Ty view, params Key[] excluded) =>
        Materialize(Runtime.Copy(view, value, excluded));
    public Outcome<ObjectRef> Join(params Source[] sources) =>
        Materialize(Runtime.Join([.. sources.Select(s => new Operand(s.View, s.Value))]));

    private Outcome<ObjectRef> Materialize(Outcome<Obj> operation)
    {
        if (operation.Error != null) return new(null, operation.Error);
        var copy = operation.Get();
        var result = Allocate(new Layout(copy.Keys));
        foreach (var key in copy.Keys) result.Put(key, copy[key].Data);
        return new(result);
    }
}
