using Caldril.Shapes;
using Caldril.Storage;
using Caldril.Storage.Model;
using System.Runtime.CompilerServices;

static void Check(bool condition, [CallerArgumentExpression(nameof(condition))] string? expression = null)
{
    if (!condition) throw new InvalidOperationException(expression);
}
static string Names(Obj obj) => string.Join(",", obj.Keys);
var store = new Store();
Check(new Property(double.NaN, Attributes.None).Allows(new(double.NaN, Attributes.None)));
Check(!new Property(0d, Attributes.None).Allows(new(-0d, Attributes.None)));
Check(!new Property(1d, Attributes.None).Allows(new(1d, Attributes.Writable)));
if (args.Contains("--storage-cost"))
{
    StorageCost.Measure(store);
    return;
}
ObjectRef Make(params (string Key, object? Data)[] entries)
{
    var obj = store.Allocate(store.Layout());
    foreach (var pair in entries) store.Put(obj, pair.Key, pair.Data);
    return obj;
}
Check(!typeof(Graph).Assembly.GetReferencedAssemblies().Any(a => a.Name!.StartsWith("Caldril.")));
Check(!typeof(Obj).Assembly.GetReferencedAssemblies().Any(a => a.Name!.StartsWith("Caldril.Storage")));
var physical = store.Layout("x", "unused", "y");
var value = store.Allocate(physical);
value.Put("y", 2).Put("x", 1);
var x = new Member("x", Ty.Number);
var y = new Member("y", Ty.Number);
var xy = new View([x, y]);
var yx = new View([y, x]);
var dict = new View([], Tail.Dictionary(Ty.Number));
var union = Ty.Or(xy, yx);
Check(!value.Has("unused") && Names(value) == "y,x");
foreach (var view in new Ty[] { xy, yx, dict, union, new View([x]) })
{
    var plain = new Obj().Put("y", 2).Put("x", 1);
    Check(store.Keys(value, view).Get().SequenceEqual(Runtime.Keys(view, plain).Get()));
    Check(JsonProjection.Stringify(view, value).Get() == JsonProjection.Stringify(view, plain).Get());
    var plan = store.PlanCopy(physical, view);
    Check(Names(store.Execute(plan, value).Get()) == Names(Runtime.Copy(view, plain).Get()));
}
Check(store.Copy(value, Ty.Unknown).Error?.Reason == Reason.Visibility);
var fixedPlan = store.PlanCopy(physical, xy);
var alias = value;
store.Relocate(value, store.Layout("y", "x"));
alias.Put("x", 4);
Check((int)store.Execute(fixedPlan, value).Get()["x"].Data! == 4 && Names(value) == "y,x");
try { store.Relocate(value, store.Layout("x")); throw new InvalidOperationException(); }
catch (ArgumentException) { Check(Names(value) == "y,x" && value.Has("y")); }
var refit = store.PlanCopy(value.Layout, Ty.Or(xy, new View([y])));
Check(Names(store.Execute(refit, value).Get()) == "y,x");
alias.Put("x", "bad");
Check(Names(store.Execute(refit, value).Get()) == "y");
Check(store.Execute(fixedPlan, value).Error?.Path == "$.x");
var getter = Make(("y", 2));
getter.Getter("x", Ty.Number, () => { getter.Put("y", 3); return 1; });
var getterPlan = store.PlanCopy(getter.Layout, xy);
Check(store.Keys(getter, xy).Get().Length == 2 && getter["x"].Reads == 0);
Check((int)store.Execute(getterPlan, getter).Get()["y"].Data! == 2 && getter["x"].Reads == 1);

