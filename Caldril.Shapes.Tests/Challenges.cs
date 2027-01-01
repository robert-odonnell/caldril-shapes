using static Caldril.Shapes.Algebra;
namespace Caldril.Shapes.Tests;

internal static partial class Tests
{
    static void Challenges()
    {
        var x = new View([new("x", Ty.Number)]);
        var y = new View([new("y", Ty.Number)]);
        var xy = new Obj().Put("x", 1).Put("y", 2);
        var yx = new Obj().Put("y", 2).Put("x", 1);
        var dict = new View([], Tail.Dictionary(Ty.Number));

        Example(() =>
        {
            var union = Ty.Or(x, y);
            Assert(Safety.Assign(union, Ty.Or(y, x)).Status == Status.Proven);
            var variable = new Key("K", KeyKind.Variable);
            var row = new View(x.Ordered, Tail.Open, new Dictionary<Key, Exclusion> { { variable, Exclusion.Unstated } });
            var resolved = (View)Substitute(row, new Dictionary<string, Ty>(), new Dictionary<string, Key> { { "K", "x" } });
            Assert(resolved.Facts.Named("x") == null && !resolved.Facts.Absent("x"));
        });
        Example(() =>
        {
            View NestedFlag(Ty type) => new([new("inner", new View([new("flag", type, Readonly: true)]), Readonly: true)]);
            var target = Ty.Or(NestedFlag(Ty.Lit(true)), NestedFlag(Ty.Lit(false)));
            // Another holder could change the flag, and with it the arm. Nobody can if all of it is new.
            Assert(Safety.Assign(NestedFlag(Ty.Boolean), target, Ownership.Whole).Status == Status.Proven);
            Assert(Safety.Assign(NestedFlag(Ty.Boolean), target, Ownership.Outer).Error?.Reason == Reason.Transient);
            Assert(Safety.Assign(NestedFlag(Ty.Boolean), target).Error?.Reason == Reason.Transient);
            var mixed = new object?[] { true, false };
            var alternatives = Ty.Or(new Sequence(Ty.Lit(true), true), new Sequence(Ty.Lit(false), true));
            Assert(Safety.Assign(new Sequence(Ty.Boolean, true), alternatives, fresh: true).Test!.Run(mixed) != null);
        });
        Example(() =>
        {
            var declared = new View([new("x", Ty.Number), new("y", Ty.Number)]);
            var closed = new View(declared.Ordered, Tail.Exact);
            var source = Ty.Or(declared, closed);
            var result = Remove(source, true);
            var copied = Runtime.Copy(source, yx).Get();
            Assert(Structural(result, closed) && !Observational(result, closed));
            Assert(Runtime.Keys(result, copied).Get().SequenceEqual(yx.Keys));
            Assert(Runtime.Keys(closed, copied).Get().SequenceEqual(xy.Keys));
            var optional = new View([new("z", Ty.Number, true), .. declared.Ordered]);
            var mixed = Ty.Or(optional, new View(optional.Ordered, Tail.Exact));
            var spread = Runtime.Join(new(Remove(mixed, true), Runtime.Copy(mixed, yx).Get()),
                new(new View([new("z", Ty.Number)]), new Obj().Put("z", 3))).Get();
            Assert(spread.Keys.SequenceEqual(new Key[] { "z", "y", "x" }));
        });
        // Law 3: z is never emitted, but its absence decides whether y is shown.
        Example(() =>
        {
            var conditional = new View(y.Ordered, Tail.Open, new Dictionary<Key, Exclusion> { { "z", Exclusion.Absent } });
            var u = Ty.Or(x, conditional);
            var extra = new Obj().Put("x", 1).Put("y", 2).Put("z", 0);
            Assert(Runtime.Copy(u, xy).Get().Has("y") && !Runtime.Copy(u, extra).Get().Has("y"));
        });
        // Law 7: a dictionary intermediate forgets an unoccupied position.
        Example(() =>
        {
            var a = new View([new("x", Ty.Number, true), new("y", Ty.Number)]);
            var first = new Obj().Put("y", 2);
            var third = new Obj().Put("x", 1);
            var ab = Runtime.Join(new(a, first), new(dict, new())).Get();
            var bc = Runtime.Join(new(dict, new()), new(x, third)).Get();
            var left = Runtime.Join(new(Join(a, dict), ab), new(x, third)).Get();
            var right = Runtime.Join(new(a, first), new(Join(dict, x), bc)).Get();
            var leftView = Join(Join(a, dict), x);
            var rightView = Join(a, Join(dict, x));
            var flat = Runtime.Join(new(a, first), new(dict, new()), new(x, third)).Get();

            // Eliminating the left intermediate by flattening would change both observers.
            Assert(Structural(leftView, rightView));
            Assert(Equal(left, right, false) && Equal(right, flat));
            Assert(Runtime.Keys(leftView, left).Get().SequenceEqual(new Key[] { "y", "x" }));
            Assert(Runtime.Keys(rightView, right).Get().SequenceEqual(new Key[] { "x", "y" }));
            Assert(JsonProjection.Stringify(leftView, left).Get() == """{"y":2,"x":1}""");
            Assert(JsonProjection.Stringify(rightView, right).Get() == """{"x":1,"y":2}""");
        });
        Example(() =>
        {
            var t = Binding.Annotate(Ty.Unknown).Improve(new View(x.Ordered, Tail.Exact));
            // Knowing the object better gives back no right to write it, and unknown gives none.
            Assert(t.AssertAs(x).Error?.Reason == Reason.Silent);
            Assert(t.AssertAs(Mark(x, Op.Readonly)).Error?.Reason == Reason.Transient);
            Assert(t.AssertAs(dict).Status == Status.Refused && t.AssertAs(Ty.Json).Status == Status.Refused);
            Assert(Safety.Assign(Ty.Json, new Sequence(Ty.Json, true)).Status == Status.Check);
            Assert(Safety.Assign(Ty.Json, new Sequence(Ty.Json)).Error?.Reason == Reason.Silent);
        });
        Example(() =>
        {
            foreach (var (type, status) in new (Ty, Status)[]{
                (Ty.Lit(2),Status.Proven),(Ty.Or(Ty.String,Ty.Number),Status.Check),(Ty.String,Status.Refused)})
            {
                var later = new View([new("x", type)]);
                var answer = Safety.Assign(Join(x, later), Meet(x, later), fresh: true);
                Assert(answer.Status == status);
            }
        });
        // Law 9: selecting types before fitting can enable a previously impossible arm.
        Example(() =>
        {
            var u = Ty.Or(x, new View([new("y", Ty.Number), new("z", Ty.Number)]));
            Assert(!Runtime.Copy(u, xy).Get().Has("y"));
            Assert(Runtime.Copy(Keep(u, "x", "y"), xy).Get().Has("y"));
            Assert(!Runtime.KeepVisible(u, xy, "x", "y").Get().Has("y"));
        });
        // Law 13: even one dictionary has insertion order.
        Example(() => Assert(!Equal(Runtime.Copy(dict, xy).Get(), Runtime.Copy(dict, yx).Get())));
        // Dropping an arm can change a nested projection even when outer names coincide.
        Example(() =>
        {
            var a = new View([new("inner", x)]);
            var b = new View([new("inner", new View([.. x.Ordered, .. y.Ordered]))]);
            var value = new Obj().Put("inner", xy);
            Assert(Safety.Subset(b, a));
            Assert(JsonProjection.Stringify(Ty.Or(a, b), value).Get() != JsonProjection.Stringify(a, value).Get());
        });
        Example(() =>
        {
            var plan = Prepare(Op.Join, x, y);
            Assert(plan.Status == Status.Check && plan.Validate(xy, xy) == null);
            Assert(plan.Validate(xy, new Obj())?.Path == "$[1].y");
            Assert(Prepare(Op.Rest, new View([])).Error?.Reason == Reason.Visibility);
            Assert(Prepare(Op.Rest, new Variable("T")).Result is Formula);
            Assert(Prepare(Op.Readonly, x).Status == Status.Proven);
        });
        Example(() =>
        {
            var unknown = Binding.Annotate(Ty.Unknown);
            Assert(unknown.AssertAs(Ty.Json).Status == Status.Refused);
            // Someone else may hold what is behind unknown. Nobody else can change a JSON value.
            var seen = Mark(x, Op.Readonly);
            Assert(Flow.ValidateClaim(unknown, new Claim(x), true, xy).Error?.Reason == Reason.Silent);
            Assert(Flow.ValidateClaim(unknown, new Claim(seen), true, xy).Error?.Reason == Reason.Transient);
            var input = Binding.Annotate(Ty.Json);
            Assert(Flow.ValidateClaim(input, new Claim(seen), true, new Obj()).Error?.Path == "$.x");
            Assert(Flow.ValidateClaim(input, new Claim(seen), false, xy).Get() == input);
            Assert(Binding.Annotate(seen).CheckedAssignment(input, xy).Get().View == seen);
            Assert(Binding.Annotate(seen).CheckedAssignment(input, new Obj()).Error?.Reason == Reason.Missing);
            Assert(Flow.ValidateClaim(Binding.Annotate(x), new Claim(x), true, new Obj()).Error?.Reason == Reason.Missing);
        });
        Example(() =>
        {
            var omitted = Remove(dict, false, "x");
            var present = Flow.Split(Binding.Annotate(omitted), new Has("x")).Yes;
            Assert(((View)present.View).Facts.Named("x")?.Type == Ty.Unknown);
            // The test shows that x is there now. It may go, and it may be of any type.
            Assert(((View)present.View).Facts.Named("x")!.Optional);
            Assert(Safety.Dictionary(present.View, Ty.Number).Error?.Reason == Reason.Transient);
            Assert(Safety.Dictionary(present.View, Ty.Number, fresh: true).Status == Status.Check);
        });
        Example(() =>
        {
            int calls = 0;
            var data = new Obj().Getter("x", Ty.Number, () => ++calls);
            var outer = new View([new("a", x), new("b", x)]);
            var root = new Obj().Put("a", data).Put("b", data);
            Assert(Runtime.Keys(x, data).Get().Length == 1 && calls == 0);
            Assert(JsonProjection.Stringify(outer, root).Get() == "{\"a\":{\"x\":1},\"b\":{\"x\":1}}" && calls == 1);
            Assert(Runtime.Values(x, data).Get().Single() is 2 && Runtime.Entries(x, data).Get().Single().Value is 3);
        });
    }
}
