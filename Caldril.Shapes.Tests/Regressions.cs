using static Caldril.Shapes.Algebra;
using static Caldril.Shapes.Runtime;
using Caldril.Shapes.Model;
namespace Caldril.Shapes.Tests;

internal static partial class Tests
{
    static void Regressions()
    {
        var x = new View([new("x", Ty.Number)], Tail.Exact);
        var one = new Obj().Put("x", 1);
        var two = new Obj().Put("x", 2);
        var text = new View([new("x", Ty.String)], Tail.Exact);
        var xy = new View([new("x", Ty.Number), new("y", Ty.Number)]);
        var yx = new View(xy.Ordered.Reverse());
        var reversed = new Obj().Put("y", 2).Put("x", 1);
        var named = new View(x.Ordered);
        var dict = new View([], Tail.Dictionary(Ty.Number));
        var k = new Key("x");
        // The ten false identities in paper order.
        Example(() => Assert(!Equal(Runtime.Join(new(x, one), new(x, two)).Get(), Runtime.Join(new(x, two), new(x, one)).Get())));
        Example(() => Assert(Meet(x, text) == Ty.Never && Fits(Algebra.Join(x, text), new Obj().Put("x", "a"))));
        Example(() =>
        {
            var method = new View([new("x", Ty.Number, false, true), new("f", Ty.Function, Kind: MemberKind.Method)]);
            var duplicate = (View)Algebra.Join(method, method);
            Assert(duplicate.Tail == Tail.Exact && duplicate.Ordered is [{ Readonly: false }] && !Structural(method, duplicate));
        });
        Example(() =>
        {
            var rebuild = Runtime.Join(new(Keep(xy, "y"), reversed), new(Remove(xy, true, "y"), Copy(xy, reversed, "y").Get())).Get();
            Assert(!Equal(rebuild, Copy(xy, reversed).Get()) && Equal(rebuild, Copy(xy, reversed).Get(), false));
        });
        Example(() =>
        {
            var optional = Mark(x, Op.Optional);
            Assert(Fits(optional, new Obj()) && !Fits(Mark(Mark(optional, Op.Optional), Op.Required), new Obj()));
        });
        Example(() =>
        {
            var u = Ty.Or(named, new View([new("y", Ty.String)]));
            Assert(!Structural(Remove(Common(u), false, "tag"), Each(u, t => Remove(t, false, "tag"))));
            Assert(CanEnumerate(Common(u)).Status == Status.Refused);
        });
        Example(() => Assert(Safety.Subset(xy, named) && Copy(Ty.Or(named, xy), reversed).Get().Has("y")
            && !Copy(named, reversed).Get().Has("y")));
        Example(() => Assert(Structural(xy, yx) && !Equal(Copy(xy, reversed).Get(), Copy(yx, reversed).Get())));
        Example(() =>
        {
            var omitted = Remove(dict, false, k);
            Assert(Fits(omitted, one) && !Fits(Remove(dict, true, k), one));
            Assert(!Copy(omitted, one).Get().Has(k));
        });
        Example(() => Assert(Safety.Assign(new View([new("inner", named)], Tail.Exact), Ty.Json).Status == Status.Refused));

        Example(() =>
        {
            var narrow = new View([new("x", Ty.Lit(1)), new("y", Ty.Number)]);
            Assert(Safety.Subset(narrow, xy));
            Assert(!Equal(Copy(Ty.Or(xy, narrow), reversed).Get(), Copy(xy, reversed).Get()));
            Assert(Equal(Copy(Ty.Or(xy, xy), reversed).Get(), Copy(xy, reversed).Get()));
        });
        Example(() =>
        {
            var u = Ty.Or(named, Mark(xy, Op.Optional));
            var o = new Obj().Put("x", 1).Put("y", "s");
            var once = Copy(u, o).Get();
            Assert(!Fits(Mark(xy, Op.Optional), o) && Fits(Mark(xy, Op.Optional), once) && Equal(once, Copy(u, once).Get()));
        });
        Example(() =>
        {
            var optional = new View([new("x", Ty.Or(Ty.Number, Ty.Undefined), true), new("y", Ty.Number)]);
            var missing = new Obj().Put("y", 2);
            var joined = Runtime.Join(new(optional, missing), new(x, one)).Get();
            Assert(joined.Keys.SequenceEqual(xy.Keys));
            Assert(Equals(Runtime.Join(new(x, one), new(optional, missing)).Get()[k].Data, 1));
            missing.Put("x", Special.Undefined);
            Assert(Runtime.Join(new(x, one), new(optional, missing)).Get()[k].Data is Special.Undefined);
            Assert(Safety.Assign(Algebra.Join(x, optional), Mark(named, Op.Readonly), fresh: true).Status == Status.Check);
        });
        Example(() =>
        {
            var symbol = new Key("x", KeyKind.Symbol);
            var v = new View([new(symbol, Ty.Number), new("x", Ty.Number)]);
            var o = new Obj().Put("x", 1).Put(symbol, 2);
            Assert(Copy(v, o).Get().Keys.SequenceEqual(v.Keys) && JsonProjection.Stringify(v, o).Get() == "{\"x\":1}");
        });
        Example(() =>
        {
            int calls = 0;
            var o = new Obj().Getter("x", Ty.Number, () => ++calls);
            Assert(Enumerate(named, o).Get().Keys.Single() == k && calls == 0);
            Assert(!Fits(text, o) && calls == 0);
            Assert(!Copy(named, o, k).Get().Has(k) && calls == 0);
            Assert(Copy(Ty.Or(named, x), o).Get().Has(k) && calls == 1);
        });
        Example(() =>
        {
            Assert(Copy(Empty, new()).Get().Keys.Count() == 0);
            foreach (var t in new Ty[] { Ty.Unknown, Ty.Object, new View([]) })
                Assert(Copy(t, new()).Error?.Reason == Reason.Visibility);
            Assert(Copy(Ty.Or(named, Ty.Null, Ty.Undefined), one).Get().Has(k));
        });
        Example(() =>
        {
            var o = new Obj().Put("x", 1).Put("y", 2);
            var rest = Copy(dict, o, k).Get();
            var restored = Runtime.Join(new(Keep(dict, k), o), new(Remove(dict, true, k), rest)).Get();
            Assert(Equal(o, restored, false));
            Assert(CanEnumerate(Keep(dict)).Status == Status.Refused);
            Assert(CanEnumerate(Keep(named, "unknown")).Status == Status.Refused);
        });
        Example(() =>
        {
            var omitted = Remove(dict, false, "x");
            var both = (View)Meet(omitted, new View(text.Ordered));
            Assert(Fits(both, new Obj().Put("x", "s").Put("y", 2)) && !Fits(both, new Obj().Put("x", "s").Put("y", "s")));
            Assert(Structural(Algebra.Join(Algebra.Join(dict, text), x), Algebra.Join(dict, Algebra.Join(text, x))));
            Assert(Safety.Dictionary(omitted, Ty.Number).Status == Status.Refused);
            Assert(Safety.Dictionary(Remove(omitted, true), Ty.Number).Status == Status.Proven);
        });
        Example(() =>
        {
            Assert(Safety.Dictionary(named, Ty.Number).Status == Status.Refused);
            Assert(Safety.Dictionary(x, Ty.Number, true).Error?.Reason == Reason.SharedWrite);
            Assert(Safety.Dictionary(Algebra.Join(named, Empty), Ty.Number, true, true).Status == Status.Proven);
            Assert(Safety.Assign(x, new View([new("x", Ty.Unknown)])).Status == Status.Refused);
            Assert(Safety.Assign(x, new View([new("x", Ty.Unknown, false, true)])).Status == Status.Proven);
        });
        Example(() =>
        {
            var row = new View([new("a", Ty.String)], Tail.Of(new("T")));
            var env = new Dictionary<string, Ty> { { "T", dict } };
            var mapped = Substitute(Map(new Variable("T"), new Sequence(new Variable("$"))), env);
            Assert(((View)mapped).Tail.Value is Sequence { Item: var item } && item == Ty.Number);
            Assert(Substitute(row, new Dictionary<string, Ty> { { "T", x } }) is View { Ordered.Length: 2 });
            Assert(Substitute(Remove(new Variable("T"), false, new Key("K", KeyKind.Variable)), env) is Formula);
            Assert(Safety.Assign(Ty.Unknown, Substitute(new Variable("T"), env)).Status == Status.Refused);
        });
        Challenges();
        FlowExamples();
        JsonExamples();
    }
}