var derived = store.Allocate(store.Layout("x"));
derived.InstanceOf("Derived", "Base").Inherit("size", Ty.Number).Inherit("method", Ty.Function).Put("x", 1);
var asBase = new View([x, new("size", Ty.Number, Kind: MemberKind.ClassAccessor),
    new("method", Ty.Function, Kind: MemberKind.Method)])
{ Lineage = ["Base"] };
var classPlan = store.PlanCopy(derived.Layout, asBase);
var plainCopy = store.Execute(classPlan, derived).Get();
Check(Names(plainCopy) == "x" && !plainCopy.IsInstance("Base") && plainCopy.Inherited("size") == null);
Check(store.Execute(classPlan, plainCopy).Error?.Reason == Reason.Incompatible);
var asData = new View([new("size", Ty.Number)]);
var dataPlan = store.PlanCopy(derived.Layout, asData);
Check(store.Execute(dataPlan, derived).Error is { Reason: Reason.Missing, Path: "$.size" });
store.Relocate(derived, store.Layout("size", "x"));
Check(Runtime.Fits(asBase, derived) && Names(store.Execute(classPlan, derived).Get()) == "x");
derived.Put("size", 2);
Check((int)store.Execute(dataPlan, derived).Get()["size"].Data! == 2);

var definition = new Definition("Node");
var node = definition.Of();
definition.Be(new View([new("next", node), new("other", node)]));
var root = Make();
root.Put("next", root).Put("other", root);
var shallow = store.Copy(root, node).Get();
Check(shallow != root && ReferenceEquals(shallow["next"].Data, root));
Check(ReferenceEquals(shallow["next"].Data, shallow["other"].Data));
store.Relocate(root, store.Layout("other", "next"));
Check(ReferenceEquals(root["next"].Data, root) && Runtime.Fits(node, root));
Check(store.Project(root, node).Error?.Reason == Reason.Cycle);
Check(Names(store.Copy(root, node, "next").Get()) == "other");
var graph = new Graph();
var ids = Enumerable.Range(0, 4).Select(_ => graph.New()).ToArray();
var objects = ids.Select(_ => store.Allocate(store.Layout("b", "a"))).ToArray();
var random = new Random(24122026);
var refs = new View([new("a", Ty.Unknown, true), new("b", Ty.Unknown, true)]);
var plans = objects.Select(o => store.PlanCopy(o.Layout, refs)).ToArray();
var restView = Algebra.Remove(refs, true, "a");
var expressionPlan = Prepare(Symbolic.Join(Symbolic.Remove(refs, "a"), refs));
var operands = new ObjectRef[2];
for (int i = 0; i < 2000; i++)
{
    int from = random.Next(4), to = random.Next(4);
    string field = random.Next(2) == 0 ? "a" : "b";
    graph.Write(ids[from], field, ids[to]);
    objects[from].Put(field, objects[to]);
    if (i % 7 == 0) store.Relocate(objects[from], (i % 4) switch
    {
        0 => store.DictionaryLayout,
        1 => store.Layout("a", "b"),
        2 => store.FixedLayout("b", "a"),
        _ => store.Layout("b", "a")
    });
    var expected = graph.Copy(ids[from], ["a", "b"]);
    var actual = store.Execute(plans[from], objects[from]).Get();
    Check(graph.Names(ids[from]).SequenceEqual(objects[from].Keys.Select(k => k.Name)));
    Check(graph.Names(expected).SequenceEqual(actual.Keys.Select(k => k.Name)));
    foreach (var key in graph.Names(expected))
        Check(ReferenceEquals(actual[key].Data, objects[((Id)graph.Read(expected, key)!).Index]));

    operands[0] = objects[from];
    operands[1] = objects[to];
    var reference = graph.Spread((ids[from], ["b"]), (ids[to], ["a", "b"]));
    var left = Runtime.Copy(refs, operands[0], "a").Get();
    var eager = Runtime.Join(new(restView, left), new(refs, operands[1])).Get();
    var deferred = expressionPlan.Execute(operands).Get();
    var stored = store.Execute(expressionPlan, operands).Get();
    foreach (var copy in new Obj[] { eager, deferred, stored })
    {
        Check(graph.Names(reference).SequenceEqual(copy.Keys.Select(k => k.Name)));
        foreach (var key in graph.Names(reference))
            Check(ReferenceEquals(copy[key].Data, objects[((Id)graph.Read(reference, key)!).Index]));
    }
}

