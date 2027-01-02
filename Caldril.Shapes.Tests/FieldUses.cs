namespace Caldril.Shapes.Tests;

internal static partial class Tests
{
    static void FieldUses()
    {
        var evaluator = new Evaluator();
        WideLiteralWrites();
        TaggedInitializers();
        var writes = new ScalarWrites();
        var choices = Ty.Or(Ty.Lit(1), Ty.Lit(2));
        Assert(writes.At("k") == Ty.Never && writes.Values == Ty.Never);
        writes.Include("k", Ty.Lit(1));
        writes.Include("k", Ty.Lit(2));
        writes.Include("k", Ty.Lit(1));
        Assert(Done(evaluator.Assignable(writes.At("k"), choices)).Value.Status == Status.Proven);
        Assert(Done(evaluator.Assignable(writes.At("k"), Ty.Lit(1))).Value.Status != Status.Proven);
        for (int i = 0; i < 500; i++) writes.Include("text", Ty.Lit("s" + i));
        Assert(writes.At("text") == Ty.String);
        Assert(writes.Values.Arms.Count() == 3 && Safety.Subset(writes.Values, Ty.Or(choices, Ty.String)));
        Assert(!Safety.Subset(writes.Values, Ty.Or(choices, Ty.Lit("s0"))));
        writes.IncludeUnknownKey(Ty.Lit(3));
        Assert(!Safety.Subset(writes.At("k"), choices));
        Assert(Safety.Subset(Ty.Lit(3), writes.At("text")));
        Assert(Safety.Subset(Ty.Lit(3), writes.At("unseen")));
        writes.Include("k", Ty.Number);
        Assert(writes.At("k") == Ty.Number && writes.Values.Arms.Count() == 2);
        writes.Include("k", new View([]));
        Assert(writes.At("k") == Ty.Unknown && writes.Values == Ty.Unknown);

        var named = new View([new("name", Ty.String)]);
        var loose = new View([new("name", Ty.Or(Ty.String, Ty.Number))]);
        var optional = new View([new("name", Ty.String, Optional: true)]);
        var both = Ty.Or(named, loose);
        Assert(Done(evaluator.Readable(named, "name", Ty.String)).Value.Status == Status.Proven);
        Assert(Done(evaluator.Readable(optional, "name", Ty.String)).Value.Status == Status.Check);
        Assert(Done(evaluator.Readable(optional, "name", Ty.Or(Ty.String, Ty.Undefined))).Value.Status == Status.Proven);
        Assert(Done(evaluator.Assignable(optional, new View([new("name", Ty.String, Readonly: true)]))).Value.Error?.Reason == Reason.Transient);
        Assert(Done(evaluator.Readable(both, "name", Ty.String)).Value.Status != Status.Proven);
        Assert(Done(evaluator.Readable(both, "name", Ty.Or(Ty.Number, Ty.String))).Value.Status == Status.Proven);
        Assert(Done(evaluator.Readable(named, "hidden", Ty.Number)).Value.Error?.Reason == Reason.Visibility);
        Assert(Done(evaluator.Readable(new View([], Tail.Exact), "name", Ty.String)).Value.Status == Status.Refused);
        var snapshot = Done(evaluator.Readable(optional, "name", Ty.String)).Value.Test!;
        Assert(snapshot.Run("Ada") == null && snapshot.Run(5) != null);
        var hidden = new View([new("name", Ty.Number)], Tail.Exact);
        var mask = new View([new("name", Ty.String)], Tail.Exact);
        var sometimes = Ty.Or(mask, new View([], Tail.Exact));
        Assert(Done(evaluator.Readable(Symbolic.Join(hidden, mask), "name", Ty.String)).Value.Status == Status.Proven);
        Assert(Done(evaluator.Readable(Symbolic.Join(hidden, sometimes), "name", Ty.String)).Value.Status == Status.Check);
        Assert(Done(evaluator.Readable(Symbolic.Remove(mask, "name"), "name", Ty.Undefined)).Value.Status == Status.Proven);
        Assert(Done(evaluator.Readable(new View([new("name", Ty.String, Kind: MemberKind.Accessor)]),
            "name", Ty.String)).Value.Error?.Reason == Reason.Visibility);

        Answer Write(Ty row, Ty value) => Done(evaluator.Writable(row, "name", value)).Value;
        Assert(Write(both, Ty.String).Status == Status.Proven);
        Assert(Write(both, Ty.Number).Error is { Path: "$.name" });
        Assert(Write(Ty.Or(loose, named), Ty.Number).Status == Status.Refused);
        Assert(Write(optional, Ty.String).Status == Status.Proven);
        Assert(Write(new View([], Tail.Dictionary(Ty.String, writable: true)), Ty.String).Status == Status.Proven);
        Assert(Write(new View([new("name", Ty.Lit("one"))]), Ty.Lit("one")).Status == Status.Proven);
        var check = Write(named, Ty.Or(Ty.String, Ty.Number));
        Assert(check.Status == Status.Check && check.Test != null);
        Assert(check.Test!.Run("one") == null && check.Test.Run(1) != null);

        Ty[] denied = [new View([]), new View([], Tail.Exact), new View([], Tail.Dictionary(Ty.String)),
            new View([new("name", Ty.String, Readonly: true)]), new View([new("name", Ty.String)]) { Frozen = true },
            new View([new("name", Ty.String, Kind: MemberKind.Accessor)]), new View([new("name", Ty.String, Kind: MemberKind.Method)])];
        foreach (var row in denied)
        {
            Assert(Write(row, Ty.String).Status == Status.Refused);
            Assert(Write(Ty.Or(named, row), Ty.String).Status == Status.Refused);
        }
        var nested = new View([new("name", loose)]);
        Assert(Write(nested, named).Status == Status.Refused);
        Assert(Done(evaluator.Writable(nested, "name", named, Ownership.Outer)).Value.Status == Status.Proven);
        var original = new View([new("name", Ty.String, Readonly: true)], Tail.Exact);
        var unnamed = new View([]);
        var places = Ty.Or(unnamed, optional, original);
        Answer Initialize(Ty expression, Ty destinations) =>
            Done(evaluator.Initializes(expression, destinations)).Value;
        Assert(Initialize(mask, places).Status == Status.Proven);
        Assert(Initialize(hidden, places).Status != Status.Proven);
        Assert(Initialize(hidden, Ty.Or(unnamed, loose)).Status == Status.Proven);
        Assert(Initialize(hidden, Ty.Or(unnamed, loose, optional)).Status == Status.Refused);
        Assert(Initialize(Symbolic.Join(hidden, mask), places).Status == Status.Proven);
        Assert(Initialize(Symbolic.Join(hidden, sometimes), places).Status != Status.Proven);
        Assert(Initialize(sometimes, places).Status != Status.Proven);
        Assert(Initialize(sometimes, Ty.Or(unnamed, optional)).Status == Status.Proven);
        Assert(Initialize(Symbolic.Remove(hidden, "name"), optional).Status == Status.Proven);
        Assert(Initialize(mask, new View([], exclusions: [new("name", Exclusion.Absent)])).Status == Status.Refused);
        Assert(Initialize(new View([new("name", Ty.Undefined)], Tail.Exact), optional).Status == Status.Refused);
        var withNumber = new View([new("a", Ty.Number), new("b", Ty.Number)], Tail.Exact);
        var a = new View([new("a", Ty.Number)]);
        var b = new View([new("a", Ty.Number), new("b", Ty.String)]);
        Assert(Initialize(withNumber, a).Status == Status.Proven);
        Assert(Done(evaluator.Writable(a, "b", Ty.String)).Value.Status == Status.Refused);
        Assert(Done(evaluator.Assignable(withNumber, Ty.Or(a, b), Ownership.Outer)).Value.Status == Status.Proven);
        Assert(Initialize(withNumber, Ty.Or(a, b)).Status == Status.Refused);
        Assert(Initialize(withNumber, Ty.Or(b, a)).Status == Status.Refused);
        Assert(Initialize(withNumber, Ty.Or(a, new View([new("b", Ty.Number), new("other", Ty.String)]))).Status != Status.Proven);
        Assert(Initialize(withNumber, Ty.Or(b, new View([new("a", Ty.String), new("b", Ty.Number)]))).Status != Status.Proven);
        Assert(Initialize(new View([new("name", named)], Tail.Exact), nested).Error?.Reason == Reason.SharedWrite);
        Assert(Write(places, Ty.String).Status == Status.Refused);
        Assert(Write(Symbolic.Copy(original), Ty.String).Status == Status.Proven);
        Assert(Write(Symbolic.Remove(original, "name"), Ty.String).Status == Status.Refused);
        Assert(evaluator.Writable(Ty.Or(named, new View([new("name", Ty.Number)])), "name",
            Ty.Or(Ty.Number, Ty.String)) is Deferred<Answer> { Reason: Pending.Unsupported });
        Assert(evaluator.Readable(named, new("K", KeyKind.Variable), Ty.String) is Deferred<Answer> { Reason: Pending.Arguments });
        Assert(evaluator.Writable(named, new("K", KeyKind.Variable), Ty.String) is Deferred<Answer> { Reason: Pending.Arguments });
        Assert(evaluator.Writable(named, "name", new Variable("T")) is Deferred<Answer> { Reason: Pending.Arguments });
        var limited = new Evaluator(1).Writable(named, "name", Ty.String);
        Assert(limited is Deferred<Answer> { Reason: Pending.Budget });
        Assert(Done(((Deferred<Answer>)limited).Retry(1000)).Value.Status == Status.Proven);

        // Exact budgets must decide the same way on a cold retry.
        foreach (var query in new Query<Answer>[] {
            new ReadQuery(Symbolic.Join(hidden, sometimes), "name", Ty.String),
            new InitializationQuery(Symbolic.Join(hidden, mask), places),
            new WriteQuery(both, "name", Ty.String), new WriteQuery(both, "name", Ty.Number) })
        {
            var full = Done(evaluator.Evaluate(query));
            var cut = new Evaluator(full.Work.Total - 1).Evaluate(query);
            Assert(cut is Deferred<Answer> { Reason: Pending.Budget });
            var retried = Done(((Deferred<Answer>)cut).Retry(full.Work.Total));
            Assert(retried.Work == full.Work && retried.Value.Status == full.Value.Status);
        }
    }

