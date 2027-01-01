using static Caldril.Shapes.Flow;
using static Caldril.Shapes.Algebra;
using Caldril.Shapes.Model;
namespace Caldril.Shapes.Tests;

internal static partial class Tests
{
    static View Seen(params (string Name, Ty Type)[] members) => new(members.Select(m => new Member(m.Name, m.Type, false, true)));
    static View Written(params (string Name, Ty Type)[] members) => new(members.Select(m => new Member(m.Name, m.Type)));

    static void GetterTargets()
    {
        law = 44;
        var evaluator = new Evaluator();
        int cases = 0;
        void Check(Ty source, Ty target, Ownership own, Reason? reason = null, string? path = null)
        {
            var direct = Safety.Assign(source, target, own);
            var symbolic = Done(evaluator.Assignable(source, target, own)).Value;
            foreach (var result in new[] { direct, symbolic })
                Assert(result.Status == (reason == null ? Status.Proven : Status.Refused) &&
                    result.Error?.Reason == reason && (path == null || result.Error?.Path == path),
                    $"{own} {source} -> {target}: {result}");
            cases++;
        }

        var writable = new View([], Tail.Dictionary(Ty.Number, writable: true));
        var readable = new View([], Tail.Dictionary(Ty.Number));
        var inner = Seen(("n", Ty.Lit(1)));
        var outer = Written(("n", Ty.Number));
        var nested = new View([], Tail.Dictionary(outer));
        foreach (var kind in new[] { MemberKind.Accessor, MemberKind.ClassAccessor })
        foreach (var own in Enum.GetValues<Ownership>())
        {
            View Source(Ty type, bool setter = false) =>
                new([new("x", type, Readonly: !setter, Kind: kind)], Tail.Exact);
            var getter = Source(Ty.Number);
            Check(getter, writable, own, Reason.SharedWrite, own == Ownership.Shared ? "$" : "$.x");
            Check(getter, Written(("x", Ty.Number)), own, Reason.SharedWrite, "$.x");
            Check(getter, readable, own);
            Check(getter, Seen(("x", Ty.Number)), own);
            Check(Source(Ty.Number, setter: true), writable, own, own == Ownership.Shared ? Reason.SharedWrite : null);

            foreach (bool setter in new[] { false, true })
            {
                Check(Source(inner, setter), nested, own, Reason.SharedWrite, "$.x.n");
                Check(Source(inner, setter), Seen(("x", outer)), own, Reason.SharedWrite, "$.x.n");
                Check(Source(inner, setter), new View([], Tail.Dictionary(inner)), own);
            }
            var stored = new View([new("x", inner)], Tail.Exact);
            Check(stored, nested, own, own == Ownership.Whole ? null : Reason.SharedWrite);
            // An explicit declaration overrides the tail. A concealed key grants no write.
            if (own != Ownership.Shared)
            {
                Check(getter, new View([new("x", Ty.Number, Readonly: true)], writable.Tail), own);
                Check(getter, new View([], writable.Tail, new Dictionary<Key, Exclusion> { ["x"] = Exclusion.Unstated }), own);
            }
            Check(getter, new View([new("x", Ty.Number)], readable.Tail), own, Reason.SharedWrite, "$.x");
            var changing = Source(Ty.Or(Ty.Lit("a"), Ty.Lit("b")));
            Check(changing, Ty.Or(new View([], Tail.Dictionary(Ty.Lit("a"))),
                new View([], Tail.Dictionary(Ty.Lit("b")))), own, Reason.Transient, "$.x");
        }
        Console.WriteLine($"Getter assignment cases={cases}");
        law = 0;
    }

