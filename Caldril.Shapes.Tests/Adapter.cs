using Caldril.Shapes.Model;
namespace Caldril.Shapes.Tests;

internal static partial class Tests
{
    static Ty Translate(Domain d) => Ty.Or(d.Choices.Select<object?, Ty>(x => x switch
    {
        null => Ty.Null,
        Token.Undefined => Ty.Undefined,
        Token.Function => Ty.Function,
        Token.Symbol => Ty.Symbol,
        Type p when p == typeof(object) => Ty.Unknown,
        Type p when p == typeof(int) => Ty.Number,
        Type p when p == typeof(string) => Ty.String,
        Type p when p == typeof(bool) => Ty.Boolean,
        Contract c => Translate(c),
        // The model has no writes to arrays, so its arrays are readonly.
        Domain item => new Sequence(Translate(item), true),
        _ => Ty.Lit(x)
    }));
    static View Translate(Contract c, bool write = false)
    {
        var excluded = (c.Missing ?? []).ToDictionary(k => new Key(k), _ => Exclusion.Absent);
        foreach (var k in c.Hidden ?? []) excluded.Add(k, Exclusion.Unstated);
        return new(c.Fields.Select(f => new Member(f.Name, Translate(f.Values), f.Optional, !f.Writable,
            f.Method ? MemberKind.Method : MemberKind.Data)),
            c.Closed ? Tail.Exact : c.Others == null ? Tail.Open : Tail.Dictionary(Translate(c.Others), write), excluded);
    }
    static object? ConvertValue(object? x) => x switch
    {
        Token token => Enum.Parse<Special>(token.ToString()),
        Bag bag => Translate(bag),
        object?[] arr => arr.Select(ConvertValue).ToArray(),
        _ => x
    };
    static Obj Translate(Bag b) => b.Aggregate(new Obj(), (o, p) => o.Put(p.Key, ConvertValue(p.Value)));
    static bool Same(Obj actual, Bag expected, bool order = true) =>
        (!order || actual.Keys.Select(k => k.Name).SequenceEqual(expected.Keys)) &&
        actual.Keys.Count() == expected.Count && expected.All(p => actual.Has(p.Key) &&
            (p.Value is Bag nested ? actual[p.Key].Data is Obj obj && Same(obj, nested) : Equals(actual[p.Key].Data, ConvertValue(p.Value))));
    static bool Equal(Obj a, Obj b, bool order = true) => (!order || a.Keys.SequenceEqual(b.Keys)) &&
        a.Keys.ToHashSet().SetEquals(b.Keys) && a.Keys.All(k => Equals(a[k].Data, b[k].Data));
}