    static void TaggedInitializers()
    {
        var evaluator = new Evaluator();
        var a = new View([new("id", Ty.Lit("x")), new("kind", Ty.Lit("a")), new("n", Ty.Number, true)]);
        var b = new View([new("id", Ty.Lit("x")), new("kind", Ty.Lit("b")), new("value", Ty.String)]);
        var input = new View([new("id", Ty.Lit("x")), new("kind", Ty.Lit("a"))], Tail.Exact);
        var second = new View([new("kind", Ty.Lit("b")), new("value", Ty.String), new("id", Ty.Lit("x"))], Tail.Exact);
        foreach (var union in new[] { Ty.Or(a, b), Ty.Or(b, a) })
        {
            bool Fits(Ty expression) => Done(evaluator.Initializes(expression, union)).Value.Status == Status.Proven;
            Assert(Fits(input) && Fits(second));
            Assert(Fits(new View([.. input.Ordered, new("n", Ty.Lit(5))], Tail.Exact)));
            Assert(!Fits(new View([.. input.Ordered, new("n", Ty.String)], Tail.Exact)));
            Assert(!Fits(new View(input.Ordered)));
            Assert(!Fits(new View([new("id", Ty.Lit("x")), new("kind", Ty.Lit("b"))], Tail.Exact)));
            // Even a compatible hidden value can make "value" in p
            // select the other arm and give the wrong type for kind.
            foreach (var extra in new[] { Ty.String, Ty.Number })
                Assert(!Fits(new View([.. input.Ordered, new("value", extra)], Tail.Exact)));
            var full = Done(evaluator.Initializes(input, union));
            var cut = new Evaluator(full.Work.Total - 1).Initializes(input, union);
            Assert(cut is Deferred<Answer> { Reason: Pending.Budget });
            var retried = Done(((Deferred<Answer>)cut).Retry(full.Work.Total));
            Assert(retried.Work == full.Work && retried.Value.Status == Status.Proven);
        }
        var same = new View([new("id", Ty.Lit("x")), new("kind", Ty.Lit("a")), new("value", Ty.String)]);
        Assert(Done(evaluator.Initializes(input, Ty.Or(a, same))).Value.Status != Status.Proven);
        Assert(Done(evaluator.Writable(Ty.Or(a, b), "n", Ty.Number)).Value.Status == Status.Refused);

        // A tag on the new outer object cannot make its child private.
        var inner = new View([new("s", Ty.String)]);
        var loose = new View([new("s", Ty.Or(Ty.String, Ty.Number))]);
        var nested = new View([new("tag", Ty.Lit(1)), new("child", inner)], Tail.Exact);
        var other = new View([new("tag", Ty.Lit(2))]);
        Ty Place(Ty type) => Ty.Or(new View([new("tag", Ty.Lit(1)), new("child", type)]), other);
        Assert(Done(evaluator.Initializes(nested, Place(inner))).Value.Status == Status.Proven);
        Assert(Done(evaluator.Initializes(nested, Place(loose))).Value.Status != Status.Proven);
    }