    // What a check finds out must stay true for as long as the new view is used.
    static void LastingChecks()
    {
        var tag = Written(("tag", Ty.Number));
        Assert(Safety.Assign(tag, Seen(("tag", Ty.Lit(1)))).Error is { Reason: Reason.Transient, Path: "$.tag" });
        // Readonly speaks for one name. Another may still write.
        Assert(Safety.Assign(Seen(("tag", Ty.Number)), Seen(("tag", Ty.Lit(1)))).Error?.Reason == Reason.Transient);
        Assert(Safety.Assign(tag, Seen(("tag", Ty.Lit(1))), fresh: true).Status == Status.Check);
        Assert(Safety.Assign(tag, Seen(("tag", Ty.Or(Ty.Number, Ty.String)))).Status == Status.Proven);
        // A primitive is not shared.
        Assert(Safety.Assign(Ty.Or(Ty.Number, Ty.String), Ty.Number).Status == Status.Check);
        Assert(Safety.Assign(Ty.Unknown, Ty.Number).Status == Status.Check);

        // Two names that may write other things into one object are no harm where nobody does.
        View narrow = Written(("name", Ty.String)), wide = Written(("name", Ty.Or(Ty.String, Ty.Undefined)));
        Assert(Safety.Assign(narrow, wide).Error is { Reason: Reason.SharedWrite, Path: "$.name" });
        Assert(Safety.AssignWhere(narrow, wide, Ownership.Shared, (_, _, _) => false).Status == Status.Proven);
        Assert(Safety.AssignWhere(narrow, wide, Ownership.Shared, (from, to, member) => from == narrow && to == wide && member?.Key.Name == "name").Error?.Reason == Reason.SharedWrite);
        Assert(Safety.AssignWhere(Seen(("name", Ty.String)), narrow, Ownership.Shared, (_, _, _) => false).Error?.Reason == Reason.SharedWrite);
        Assert(Safety.AssignWhere(new Sequence(Ty.String), new Sequence(Ty.Or(Ty.String, Ty.Number)), Ownership.Shared, (_, _, _) => false).Status == Status.Proven);

        // A member the source does not state, or may lose.
        var named = Seen(("name", Ty.String));
        View optional = new([.. named.Ordered, new("age", Ty.Number, true, true)]);
        Assert(Safety.Assign(named, optional).Error is { Reason: Reason.Transient, Path: "$.age" });
        Assert(Safety.Assign(optional, Seen(("name", Ty.String), ("age", Ty.Number))).Error is { Reason: Reason.Transient, Path: "$.age" });
        Assert(Safety.Assign(new View(named.Ordered, Tail.Exact), optional).Status == Status.Proven);
        // A dictionary may gain names.
        Assert(Safety.Assign(new View([], Tail.Dictionary(Ty.Number)), new View([new("a", Ty.Number, true, true)], Tail.Exact)).Error?.Reason == Reason.Transient);

        // An object keeps its arm when no object can be in both.
        View circle = Written(("kind", Ty.Lit("circle")), ("r", Ty.Number)), square = Written(("kind", Ty.Lit("square")), ("side", Ty.Number));
        Assert(Safety.Assign(Ty.Or(circle, square), circle).Status == Status.Check);
        Assert(Safety.Assign(Ty.Or(circle, square, Ty.Null), Ty.Or(circle, Ty.Null)).Status == Status.Check);
        View some = Written(("x", Ty.Number)), one = Written(("x", Ty.Lit(1)));
        Assert(Safety.Assign(Ty.Or(some, one), one).Status == Status.Refused);
        Assert(Safety.Assign(Ty.Or(Seen(("x", Ty.Number)), Seen(("x", Ty.Lit(1)))), Seen(("x", Ty.Lit(1)))).Error?.Reason == Reason.Transient);
        // One member that can be either does not make the object one of two arms.
        var either = Ty.Or(Seen(("ok", Ty.Lit(true))), Seen(("ok", Ty.Lit(false))));
        Assert(Safety.Assign(Seen(("ok", Ty.Boolean)), either).Error?.Reason == Reason.Transient);
        Assert(Safety.Assign(Seen(("ok", Ty.Boolean)), either, fresh: true).Status == Status.Proven);

        // A query of one column must give the answer that the arms give.
        Ty mixed = Ty.Or(Seen(("k", Ty.Lit(0)), ("x", Ty.Number)), Seen(("k", Ty.Lit(1)), ("x", Ty.String)));
        Assert(Done(new Evaluator().Assignable(Symbolic.Copy(mixed), Seen(("x", Ty.Number)))).Value.Status == Status.Check);
        Assert(Safety.Assign(Algebra.Remove(mixed, true), Seen(("x", Ty.Number))).Status == Status.Check);

        // Replay the write that the refusal is about.
        var shared = new Obj().Put("tag", 1);
        Assert(Runtime.Fits(Seen(("tag", Ty.Lit(1))), shared));
        shared.Put("tag", 2);
        Assert(!Runtime.Fits(Seen(("tag", Ty.Lit(1))), shared));

        // Unions of contracts, against the model.
        Contract[] rows = [new([new("k", new(0)), new("x", Domain.Numeric)]), new([new("k", new(1)), new("x", Domain.Text)]),
            new([new("x", Domain.Numeric)]), new([new("x", new(1))]), new([new("k", new(0, 1))]), new([new("k", new(0))]),
            new([new("x", Domain.Numeric, true)], true), new([new("k", new(1)), new("x", Domain.Any)])];
        foreach (var a in rows)
            foreach (var b in rows)
                foreach (var c in rows)
                    foreach (var d in rows)
                    {
                        var expected = Search.Classify([a, b], [c, d]);
                        var answer = Safety.Assign(Ty.Or(Translate(a), Translate(b)), Ty.Or(Translate(c), Translate(d)));
                        if (answer.Error?.Reason == Reason.Visibility) continue;
                        exhaustive++;
                        Assert(answer.Status.ToString() == expected.Verdict.ToString(),
                            $"{Ty.Or(Translate(a), Translate(b))} to {Ty.Or(Translate(c), Translate(d))}: {expected} vs {answer.Status} {answer.Error?.Reason}");
                    }
    }

