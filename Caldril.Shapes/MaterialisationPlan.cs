namespace Caldril.Shapes;

// A leaf consumes one input. A view operation changes the interpretation of
// that input or intermediate result. Only Rest and Join allocate intermediates.
public sealed class MaterialisationPlan
{
    private sealed record Step(Ty? View, Step? Left = null, Step? Right = null, Key[]? Excluded = null);
    private readonly Step root;
    private MaterialisationPlan(Step root, int count) => (this.root, OperandCount) = (root, count);
    public int OperandCount { get; }
    // A single copy can be specialised by a storage provider without erasing
    // an exclusion, a second materialisation or an operand boundary.
    public Ty? SingleCopyView => root is { Left.Left: null, Right: null, Excluded.Length: 0 }
        ? root.Left.View : null;

    internal static MaterialisationPlan Build(Ty expression, Meter meter)
    {
        int count = 0;
        Step Visit(Ty t, bool needView)
        {
            meter.Node();
            Ty? view = needView ? Algebra.Describe(t, meter) : null;
            if (t is Formula f)
            {
                if (f.Operation == Op.Join)
                    return new(view, Visit(f.Left, true), Visit(f.Right!, true));
                if (f.Operation == Op.Rest)
                    return new(view, Visit(f.Left, true), Excluded: [.. f.Keys]);
                // Meet's right operand is a constraint and Map's is a template.
                return Visit(f.Left, false) with { View = view };
            }
            count++;
            return new(view);
        }
        bool copy = expression is not Formula { Operation: Op.Rest or Op.Join };
        var result = Visit(expression, copy);
        return new(copy ? new(null, result, Excluded: []) : result, count);
    }

    public Outcome<Obj> Execute(params Obj[] operands)
    {
        if (operands.Length != OperandCount)
            throw new ArgumentException($"Expected {OperandCount} operands.", nameof(operands));
        int index = 0;
        Outcome<Obj> Run(Step step)
        {
            if (step.Left == null) return new(operands[index++]);
            var left = Run(step.Left);
            if (left.Error != null) return left;
            if (step.Right == null) return Runtime.Copy(step.Left.View!, left.Get(), step.Excluded!);
            // Observe the left operand before entering the right subtree.
            var builder = new Runtime.Builder();
            if (builder.Add(new(step.Left.View!, left.Get()), []) is Issue first) return new(null, first);
            var right = Run(step.Right);
            if (right.Error != null) return right;
            if (builder.Add(new(step.Right.View!, right.Get()), []) is Issue second) return new(null, second);
            return new(builder.Finish());
        }
        return Run(root);
    }
}