    static void WideLiteralWrites()
    {
        var texts = Enumerable.Range(0, 500).Select(i => Ty.Lit("s" + i)).ToArray();
        var place = Ty.Or(texts);
        var writes = new ScalarWrites();
        foreach (var text in texts) writes.Include("k", text);
        Assert(writes.At("k") == Ty.String && writes.Values == Ty.String);
        Assert(writes.At("k", place) == place && writes.ValuesFor(place) == place);
        Assert(writes.At("missing", place) == Ty.Never);
        var shortByOne = Ty.Or(texts.Skip(1));
        Assert(writes.At("k", shortByOne) == Ty.String && writes.ValuesFor(shortByOne) == Ty.String);
        writes.Include("n", Ty.Lit(3));
        Assert(writes.At("k", place) == place && !Safety.Subset(writes.ValuesFor(place), place));
        var mixed = Ty.Or(place, Ty.Lit(3));
        Assert(writes.ValuesFor(mixed) == mixed);
        writes.Include("k", Ty.String);
        Assert(writes.At("k", place) == Ty.String && !Safety.Subset(writes.ValuesFor(mixed), mixed));

        // Each column is small on its own. Their combination widens.
        var split = new ScalarWrites();
        var numbers = Enumerable.Range(1, 24).Select(i => Ty.Lit(i)).ToArray();
        var numeric = Ty.Or(numbers);
        foreach (var n in numbers.Take(12)) split.Include("n", n);
        foreach (var n in numbers.Skip(12)) split.IncludeUnknownKey(n);
        Assert(split.At("n") == Ty.Number && split.At("n", numeric) == numeric);
        Assert(split.ValuesFor(numeric) == numeric);
        split.IncludeUnknownKey(Ty.Lit(0));
        Assert(split.At("n", numeric) == Ty.Number && split.ValuesFor(numeric) == Ty.Number);

        var open = new ScalarWrites();
        open.IncludeUnknownKey(place);
        Assert(open.At("n", place) == place && open.ValuesFor(place) == place);
        open.IncludeUnknownKey(new View([]));
        Assert(open.At("n", place) == Ty.Unknown && open.ValuesFor(place) == Ty.Unknown);
    }
}
