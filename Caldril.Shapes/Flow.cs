using System.Collections.Immutable;
namespace Caldril.Shapes;

public sealed record Binding(Ty Declared, Ty Current, Ty View)
{
    public ImmutableHashSet<Key> Tested { get; init; } = [];
    public static Binding Annotate(Ty type) => new(type, type, type);
    public Binding Infer() => new(View, Current, View);
    public Ty Argument(Ty? written = null) => written ?? View;
    public Binding Improve(Ty current) => this with { Current = current };
    // Transfer after the caller has established assignability. Use CheckedAssignment for an untrusted input.
    public Binding Assign(Binding source) => new(Declared, source.Current, Declared);
    public Binding Invalidate(Key? written = null) =>
        written == null || Tested.Contains(written.Value) ? Annotate(Declared) : this;
    public Binding Capture(bool reassigned) => reassigned ? Invalidate() : this;
    public Answer CanAssign(Binding source) => source.AssertAs(Declared);
    public Answer AssertAs(Ty target)
    {
        var byView = Safety.Assign(View, target);
        if (byView.Status != Status.Check) return byView;
        if (Safety.Subset(Current, target)) return Answer.Proof(target, "Current facts imply the permitted target.");
        if (!Safety.Overlaps(Current, target))
            return Answer.Refuse(new(Reason.Incompatible, "$", Current, target, "No currently possible value fits."));
        return byView;
    }
    public Outcome<Binding> CheckedAssignment(Binding source, object? value)
    {
        var decision = CanAssign(source);
        var error = decision.Error ?? decision.Test?.Run(value);
        if (error != null) return new(null, error);
        var current = Safety.Subset(source.Current, Declared) ? source.Current : Algebra.Meet(source.Current, Declared);
        return new(new(Declared, current, Declared));
    }
    public Answer Satisfies(Ty expected) => AssertAs(expected);
    public static Binding Merge(params Binding[] reaching)
    {
        var live = reaching.Where(b => b.View != Ty.Never).ToArray();
        // Code no path reaches still knows what the variable was declared to hold.
        if (live.Length == 0)
            return reaching.Length == 0 ? Annotate(Ty.Never) : reaching[0] with { Current = Ty.Never, View = Ty.Never };
        return new(live[0].Declared, Ty.Or(live.Select(b => b.Current)), Ty.Or(live.Select(b => b.View)))
        { Tested = live.SelectMany(b => b.Tested).ToImmutableHashSet() };
    }
}

public abstract record Condition;
public sealed record Not(Condition Inner) : Condition;
public sealed record And(Condition Left, Condition Right) : Condition;
public sealed record Or(Condition Left, Condition Right) : Condition;
public sealed record Tag(Key Key, Ty Literal) : Condition;
public sealed record TypeOf(Kind Kind) : Condition;
public sealed record EqualAbsent(bool Null = true, bool Undefined = true) : Condition;
public sealed record IsArray : Condition;
public sealed record Instance(View Class) : Condition;
public sealed record Has(Key Key) : Condition;
public sealed record Claim(Ty Target, bool Assertion = false) : Condition;
public sealed record Fact(Ty Current) : Condition;
public sealed record Branches(Binding Yes, Binding No, ImmutableArray<Answer> Validations);

