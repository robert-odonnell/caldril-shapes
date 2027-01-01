namespace Caldril.Shapes.Tests;

internal static partial class Tests
{
    static readonly string[] Names = [
        "Truth. The result of an operation on real values fits the shape the algebra gave",
        "Early or late. Filling in `T` and then working a formula out equals working it out and then filling in `T`",
        "Visibility. Two objects made in the same order, that agree on the members a view names, enumerate the same through it",
        "Stability. Assignment, naming, optimisation and a better checker leave every view as it is",
        "Each. An Each operation on `A \\| B` equals the operation on `A` or on `B`",
        "Visible is a set. The order of the arms, and repeating one, change nothing",
        "Joining is grouped any way: `(a, b), c` equals `a, (b, c)`. Joining with `{}` changes no members",
        "Keeping names twice, or removing them twice, equals doing it once",
        "A copy that keeps `K` and a copy that removes `K`, joined again, give every visible member back",
        "Meet does not depend on the order, for data members",
        "Copying twice through one view equals copying once, for plain data",
        "Listing an object and listing its copy give the same names in the same order",
        "The order of a copy depends only on its operands’ views, unless several arms fit",
        "Adding an arm to a union never hides a member",
        "A test that rules out an arm changes nothing that is shown; only a test that names something shows more, or less",
        "One operation reads each member at most once, however many arms name it",
        "Inlining, constant propagation and specialisation keep the view of every enumeration",
        "What a variable shows does not depend on the type of the expression assigned to it",
        "After `const w = u`, `w` shows what `u` shows; an inferred type argument does the same",
        "`JSON.stringify(x)` equals `JSON.stringify(Json.project(x))`, wherever the projection is allowed",
        "Objects that agree on what their views show, at every level, have equal projections"
    ];
}
