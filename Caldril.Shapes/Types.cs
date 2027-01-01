using System.Collections.Immutable;

namespace Caldril.Shapes;

public enum KeyKind { Text, Symbol, Variable }
public readonly record struct Key(string Name, KeyKind Kind = KeyKind.Text)
{
    public static implicit operator Key(string name) => new(name);
    public override string ToString() => Kind == KeyKind.Text ? Name : $"[{Kind}:{Name}]";
}
// Methods and class accessors belong to the class. They can be used through the object, and
// are not among its own members, so no listing or copy has them.
public enum MemberKind { Data, Method, Accessor, ClassAccessor }
public enum Exclusion { Absent, Unstated }
public enum TailKind { Exact, Open, Dictionary, Variable }
public enum Kind { Never, Unknown, Object, Null, Undefined, Number, String, Boolean, Symbol, Function, Json, BigInt }

public abstract class Ty
{
    public static readonly Atom Never = new(Kind.Never), Unknown = new(Kind.Unknown),
        Object = new(Kind.Object), Null = new(Kind.Null), Undefined = new(Kind.Undefined),
        Number = new(Kind.Number), String = new(Kind.String), Boolean = new(Kind.Boolean),
        Function = new(Kind.Function), Symbol = new(Kind.Symbol), Json = new(Kind.Json), BigInt = new(Kind.BigInt);

    public static Atom Lit(object value) => value switch
    {
        // spec: CMP-HIL-005(3). A bigint literal keeps its exact integer value.
        System.Numerics.BigInteger => new(Kind.BigInt, value),
        string => new(Kind.String, value),
        bool => new(Kind.Boolean, value),
        int or double => new(Kind.Number, Convert.ToDouble(value)),
        _ => throw new ArgumentException("Expected a string, number, bigint or boolean.")
    };

    // Arms opens references at the head. Everything below stays as it was written.
    public IEnumerable<Ty> Arms => this switch
    {
        Union u => u.Distinct,
        Reference r => r.Unfold().Arms,
        _ => [this]
    };
    internal Ty Head
    {
        get
        {
            var t = this;
            for (int hops = 0; t is Reference r; t = r.Unfold())
                if (++hops > 1000) throw new ArgumentException($"{this} refers to itself with no member in between.");
            return t;
        }
    }
    // Whether a reference occurs anywhere in the description.
    internal virtual bool Recursive => false;
    internal virtual int Height => 0;
    private int? mark;
    internal int Mark => mark ??= Hash();
    protected abstract int Hash();

    public static Ty Or(params IEnumerable<Ty> types) => Collect(types, null);

    internal static Ty Collect(IEnumerable<Ty> types, Meter? meter)
    {
        List<Ty> arms = [];
        foreach (var arm in types.SelectMany(t => t is Union u ? u.Options : (IEnumerable<Ty>)[t]))
            if (arm != Never && !arms.Any(a =>
            {
                meter?.Compare();
                return Algebra.Written(a, arm);
            })) arms.Add(arm);
        return arms.Count switch { 0 => Never, 1 => arms[0], _ => new Union([.. arms]) };
    }
}
public sealed class Atom : Ty
{
    internal Atom(Kind kind, object? literal = null) => (Tag, Literal) = (kind, literal);
    public Kind Tag { get; }
    public object? Literal { get; }
    protected override int Hash() => HashCode.Combine(Tag, Literal);
    public override string ToString() => Literal is string s ? $"'{s}'" : Literal?.ToString() ?? Tag.ToString();
}
public sealed class Union : Ty
{
    internal Union(ImmutableArray<Ty> options)
    {
        Options = options;
        HasFormula = options.Any(a => a is Formula);
        Recursive = options.Any(a => a.Recursive);
        Height = options.Max(a => a.Height);
    }
    private Ty[]? flat, distinct;
    internal IEnumerable<Ty> Flat => !Recursive ? Options : flat ??= [.. Options.SelectMany(Recursion.Flat)];
    // Two references can name the same description, which counts as one arm.
    internal IEnumerable<Ty> Distinct
    {
        get
        {
            if (!Recursive) return Options;
            if (distinct != null) return distinct;
            List<Ty> kept = [];
            foreach (var arm in Flat)
                if (!kept.Any(a => Algebra.Observational(a, arm))) kept.Add(arm);
            return distinct = kept.Count == 0 ? [Never] : [.. kept];
        }
    }
    internal override bool Recursive { get; }
    internal override int Height { get; }
    protected override int Hash() => Options.Aggregate(3, (sum, a) => unchecked(sum + a.Mark));
    internal bool HasFormula { get; }
    public ImmutableArray<Ty> Options { get; }
    public override string ToString() => string.Join(" | ", Options);
}
public sealed class Sequence(Ty item, bool isReadonly = false) : Ty
{
    public bool Readonly { get; } = isReadonly;
    public Ty Item { get; } = item;
    // Nobody writes this array, through any name. An array inside a JSON value is one.
    public bool Frozen { get; init; }
    internal override bool Recursive => Item.Recursive;
    internal override int Height { get; } = item.Height + 1;
    protected override int Hash() => HashCode.Combine(5, Item.Mark, Readonly);
    public override string ToString() => $"{(Readonly ? "Readonly" : "")}Array<{Item}>";
}
public sealed class Variable(string name) : Ty
{
    public string Name { get; } = name;
    protected override int Hash() => HashCode.Combine(7, Name);
    public override string ToString() => Name;
}

