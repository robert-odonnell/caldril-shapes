# Caldril.Shapes and Caldril.Storage

**Accepted production baseline** — [symbolic composition and demand-driven evaluation](SYMBOLIC.md). [Standalone managed storage](STORAGE.md) supports grouped materialisation plans. The [decision record](PLAN.md#production-baseline-and-readiness) tracks remaining exponential searches as workload-driven performance work.

caldril-compiler describes types with Caldril.Shapes, and its level 1 interpreter stores objects in Caldril.Storage.

See [session reuse, diagnostics and workload results](SESSIONS.md) for bounded query sharing and [layout selection](STORAGE.md#representation-and-plans) for indexed, fixed and dictionary storage.

Standalone .NET 10 solution. No compiler, VM or module dependencies. The algebra has no storage dependency. The SDK selection in `global.json` allows installed .NET 10 feature bands.

| Project | Responsibility |
|---|---|
| Caldril.Shapes | Immutable type descriptions, ordered views, symbolic operations, checks, abstract flow and a small executable object representation |
| Caldril.Shapes.Model | Independent executable interpreter over dictionaries, field contracts and finite witnesses |
| Caldril.Shapes.Tests | Adapters, regressions, numbered laws, generated and differential cases |
| Caldril.Storage | Stable object references, shared layouts, relocation and copy plans |
| Caldril.Storage.Model | Independent integer-indexed graph with ordered association lists |
| Caldril.Storage.Tests | Identity, aliasing, order, graph differential checks and storage regressions |

## Recursive objects

```csharp
using Caldril.Shapes;
using Caldril.Storage;

var definition = new Definition("Node");
var node = definition.Of();
definition.Be(new View([
    new("value", Ty.Number), new("next", node, Optional: true)
]));
var store = new Store();
var layout = store.Layout("next", "value");
var n = store.Allocate(layout);
store.Put(n, "value", 1);
store.Put(n, "next", n);
var plan = store.PlanCopy(layout, node);
var copy = store.Execute(plan, n).Get();
// copy != n, ReferenceEquals(copy["next"].Data, n)
```

See [recursive semantics](SEMANTICS.md#types-that-mention-themselves) for the different rules governing fitting, copying and projection.

## Run from the solution directory

```powershell
dotnet build Caldril.Shapes.slnx -c Release
dotnet run --project Caldril.Storage.Tests -c Release --no-build
dotnet run --project Caldril.Shapes.Tests -c Release --no-build -- --recursive
dotnet run --project Caldril.Shapes.Model -c Release --no-build
dotnet run --project Caldril.Shapes.Tests -c Release --no-build
dotnet run --project Caldril.Shapes.Tests -c Release --no-build -- --extended --seed 24122026
dotnet run --project Caldril.Shapes.Tests -c Release --no-build -- --seed 24122026 --case 12
dotnet run --project Caldril.Shapes.Tests -c Release --no-build -- --mix "0,1"
dotnet run --project Caldril.Shapes.Tests -c Release --no-build -- --mix "9,6,15"
```

The test project is a dependency-free console runner. Use `dotnet run` to execute it. Failures exit nonzero. Case numbers start at zero and are independent of profile. A generated failure prints its seed, index and reduced input. The shrinker tries smaller byte values in each position while preserving the failing assertion. Add a minimised example to the test project. Extend the finite domains in `Differential.cs` or the generator in `Laws.cs`. Keep expected results in the model and translations in `Adapter.cs`.

The extended profile also crosses 16 operand recipes in every position. The runner prints the operand index and each law's matrix count. Replay an ordered pair or triple with `--mix` and the indices printed on failure. The two examples above reproduce the Exact/Open ordering regression and a dictionary union followed by explicit undefined and a generic join.

## Focused verification

```powershell
dotnet run --project Caldril.Shapes.Tests -c Release --no-build -- --composition
dotnet run --project Caldril.Shapes.Tests -c Release --no-build -- --precision --extended
./Caldril.Shapes.Tests/Mutations.ps1
```

The composition run counts order changes separately from structural checks. The precision run checks exact finite images of union copies and optional positions. The PowerShell script builds isolated source snapshots under ignored `obj/`, restores each changed file and checks its hash. It cleans build outputs but retains the snapshots. The normal seeded profiles also run the 14-step formulas and nested dictionary tests. Use `--case` to replay a particular formula.

## Deferred shape algebra

Use [symbolic composition](SYMBOLIC.md) to ask a question without building a complete ordered description. `Symbolic.Remove` means materialising rest. `Symbolic.Bind` retains the formula through partial or complete substitution.

```csharp
var expression = Symbolic.Join(Symbolic.Remove(source, "tag"), additions);
var evaluator = new Evaluator(allowance: 10_000);
var member = evaluator.Member(expression, "x");
var assignment = evaluator.Assignable(expression, target);
var membership = evaluator.Contains(expression, candidate);
if (membership is Deferred<bool> { Reason: Pending.Budget } pending)
    membership = new Evaluator(100_000).Evaluate(pending.Question);
```

Check `Resolved<T>.Evidence.Status` before using the answer. Each request has its own allowance. Use `Runtime.Covers(view, obj)` for an unbudgeted coverage check on a concrete view. See [query measurements](SYMBOLIC.md#membership-measurements) and [raw CSV](QUERY-COSTS.csv).

```powershell
dotnet run --project Caldril.Shapes.Tests -c Release --no-build -- --queries
dotnet run --project Caldril.Shapes.Tests -c Release --no-build -- --query-cost
```

### Preparing a reusable plan

```csharp
var store = new Store();
var left = new View([new("x", Ty.Number), new("tag", Ty.String)]);
var right = new View([new("y", Ty.Number)]);
var expression = Symbolic.Join(Symbolic.Remove(left, "tag"), right);

var a = store.Allocate(store.Layout("tag", "x"));
a.Put("x", 1).Put("tag", "old");
var b = store.Allocate(store.DictionaryLayout);
b.Put("y", 2);

if (store.Prepare(expression, 10_000) is Resolved<MaterialisationPlan> ready
    && ready.Evidence.Status == Status.Proven)
{
    var result = store.Execute(ready.Value, a, b).Get(); // x, y
}
```

`Describe` requests the complete description. `Enumerate` and `Project` observe a supplied result value. `Prepare` and `Execute` take an expression and its input values respectively. See [evaluation strategies](SYMBOLIC.md) and [measured workloads](DEFERRED.md).

```powershell
dotnet run --project Caldril.Shapes.Tests -c Release --no-build -- --deferred
dotnet run --project Caldril.Shapes.Tests -c Release --no-build -- --deferred-cost
dotnet run --project Caldril.Storage.Tests -c Release --no-build -- --storage-cost
```

## Original union cost investigation

[Timing and allocations](UNION-COSTS.md) · [Raw samples by family and size](UNION-COSTS.csv) · [Storage readiness obligations](STORAGE.md)

The `--cost` profile compares eager copy descriptions with a test-only symbolic membership query. It has its own measurement stop conditions and runs independently of the law profiles. See the investigation for reproduction and limits.

## Compiler optimisation constraint

Law 7 permits structural reasoning about grouped joins. Reassociating spreads or eliminating an intermediate allocation requires preserving observable behaviour, including enumeration order. See the [dictionary counterexample and expected outputs](SEMANTICS.md#law-7-and-spread-optimisation).

## Using the library

```csharp
using Caldril.Shapes;

var user = new Obj().Put("name", "Robert").Put("secret", "hidden");
var visible = new View([new("name", Ty.String)]);
var copy = Runtime.Copy(visible, user).Get();
var shape = Algebra.Remove(visible, rest: true);
var conversion = Safety.Dictionary(shape, Ty.String);
var json = JsonProjection.Stringify(visible, user).Get();
```

Use `Algebra` for pure type transformations. `Prepare` supplies a plan for operations on operands. `Safety.Assign` and `Safety.Dictionary` decide whether a conversion is permitted. `Safety.AssignWhere` is `Assign` for a caller that knows what the program writes: two names for one object that could write different things are no harm where neither does. Run a Check's `Test.Run` on the value and stop on any issue. A Refused result cannot be repaired by running a check. Runtime consumers return an outcome carrying a structured failure. `Get()` is a convenience for an expected success.

A `View` indexes a `Shape` and carries its permutation. Nested members carry their own descriptions. Use `Structural` or `Observational` explicitly. The latter recognises equal ordered descriptions modulo union permutation and duplicate arms. It is a sufficient criterion for safe replacement. `Variable("$")` inside a Map template stands for the present member type. Supply type and key environments to `Substitute`.

`Binding.Assign` models the transfer after assignment is permitted. `CheckedAssignment` combines validation and transfer. `Flow.Split` describes continuations. `Flow.Evaluate` accepts abstract leaf outcomes in execution order, short-circuits and validates reached positive claims. The caller supplies branch reachability and alias invalidations.

See [plan and law matrix](PLAN.md), [semantic decisions and counterexamples](SEMANTICS.md) and [verification evidence](VERIFICATION.md).
