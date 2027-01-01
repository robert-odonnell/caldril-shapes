using System.Collections.Immutable;
namespace Caldril.Shapes;

// A plan checks its operands, whereas an assignment checks one value against the target.
public sealed record Plan(Status Status, Ty Result, string Rule, ImmutableArray<Test> Tests, Issue? Error)
{
    public Issue? Validate(params object?[] values)
    {
        if (Error != null) return Error;
        if (Tests.Length != values.Length) throw new ArgumentException("Expected one value per test.");
        for (int i = 0; i < Tests.Length; i++)
            if (Tests[i].Run(values[i]) is Issue e) return e with { Path = $"$[{i}]" + e.Path[1..] };
        return null;
    }
}
public static partial class Algebra
{
    public static Plan Prepare(Op operation, Ty left, Ty? right = null, params Key[] keys)
    {
        var formula = new Formula(operation, left, right, keys);
        if (operation is Op.Join or Op.Meet or Op.Map && right == null)
            throw new ArgumentException("A binary operator needs a right operand.");
        ImmutableArray<Test>.Builder tests = ImmutableArray.CreateBuilder<Test>();
        if (operation is Op.Join or Op.Rest)
        {
            foreach (Ty operand in operation == Op.Join ? new[] { left, right! } : new[] { left })
            {
                var decision = Runtime.CanEnumerate(operand);
                if (decision.Error is Issue e) return new(Status.Refused, e.Reason == Reason.Unresolved ? formula : Ty.Never,
                    decision.Rule, [], e);
                tests.Add(decision.Test!);
            }
        }
        var result = Apply(operation, left, right, keys);
        if (Unresolved(result))
            return new(Status.Refused, result, "Substitute the remaining arguments.", [],
                new(Reason.Unresolved, "$", result, formula, "Substitute the remaining arguments."));
        return tests.Count == 0
            ? new(Status.Proven, result, $"Applied {operation} to known descriptions.", [], null)
            : new(Status.Check, result, "Validate operand arms before reading.", tests.ToImmutable(), null);
    }
}
