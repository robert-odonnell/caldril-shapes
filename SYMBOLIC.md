# Deferred shape algebra

**Accepted as the current production baseline.** The [decision record](PLAN.md#production-baseline-and-readiness) records the baseline and the criteria for further search optimisation. See the [current audit and measurements](DEFERRED.md).

## Coverage and inherited members

Coverage requires a fitting arm and accounts for occupied keys only. A class declaration can affect whether an arm fits. Its failure against a named constraint tells us nothing about the entries checked by other dictionary arms. Uniform dictionary rejection therefore requires an object without inherited declarations.

For numeric dictionaries requiring x and y respectively, consider an object with own y = 1 and inherited x. With inherited string x only the y arm fits. With inherited numeric x both arms fit. Coverage and membership in the copy result are true in both cases, in either order. Enumeration and actual copying fail with Missing at `$.x` in the second case because a fitting arm requires an own field the object lacks. The y arm alone permits the result bindings.

The plain copy membership shortcut skips candidates with inherited declarations and sources with lineage constraints. The general search checks result rows, which have shed source class identity. This fallback can cost more and can defer under a work limit. Use enumeration or plan execution to check a particular source.

## Contract

Shape contains constraints. View supplies their observable order. Formula retains an operation, operands and keys. The same variable binding walks eager descriptions and retained expressions. Each query names an expression and exactly one question. An evaluator owns the work limit, with a fresh counter per request. Evidence explains either the answer or the remaining obligation.

|Question|Meaning|
|---|---|
|Describe|Collect the complete description, including order evidence. This request can require all alternatives.|
|Enumerate|Return the ordered listing and reserved positions of a supplied result value.|
|Project|Project a supplied result value to JSON through the expression's view.|
|Prepare|Produce a reusable materialisation plan from the expression alone.|
|Covers|At least one arm fits and their visible keys cover all occupied keys. No ordering or reads.|
|Contains|Membership of a candidate in the permitted result bindings. It does not compare key order.|
|Member|What values a named field can show when present, and whether it can be missing. This is a read summary, never permission to write or to enumerate an unnamed field.|
|Assignable|Can the expression result be used as the target, with the supplied ownership assumptions? A Check includes the executable test.|

A resolved boolean is a proven true or false fact. A resolved refusal has a diagnostic. A resolved check requires a runtime test. A deferred evaluation has no semantic answer. It retains the question, expression and reason. A caller can supply missing arguments or repeat the query with a larger allowance. There is no algebra policy for an unresolved question at a compilation boundary.

## Production strategies

1. Keep formulas intact through substitution. Validate copy visibility before probing data. Share arm fitting and name eligibility with enumeration. Stop on coverage, including a fully accounted fitting dictionary.
2. For a plain shallow copy, use coverage to decide binding membership. For removed or overwritten fields, search for contributing alternatives with their constraints intact. Stream when a question can stop early. Preserve the explicit eager operation for complete ordered descriptions.
3. Compare against both the independent finite interpreter and eager algebra. Measure preparation, a hit and miss, and reuse separately. Account for actual traversal and attempted combinations, including failures. Meter exhaustion leaves the expression unresolved.
4. Keep the plan's semantic operations independent of storage. A storage provider can specialise a suitable plan using physical offsets.

### Where the shortcuts apply

For a plain data copy with no removed keys, a covered candidate witnesses its own reachability. In the other direction, each originally fitting arm still fits the copy. Every required or visible present member it constrained survived, and dropping hidden fields cannot violate an absence constraint. Those arms together still cover the copied bindings. This argument concerns bindings only. Ordering, accessor execution, a removed discriminator and a value overwritten by a later operand each need their own reasoning.

`Runtime.Covers` and ordered enumeration share the fit check and visibility predicate. An empty object still needs a fitting arm. A fitting fully accounting dictionary or Exact view can finish immediately. Partial views contribute visible occupied names to a set. An Unstated exclusion can leave a hole for another arm to cover. Fitting examines accessor declarations without invoking getters. A present incompatible value also permits early rejection when every arm is a dictionary with the same bound on every name and no exclusions. The evaluator verifies this condition on demand. A missing required member never licenses this rejection.

`Member` follows rest exclusions and reads a join from the right. Only a possibly missing later member needs the earlier summary. A single readonly scalar requirement on an Open target can use this summary. A whole-object assignment, correlated constraints and write permissions generally need more information. `Assignable` streams alternatives through the safety rules, retaining possible checks and stopping on a prohibited exposure or write. The evaluator shares the eager merge, intersection and safety primitives. The executable model supplies the independent comparison.

`Contains` streams rows when removed or overwritten keys could hide a witness. It tries singles before joint partial arms and stops at the first fitting result. A failed search can still take exponential time. The iterative intersection search retains the partial inputs and active prefixes. It does not build the complete output union. No grouping is changed. Both the eager API and an explicit deferred description query can supply complete descriptions. Use the evaluator for binding questions and keep enumeration for order, reservation evidence and actual reads.

All operations in `Op` have retained forms. `Copy` is rest without exclusions. `Remove` materialises rest. `Omit` hides the selected keys at the type level. `Keep`, `Map`, `Optional`, `Required`, `Readonly`, `Writable`, `Meet` and `Common` transform descriptions. A map template binds `$` to the previous present type of each member, including a dictionary tail. A sequence template wraps each arm separately. A union of the input and constants can instead use the member summary. `Common` can stop a single-key query as soon as one arm lacks that name.

`Symbolic.Bind` retains the operations and substitutes type and key arguments. A retained assignment target is described under the same allowance as its source. A formula embedded directly inside a raw member declaration still needs a concrete member description or a named definition. The evaluator caches no answer over a mutable object. A retry observes its current value.

### Observation and execution

`Enumerate` streams alternatives, keeping the distinct fitting views needed for reservations and order. `Project` first obtains a concrete description so that nested visibility can be checked before getter reads. Both return an `Outcome` inside the evaluation. Check the outer evidence for a semantic refusal and the inner outcome for an observation failure.

`Prepare` consumes no values. Each concrete operand view or union consumes one input when the plan runs. Rest consumes its left expression and join consumes both subexpressions, left first. A map template and the right operand of meet describe types and take no extra value. Other transformations change the view of the left result. A view-only root is observed by shallow copying through that view. Mapping a field type does not convert stored data. Execution checks current inputs and preserves intermediate materialisation, including arm refitting. The caller supplies exactly `OperandCount` values.

General assignment over transformed views, JSON projection, complete descriptions, and the views required to refit intermediate results can collect full alternatives. These requests can still be exponential. Preparation does not compute a complete output union for a root copy or join. Plan execution and the runtime portion of projection are ordinary observation operations. The evaluator's logical allowance applies to preparation and question-specific traversal, and does not bound getter bodies, JSON traversal or subsequent plan execution.

### Reads and writes through an alias

Use `Readable(receiver, key, expected)` for a single saved data value. A missing field on an exact row contributes `undefined`. An unmentioned field on an open row has no such guarantee. A check tests the saved value at the point of use. It cannot establish a lasting view of the object. Use `Assignable` when the whole object or a reference to it will escape.

Use `Writable(receiver, key, value)` for a particular store. Every possible receiver must have a writable data slot accepting the incoming value. For example, a string can be stored when one receiver takes strings and another takes strings or numbers. A number cannot. Ownership in this query describes the incoming value. A check cannot grant permission to write a readonly field.

`ScalarWrites` collects the possible values of scalar fields across aliases. Use `Include(key, value)` for each possible key, or `IncludeUnknownKey(value)` when a write can reach any key. `At(key)` includes both sources. `Values` covers every key, including ones hidden by a view. After 16 distinct literals of one primitive type, that type widens while unrelated types keep their precision. The caller determines which writes can reach the use and whether a key can be absent. A deletion alone cannot rule out a value at an earlier read.

`Initializes(copy, destination)` checks a fresh shallow copy against one destination. The whole object must fit with `Ownership.Outer`. A readonly slot can take its initial value. The values inside the copy remain shared. An open destination can leave a field hidden. In a union, a membership test on a hidden key can select another arm. Each arm that names a key must be safe to use. A missing key and a present key containing `undefined` are distinct. Supply the symbolic expression for the copy so that only possible final values contribute. Once the copy is shared, use the ordinary shared assignment rules for later moves.

The compiler tracks value identity, aliases, effects and the order of operations. Two allocations described by the same type have independent histories. A fresh copy takes its own identity. The queries take immutable descriptions, so no runtime object, compiler symbol or call graph enters their cache keys.

### Work and evidence

Each request starts at zero. One unit is charged per instrumented node visit, recursive runtime fit, field probe or traversal, attempted row pair, and comparison such as a safety decision or dictionary bound check. The sum is deterministic for fixed inputs and traversal order. A denied next charge returns `Deferred` with work spent, original query and reason. No partial row or tentative verdict escapes. A retry starts over. The allowance measures logical work. Internal costs of individual operations including nested safety checks, intersection, union deduplication and allocation are variable. It supplies neither a memory ceiling nor a deadline.

|Evaluation|Evidence available|
|---|---|
|Resolved, Proven|Answer and applied rule, including a proven negative membership result|
|Resolved, Check|Target and executable test|
|Resolved, Refused|Issue, expected and actual descriptions and path|
|Deferred|Budget, pending arguments or unsupported strategy, with the unanswered question|

## Membership measurements

These measurements predate the extended operation set and dictionary listing shortcut. See [the latest profile](DEFERRED.md).

Median wall time in milliseconds. First includes preparation and one hit then one miss timed together. Reuse covers **eight additional pairs** on a prepared plan, excluding setup. The listing strategy is the original prototype run again in the same process.

|Family|Arms|First eager|First listing|First coverage|Reuse eager|Reuse listing|Reuse coverage|
|---|---:|---:|---:|---:|---:|---:|---:|---:|
|Disjoint|256|62.745|0.198|0.131|0.376|1.020|1.074|
|Independent Open|9|53.852|0.046|0.020|4.037|0.334|0.162|
|Overlapping|9|135.829|0.128|0.065|13.186|0.950|0.470|
|Dictionary|256|32.216|94.572|0.178|244.373|463.970|1.246|
|Nested|28|70.067|0.092|0.069|2.090|0.979|0.530|

Allocated bytes for the first pair including preparation, and logical work for each coverage query.

|Family|Eager bytes|Listing bytes|Coverage bytes|Hit work|Miss work|
|---|---:|---:|---:|---:|---:|
|Disjoint|88,030,528|264,104|168,736|2,569|2,570|
|Independent Open|49,160,640|28,560|11,536|165|174|
|Overlapping|51,353,536|54,504|20,032|300|309|
|Dictionary|18,005,264|52,309,696|184,672|1,798|2,312|
|Nested|69,951,312|124,104|50,440|551|570|

The dictionary reversal supports using coverage for this query. The first arm fits the hit. The miss adds a string against a uniform numeric bound. Heterogeneous bounds and hidden keys can require more probes. For already prepared disjoint descriptions the eager path was about 2.9 times faster on reuse. Keep that path available when a full description already exists. These measurements supply no family threshold for switching strategies.

[Raw CSV](QUERY-COSTS.csv) includes standalone preparation, repeated allocations and work. The source, candidates and stateless evaluator are provided before timing. Each coverage preparation builds a 48-byte formula and each query validates it. The runner checks the expected hit and miss, warms each delegate, calibrates batch size and takes separate medians of five batches for elapsed time and current-thread allocation. Independent medians and system noise can make preparation alone appear more expensive than the combined sample. These are illustrative paired workloads on fixed objects. They do not measure full enumeration, general assignment or worst-case rest search.

```powershell
dotnet build Caldril.Shapes.slnx -c Release
$env:DOTNET_TieredCompilation = '0'
dotnet Caldril.Shapes.Tests/bin/Release/net10.0/Caldril.Shapes.Tests.dll --query-cost
```