// Reserved optional positions and arm refitting.
var hole = new Member("hole", Ty.Number, true);
var fill = Make(("hole", 3));
var fillView = new View([hole with { Optional = false }]);
void Reservation(Ty view, ObjectRef input, string expected)
{
    var first = new Source(input, view);
    var last = new Source(fill, fillView);
    Check(Names(store.Join(first, last).Get()) == expected);
    var intermediate = store.Copy(input, view).Get();
    Check(Names(store.Join(new(intermediate, Algebra.Remove(view, true)), last).Get()) == expected);
}
Reservation(Ty.Or(new View([new("p", Ty.Number, true), hole, x]), new View([hole, x])), Make(("x", 1)), "hole,x");
Reservation(Ty.Or(new View([x, hole, y]), new View([y, hole, x])), Make(("x", 1), ("y", 2)), "x,y,hole");
Reservation(Ty.Or(new View([hole, x]), new View([hole, y])), Make(("x", 1), ("y", 2)), "x,y,hole");
var one = new Source(Make(("y", 2)), new View([x with { Optional = true }, y]));
var two = new Source(Make(), dict);
var three = new Source(Make(("x", 1)), new View([x]));
Source Merge(Source a, Source b) => new(store.Join(a, b).Get(), Algebra.Join(a.View, b.View));
Check(Names(Merge(Merge(one, two), three).Value) == "y,x");
Check(Names(Merge(one, Merge(two, three)).Value) == "x,y");
Check(Names(store.Join(one, two, three).Get()) == "x,y");
var start = new Source(Make(("x", 1), ("z", "wrong")), Ty.Or(new View([hole, x]), new View([x, new("z", Ty.Number, true)])));
var empty = new Source(Make(), new View([], Tail.Exact));
var end = new Source(fill, fillView);
Check(Names(Merge(Merge(start, empty), end).Value) == "x,hole");
Check(Names(store.Join(start, empty, end).Get()) == "hole,x");
var optional = new View([new("x", Ty.Or(Ty.Number, Ty.Undefined), true)]);
Check((int)store.Join(three, new(Make(), optional)).Get()["x"].Data! == 1);
Check(store.Join(three, new(Make(("x", Special.Undefined)), optional)).Get()["x"].Data is Special.Undefined);
// Laws 37–39. All representations can serve the same plan after alias
// writes and relocation. Both offset layouts can use precomputed offsets.
MaterialisationPlan Prepare(Ty expression) =>
    ((Resolved<MaterialisationPlan>)store.Prepare(expression)).Value;
