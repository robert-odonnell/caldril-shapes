namespace Caldril.Shapes.Tests;

internal static partial class Tests
{
    static void Smoke()
    {
        var xy = new View([new("x", Ty.Number), new("y", Ty.String)]);
        var yx = new View(xy.Ordered.Reverse());
        Assert(Algebra.Structural(xy, yx) && !Algebra.Observational(xy, yx));
        Assert(Safety.Assign(xy, new View([], Tail.Dictionary(Ty.Unknown))).Status == Status.Refused);
    }
}
