using System.Text.Json;
namespace Caldril.Shapes;

public static class JsonProjection
{
    public static Answer CanProject(Ty view)
    {
        HashSet<Ty> seen = [];
        var trail = new Trail();
        Issue? Validate(Ty t, string path)
        {
            if (t.Recursive)
            {
                if (!seen.Add(t)) return null;
                trail.Step();
            }
            foreach (var a in t.Arms)
            {
                if (a is View v)
                {
                    if (Runtime.CanEnumerate(v).Error is Issue denied) return denied with { Path = path };
                    foreach (var m in v.Ordered)
                        if (m.Own && m.Key.Kind == KeyKind.Text &&
                            Validate(m.Type, path + "." + m.Key) is Issue e) return e;
                    if (v.Tail.Value != null && Validate(v.Tail.Value, path + ".*") is Issue d) return d;
                }
                else if (a is Sequence s)
                {
                    if (Validate(s.Item, path + "[]") is Issue err) return err;
                }
                else if (a != Ty.Undefined && !Safety.Subset(a, Ty.Json))
                    return new(a == Ty.Unknown || a == Ty.Object ? Reason.Visibility : Reason.NoJson,
                        path, a, Ty.Json, "Choose a view with a JSON representation.");
            }
            return null;
        }
        if (view == Ty.Undefined || view == Ty.Never)
            return Answer.Refuse(new(Reason.NoJson, "$", view, Ty.Json, "The root must have a JSON representation."));
        if (Validate(view, "$") is Issue issue) return Answer.Refuse(issue);
        return Answer.Check(view, TestKind.Project, "Check visible values and reject cycles on the active path.");
    }

    public static Outcome<object?> Project(Ty view, object? value) => Traverse(view, value, null);
    public static Outcome<string> Stringify(Ty view, object? value)
    {
        using var stream = new MemoryStream();
        using var writer = new Utf8JsonWriter(stream);
        var result = Traverse(view, value, writer);
        if (result.Error != null) return new(null, result.Error);
        writer.Flush();
        return new(System.Text.Encoding.UTF8.GetString(stream.ToArray()));
    }

    private static Outcome<object?> Traverse(Ty view, object? value, Utf8JsonWriter? writer)
    {
        if (CanProject(view).Error is Issue denied) return new(null, denied);
        if (view == Ty.Json && Runtime.Failure(view, value) is Issue invalid) return new(null, invalid);
        List<(object Value, Ty View)> active = [];
        Dictionary<Slot, object?> reads = [];
        Outcome<object?> Visit(Ty t, object? item, string path)
        {
            Outcome<object?> Bad(Reason reason, string message) =>
                new(null, new(reason, path, Runtime.Actual(item), t, message));
            if (item is not Obj and not object?[])
            {
                if (item is Special || item is double d && !double.IsFinite(d))
                    return Bad(Reason.NoJson, "No JSON representation.");
                if (Runtime.Failure(t, item, path) is Issue e) return new(null, e);
                if (writer != null) JsonSerializer.Serialize(writer, item);
                return new(item);
            }
            if (active.Any(p => ReferenceEquals(p.Value, item) && Algebra.Observational(p.View, t)))
                return Bad(Reason.Cycle, "Repeated object and view on this JSON path.");
            active.Add((item, t));
            try
            {
                if (item is object?[] array)
                {
                    var sequences = t.Arms.Where(a => a == Ty.Json || a is Sequence && Runtime.Fits(a, item))
                        .Select(a => a is Sequence s ? s.Item : Ty.Json).ToArray();
                    if (sequences.Length == 0) return new(null, Runtime.Failure(t, item, path));
                    var element = Ty.Or(sequences);
                    var output = new object?[array.Length];
                    writer?.WriteStartArray();
                    for (int i = 0; i < array.Length; i++)
                    {
                        var child = Visit(element, array[i], $"{path}[{i}]");
                        if (child.Error != null) return child;
                        output[i] = child.Value;
                    }
                    writer?.WriteEndArray();
                    return new(output);
                }
                var objects = Ty.Or(t.Arms.Where(a => a is View || a == Ty.Json)
                    .Select(a => a == Ty.Json ? new View([], Tail.Dictionary(Ty.Json)) : a));
                var listing = Runtime.Enumerate(objects, item);
                if (listing.Error is Issue failure) return new(null, failure with { Path = path + failure.Path[1..] });
                var copy = new Obj();
                writer?.WriteStartObject();
                foreach (var entry in listing.Get().Entries)
                {
                    if (entry.Key.Kind != KeyKind.Text) continue;
                    if (!reads.TryGetValue(entry.Slot, out var data))
                        reads.Add(entry.Slot, data = entry.Slot.Read());
                    if (data is Special.Undefined) continue;
                    writer?.WritePropertyName(entry.Key.Name);
                    var child = Visit(entry.View, data, path + "." + entry.Key);
                    if (child.Error != null) return child;
                    if (writer == null) copy.Put(entry.Key, child.Value);
                }
                writer?.WriteEndObject();
                return new(copy);
            }
            finally { active.RemoveAt(active.Count - 1); }
        }
        return Visit(view, value, "$");
    }
}
