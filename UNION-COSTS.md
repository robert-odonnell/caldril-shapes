# Do we need every joint intersection?

This records the original listing-based experiment. The [follow-up study](SYMBOLIC.md#membership-measurements) includes the production coverage query and repeated workloads.

**No for concrete enumeration and plain copy membership. Some static questions still require joint reasoning.** Keep the source arms, their constraints and the operation as a symbolic expression. Ask what a particular consumer needs before expanding it. The production copy-type builder still expands eagerly. The test-only experiment establishes a narrower result and leaves production policy unchanged.

## A concrete alternative

Suppose nine Open arms each require a distinct numeric field. There are 511 nonempty subsets, but a prospective copy need only have at least one field, all its names among the nine, and every present value numeric. This compact condition exactly describes the possible plain-data bindings. It does not determine which order the source showed.

For a plain shallow copy without removed keys, the prototype retains the source view. Given candidate C, it calls Enumerate(source, C) and requires success and coverage of every occupied key. No getter runs. The criterion follows from two facts.

1. For any actual copy, all arms originally fitting still fit the copied plain data. Their present named fields survived and removing unnamed extras cannot violate them. Those arms collectively cover every copied field.
2. If the candidate fits and every present key is shown, copying the candidate itself witnesses reachability of its bindings. This argument ignores order and uses ordinary data, with no overwritten or removed fields.

The finite image tests compare this predicate with the independent model on 8,280 three-arm cases and 243 four-arm cases. No differences were observed. The four-arm tests compare the two implementations for each candidate and compare the resulting set with the model's reachable outputs. This is evidence for membership, not a general symbolic implementation of the algebra.

## Measurements

A single Release run on .NET 10.0.16, Windows, Intel Core i7-12700H. Numbers are medians. [Full results in microseconds and allocated bytes](UNION-COSTS.csv). Each build starts with a ready source union. Source construction is excluded. The comparison deliberately distinguishes building a complete eager result from preparing a narrower membership query.

|Family|Arms|Eager alternatives|Eager build ms|Eager build MiB|Symbolic preparation ms|Symbolic preparation bytes|
|---|---:|---:|---:|---:|---:|---:|
|Disjoint discriminators|256|256|109.61|83.94|0.134|90,344|
|Independent Open|9|511|136.09|46.53|0.005|3,400|
|Heavily overlapping|9|511|229.12|48.26|0.010|3,904|
|Fully accounted dictionaries|256|256|17.20|5.78|0.152|76,008|
|Nested shared discriminators|28|508|224.88|67.48|0.063|28,232|

Queries reuse the prepared representation. One pair tests a valid object and then the same object with an unexpected string-valued key. Every timed input was checked for the expected outcomes.

|Same family and size|Eager pair ms|Eager bytes|Symbolic pair ms|Symbolic bytes|
|---|---:|---:|---:|---:|
|Disjoint, 256|0.142|48,552|0.397|265,920|
|Independent, 9|1.541|376,184|0.075|28,400|
|Overlapping, 9|2.661|745,112|0.214|53,824|
|Dictionaries, 256|46.661|15,136,208|222.511|61,750,744|
|Nested, 28|1.228|215,624|0.327|126,096|

At nine independent arms even the query was cheaper symbolically. For the large dictionary workload a single symbolic pair cost more than eager preparation and a pair combined. The prototype uses full enumeration, including nested entry descriptions. It is a poor universal replacement for repeated dictionary checks. On disjoint inputs, an explicit list can also pay off if repeatedly queried.

### Where expansion becomes expensive

* Independent and overlapping inputs each produce 2ⁿ−1 alternatives. Moving from eight to nine arms increased independent build time from 25.76 to 136.09 ms and overlapping build time from 61.33 to 229.12 ms. Nine independent arms allocated 48,785,528 bytes for one description.
* Nested inputs have four shared discriminator groups. Growth follows group size. At 24 arms there were 252 alternatives and a 69.43 ms build. At 28 arms there were 508 and a 224.88 ms build.
* Both disjoint and dictionary families yielded one alternative per arm. The former still performs pairwise work. Output count alone misses failed comparisons and equality checks.
* The first sampled sizes above an illustrative 10 ms build budget were 128 disjoint, 8 independent, 7 overlapping, 256 dictionary and 16 nested arms. These are measurements on this host, not cutoffs for the language or compiler. Symbolic queries were measured through 256 arms in all families, including sizes where expansion stopped.

## What to defer

|Consumer|Information needed|
|---|---|
|Concrete keys, spread, rest, projection|Fit the actual input against original arms, resolve the visible set and relative positions, then perform the operation. No powerset.|
|Plain copy membership|Use the coverage predicate above. Keep the candidate's visible bindings separate from order.|
|A particular member or discriminant|Restrict to arms relevant to that observation and carry their guards. Retain correlations with required companions and exclusions.|
|Rest or overwritten Join output membership|Retain the expression. A removed discriminator or overwritten value may need a witness in the input. Testing the output as the original source would be unsound.|
|Assignability or equivalence for all inputs|Search for a distinguishing witness, pruning incompatible constraints. A proof may require many combinations even without a materialised list.|
|An explicit list of all viable alternatives|Enumeration can be inherently exponential. Make this an explicit request.|

For example, rest removing a required tag can yield a reachable object that does not itself fit the original. A symbolic rest query must ask whether some admissible original tag could have produced it. No representation should forget the guard that prevents an impossible field combination.

**Budget work, not arm count.** Measure attempted intersections including failures, nested constraint comparisons, equality work, retained alternatives, and allocated bytes. Keep counters across recursive calls and include downstream queries. Use time and allocation measurements to calibrate deterministic work accounting. If the budget runs out, retain the unresolved expression. Exhaustion establishes neither impossibility nor proof. A runtime check remains appropriate only if executable and permitted by the original view. No production budget or new refusal was introduced.

## Reproduction and limits

```powershell
dotnet build Caldril.Shapes.slnx -c Release
$env:DOTNET_TieredCompilation = '0'
dotnet Caldril.Shapes.Tests/bin/Release/net10.0/Caldril.Shapes.Tests.dll --cost | Set-Content UNION-COSTS.csv
```

Use a fresh PowerShell session for the benchmark. The test runner warms each action, calibrates batch size, then measures five batches with Stopwatch and GC.GetAllocatedBytesForCurrentThread. It reports independent medians per invocation. Allocations are cumulative managed bytes, not peak live memory. The driver stops increasing eager size in a family once the previous median reaches 100 ms or 64 MiB, with additional experimental ceilings. Empty CSV cells indicate unmeasured eager sizes. These safeguards apply only to the experiment.

Every arm has a distinct required numeric key. Disjoint arms add a unique literal tag. Overlapping arms add a shared field and a tag admitting a common literal or a private literal. Dictionary arms constrain all other fields to numbers. Nested arms add an object whose kind can be a private literal or one of four shared literals. The hit uses the last disjoint arm, one shared nested group or all arms in the other families. Input width and fit count therefore differ. This is a workload study, not a hardware-independent limit.