    // A view that says nothing about writing gives no right to write.
    static void SilentSources()
    {
        var point = Written(("x", Ty.Number));
        foreach (var silent in new[] { Ty.Unknown, Ty.Object, Ty.Json })
        {
            Assert(Safety.Assign(silent, point).Error is { Reason: Reason.Silent, Path: "$.x" });
            Assert(Safety.Assign(silent, new Sequence(Ty.Number)).Error?.Reason == Reason.Silent);
            Assert(Safety.Assign(silent, new View([])).Status != Status.Refused || silent != Ty.Json);
        }
        // Not below the first level either, and not where only the outer object is new.
        Assert(Safety.Assign(Written(("p", Ty.Unknown)), Seen(("p", point))).Error is { Reason: Reason.Silent, Path: "$.p.x" });
        Assert(Safety.Assign(Written(("p", Ty.Unknown)), Seen(("p", point)), fresh: true).Error is { Reason: Reason.Silent, Path: "$.p.x" });
        // A value that is no object loses nothing, and there is none where no code runs.
        Assert(Safety.Assign(Ty.Never, point).Status == Status.Proven);
        Assert(Safety.Assign(Ty.Undefined, new View([new("p", point)])).Error?.Reason == Reason.Incompatible);
        // Through unknown and back: neither the wider view nor the same one.
        View narrow = Written(("n", Ty.Or(Ty.Lit(1), Ty.Lit(2))));
        var lost = Binding.Annotate(Ty.Unknown).Assign(Binding.Annotate(narrow));
        Assert(Safety.Assign(narrow, Ty.Unknown).Status == Status.Proven);
        foreach (var back in new[] { Written(("n", Ty.Number)), narrow })
        {
            Assert(lost.AssertAs(back).Error?.Reason == Reason.Silent);
            Assert(Split(lost, new Claim(back)).Yes.View == Ty.Never);
        }
        Assert(Split(Binding.Annotate(Ty.Unknown), new IsArray()).Yes.View is Sequence { Readonly: true, Item: var item } && item == Ty.Unknown);
    }

