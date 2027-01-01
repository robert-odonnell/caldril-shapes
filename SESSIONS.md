# Query reuse and diagnostics

## Public contract

`Evaluator` remains the default for one-off questions. Use a `QuerySession` when the caller owns a set of immutable expressions that recur. A session is for one owner at a time. Give separate workers separate sessions.

```csharp
using Caldril.Shapes;

var session = new QuerySession(capacity: 32, allowance: 10_000);
var template = Symbolic.Copy(new Variable("T"));
var row = new View([new("id", Ty.Number)]);
var bound = session.Bind(template, "T", row);
var question = new MemberQuery(bound, "id");
var result = session.Evaluate(question);
if (result is Deferred<ReadSummary> { Reason: Pending.Budget } pending)
    result = pending.Retry(100_000);
if (result is Resolved<ReadSummary> resolved)
{
    if (resolved.Evidence.Error is Issue issue)
        Console.WriteLine(issue.Explain());
    else
        Console.WriteLine(resolved.Value.Present);
}
session.Clear();
```

* The session retains successful member answers, prepared materialisation plans and single-parameter substitutions. Keys use expression identity, the query kind and member key, or the template, parameter name and type argument. Reusing a substituted tree therefore also allows a subsequent query to hit. General binding with multiple parameters or key arguments remains available through `Symbolic.Bind`.
* Expressions containing references bypass sharing. Their definitions can be supplied lazily. All questions about runtime values bypass sharing, including membership, coverage, listing and projection. Prepared plans capture descriptions only. Each execution observes the current slots and reads the getters again.
* Capacity counts entries across all three uses. Zero disables sharing. Eviction is first in, first out. Hits do not extend an entry's lifetime. `Clear()` releases entries and resets the hit count. A single entry can retain a large graph. Callers needing a strict byte limit should disable sharing. Other owners, including definition instance tables, can keep graphs alive independently.
* The allowance is fixed for the lifetime of a session and applies separately to each evaluation. A hit reports the original logical work. Inspect `Hits` for reuse. The allowance does not meter binding, getters, all JSON traversal or execution of a prepared plan. No refusal or pending answer is cached.
* `Deferred<T>.Retry(allowance)` starts the same question again with a fresh meter. It observes current values, including any writes since the first attempt. Retrying a missing argument requires supplying it first. Budget exhaustion reports the query, work spent and the next metered operation. A deferred answer cannot justify a semantic decision.
* `Issue.Explain()` includes the path, expected and actual types and the existing reason. For programmatic decisions use `Reason`, `Path`, `Expected` and `Actual`. Text and timing are diagnostic. A whole-ownership assignment between incompatible postcode fields reports `Incompatible at $.customer.address.postcode. Expected String, received Number.` followed by the rule's advice.

## Workloads

The [session CSV](SESSION-COSTS.csv) compares capacity 0 with 32 on the same expressions. Results measure steady state after warm-up. Each time is the median of five calibrated batches in microseconds. Allocations use current-thread counters in bytes per call. The work column reports the final query's logical cost. In the table a pair of byte counts follows the same order as the timing columns.

|Question|Disabled µs|32 entries µs|Bytes per call|Hits in 32 calls|
|---|---:|---:|---:|---:|
|Shared id across 256 message variants|53.858|0.026|117672 / 40|32|
|Prepare a copy of those variants|18.917|0.022|59896 / 24|32|
|Same member with only 50 work units|3.553|3.821|2400 / 2400|0|
|Bind then read through 48 modifiers|4.449|0.087|14800 / 80|64|
|24 rest and overwrite steps|3.007|0.027|10512 / 40|32|
|Cycle through eight saved edits|3.628|0.028|10896 / 40|32|
|Construct a new root each edit|3.673|3.464|10960 / 10960|0|
|Check 1,024 mixed dictionary values|292.300|494.967|1081400 / 1081400|0|
|Check a mutually recursive pair|0.790|0.822|1912 / 1912|0|

The 50-unit case deferred in both modes. All other rows resolved. The generic workload gets two hits per call. Reconstructing an identical root misses. The two value checks take the same evaluator path in both modes and have equal allocation and logical costs. The dictionary timing difference reversed in three of four additional processes. Those runs measured 312–349 µs disabled and 279–371 µs enabled, with zero hits throughout. There is no consistent speed advantage for this workload.

The process peak working set was 51,089,408 bytes for the whole run. The CSV's final column is the largest managed heap increase sampled after individual calls in a separate 32-call window following a full collection. It includes uncollected garbage, can miss peaks within calls and varies with collection timing. Weak-reference tests check retention after eviction and clearing independently.

Use explicit sharing when revisiting expressions. The measurements give no reason to globally intern all constructed types. Structural interning would need to account for order, reservation evidence, reference identity and lifetime. See also [layout measurements](DEFERRED.md#storage).

## Reproduction

```powershell
dotnet build Caldril.Shapes.slnx -c Release
$env:DOTNET_TieredCompilation = '0'
dotnet Caldril.Shapes.Tests/bin/Release/net10.0/Caldril.Shapes.Tests.dll --session-cost
dotnet Caldril.Shapes.Tests/bin/Release/net10.0/Caldril.Shapes.Tests.dll --deferred --seed 24122026
dotnet Caldril.Storage.Tests/bin/Release/net10.0/Caldril.Storage.Tests.dll
```
