using Caldril.Shapes.Model;
using System.Text.Json;
using static Caldril.Shapes.Algebra;
namespace Caldril.Shapes.Tests;

internal static partial class Tests
{
    static readonly View Empty = new([], Tail.Exact);
    static void Properties(int[] d)
    {
        law = 0;
        bool Bit(int i) => d[i] % 2 == 1;
        var maybe = new Domain(typeof(int), Token.Undefined);
        string[] names = ["a", "b", "c", "d", "e"];
        var order = names.Take(2 + d[0] % 4).OrderBy(k => d[k[0] - 'a' + 1]).ToArray();
        var fields = order.Select((k, i) => new Field(k, maybe, i != 0 && Bit(6 + i), Bit(11 + i))).ToArray();
        Contract first = new(fields, Bit(5));
        Bag data = new();
        foreach (var f in fields.OrderBy(f => d[6 + f.Name[0] - 'a']))
        {
            int j = f.Name[0] - 'a';
            if (!f.Optional || d[1 + j] % 3 != 0)
                data[f.Name] = d[6 + j] % 4 == 0 ? Token.Undefined : d[11 + j];
        }
        if (!first.Closed) data.Add("hidden", d[0]);
        var a = Translate(first);
        var obj = Translate(data);
        string key = order[d[9] % order.Length];
        Contract second = new([new(key, Domain.Text, Bit(7)), new("z", Domain.Numeric)]);
        Bag later = new() { ["z"] = d[2] };
        if (!Bit(7) || Bit(8)) later[key] = "new";
        var b = Translate(second);
        var other = Translate(later);
        Contract third = new([new("end", Domain.Numeric), new(key, Domain.Numeric, true)], true);
        Bag last = new() { ["end"] = d[9] };
        if (Bit(10)) last[key] = d[1];
        var c = Translate(third);
        var final = Translate(last);
        var peer = new Contract([new(order[0], maybe), new("hidden", Domain.Numeric, true)]);
        var p = Translate(peer);
        var union = Ty.Or(a, p);
        Obj Copy(Ty view) => Runtime.Copy(view, obj).Get();
        var copy = Copy(union);
        var joined = Runtime.Join(new(a, obj), new(b, other)).Get();
        var expected = Interpreter.See([first, peer], data).Data!;
        Assert(Same(copy, expected));
        Assert(Same(joined, Interpreter.Spread((first, data), (second, later))));
        var probe = (d[2] % 5) switch
        {
            0 => Domain.Numeric,
            1 => Domain.Text,
            2 => Domain.Any,
            3 => new Domain(d[4]),
            _ => new Domain(Token.Undefined)
        };
        var column = Witnesses.SpreadColumn(key, probe, (first, data), (second, later));
        var target = new Contract([new(key, probe, Bit(12))]);
        var shape = (View)Join(a, b);
        var inferred = shape.Facts.Named(key)!;
        Assert(inferred.Optional == column.CanBeMissing);
        Assert(Search.Regions([probe, maybe, Domain.Text]).All(value =>
            Runtime.Fits(inferred.Type, ConvertValue(value)) == column.Values.Contains(value)));
        var answer = Safety.Assign(shape, Translate(target), fresh: true);
        Compare(Witnesses.ReadColumn(column, probe, !Bit(12)), answer, false);
        var rejection = Interpreter.Reject(target, Interpreter.Spread((first, data), (second, later)));
        Observe(answer, joined, rejection?.Path, rejection?.Reason, false);
        Assert(Same(Runtime.Copy(a, obj, key).Get(), Interpreter.See([first], data, key).Data!));
        Law(1, () => Runtime.Fits(Join(a, b), joined) && Runtime.Fits(Remove(union, true), copy)
            && Runtime.Fits(Remove(a, true, key), Runtime.Copy(a, obj, key).Get()));

        Ty FormulaOf(Ty t, Key k) => Join(Remove(Map(t, new Variable("$")), false, k), b);
        var formula = FormulaOf(new Variable("T"), new("K", KeyKind.Variable));
        var late = Substitute(formula, new Dictionary<string, Ty> { { "T", a } }, new Dictionary<string, Key> { { "K", key } });
        Law(2, () => Observational(FormulaOf(a, key), late));
        var open = new View(a.Ordered);
        var changed = Translate(data).Put("hidden", "changed");
        Law(3, () => Equal(Copy(open), Runtime.Copy(open, changed).Get()));
        var binding = Binding.Annotate(union).Assign(Binding.Annotate(a));
        Law(4, () => binding.Improve(a).Infer().View == union && binding.View == union && binding.Current == a);
        Ty Transform(Ty t) => Mark(Remove(t, false, key), Op.Readonly);
        Law(5, () => Observational(Each(union, Transform), Ty.Or(Transform(a), Transform(p))));
        Law(6, () => Equal(copy, Copy(Ty.Or(p, a, p))) && Equal(copy, Copy(Ty.Or(a, a, p))));
        var l = Runtime.Join(new(Join(a, b), joined), new(c, final)).Get();
        var bc = Runtime.Join(new(b, other), new(c, final)).Get();
        var r = Runtime.Join(new(a, obj), new(Join(b, c), bc)).Get();
        Law(7, () => Structural(Join(Join(a, b), c), Join(a, Join(b, c))) && Equal(l, r, false) &&
            Equal(Copy(a), Runtime.Join(new(a, obj), new(Empty, new())).Get(), false));
        // This generator uses fixed-order, single-arm inputs without a dictionary boundary.
        Assert(Equal(l, r) && Same(l, Interpreter.Spread((first, data), (second, later), (third, last))));
        var keep = Keep(a, key);
        var omit = Remove(a, false, key);
        var rest = Remove(a, true, key);
        Law(8, () => Structural(Keep(keep, key), keep) && Structural(Remove(omit, false, key), omit)
            && Structural(Remove(rest, true, key), rest));
        var rebuilt = Runtime.Join(new(keep, obj), new(rest, Runtime.Copy(a, obj, key).Get())).Get();
        var split = Runtime.KeepVisible(union, obj, key).Get();
        var remainder = Runtime.Copy(union, obj, key).Get();
        Law(9, () => Equal(rebuilt, Copy(a), false) && Equal(copy,
            Runtime.Join(new(new View([], Tail.Dictionary(Ty.Unknown)), split),
                new(new View([], Tail.Dictionary(Ty.Unknown)), remainder)).Get(), false));
        Law(10, () => Structural(Meet(a, b), Meet(b, a)) && Structural(Meet(a, p), Meet(p, a)));
        Law(11, () => Equal(copy, Runtime.Copy(union, copy).Get()));
        Law(12, () => Runtime.Enumerate(union, obj).Get().Keys.SequenceEqual(copy.Keys)
            && Runtime.Enumerate(Remove(union, true), copy).Get().Keys.SequenceEqual(copy.Keys));
        var reversed = data.Reverse().Aggregate(new Bag(), (bag, pair) => bag.Set(pair.Key, pair.Value));
        Law(13, () => Equal(Copy(a), Runtime.Copy(a, Translate(reversed)).Get()));
        Law(14, () => Copy(a).Keys.All(copy.Has));
        var impossible = new View([new("impossible", Ty.Lit(d[1]))]);
        var before = Ty.Or(union, impossible);
        var eliminated = Flow.Split(Binding.Annotate(before), new Has("impossible")).No;
        Law(15, () => Equal(Copy(before), Copy(eliminated.View)) && !eliminated.View.Arms.Contains(impossible));
        var counted = Translate(data);
        foreach (var k in counted.Keys.ToArray())
        {
            var item = counted[k].Data;
            counted.Getter(k, Runtime.Actual(item), () => item);
        }
        Law(16, () => Same(Runtime.Copy(union, counted).Get(), expected) &&
            counted.Keys.All(k => counted[k].Reads == (expected.ContainsKey(k.Name) ? 1 : 0)));
        var parameter = Binding.Annotate(open).Assign(binding);
        var specialised = Substitute(new Variable("U"), new Dictionary<string, Ty> { { "U", parameter.Argument() } });
        Law(17, () => Equal(Copy(open), Copy(parameter.Improve(a).View)) && Equal(Copy(open), Copy(specialised)));
        Law(18, () => Equal(Copy(binding.View), Copy(binding.Assign(Binding.Annotate(p)).View)));
        Law(19, () => Equal(copy, Copy(binding.Infer().View)) && Equal(copy, Copy(binding.Argument())));
        Domain nested = new(new Contract(fields));
        object? left = data;
        object? right = new Bag();
        foreach (var pair in data) ((Bag)right).Add(pair.Key, pair.Value);
        ((Bag)right)["hidden"] = "secret";
        for (int i = 0; i < 1 + d[2] % 4; i++)
        {
            nested = new Domain(new Contract([new("item", nested)]));
            left = new Bag { ["item"] = left, ["unexpected"] = d[i] };
            right = new Bag { ["item"] = right, ["unexpected"] = false };
        }
        var type = Translate(nested);
        var x = ConvertValue(left);
        var y = ConvertValue(right);
        var json = JsonProjection.Stringify(type, x).Get();
        var projection = JsonProjection.Project(type, x).Get();
        var text = JsonProjection.Stringify(Ty.Json, projection).Get();
        Law(20, () => text == json && json == JsonSerializer.Serialize(Interpreter.Project(nested, left)));
        Law(21, () => text == JsonProjection.Stringify(Ty.Json, JsonProjection.Project(type, y).Get()).Get());
    }
}