    // The whole contract that can be used through an instance, from wherever it comes.
    static void ClassContracts()
    {
        View square = new([new("side", Ty.Number), new("area", Ty.Function, false, true, MemberKind.Method),
            new("name", Ty.String, false, true, MemberKind.ClassAccessor)], className: "Square");
        var plain = Written(("side", Ty.Number));
        var literal = new View([new("side", Ty.Number)], Tail.Exact);
        Assert(Safety.Assign(plain, square).Status == Status.Refused);
        Assert(Safety.Assign(literal, square, Ownership.Whole).Error is { Reason: Reason.Missing, Path: "$.area" });
        var without = new View([.. literal.Ordered, new("area", Ty.Function)], Tail.Exact);
        Assert(Safety.Assign(without, square, Ownership.Whole).Error is { Reason: Reason.Missing, Path: "$.name" });
        var whole = new View([.. without.Ordered, new("name", Ty.String)], Tail.Exact);
        Assert(Safety.Assign(whole, square, Ownership.Whole).Status == Status.Proven);
        Assert(Safety.Assign(new View([.. without.Ordered, new("name", Ty.Number)], Tail.Exact), square, Ownership.Whole).Error?.Path == "$.name");
        // Another class with the same contract, or with more.
        View box = new([.. square.Ordered, new("depth", Ty.Number)], className: "Box");
        Assert(Safety.Assign(box, square).Status == Status.Proven && Safety.Assign(square, box).Status == Status.Refused);

        // At run time.
        Obj bare = new Obj().Put("side", 2);
        Obj instance = new Obj().Put("side", 2).Inherit("area", Ty.Function).Inherit("name", Ty.String).InstanceOf("Square");
        Assert(Runtime.Failure(square, bare) is { Reason: Reason.Missing, Path: "$.area" });
        Assert(Runtime.Fits(square, instance));
        Assert(!Runtime.Fits(square, new Obj().Put("side", 2).Inherit("area", Ty.Function).Inherit("name", Ty.Number)));
        Assert(Runtime.Fits(square, new Obj().Put("side", 2).Put("area", Special.Function).Put("name", "s")));

        // An accessor or a method satisfies an interface that names it. A copy would not have it.
        var titled = Seen(("name", Ty.String));
        Assert(Safety.Assign(square, titled).Status == Status.Proven && Runtime.Fits(titled, instance));
        Assert(Runtime.Copy(titled, instance).Error is { Reason: Reason.Missing, Path: "$.name" });
        Assert(Runtime.Copy(square, instance).Get().Keys.Single() == "side");

        // A getter runs at every read. It cannot be written, and it can give another answer next time, even where nobody
        // else holds the object. One with a setter can be written at the type it says.
        foreach (var kind in new[] { MemberKind.Accessor, MemberKind.ClassAccessor })
            foreach (var own in Enum.GetValues<Ownership>())
            {
                var ab = Ty.Or(Ty.Lit("a"), Ty.Lit("b"));
                View computed = new([new("kind", ab, false, true, kind)]), settable = new([new("kind", ab, false, false, kind)]), stored = new([new("kind", ab, false, true)]);
                View writable = new([new("kind", ab)]);
                Assert(Safety.Assign(computed, Seen(("kind", ab)), own).Status == Status.Proven);
                Assert(Safety.Assign(computed, Seen(("kind", Ty.String)), own).Status == Status.Proven);
                Assert(Safety.Assign(computed, writable, own).Error is { Reason: Reason.SharedWrite, Path: "$.kind" });
                Assert(Safety.Assign(settable, writable, own).Status == Status.Proven);
                var arms = Ty.Or(Seen(("kind", Ty.Lit("a"))), Seen(("kind", Ty.Lit("b"))));
                Assert(Safety.Assign(computed, arms, own).Error is { Reason: Reason.Transient, Path: "$.kind" });
                Assert(Safety.Assign(settable, arms, own).Error is { Reason: Reason.Transient, Path: "$.kind" });
                // What it gives can be held by others, and written there.
                View inner = new([new("n", Ty.Lit(1), false, true)]), outer = new([new("n", Ty.Number)]);
                View gives = new([new("box", inner, false, true, kind)]);
                Assert(Safety.Assign(gives, Seen(("box", outer)), own).Error is { Reason: Reason.SharedWrite, Path: "$.box.n" });
                Assert(Safety.Assign(new View([new("box", inner, false, true)]), Seen(("box", outer)), own).Status == (own == Ownership.Whole ? Status.Proven : Status.Refused));
                // What is stored in an object that nobody else holds does stay as it is.
                Assert(own == Ownership.Shared || Safety.Assign(stored, writable, own).Status == Status.Proven && Safety.Assign(stored, arms, own).Status == Status.Proven);
            }

        // The class of an object never changes. The right to write it is not found again.
        var check = Split(Binding.Annotate(Ty.Unknown), new Instance(square));
        Assert(check.Validations.Single().Status == Status.Check);
        Assert(check.Validations.Single().Test!.Run(instance) == null && check.Validations.Single().Test!.Run(new Obj().Put("side", 1)) != null);
        Assert(check.Yes.View is View { ClassName: "Square" } shown && shown.Facts.Named("side")!.Readonly && shown.Facts.Named("area") != null);
        Assert(check.Yes.AssertAs(square).Error is { Reason: Reason.SharedWrite, Path: "$.side" });
        var known = Split(Binding.Annotate(Ty.Or(square, Ty.String)), new Instance(square));
        Assert(known.Yes.View == square && known.No.View == Ty.String);
        var part = Split(Binding.Annotate(Seen(("side", Ty.Number))), new Instance(square));
        Assert(((View)part.Yes.View).Facts.Named("side")!.Readonly);
        var writer = Split(Binding.Annotate(plain), new Instance(square));
        Assert(!((View)writer.Yes.View).Facts.Named("side")!.Readonly);
        Assert(Split(Binding.Annotate(Ty.Json), new Instance(square)).Validations.Single().Status == Status.Refused);
    }

