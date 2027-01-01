using Caldril.Shapes.Model;
namespace Caldril.Shapes.Tests;

internal static partial class Tests
{
    static void Compare(Decision expected, Answer actual, bool finite = true)
    {
        Assert(expected.Verdict.ToString() == actual.Status.ToString(), $"{expected} vs {actual}");
        Assert(expected.Reason == actual.Error?.Reason.ToString(), $"{expected} vs {actual}");
        Assert(actual.Rule.Length > 0 && (actual.Status == Status.Check) == (actual.Test != null));
        decisions[(int)actual.Status]++;
        if (finite) exhaustive++;
    }

    static void Observe(Answer answer, object? value, string? path, string? category, bool finite = true)
    {
        if (finite) exhaustive++;
        if (answer.Status == Status.Proven) { Assert(path == null); return; }
        if (answer.Status != Status.Check) return;
        var result = answer.Test!.Run(value);
        Assert(result?.Path == path && result?.Reason.ToString() == category, $"Expected {path} {category}, got {result}");
        if (result == null) passedChecks++; else failedChecks++;
    }

    static void Differential(bool extended)
    {
        law = 0;
        Nested();
        Domain[] regions = [Domain.Numeric,Domain.Text,new(0),new("a"),new(true),new(typeof(bool)),
            new((object?)null),new(Token.Undefined),Domain.Any,new(typeof(int),Token.Undefined),new(false,true)];
        if (extended) regions = [..regions,..Enumerable.Range(1,63).Select(mask =>
            new Domain(new object?[]{ 1,2,"x","y",null,false }.Where((_,i) => (mask & 1<<i) != 0).ToArray()))];
        foreach (var x in regions)
            foreach (var y in regions)
            {
                var answer = Safety.Assign(Translate(x), Translate(y));
                Compare(Search.Classify(x, y), answer);
                foreach (var item in Search.Regions([x, y]).Where(x.Accepts))
                {
                    var ok = y.Accepts(item);
                    Observe(answer, ConvertValue(item), ok ? null : "$", ok ? null : "Incompatible");
                }
            }

        List<Contract> rows = [new([],true),new([]),new([],false,Domain.Numeric),
            new([],false,Domain.Numeric,["x"]),new([],false,Domain.Numeric,null,["x"])];
        foreach (var d in regions.Take(extended ? 12 : 4))
            foreach (bool closed in new[] { false, true })
                foreach (bool optional in new[] { false, true })
                    rows.Add(new([new("x", d, optional)], closed));
        foreach (var from in rows)
            foreach (var to in rows)
            {
                var expected = Search.Classify(from, to);
                var a = Translate(from);
                var b = Translate(to);
                var answer = Safety.Assign(a, b);
                try
                {
                    Compare(expected, answer);
                    // Nobody else holds a new object, so what a check finds out stays true.
                    var made = Safety.Assign(a, b, fresh: true);
                    Compare(Search.Classify(from, to, fresh: true), made);
                    foreach (var bag in Search.Objects([from, to]).Where(x => Interpreter.Reject(from, x) == null))
                    {
                        var rejection = Interpreter.Reject(to, bag);
                        Observe(answer, Translate(bag), rejection?.Path, rejection?.Reason);
                        Observe(made, Translate(bag), rejection?.Path, rejection?.Reason);
                    }
                }
                catch { Console.Error.WriteLine($"{a} -> {b}, rows {rows.IndexOf(from)} -> {rows.IndexOf(to)}"); throw; }
            }

        foreach (var source in regions.Take(6))
            foreach (var target in regions.Take(6))
                foreach (bool write in new[] { false, true })
                    foreach (bool fresh in new[] { false, true })
                    {
                        var from = new Contract([new("x", source, Writable: write)], true);
                        var to = new Contract([new("x", target, Writable: true)]);
                        Compare(Search.Classify(from, to, fresh), Safety.Assign(Translate(from), Translate(to), fresh));
                        var dictionary = new Contract([], Others: target);
                        Compare(Search.Classify(from, dictionary, fresh, write), Safety.Dictionary(Translate(from), Translate(target), write, fresh));
                    }

        Contract[] arms = [new([new("a",Domain.Numeric)]),new([new("b",Domain.Text,true)]),
            new([new("b",Domain.Numeric),new("a",Domain.Numeric)]),new([new("a",Domain.Numeric)],true),
            new([],false,Domain.Any,["b"]),new([],false,Domain.Numeric,null,["a"])];
        var candidates = extended ? arms : arms[..3];
        var expressions = candidates.Select(c => (Ty)Translate(c)).ToList();
        expressions.Add(Ty.Or(expressions[0], expressions[1]));
        expressions.Add(Ty.Or(expressions[0], expressions[2]));
        if (extended) expressions.Add(Ty.Or(expressions[2], expressions[4]));
        foreach (var left in expressions)
            foreach (var middle in expressions)
                foreach (var right in expressions)
                {
                    exhaustive++;
                    var a = Algebra.Join(Algebra.Join(left, middle), right);
                    var b = Algebra.Join(left, Algebra.Join(middle, right));
                    Assert(Algebra.Structural(a, b), $"{left}, {middle}, {right} -> {a} vs {b}");
                }
        foreach (var x in candidates)
            foreach (var y in candidates)
            {
                Ty union = Ty.Or(Translate(x), Translate(y));
                var shape = Algebra.Remove(union, true);
                foreach (var bag in Search.Objects([x, y]))
                {
                    foreach (var data in new[] { bag, bag.Reverse().Aggregate(new Bag(), (s, p) => s.Set(p.Key, p.Value)) })
                    {
                        exhaustive++;
                        var expected = Interpreter.See([x, y], data);
                        var actual = Runtime.Copy(union, Translate(data));
                        Assert(expected.Reason == actual.Error?.Reason.ToString() && expected.Path == actual.Error?.Path);
                        if (expected.Data != null)
                        {
                            Assert(Same(actual.Get(), expected.Data), $"{union}, {string.Join('/', data)}, want {string.Join('/', expected.Data)}, got {string.Join('/', actual.Get().Keys)}");
                            Assert(Runtime.Fits(shape, actual.Get()), $"{union} -> {shape}, {string.Join(',', actual.Get().Keys)}");
                            Assert(Equal(actual.Get(), Runtime.Copy(union, actual.Get()).Get()));
                            Assert(Runtime.Enumerate(shape, actual.Get()).Get().Keys.SequenceEqual(actual.Get().Keys));
                        }
                    }
                }
            }
    }
}
