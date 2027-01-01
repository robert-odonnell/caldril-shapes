using Caldril.Shapes.Model;
using System.Text.Json;
using static Caldril.Shapes.Algebra;

namespace Caldril.Shapes.Tests;

internal static partial class Tests
{
    static readonly int[] mixed = new int[22];

    sealed record Sample(string Name, Contract[] Rules, Bag Data, Ty Type)
    {
        public Operand Input { get; } = new(Type, Translate(Data));
        public (Contract[], Bag) Model => (Rules, Data);
    }

    static Sample[] Operands(int variant)
    {
        var number = Domain.Numeric;
        var maybe = new Domain(typeof(int), Token.Undefined);
        var x = new Field("x", number);
        var y = new Field("y", number);
        var z = new Field("z", maybe, true);
        var pair = new Contract([x, y]);
        var optional = new Contract([z, y, x]);
        var dictionary = new Contract([], Others: maybe);
        var absent = dictionary with { Missing = ["z"] };
        var unstated = dictionary with { Hidden = ["z"] };
        var alternate = new Contract([y, new("z", Domain.Text, true)]);
        Bag Data() => new Bag().Set("y", variant + 10).Set("x", variant);
        var data = Data().Set("z", variant + 20);
        var missing = Data();
        var present = Data().Set("z", Token.Undefined);
        var hidden = Data().Set("z", "secret");
        Sample Row(string name, Bag value, params Contract[] rules) =>
            new(name, rules, value, Ty.Or(rules.Select(r => Translate(r))));
        Ty Resolve(Ty formula, Ty source) => Substitute(formula,
            new Dictionary<string, Ty> { ["T"] = source }, new Dictionary<string, Key> { ["K"] = "z" });
        var t = new Variable("T");
        var key = new Key("K", KeyKind.Variable);
        var text = new Contract([new("x", Domain.Text), new("y", Domain.Text)], Closed: true);
        var extra = new Contract([new("w", Domain.Text, true), y, x], Hidden: ["z"]);
        var appended = new Contract([new("w", Domain.Text)]);
        var genericJoin = Join(Remove(t, true, key), Translate(appended));
        return [
            Row("exact", missing, pair with { Closed = true }),
            Row("open", data, pair),
            Row("dictionary", data, dictionary),
            Row("absent", missing, absent),
            Row("unstated", hidden, unstated),
            Row("optional-missing", missing, optional),
            Row("optional-undefined", present, optional),
            Row("overlap", data, pair, optional),
            Row("single-fit", present, pair, alternate),
            Row("dictionary-union", hidden, unstated, alternate),
            new("generic-omit", [unstated], hidden, Resolve(Remove(t, false, key), Translate(dictionary))),
            new("generic-rest", [absent], missing, Resolve(Mark(Remove(t, true, key), Op.Readonly), Translate(dictionary))),
            new("generic-union", [optional, alternate], data,
                Resolve(Map(t, new Variable("$")), Ty.Or(Translate(optional), Translate(alternate)))),
            Row("text-exact", new Bag().Set("y", $"s{variant}").Set("x", $"t{variant}"), text),
            Row("open-unstated", Data().Set("z", "secret").Set("w", $"w{variant}"), extra),
            new("generic-join", [new Contract([x with { Writable = true }, y with { Writable = true },
                new("w", Domain.Text, Writable: true)], Closed: true)], Data().Set("w", $"w{variant}"),
                Resolve(genericJoin, Translate(pair)))
        ];
    }

    static void Composition(string? replay = null)
    {
        var left = Operands(1);
        var middle = Operands(2);
        var right = Operands(3);
        int size = left.Length;
        Assert(size >= 16 && left.Select(s => s.Name).Distinct().Count() == size);
        Assert(left.Any(s => s.Type is Union) && left.Any(s => s.Name.StartsWith("generic-")));
        var arms = left.SelectMany(s => s.Type.Arms).OfType<View>().ToArray();
        Assert(arms.Any(v => v.Tail.Kind == TailKind.Dictionary) && arms.Any(v => v.Ordered.Any(m => m.Optional)));
        foreach (var kind in Enum.GetValues<Exclusion>())
            Assert(arms.Any(v => v.Facts.Exclusions.Values.Contains(kind)));
        Console.WriteLine("Composition operands " + string.Join(", ", left.Select((v, i) => $"{i}={v.Name}")));
        foreach (var sample in left.Concat(middle).Concat(right))
        {
            Assert(Observational(sample.Type, Ty.Or(sample.Rules.Select(r => Translate(r)))), sample.Name);
            Assert(Same(Runtime.Copy(sample.Type, sample.Input.Value).Get(), Interpreter.See(sample.Rules, sample.Data).Data!), sample.Name);
        }

        void Run(string id, Action check)
        {
            try { check(); }
            catch
            {
                Console.Error.WriteLine($"Composition law {law}, replay --mix {id}");
                throw;
            }
            exhaustive++;
        }

        if (replay != null)
        {
            var indices = replay.Split(',').Select(int.Parse).ToArray();
            if (indices.Length == 2) Run(replay, () => Pair(left[indices[0]], middle[indices[1]]));
            else if (indices.Length == 3) Run(replay, () => Triple(left[indices[0]], middle[indices[1]], right[indices[2]]));
            else throw new ArgumentException("Expected --mix a,b or --mix a,b,c");
            Console.WriteLine($"Passed composition {replay}");
            return;
        }

        for (int i = 0; i < size; i++)
            for (int j = 0; j < size; j++)
            {
                Run($"{i},{j}", () => Pair(left[i], middle[j]));
                for (int k = 0; k < size; k++)
                    Run($"{i},{j},{k}", () => Triple(left[i], middle[j], right[k]));
            }
        for (int n = 1; n <= 21; n++) Assert(mixed[n] == size * size * (n == 7 ? size : 1));
        Console.WriteLine($"Composition {size * size} ordered pairs, {size * size * size} ordered triples");
        Assert(triples == mixed[7] && fused == 2 * triples);
        Console.WriteLine($"Observed {triples} triples, regrouping changed={regrouped}, flatten-left={leftFlattened}, flatten-right={rightFlattened}, elisions={fused}");
    }