public static class Flow
{
    public static Branches Split(Binding input, Condition test)
    {
        Binding Show(Ty t) => input with { View = t, Current = t };
        Binding Select(Func<Ty, bool> accepts) => Show(Ty.Or(input.View.Arms.Where(accepts)));
        bool Possible(Ty a, Ty b) => Safety.Overlaps(a, b);
        // A test on the kind of value looks one level into what JSON or an object can be.
        Ty[] Kinds() => [.. input.View.Arms.SelectMany(a => a == Ty.Json ? Algebra.JsonArms.Arms : [a])];
        switch (test)
        {
            case Not n:
                var inverse = Split(input, n.Inner);
                return new(inverse.No, inverse.Yes, inverse.Validations);
            case And andTest:
                var left = Split(input, andTest.Left);
                var right = Split(left.Yes, andTest.Right);
                return new(right.Yes, Binding.Merge(left.No, right.No), [.. left.Validations, .. right.Validations]);
            case Or orTest:
                var first = Split(input, orTest.Left);
                var second = Split(first.No, orTest.Right);
                return new(Binding.Merge(first.Yes, second.Yes), second.No, [.. first.Validations, .. second.Validations]);
            case Fact f: return new(input.Improve(f.Current), input, []);
            case Claim p:
                var check = Safety.Assign(input.View, p.Target);
                if (check.Status == Status.Proven)
                    check = Answer.Check(p.Target, TestKind.Fits, "Validate the predicate's positive claim.");
                return new(Show(check.Result), p.Assertion ? Show(Ty.Never) : input, [check]);
            case Instance i:
                var shown = Ty.Or(input.View.Arms.Select(a => Safety.AsInstance(a, i.Class)));
                var allowed = shown == Ty.Never
                    ? Answer.Refuse(new(Reason.Incompatible, "$", input.View, i.Class, "No possible value is an instance of the class."))
                    : Answer.Check(i.Class, TestKind.Instance, "Validate the class of the object.");
                return new(Show(shown), Select(a => a != i.Class &&
                    (i.Class.ClassName == null || (a as View)?.ClassName != i.Class.ClassName)), [allowed]);
            case EqualAbsent e:
                var absent = Ty.Or(e.Null ? Ty.Null : Ty.Never, e.Undefined ? Ty.Undefined : Ty.Never);
                return new(Show(Algebra.Meet(input.View, absent)), e.Null
                    ? Show(Ty.Or(Kinds().Where(a => !Safety.Subset(a, absent)))) : Select(a => !Safety.Subset(a, absent)), []);
            case IsArray:
                return new(Show(Ty.Or(Kinds().Select(a => a is Sequence ? a : a == Ty.Unknown || a == Ty.Object
                    ? new Sequence(Ty.Unknown, true) : Ty.Never))), Show(Ty.Or(Kinds().Where(a => a is not Sequence))), []);
            case TypeOf t:
                Ty kind = t.Kind switch
                {
                    Kind.String => Ty.String,
                    Kind.Number => Ty.Number,
                    Kind.Boolean => Ty.Boolean,
                    Kind.Function => Ty.Function,
                    Kind.Symbol => Ty.Symbol,
                    Kind.Undefined => Ty.Undefined,
                    Kind.Object => Ty.Or(Ty.Object, Ty.Null),
                    _ => throw new ArgumentException("Invalid typeof")
                };
                bool Matches(Ty a) => a != Ty.Function || t.Kind == Kind.Function;
                // The object type also admits functions, whose kind is their own.
                return new(Show(Ty.Or(Kinds().Where(a => Matches(a) && Possible(a, kind))
                    .Select(a => a == Ty.Unknown || a == Ty.Object ? Algebra.Meet(a, kind) : a))),
                    Show(Ty.Or(Kinds().Select(a => a == Ty.Object && t.Kind == Kind.Object ? Ty.Function
                        : !Matches(a) || !Safety.Subset(a, kind) ? a : Ty.Never))), []);
            case Tag tag:
                bool CanEqual(Ty a) => a is not View v || (!v.Facts.Absent(tag.Key)
                    ? Possible(v.Facts.Named(tag.Key)?.Type ?? Ty.Unknown, tag.Literal) : tag.Literal == Ty.Undefined)
                    || v.Facts.Named(tag.Key)?.Optional == true && tag.Literal == Ty.Undefined;
                bool CanDiffer(Ty a) => a is not View v || (v.Facts.Absent(tag.Key) ? tag.Literal != Ty.Undefined :
                    v.Facts.Named(tag.Key) is not Member m || m.Optional && tag.Literal != Ty.Undefined ||
                    !Safety.Subset(m.Type, tag.Literal));
                return Track(tag.Key, Select(CanEqual), Select(CanDiffer));
            case Has h:
                var yes = Select(a => a is View v ? !v.Facts.Absent(h.Key) : a == Ty.Unknown || a == Ty.Object);
                if (!yes.View.Arms.OfType<View>().Any(v => v.Facts.Named(h.Key) != null))
                    yes = Show(Algebra.Each(yes.View, a =>
                    {
                        if (a == Ty.Never) return a;
                        var v = a as View;
                        var tail = v?.Tail;
                        if (tail?.Kind == TailKind.Dictionary) tail = Tail.Computed(tail.Value!, tail.Writable);
                        return new View((v?.Ordered.AsEnumerable() ?? []).Append(new(h.Key, Ty.Unknown, true, true)),
                            tail, v?.Facts.Exclusions.Remove(h.Key), v?.ClassName) { Frozen = v?.Frozen == true, Lineage = v?.Lineage ?? [], Erased = v?.Erased == true };
                    }));
                return Track(h.Key, yes, Select(a => a is not View v || v.Facts.Named(h.Key)?.Optional != false));
            default: throw new ArgumentException("Unknown condition.");
        }
    }
    // Leaf results come from the caller. Short-circuiting consumes only reached results.
    // The continuation receives the statically merged view for the whole condition.
    public static Outcome<Binding> Evaluate(Binding input, Condition test, object? value, IEnumerable<bool> results)
    {
        using var answers = results.GetEnumerator();
        Issue? failure = null;
        bool Run(Binding start, Condition current)
        {
            if (failure != null) return false;
            switch (current)
            {
                case Not n: return !Run(start, n.Inner);
                case And both: return Run(start, both.Left) && Run(Split(start, both.Left).Yes, both.Right);
                case Or either: return Run(start, either.Left) || Run(Split(start, either.Left).No, either.Right);
                default:
                    if (!answers.MoveNext()) throw new ArgumentException("Missing outcome for a reached test.");
                    bool yes = answers.Current;
                    if (yes && current is Claim or Instance)
                    {
                        var decision = Split(start, current).Validations.Single();
                        failure = decision.Error ?? decision.Test?.Run(value);
                    }
                    return yes;
            }
        }
        var branches = Split(input, test);
        var refusal = branches.Validations.FirstOrDefault(a => a.Status == Status.Refused);
        if (refusal != null) return new(null, refusal.Error);
        var success = Run(input, test);
        return failure == null ? new(success ? branches.Yes : branches.No) : new(null, failure);
    }

    public static Outcome<Binding> ValidateClaim(Binding input, Claim claim, bool returned, object? value)
    {
        var branches = Split(input, claim);
        if (!returned) return new(branches.No);
        var decision = branches.Validations.Single();
        var error = decision.Error ?? decision.Test?.Run(value);
        return error == null ? new(branches.Yes) : new(null, error);
    }
    private static Branches Track(Key k, Binding yes, Binding no) =>
        new(yes with { Tested = yes.Tested.Add(k) }, no with { Tested = no.Tested.Add(k) }, []);
    public static Binding Default(Binding input, Key key, params Ty[] cases) =>
        cases.Aggregate(input, (state, literal) => Split(state, new Tag(key, literal)).No);
}