var fixedLayout = store.FixedLayout("z", "y", "x");
var observed = store.Allocate(fixedLayout);
observed.Put("z", 9).Put("y", 2).Put("x", 1);
var selection = Prepare(Symbolic.Copy(Symbolic.Keep(xy, "x", "y")));
var specialised = store.Specialise(selection, fixedLayout);
var dynamicPlan = store.Specialise(selection, store.DictionaryLayout);
var reused = Prepare(Symbolic.Copy(Ty.Or(xy, new View([y]))));
foreach (var layout in new[] { fixedLayout, store.DictionaryLayout, store.Layout("y", "x", "z"), fixedLayout })
{
    store.Relocate(observed, layout);
    Check(Names(observed) == "z,y,x" && Names(store.Execute(reused, observed).Get()) == "y,x");
    foreach (var plan in new[] { specialised, dynamicPlan })
    {
        Check(Names(store.Execute(plan, observed).Get()) == "x,y");
        observed.Put("x", "changed");
        Check(store.Execute(plan, observed).Error?.Path == "$.x");
        Check(Names(store.Execute(reused, observed).Get()) == "y");
        observed.Put("x", 1);
    }
}
// Law 42. Every ordered subset of four optional fields, including empty.
var candidates = new Key[] { "a", "b", "c", "d" };
var sparse = new View(candidates.Select(k => new Member(k, Ty.Number, true)));
var sparsePlan = Prepare(Symbolic.Copy(sparse));
int orderedCases = 0;
foreach (var layout in new[] { store.FixedLayout(candidates), store.Layout(candidates), store.DictionaryLayout })
{
    var copyPlan = store.Specialise(sparsePlan, layout);
    void Compare(Key[] keys)
    {
        var instance = store.Allocate(layout);
        var plain = new Obj();
        foreach (var key in keys)
        {
            instance.Put(key, 1);
            plain.Put(key, 1);
        }
        if (keys.Length != 0)
        {
            instance.Put(keys[0], 2);
            plain.Put(keys[0], 2);
        }
        Check(instance.Keys.SequenceEqual(keys));
        foreach (var view in new Ty[] { sparse, dict, Ty.Or(sparse, dict) })
        {
            Check(store.Keys(instance, view).Get().SequenceEqual(Runtime.Keys(view, plain).Get()));
            Check(JsonProjection.Stringify(view, instance).Get() == JsonProjection.Stringify(view, plain).Get());
        }
        var expected = Runtime.Copy(sparse, plain).Get();
        var copy = store.Execute(copyPlan, instance).Get();
        Check(copy.Keys.SequenceEqual(expected.Keys) && copy.Keys.All(k => Equals(copy[k].Data, expected[k].Data)));
        orderedCases++;
        foreach (var next in candidates.Except(keys)) Compare([.. keys, next]);
    }
    Compare([]);
}
Check(orderedCases == 195);
var sharedLayout = store.FixedLayout("x", "y");
var stable = store.Allocate(sharedLayout);
var changing = store.Allocate(sharedLayout);
changing.Getter("x", Ty.Number, () => { changing.Put("extra", 0).Put("y", 99); return 1; }).Put("y", 2);
var beforeGrowth = store.PlanCopy(sharedLayout, xy);
Check((int)store.Execute(beforeGrowth, changing).Get()["y"].Data! == 2);
Check(!changing.Layout.IsFixed && stable.Layout == sharedLayout && Names(changing) == "x,y,extra");
Check((int)store.Execute(beforeGrowth, changing).Get()["y"].Data! == 99 && changing["x"].Reads == 2);
var wideKeys = Enumerable.Range(0, 256).Select(i => new Key($"k{i}")).ToArray();
var compact = store.FixedLayout(wideKeys);
var wide = store.Allocate(compact);
foreach (var key in wideKeys.Reverse()) wide.Put(key, null);
wide.Put("k255", wide);
Check(wide.Keys.SequenceEqual(wideKeys.Reverse()) && wide.Layout == compact);
try { store.Relocate(wide, store.FixedLayout("k255")); throw new InvalidOperationException(); }
catch (ArgumentException) { Check(wide.Layout == compact && wide.Keys.Count() == 256); }
wide.Put("extra", 42);
Check(!wide.Layout.IsFixed && wide.Keys.SequenceEqual(wideKeys.Reverse().Append(new Key("extra"))));
Check(ReferenceEquals(wide["k255"].Data, wide));
try { store.FixedLayout([.. wide.Keys]); throw new InvalidOperationException(); }
catch (ArgumentOutOfRangeException) { }
var dynamicValue = store.Allocate(store.DictionaryLayout);
dynamicValue.Put("y", 1).Put("x", 2).Put("y", 3);
Check(dynamicValue.Layout == store.DictionaryLayout && Names(store.Copy(dynamicValue, dict).Get()) == "y,x");
Check(Names(store.Execute(Prepare(Symbolic.Remove(dict, "x")), dynamicValue).Get()) == "y");
Check(ReferenceEquals(store.Execute(Prepare(Symbolic.Copy(node)), root).Get()["next"].Data, root));