    static void Mix(int n, Func<bool> check)
    {
        Law(n, check);
        mixed[n]++;
    }

    static void Triple(Sample a, Sample b, Sample c)
    {
        law = 7;
        var ab = Join(a.Type, b.Type);
        var bc = Join(b.Type, c.Type);
        var left = Join(ab, c.Type);
        var right = Join(a.Type, bc);
        var l = Runtime.Join(new(ab, Runtime.Join(a.Input, b.Input).Get()), c.Input).Get();
        var r = Runtime.Join(a.Input, new(bc, Runtime.Join(b.Input, c.Input).Get())).Get();
        var flat = Runtime.Join(a.Input, b.Input, c.Input).Get();
        var evaluator = new Evaluator();
        Assert(Done(evaluator.Contains(Symbolic.Join(Symbolic.Join(a.Type, b.Type), c.Type), l)).Value);
        Assert(Done(evaluator.Contains(Symbolic.Join(a.Type, Symbolic.Join(b.Type, c.Type)), r)).Value);
        var leftPlan = Done(evaluator.Prepare(Symbolic.Join(Symbolic.Join(a.Type, b.Type), c.Type))).Value;
        var rightPlan = Done(evaluator.Prepare(Symbolic.Join(a.Type, Symbolic.Join(b.Type, c.Type)))).Value;
        Assert(Equal(l, leftPlan.Execute(a.Input.Value, b.Input.Value, c.Input.Value).Get()));
        Assert(Equal(r, rightPlan.Execute(a.Input.Value, b.Input.Value, c.Input.Value).Get()));
        var expected = Interpreter.SpreadViews(a.Model, b.Model, c.Model);
        var empty = new Operand(Empty, new());
        Mix(7, () => Structural(left, right) && Runtime.Fits(left, l) && Runtime.Fits(right, r)
            && Same(l, expected, false) && Same(r, expected, false)
            && Equal(flat, Runtime.Join(empty, a.Input, b.Input, c.Input, empty).Get(), false));

        // Observational equality is a separate question for each evaluation.
        ObserveGrouping(a, b, c, l, r, flat);
    }