    // Classes that say who made an object, for a language whose classes are not compared by shape.
    static void Lineages()
    {
        View Class(bool erased, string[] lineage, params (string, Ty)[] members) => new(Written(members).Ordered, className: lineage[0])
        { Lineage = [.. lineage], Erased = erased };
        View shape = Class(false, ["Shape"], ("name", Ty.String)), circle = Class(false, ["Circle", "Shape"], ("name", Ty.String), ("r", Ty.Number)),
            square = Class(false, ["Square", "Shape"], ("name", Ty.String), ("r", Ty.Number));
        Assert(Safety.Assign(circle, shape).Status == Status.Proven && Safety.Assign(circle, square).Status == Status.Refused);
        Assert(Meet(circle, square) == Ty.Never && Meet(circle, shape) is View { Lineage: ["Circle", "Shape"] });
        Assert(Safety.Assign(new View(circle.Ordered), circle).Status == Status.Check && Safety.Assign(Ty.Json, circle, Ownership.Whole).Status == Status.Refused);
        // The class settles everything about the object, though its members are as those of another.
        Assert(Safety.Assign(Ty.Or(circle, square), circle).Status == Status.Check);
        var instance = new Obj().Put("name", "c").Put("r", 1).InstanceOf("Circle", "Shape");
        Assert(Runtime.Fits(circle, instance) && Runtime.Fits(shape, instance) && !Runtime.Fits(square, instance));
        Assert(!Runtime.Fits(circle, new Obj().Put("name", "c").Put("r", 1)));
        // It does not settle type arguments.
        var box = Class(true, ["Box"], ("value", Ty.Number));
        Assert(Safety.Assign(Ty.Unknown, Mark(box, Op.Readonly)).Error?.Reason == Reason.Transient);
        Assert(Safety.Assign(Ty.Unknown, Mark(circle, Op.Readonly)).Status == Status.Check);
        Assert(Safety.Assign(Ty.Or(box, Ty.Undefined), box).Status == Status.Check);

        // Narrowing gives back no right to write, at any depth. It keeps those the declared type had.
        var node = new Definition("Node");
        node.Be(new View([new("v", Ty.Number), new("next", Ty.Or(node.Of(), Ty.Null)), new("tags", new Sequence(Ty.String))], className: "Node")
        { Lineage = ["Node"] });
        var seen = (View)Safety.Narrow(Ty.Unknown, node.Of());
        Assert(seen.Ordered.All(m => m.Readonly) && seen.Facts.Named("tags")!.Type is Sequence { Readonly: true });
        Assert(seen.Facts.Named("next")!.Type.Arms.OfType<View>().Single().Facts.Named("v")!.Readonly);
        Assert(Safety.Assign(seen, node.Of()).Error is { Reason: Reason.SharedWrite, Path: "$.v" });
        Assert(Safety.Assign(seen, Safety.Silence(node.Of())).Status == Status.Proven);
        Assert(Safety.Narrow(Ty.Or(node.Of(), Ty.String), node.Of()).Arms.Single() is View { Lineage: ["Node"] } same && !same.Facts.Named("v")!.Readonly);
        // A value goes into a union that has its own type. Finding another arm there gives no right that its own arm lacked.
        Ty many = Ty.Or(Ty.Unknown, new Sequence(Ty.Unknown));
        Assert(Safety.Assign(Ty.Unknown, many).Status == Status.Proven && Safety.Assign(Ty.Unknown, Ty.Or(Ty.Number, new Sequence(Ty.Unknown))).Error?.Reason == Reason.Silent);
        Assert(Safety.Narrow(many, new Sequence(Ty.Unknown)) is Sequence { Readonly: true });
        View readable = Seen(("name", Ty.String)), writable = Written(("name", Ty.String), ("size", Ty.Number));
        // An arm that the declared type names has the writes it names.
        Assert(Safety.Narrow(Ty.Or(readable, writable), writable) == writable);
        var held = (View)Safety.Narrow(Written(("p", Ty.Or(writable, Ty.Null))), Written(("p", writable)));
        Assert(!held.Facts.Named("p")!.Readonly && held.Facts.Named("p")!.Type == writable);
        Assert(Safety.Assign(readable, Seen(("name", Ty.String), ("p", Written(("x", Ty.Number))))).Error?.Reason == Reason.SharedWrite);
        var holder = Safety.Narrow(Seen(("name", Ty.String), ("inner", Ty.Unknown)), Written(("name", Ty.String), ("inner", Written(("x", Ty.Number)))));
        Assert(((View)((View)holder).Facts.Named("inner")!.Type).Facts.Named("x")!.Readonly && ((View)holder).Facts.Named("name")!.Readonly);
        var partly = (View)Safety.Narrow(Ty.Or(Written(("a", Ty.Number)), Written(("a", Ty.Number), ("b", Ty.Number))), Written(("a", Ty.Number), ("b", Ty.Number), ("c", Ty.Number)));
        Assert(!partly.Facts.Named("a")!.Readonly && partly.Facts.Named("b")!.Readonly && partly.Facts.Named("c")!.Readonly);
    }
}