// Law 40. Keep grouping and re-fit each intermediate value.
var groupedLeft = Prepare(Symbolic.Join(Symbolic.Join(one.View, two.View), three.View));
var groupedRight = Prepare(Symbolic.Join(one.View, Symbolic.Join(two.View, three.View)));
Check(groupedLeft.OperandCount == 3 && groupedLeft.SingleCopyView == null);
Check(Names(store.Execute(groupedLeft, one.Value, two.Value, three.Value).Get()) == "y,x");
Check(Names(store.Execute(groupedRight, one.Value, two.Value, three.Value).Get()) == "x,y");
var regroup = Prepare(Symbolic.Join(Symbolic.Join(start.View, empty.View), end.View));
Check(Names(store.Execute(regroup, start.Value, empty.Value, end.Value).Get()) == "x,hole");
var log = new List<int>();
ObjectRef Access(int id)
{
    var obj = Make();
    obj.Getter("x", Ty.Number, () => { log.Add(id); return id; });
    return obj;
}
var read = new View([x]);
var sequence = Symbolic.Join(read, Symbolic.Join(read, read));
var readers = new[] { Access(1), Access(2), Access(3) };
Check(store.Prepare(sequence, 0) is Deferred<MaterialisationPlan> && log.Count == 0);
var ordered = Prepare(sequence);
Check((int)store.Execute(ordered, readers).Get()["x"].Data! == 3 && log.SequenceEqual([1, 2, 3]));
log.Clear();
Check(store.Execute(ordered, Make(), readers[1], readers[2]).Error?.Reason == Reason.Missing && log.Count == 0);
// A reusable plan can cross storage representations without retaining a value.
var sharedQueries = new QuerySession(4);
var sharedQuestion = new PreparationQuery(sequence);
var sharedPlan = ((Resolved<MaterialisationPlan>)sharedQueries.Evaluate(sharedQuestion)).Value;
foreach (var representation in new[] { store.FixedLayout("x"), store.Layout("x"), store.DictionaryLayout })
{
    foreach (var reader in readers) store.Relocate(reader, representation);
    var same = ((Resolved<MaterialisationPlan>)sharedQueries.Evaluate(sharedQuestion)).Value;
    Check(ReferenceEquals(sharedPlan, same));
    log.Clear();
    Check((int)store.Execute(same, readers).Get()["x"].Data! == 3 && log.SequenceEqual([1, 2, 3]));
}
Check(sharedQueries.Hits == 3);
Console.WriteLine($"Ordered layout comparisons={orderedCases}");
Console.WriteLine("Storage laws passed. 2,000 graph updates, shallow copies and rest/spread results matched the independent model.");

// The store's empty layout must not root all its successors.
[MethodImpl(MethodImplOptions.NoInlining)]
static WeakReference<Layout> Transient(Store store) => new(store.Layout("fleeting"));
var transient = Transient(store);
GC.Collect(2);
GC.WaitForPendingFinalizers();
GC.Collect(2);
Check(!transient.TryGetTarget(out _));
var replacement = store.Layout("fleeting");
Check(replacement.Offset("fleeting") == 0 && !transient.TryGetTarget(out _));

var peer = Make(("a", 1), ("b", null));
Check(peer.Layout == Make(("a", 0), ("b", 1)).Layout);
Check(peer.Layout.Offset("b") == 1);
var minusZero = store.Create();
Check(minusZero.Define("zero", new(-0d, Attributes.None)));
Check(!minusZero.Define("zero", new(0d, Attributes.None)));
var pair = new Accessors("get", "set");
Check(peer.Define("a", new(null, Attributes.Accessor, pair)));
store.Relocate(peer, store.DictionaryLayout);
store.Relocate(peer, store.FixedLayout("b", "a"));
Check(peer.Own("a")!.Accessors == pair && !peer.Delete("a"));
Check(peer.Delete("b") && peer.Define("b", new(3)));
var huge = store.Create(array: true);
Check(huge.Define("4294967294", new(null)) && huge.Length == uint.MaxValue);
Check(huge.Define("3", new(null, Attributes.None)));
Check(!huge.Define("length", new(1d, Attributes.None)) && huge.Length == 4);
Check(!huge.Define("4", new(null)) && huge.Own("4294967294") == null);

