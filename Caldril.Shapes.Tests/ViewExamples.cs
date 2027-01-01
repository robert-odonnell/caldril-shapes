using static Caldril.Shapes.Flow;
using static Caldril.Shapes.JsonProjection;
namespace Caldril.Shapes.Tests;

internal static partial class Tests
{
    static void FlowExamples()
    {
        var a = new View([new("kind", Ty.Lit("a")), new("a", Ty.Number)], className: "A");
        var b = new View([new("kind", Ty.Lit("b")), new("b", Ty.String)], className: "B");
        var union = Ty.Or(a, b);
        var input = Binding.Annotate(union);
        var tag = new Tag("kind", Ty.Lit("a"));
        var branch = Split(input, tag);
        Example(() =>
        {
            Assert(branch.Yes.View == a && branch.No.View == b);
            Assert(branch.Yes.Invalidate("kind").View == union && branch.Yes.Invalidate("a").View == a);
            Assert(branch.Yes.Capture(true).View == union && branch.Yes.Capture(false).View == a);
            Assert(branch.Yes.Assign(Binding.Annotate(b)).View == union);
            Assert(Default(input, "kind", Ty.Lit("a")).View == b);
        });
        Example(() =>
        {
            var nullable = Binding.Annotate(Ty.Or(union, Ty.Null, Ty.Undefined));
            var guard = new Or(new EqualAbsent(), new Not(tag));
            Assert(Split(nullable, guard).No.View == a);
            Assert(Split(nullable, new And(new Not(new EqualAbsent()), tag)).Yes.View == a);
            Assert(Algebra.Observational(Binding.Merge(branch.Yes, branch.No).View, union));
            Assert(Split(nullable, new EqualAbsent(false, true)).Yes.View == Ty.Undefined);
            Assert(Split(input, new Fact(a)).Yes.View == union);
        });
        Example(() =>
        {
            var test = Split(Binding.Annotate(Ty.Or(a, Ty.String)), new TypeOf(Kind.String));
            Assert(test.Yes.View == Ty.String && test.No.View == a);
            Assert(Split(input, new Instance(a)).No.View == b);
            Assert(input.Argument(a) == a && input.Satisfies(Ty.Unknown).Status == Status.Proven && input.View == union);
        });
        Example(() =>
        {
            var presence = Split(input, new Has("b"));
            Assert(presence.Yes.View.Arms.Contains(a) && presence.No.View == a);
            var unknown = Split(Binding.Annotate(a), new Has("b"));
            Assert(((View)unknown.Yes.View).Facts.Named("b")?.Type == Ty.Unknown);
            var stale = new Obj().Put("kind", "b").Put("a", 1);
            Assert(Runtime.Copy(branch.Yes.View, stale).Error?.Path == "$.kind");
        });
        Example(() =>
        {
            var unknown = Binding.Annotate(Ty.Unknown);
            var json = Binding.Annotate(Ty.Json);
            Assert(Split(unknown, new Claim(a)).Validations.Single().Error?.Reason == Reason.Silent);
            var seen = Algebra.Mark(a, Op.Readonly);
            Assert(Split(unknown, new Claim(seen)).Validations.Single().Error?.Reason == Reason.Transient);
            var guarded = new Or(new EqualAbsent(), new Claim(seen));
            Assert(Evaluate(json, guarded, null, [true]).Error == null);
            Assert(Evaluate(json, guarded, new Obj(), [false, true]).Error?.Path == "$.kind");
            Assert(Evaluate(json, guarded, new Obj(), [false, false]).Error == null);
            var claim = Split(json, new Claim(seen));
            Assert(claim.No == json && claim.Yes.View == seen);
            var check = claim.Validations.Single();
            Assert(check.Status == Status.Check && check.Test!.Run(new Obj().Put("kind", "a"))?.Path == "$.a");
            Assert(Split(json, new Claim(seen, true)).No.View == Ty.Never);
            foreach (var t in new Ty[] { Ty.Json, new View([], Tail.Dictionary(Ty.Unknown)), new View([new("x", Ty.Json)]) })
                Assert(Split(unknown, new Claim(t)).Yes.View == Ty.Never);
        });
    }

    static void JsonExamples()
    {
        var inner = new View([new("x", Ty.Number)]);
        var outer = new View([new("a", inner), new("b", inner)], Tail.Exact);
        var data = new Obj().Put("x", 3).Put("private", "hidden");
        var root = new Obj().Put("a", data).Put("b", data);
        Example(() =>
        {
            var projected = (Obj)Project(outer, root).Get()!;
            Assert(projected["a"].Data != projected["b"].Data);
            Assert(Stringify(outer, root).Get() == "{\"a\":{\"x\":3},\"b\":{\"x\":3}}");
            Assert(Stringify(Ty.Json, projected).Get() == Stringify(outer, root).Get());
            Assert(Safety.Assign(outer, Ty.Json, Ownership.Whole).Error is { Path: "$.a", Reason: Reason.Visibility });
            Assert(Safety.Assign(outer, Ty.Json).Error?.Reason == Reason.SharedWrite);
        });
        Example(() =>
        {
            var loop = new Obj();
            loop.Put("self", loop);
            Assert(Project(Ty.Json, loop).Error is { Reason: Reason.Cycle, Path: "$.self" });
            var list = new object?[1];
            list[0] = list;
            Assert(Project(Ty.Json, list).Error?.Reason == Reason.Cycle);
            data.Put("loop", data);
            Assert(Stringify(inner, data).Get() == "{\"x\":3}");
        });
        Example(() =>
        {
            var list = new object?[] { data, null };
            Assert(Stringify(new Sequence(Ty.Or(inner, Ty.Null)), list).Get() == "[{\"x\":3},null]");
            Assert(CanProject(new View([], Tail.Dictionary(Ty.Unknown))).Status == Status.Refused);
            Assert(CanProject(new View([new("x", Ty.Function)])).Error?.Reason == Reason.NoJson);
            Assert(CanProject(new View([new("x", Ty.Unknown)])).Error?.Path == "$.x");
        });
        Example(() =>
        {
            var other = new View([new("private", Ty.String)]);
            var either = Ty.Or(new View([new("a", inner)]), new View([new("a", other)]));
            Assert(Stringify(either, root).Get() == "{\"a\":{\"x\":3,\"private\":\"hidden\"}}");
        });
    }
}