public sealed record Member(Key Key, Ty Type, bool Optional = false, bool Readonly = false,
    MemberKind Kind = MemberKind.Data)
{
    public bool Own => Kind is MemberKind.Data or MemberKind.Accessor;
    // Reading it runs code, so two reads can differ.
    public bool Computed => Kind is MemberKind.Accessor or MemberKind.ClassAccessor;
    public override string ToString() => $"{Key}{(Optional ? "?" : "")}: {Type}";
}
public sealed record Tail
{
    private Tail(TailKind kind, Ty? value = null, bool writable = false) =>
        (Kind, Value, Writable) = (kind, value, writable);
    public TailKind Kind { get; }
    public Ty? Value { get; }
    public bool Writable { get; }
    public static readonly Tail Exact = new(TailKind.Exact), Open = new(TailKind.Open);
    public static Tail Dictionary(Ty value, bool writable = false) => new(TailKind.Dictionary, value, writable);
    internal bool Derived { get; private init; }
    // The named members may differ from the bound of the others.
    public static Tail Computed(Ty others, bool writable) => Dictionary(others, writable) with { Derived = true };
    public static Tail Of(Variable t) => new(TailKind.Variable, t);
}

// The shape owns facts. Only the view carries the permutation.
public sealed class Shape
{
    internal Shape(IEnumerable<Member> members, Tail tail, IEnumerable<KeyValuePair<Key, Exclusion>>? exclusions)
    {
        Members = members.ToImmutableDictionary(m => m.Key);
        Tail = tail;
        Exclusions = exclusions?.ToImmutableDictionary() ?? ImmutableDictionary<Key, Exclusion>.Empty;
        if (Exclusions.Count > 0 && (tail == Tail.Exact || Exclusions.Keys.Any(Members.ContainsKey)))
            throw new ArgumentException("Exclusions must be unique, unnamed and on a non-Exact tail.");
        CheckBound();
    }
    internal void CheckBound()
    {
        if (Tail.Kind == TailKind.Dictionary && !Tail.Derived)
            foreach (var m in Members.Values)
                if (!Algebra.Unresolved(m.Type) && !Algebra.Unresolved(Tail.Value!) &&
                    !Safety.Subset(m.Type, Tail.Value!))
                    throw new ArgumentException($"{m} exceeds dictionary bound {Tail.Value}");
    }
    public Ty? DictionaryBound => Tail.Kind != TailKind.Dictionary ? null :
        Ty.Or(Members.Values.Select(m => m.Type).Prepend(Tail.Value!));
    public ImmutableDictionary<Key, Member> Members { get; }
    public Tail Tail { get; }
    public ImmutableDictionary<Key, Exclusion> Exclusions { get; }
    public bool Absent(Key k) => !Members.ContainsKey(k) &&
        (Tail == Tail.Exact || Exclusions.TryGetValue(k, out var e) && e == Exclusion.Absent);
    internal Ty? PresentType(Key k) => Members.TryGetValue(k, out var m) ? m.Type :
        Tail.Kind == TailKind.Dictionary && !Exclusions.ContainsKey(k) ? Tail.Value : null;
    public Member? Named(Key k) => Members.GetValueOrDefault(k) ??
        (PresentType(k) is Ty item ? new Member(k, item, true, !Tail.Writable) : null);
}
public sealed class View : Ty
{
    public View(IEnumerable<Member> members, Tail? tail = null,
        IEnumerable<KeyValuePair<Key, Exclusion>>? exclusions = null, string? className = null)
    {
        Ordered = [.. members];
        Facts = new(Ordered, tail ?? Tail.Open, exclusions);
        ClassName = className;
        Recursive = Ordered.Any(m => m.Type.Recursive) || Tail.Value?.Recursive == true;
        Height = 1 + Ordered.Select(m => m.Type.Height).Append(Tail.Value?.Height ?? 0).Max();
    }
    internal override bool Recursive { get; }
    internal override int Height { get; }
    protected override int Hash() => Ordered.Aggregate(HashCode.Combine(Tail.Kind, Tail.Value?.Mark, ClassName),
        (sum, m) => unchecked(sum + HashCode.Combine(m.Key, m.Type.Mark)));
    // A union copy may collapse several fitting arms into one identical
    // description. Its actual order was decided when it was constructed.
    public bool ConstructionOrder { get; internal init; }
    // A joint copy arm can be the only arm left after refitting. Its merged
    // field list alone cannot say which relative positions were unanimous.
    internal ImmutableArray<ImmutableArray<Key>> ReservationOrders { get; init; } = [];
    internal IEnumerable<ImmutableArray<Key>> Orders => ReservationOrders.IsEmpty
        ? [Ordered.Where(m => m.Own).Select(m => m.Key).ToImmutableArray()]
        : ReservationOrders;
    public string? ClassName { get; }
    // The class that made the object, and those it derives from. An object keeps them for good, so
    // two views whose classes do not derive from each other share no object. Empty where any object fits.
    public ImmutableArray<string> Lineage { get; init; } = [];
    // The class has type arguments, and an object does not say which it was made with.
    public bool Erased { get; init; }
    // Nobody writes this object, through any name. Readonly says only that this view does not.
    public bool Frozen { get; init; }
    public ImmutableArray<Member> Ordered { get; }
    public Shape Facts { get; }
    public Tail Tail => Facts.Tail;
    public IEnumerable<Key> Keys => Ordered.Select(m => m.Key);
    public override string ToString() => $"{{{string.Join(", ", Ordered)}}} {Tail.Kind} {Tail.Value}";
}