Key KeyOf(string name) => name.StartsWith('@') ? new(name, KeyKind.Symbol) : new(name);
string[] keys = ["0", "2", "1", "01", "-0", "x", "7", "4294967295", "@a", "@b", "length"];
for (int round = 0; round < 200; round++)
{
    Row[] rows = [new(true), new(false), new(true)];
    ObjectRef[] actual = [store.Create(array: true), store.Create(), store.Create(array: true)];
    for (int step = 0; step < 100; step++)
    {
        int index = random.Next(3), other = random.Next(3);
        var a = actual[index];
        var m = rows[index];
        string name = keys[random.Next(keys.Length)];
        Key key = KeyOf(name);
        switch (random.Next(16))
        {
            case 0: Check(a.SetPrototype(actual[other]) == m.Inherit(rows[other])); break;
            case 1 or 2: Check(a.Delete(key) == m.Delete(name)); break;
            case 3 when step > 50:
                if (other == 0) a.PreventExtensions();
                else a.Seal(other == 2);
                m.Close(other != 0, other == 2);
                break;
            default:
                bool accessor = other == 0 && name != "length";
                var flags = name == "length" ? Attributes.Writable : (Attributes)random.Next(8);
                if (accessor) flags = flags & ~Attributes.Writable | Attributes.Accessor;
                var n = (double)random.Next(10);
                Property prop = accessor ? new(null, flags, new(n, n)) : new(n, flags);
                Check(a.Define(key, prop) == m.Define(new(name, n, prop.Writable, prop.Enumerable, prop.Configurable, accessor)));
                break;
        }
        Check(a.Extensible == m.Open && a.OwnKeys().SequenceEqual(m.Ordered.Select(e => KeyOf(e.Name))));
        foreach (string k in keys)
        {
            var got = a.Lookup(KeyOf(k));
            var want = m.Find(k);
            Check(got == null ? want == null : new Caldril.Storage.Model.Entry(k, (double)(got.Accessors?.Get ?? got.Value!),
                got.Writable, got.Enumerable, got.Configurable, got.IsAccessor) == want);
        }
    }
}
Console.WriteLine("20,000 property and array operations matched the independent model.");

var leftRow = store.Create();
var rightRow = store.Create();
for (int i = 0; i < 10_000; i++)
{
    string key = $"key{i}";
    Check(leftRow.Define(key, new(i)));
    Check(rightRow.Define(key, new(-i)));
}
var seenLayout = leftRow.Layout;
int seenOffset = seenLayout.Offset("key7890");
Check(seenLayout == rightRow.Layout && seenLayout.Fields[seenOffset] == "key7890");
Check((int)rightRow.At(seenLayout, seenOffset)!.Data! == -7890);
Check(leftRow.Delete("key7890") && leftRow.At(seenLayout, seenOffset) == null);
Check(leftRow.Define("key7890", new(null, Attributes.Accessor, pair)));
Check(leftRow.At(seenLayout, seenOffset) == null);
Check(leftRow.Layout.Flags("key7890") == Attributes.Accessor);
Check(leftRow.At(leftRow.Layout, seenOffset)!.Data is Accessors accessorPair && accessorPair == pair);

// ArrayBuffer and view bounds, ECMA-262 25.1, 25.3 and 10.4.5.
var shared = new ByteBlock(2, 9, shared: true);
var prefix = shared.Writable;
shared.Grow(8);
prefix[1] = 42;
Check(shared.Bytes.Length == 8 && shared.Bytes[1] == 42 && shared.Bytes[7] == 0);
Check(shared.ViewLength(2, null, 2) == 6);
try { shared.Grow(3); Check(false); } catch (ArgumentOutOfRangeException) { }
try { shared.Detach(); Check(false); } catch (InvalidOperationException) { }

var block = new ByteBlock(6, 10);
block.Writable[3] = 19;
block.Resize(3);
Check(block.ViewLength(2, null, 2) == 0);
Check(block.ViewLength(2, 2, 2) == null);
block.Resize(7);
Check(block.ViewLength(2, 2, 2) == 2 && block.Bytes[3] == 0);
Check(block.ViewLength(2, null, 2) == 4);
block.Detach();
Check(block.Detached && block.ViewLength(0, 0, 1) == null);
var frozenBytes = new ByteBlock(1);
frozenBytes.MakeImmutable();
bool refusedWrite = false;
try { frozenBytes.Writable.Clear(); }
catch (InvalidOperationException) { refusedWrite = true; }
Check(refusedWrite);
