namespace Caldril.Shapes.Model;

public static class Search
{
    // A representative for each literal, plus a fresh inhabitant of each primitive region.
    public static IEnumerable<object?> Regions(IEnumerable<Domain> domains, int depth = 1)
    {
        var all = domains.SelectMany(d => d.Choices).ToArray();
        var literals = all.Where(x => x is string or bool or int).Distinct().ToList();
        var fresh = "other";
        while (literals.Contains(fresh)) fresh += "_";
        int n = 0;
        while (literals.Contains(n)) n++;
        foreach (var x in literals.Concat([n, fresh, true, false, null, Token.Undefined, Token.Function, Token.Symbol]).Distinct())
            yield return x;
        if (depth <= 0) yield break;
        var rows = all.OfType<Contract>().ToArray();
        if (rows.Length == 0) yield return new Bag();
        else foreach (var sample in Objects(rows, depth - 1)) yield return sample;
    }

    public static IEnumerable<Bag> Objects(Contract[] contracts, int depth = 1)
    {
        var names = contracts.SelectMany(r => r.Fields.Select(f => f.Name).Concat(r.Hidden ?? []).Concat(r.Missing ?? []))
            .Distinct().ToList();
        var extra = "extra";
        while (names.Contains(extra)) extra += "_";
        names.Add(extra);
        IEnumerable<Bag> Expand(int index)
        {
            if (index == names.Count) { yield return new Bag(); yield break; }
            var key = names[index];
            var constraints = contracts.Select(c => c.Find(key)?.Values ?? c.Others).OfType<Domain>();
            var values = Regions(constraints, depth).ToArray();
            foreach (var smaller in Expand(index + 1))
            {
                yield return smaller;
                foreach (var value in values)
                {
                    Bag next = new() { [key] = value };
                    foreach (var item in smaller) next.Add(item.Key, item.Value);
                    yield return next;
                }
            }
        }
        return Expand(0);
    }

    public static Decision Classify(Contract from, Contract to, bool fresh = false, bool writableDictionary = false)
    {
        if ((to.Others != null || to.Closed) && !from.Closed &&
            (from.Others == null || (from.Hidden ?? []).Any(k => !(to.Hidden ?? []).Contains(k)))) return new(Verdict.Refused, "Visibility");
        if (writableDictionary && !fresh) return new(Verdict.Refused, "SharedWrite");
        foreach (var field in to.Fields)
        {
            foreach (var nested in field.Values.Choices.OfType<Contract>())
            {
                var sources = from.Find(field.Name)?.Values ?? from.Others ?? Domain.Any;
                if ((nested.Others != null || nested.Closed) && sources.Choices.Any(c =>
                    c is Type t && t == typeof(object) || c is Contract { Closed: false, Others: null }))
                    return new(Verdict.Refused, "Visibility");
            }
        }
        foreach (var f in to.Fields.Where(f => f.Writable && !fresh))
        {
            var source = from.Find(f.Name);
            if (source == null || !source.Writable || f.Optional && !source.Optional ||
                Regions([source.Values, f.Values]).Any(x => source.Values.Accepts(x) != f.Values.Accepts(x)))
                return new(Verdict.Refused, "SharedWrite");
        }
        List<Bag> passed = [], failed = [];
        var bounded = new[] { from, to }.Any(r => r.Fields.Any(f => f.Values.Choices.Any(x => x is Contract or Domain))
            || r.Others?.Choices.Any(x => x is Contract or Domain) == true);
        foreach (var bag in Objects([from, to]))
        {
            if (Interpreter.Reject(from, bag) != null) continue;
            (Interpreter.Reject(to, bag) == null ? passed : failed).Add(bag);
        }
        bool pass = passed.Count > 0, fail = failed.Count > 0;
        // Another holder can turn any object of the source into any other. If nobody else holds
        // the outer object, only the objects inside it can still change.
        if (pass && fail) return !fresh || passed.Any(p => failed.Any(q => Reaches(p, q)))
            ? new(Verdict.Refused, "Transient", bounded) : new(Verdict.Check, null, bounded);
        if (!pass && !fail) return new(Verdict.Unexamined);
        if (pass) return new(bounded ? Verdict.Unexamined : Verdict.Proven, null, bounded);
        if (bounded) return new(Verdict.Unexamined, null, true);
        return new(Verdict.Refused, to.Fields.Any(f => !f.Optional && (from.Closed && from.Find(f.Name) == null || (from.Missing ?? []).Contains(f.Name)))
            ? "Missing" : "Incompatible");
    }

    private static bool Reaches(Bag now, Bag later) => now.Count == later.Count && now.All(p =>
        later.TryGetValue(p.Key, out var next) &&
        (Equals(p.Value, next) || p.Value is Bag && next is Bag || p.Value is object?[] && next is object?[]));

    // An object of a union belongs to one arm for good, and can become anything that arm allows.
    // Each arm must then be all inside one arm of the target, or all outside the target.
    public static Decision Classify(Contract[] from, Contract[] to)
    {
        bool pass = false, fail = false;
        var objects = Objects([.. from, .. to]).ToArray();
        foreach (var arm in from)
        {
            var own = objects.Where(o => Interpreter.Reject(arm, o) == null).ToArray();
            if (own.Length == 0) continue;
            if (to.Any(t => own.All(o => Interpreter.Reject(t, o) == null))) pass = true;
            else if (own.All(o => to.All(t => Interpreter.Reject(t, o) != null))) fail = true;
            else return new(Verdict.Refused, "Transient");
        }
        return pass ? new(fail ? Verdict.Check : Verdict.Proven) : new(Verdict.Refused, "Incompatible");
    }

    public static Decision Classify(Domain source, Domain target)
    {
        if (source.Choices.Concat(target.Choices).Any(x => x is Contract or Domain)) return new(Verdict.Unexamined);
        var hits = Regions([source, target]).Where(source.Accepts).Select(target.Accepts).Distinct().ToArray();
        return hits.Length switch
        {
            0 => new(Verdict.Unexamined),
            2 => new(Verdict.Check),
            _ => hits[0] ? new(Verdict.Proven) : new(Verdict.Refused, "Incompatible")
        };
    }
}
