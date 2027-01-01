namespace Caldril.Shapes;

// Single-owner FIFO. Ty uses reference identity. Only value-independent results
// are retained. No entry depends on an Obj, getter, or a caller's argument map.
public sealed class QuerySession
{
    private readonly Evaluator evaluator;
    private readonly Dictionary<object, object> entries = [];
    private readonly Queue<object> order = [];
    public int Capacity { get; }
    public int Count => entries.Count;
    public long Hits { get; private set; }

    public QuerySession(int capacity, long allowance = long.MaxValue)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(capacity);
        Capacity = capacity;
        evaluator = new(allowance);
    }

    public void Clear()
    {
        entries.Clear();
        order.Clear();
        Hits = 0;
    }

    private T Remember<T>(object key, T value) where T : class
    {
        if (entries.Count == Capacity) entries.Remove(order.Dequeue());
        order.Enqueue(key);
        entries.Add(key, value);
        return value;
    }

    public Evaluation<T> Evaluate<T>(Query<T> question)
    {
        if (Capacity == 0 || question is not (MemberQuery or PreparationQuery) || question.Expression.Recursive)
            return evaluator.Evaluate(question);
        if (entries.TryGetValue(question, out var cached))
        {
            Hits++;
            return (Resolved<T>)cached;
        }
        var result = evaluator.Evaluate(question);
        return result is Resolved<T> { Evidence.Status: Status.Proven } ? Remember(question, result) : result;
    }

    // Single-parameter substitution with identity reuse of the resulting tree.
    public Ty Bind(Ty template, string parameter, Ty argument)
    {
        bool share = Capacity > 0 && !template.Recursive && !argument.Recursive;
        var key = (template, parameter, argument);
        if (share && entries.TryGetValue(key, out var cached))
        {
            Hits++;
            return (Ty)cached;
        }
        var result = Symbolic.Bind(template, new Dictionary<string, Ty> { [parameter] = argument });
        return share ? Remember(key, result) : result;
    }
}
