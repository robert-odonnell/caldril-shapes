namespace Caldril.Shapes;

public abstract record Query<T>(Ty Expression);
public sealed record DescriptionQuery(Ty Expression) : Query<Ty>(Expression);
public sealed record EnumerationQuery(Ty Expression, Obj Value) : Query<Outcome<Listing>>(Expression);
public sealed record ProjectionQuery(Ty Expression, Obj Value) : Query<Outcome<object?>>(Expression);
public sealed record PreparationQuery(Ty Expression) : Query<MaterialisationPlan>(Expression);
public sealed record ContainsQuery(Ty Expression, Obj Candidate) : Query<bool>(Expression);
public sealed record CoverageQuery(Ty Expression, Obj Value) : Query<bool>(Expression);
public sealed record MemberQuery(Ty Expression, Key Key) : Query<ReadSummary>(Expression);
// A check applies to the one value obtained by this read. It gives
// neither a lasting view of the owner nor permission to enumerate it.
public sealed record ReadQuery(Ty Expression, Key Key, Ty Expected) : Query<Answer>(Expression);
// The receiver stays shared. Ownership describes the incoming value.
public sealed record WriteQuery(Ty Expression, Key Key, Ty Value, Ownership Ownership = Ownership.Shared) : Query<Answer>(Expression);
// The outer object is new. Nested references still belong to the inputs.
public sealed record InitializationQuery(Ty Expression, Ty Destination) : Query<Answer>(Expression);
public sealed record AssignmentQuery(Ty Expression, Ty Target, Ownership Ownership = Ownership.Shared) : Query<Answer>(Expression);

public sealed record ReadSummary(Ty Present, bool MayBeMissing);
public enum Pending { Arguments, Budget, Unsupported }
public readonly record struct Work(long Nodes, long Fits, long Fields, long Combinations, long Comparisons)
{
    public long Total => Nodes + Fits + Fields + Combinations + Comparisons;
}

public abstract record Evaluation<T>(Query<T> Question, Work Work);
public sealed record Resolved<T> : Evaluation<T>
{
    private readonly T value;
    internal Resolved(Query<T> question, Work work, T value, Answer evidence)
        : base(question, work) => (this.value, Evidence) = (value, evidence);
    public Answer Evidence { get; }
    public T Value => Evidence.Status == Status.Refused && value is not Answer
        ? throw new InvalidOperationException(Evidence.Error!.ToString()) : value;
}
public sealed record Deferred<T>(Query<T> Question, Work Work, Pending Reason, string Detail)
    : Evaluation<T>(Question, Work)
{
    public Evaluation<T> Retry(long allowance) => new Evaluator(allowance).Evaluate(Question);
}

// Nothing was decided. The evaluator turns this into a deferred answer.
public sealed class Pause(Pending reason, string message) : Exception(message)
{
    public Pending Reason => reason;
}

// A request owns its counter. Work never leaks between queries or changes their semantics.
internal sealed class Meter(long allowance)
{
    private long left = allowance, nodes, fits, fields, combinations, comparisons;
    public Work Used => new(nodes, fits, fields, combinations, comparisons);
    private void Spend(ref long bucket, [System.Runtime.CompilerServices.CallerMemberName] string operation = "")
    {
        if (left == 0) throw new Pause(Pending.Budget, $"Work limit reached before {operation}.");
        left--;
        bucket++;
    }
    public void Node() => Spend(ref nodes);
    public void Fit() => Spend(ref fits);
    public void Field() => Spend(ref fields);
    public void Combine() => Spend(ref combinations);
    public void Compare() => Spend(ref comparisons);
}

public static class Symbolic
{
    public static Formula Copy(Ty source) => new(Op.Rest, source);
    public static Formula Join(Ty left, Ty right) => new(Op.Join, left, right);
    public static Formula Remove(Ty source, params Key[] keys) => new(Op.Rest, source, null, keys);
    public static Formula Omit(Ty source, params Key[] keys) => new(Op.Omit, source, null, keys);
    public static Formula Keep(Ty source, params Key[] keys) => new(Op.Keep, source, null, keys);
    public static Formula Map(Ty source, Ty template) => new(Op.Map, source, template);
    public static Formula Meet(Ty left, Ty right) => new(Op.Meet, left, right);
    public static Formula Common(Ty source) => new(Op.Common, source);
    public static Formula Mark(Ty source, Op modifier) => modifier is Op.Optional or Op.Required or Op.Readonly or Op.Writable
        ? new(modifier, source) : throw new ArgumentException("Expected a modifier.", nameof(modifier));
    public static Formula Optional(Ty source) => Mark(source, Op.Optional);
    public static Formula Required(Ty source) => Mark(source, Op.Required);
    public static Formula Readonly(Ty source) => Mark(source, Op.Readonly);
    public static Formula Writable(Ty source) => Mark(source, Op.Writable);
    public static Ty Bind(Ty expression, IReadOnlyDictionary<string, Ty> types,
        IReadOnlyDictionary<string, Key>? keys = null) => Algebra.Bind(expression, types, keys, false);
}