    static void Pair(Sample a, Sample b)
    {
        law = 1;
        var first = a.Type;
        var second = b.Type;
        var shape = Join(first, second);
        var joined = Runtime.Join(a.Input, b.Input).Get();
        var expected = Interpreter.SpreadViews(a.Model, b.Model);
        var union = Ty.Or(first, second);
        Contract[] rules = [.. a.Rules, .. b.Rules];
        var data = a.Input.Value;
        var shown = Interpreter.See(rules, a.Data).Data!;
        var copy = Runtime.Copy(union, data).Get();
        Mix(1, () => Same(joined, expected) && Runtime.Fits(shape, joined) && Same(copy, shown)
            && Runtime.Fits(Remove(union, true), copy));

        var types = new Dictionary<string, Ty> { ["A"] = first, ["B"] = second };
        var keys = new Dictionary<string, Key> { ["K"] = "z" };
        Ty Formula(Ty x, Ty y, Key key) => Join(Remove(x, true, key), Mark(Map(y, new Variable("$")), Op.Readonly));
        var deferred = Formula(new Variable("A"), new Variable("B"), new("K", KeyKind.Variable));
        var early = Formula(first, second, "z");
        Mix(2, () => Unresolved(deferred) && Observational(early, Substitute(deferred, types, keys))
            && Observational(early, Substitute(Substitute(deferred, types), types, keys))
            && Observational(early, Substitute(Substitute(deferred, new Dictionary<string, Ty>(), keys), types)));
        var hidden = Remove(union, false, "x");
        var changed = Translate(a.Data).Put("x", "changed");
        Mix(3, () => Equal(Runtime.Copy(hidden, data).Get(), Runtime.Copy(hidden, changed).Get()));
        var binding = Binding.Annotate(union).Assign(Binding.Annotate(first));
        Mix(4, () => binding.Improve(first).Infer().View == union && binding.Invalidate().View == union);
        Ty Transform(Ty t) => Mark(Remove(t, false, "z"), Op.Optional);
        Mix(5, () => Observational(Each(union, Transform), Ty.Or(Transform(first), Transform(second)))
            && Observational(Transform(union), Each(union, Transform)));
        Mix(6, () => Equal(copy, Runtime.Copy(Ty.Or(second, first, second), data).Get()));
        Mix(8, () => new[] { union, shape }.All(source =>
        {
            var keep = Keep(source, "y", "z");
            var omit = Remove(source, false, "z");
            var rest = Remove(source, true, "z");
            return Structural(Keep(keep, "y", "z"), keep) && Structural(Remove(omit, false, "z"), omit)
                && Structural(Remove(rest, true, "z"), rest);
        }));
        Mix(9, () =>
        {
            var kept = Runtime.KeepVisible(union, data, "x", "z").Get();
            var rest = Runtime.Copy(union, data, "x", "z").Get();
            var all = new View([], Tail.Dictionary(Ty.Unknown));
            return kept.Has("x") && rest.Has("y") && Same(Runtime.Join(new(all, kept), new(all, rest)).Get(), shown, false);
        });
        Mix(10, () =>
        {
            var intersection = Meet(first, second);
            return Structural(intersection, Meet(second, first)) && new[] { a.Data, b.Data, expected }.All(bag =>
                Runtime.Fits(intersection, Translate(bag)) == (a.Rules.Any(r => Interpreter.Reject(r, bag) == null)
                    && b.Rules.Any(r => Interpreter.Reject(r, bag) == null)));
        });
        Mix(11, () => Equal(copy, Runtime.Copy(union, copy).Get()) && Equal(joined, Runtime.Copy(shape, joined).Get()));
        Mix(12, () => Runtime.Keys(union, data).Get().SequenceEqual(Runtime.Keys(Remove(union, true), copy).Get())
            && Runtime.Keys(shape, joined).Get().SequenceEqual(joined.Keys));
        Mix(13, () =>
        {
            var reversed = a.Data.Reverse().Aggregate(new Bag(), (bag, p) => bag.Set(p.Key, p.Value));
            var result = Runtime.Join(new(first, Translate(reversed)), b.Input).Get();
            return Same(result, Interpreter.SpreadViews((a.Rules, reversed), b.Model)) && Same(joined, expected);
        });
        Mix(14, () => Runtime.Keys(first, data).Get().All(copy.Has));
        var impossible = new View([new("absent", Ty.String)]);
        var before = Ty.Or(union, impossible);
        var after = Flow.Split(Binding.Annotate(before), new Has("absent")).No;
        Mix(15, () => Observational(after.View, union) && Equal(Runtime.Copy(before, data).Get(), Runtime.Copy(after.View, data).Get()));
        Mix(16, () =>
        {
            var counted = new Obj();
            foreach (var (name, v) in a.Data)
            {
                var value = ConvertValue(v);
                counted.Getter(name, Runtime.Actual(value), () => value);
            }
            return Same(Runtime.Copy(union, counted).Get(), shown) &&
                counted.Keys.All(k => counted[k].Reads == (shown.ContainsKey(k.Name) ? 1 : 0));
        });
        var specialised = Substitute(new Variable("A"), new Dictionary<string, Ty> { ["A"] = binding.Argument() });
        Mix(17, () => Equal(copy, Runtime.Copy(specialised, data).Get()) && Equal(copy, Runtime.Copy(binding.Improve(first).View, data).Get()));
        var precise = new View(data.Keys.Select(k => new Member(k, Runtime.Actual(data[k].Data))), Tail.Exact);
        Mix(18, () => Equal(copy, Runtime.Copy(binding.Assign(Binding.Annotate(precise)).View, data).Get()));
        Mix(19, () => Equal(copy, Runtime.Copy(binding.Infer().View, data).Get()) && Equal(copy, Runtime.Copy(binding.Argument(), data).Get()));

        var envelope = new View([new("item", union)]);
        var value = new Obj().Put("item", data).Put("private", 1);
        var json = JsonProjection.Stringify(envelope, value).Get();
        string Project(Obj input) => JsonProjection.Stringify(Ty.Json, JsonProjection.Project(envelope, input).Get()).Get();
        var oracle = Interpreter.Project(new Domain(new Contract([new("item", new Domain(rules))])), new Bag().Set("item", a.Data));
        Mix(20, () => json == Project(value) && json == JsonSerializer.Serialize(oracle));
        var hiddenEnvelope = new View([new("item", hidden)]);
        Mix(21, () => Project(value) == Project(new Obj().Put("item", Translate(a.Data)).Put("private", 2))
            && JsonProjection.Stringify(hiddenEnvelope, value).Get() ==
                JsonProjection.Stringify(hiddenEnvelope, new Obj().Put("item", changed).Put("private", 2)).Get());
    }
}
