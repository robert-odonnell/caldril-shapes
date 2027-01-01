# Implementation plan

## Production baseline and readiness

Decision accepted on 25 December 2026. [Symbolic composition and demand-driven evaluation](SYMBOLIC.md) are the current production baseline. Retain the eager algebra for complete ordered descriptions and bounded differential comparisons alongside the independent model. See the [verification report](VERIFICATION.md).

Design decisions follow the observable behaviour of the algebra and storage. Future consumers can supply examples and workloads. Their representation choices impose no requirements here.

|Workstream|Status|Initial scope|
|---|---|---|
|Standalone storage implementation|Managed baseline implemented|Use the [storage obligations and acceptance tests](STORAGE.md) to verify order, presence, reservations and arm refitting across views and mutations.|
|Compiler-to-algebra translation|In use by caldril-compiler|`HilShapes` translates checked types, source views, generic bindings and grouped operations into algebra descriptions and retained expressions. Compiler policy for deferred questions stays at the compiler boundary.|

### Workload-driven performance work

Searches over compatible combinations of Open arms can still take exponential time. Examples include proving a candidate unreachable after rest removes a discriminator or a join overwrites it, and checking assignments that require reasoning across fields. Budget exhaustion leaves the original question deferred with no semantic verdict.

Investigate further improvements when an actual workload shows costly searches or repeated deferrals. Capture the expression and question, measure work by category, elapsed time and allocations, and preserve the case as a regression when improving the search. Prioritise measured impact over union arm count.

## Standalone algebra

1. Represent ordered descriptions separately from structural comparison. A member owns a nested view. Index unique names and exclusions and validate dictionary bounds. Keep undefined in the value type and absence in the presence bit.
2. Define type transformations, deferred evaluation and three-way safety answers. Inspect source visibility before testing values. Shared writes require invariance. Bindings keep declared, current and visible types separately.
3. Interpret checks over ordered slots with side-effect-free type probes. Route all copies and recursive JSON consumers through enumeration. Reserve optional positions before reading.
4. Build an isolated dictionary interpreter and finite witness search. Compare observations and decisions in a seeded executable runner. Exercise the matrix below, minimise discrepancies, inject faults and rerun both profiles.

## Graph laws

The standalone graph suites extend the original matrix. Run `--recursive` in Caldril.Shapes.Tests and the Caldril.Storage.Tests executable. These obligations have their own counts and include tests on deliberately cyclic inputs.

|Law|Observation|
|---|---|
|22 Identity|Changing the source view preserves identity and physical presence.|
|23 Aliasing|A write through an alias affects the next fit and read.|
|24 Materialisation|Copy creates a fresh outer object.|
|25 Self-reference|The copied edge targets the original object.|
|26 Sharing|Equal reference targets remain shared through a shallow copy.|
|27 Recursive equivalence|Binder names do not affect structural or observational equality.|
|28 Recursive fitting|A finite graph must satisfy every reachable obligation under the selected alternatives.|
|29 Termination|Back edges terminate fitting. A depleted allowance defers the question.|
|30 Projection|Hidden back edges do not prevent projection. Repeating an active object and view fails.|
|31 Layout independence|Physical offsets do not determine observable order.|
|32 Relocation|Moving occupied slots preserves aliases, order and contents.|

## Deferred evaluation and plan laws

The operation matrix crosses all 16 operand recipes in both positions. It compares 14 expressions per pair, including nested selection, mapping, modifiers and materialising operations. The independent finite interpreter checks deep compositions. The storage suite compares graph identities after mutation and relocation.

|Law|Observation|
|---|---|
|33 Agreement|Deferred descriptions, concrete queries and observed results agree with eager operations.|
|34 Substitution|Binding types and keys in stages preserves the expression and the final answer. A map binds its own `$`.|
|35 Query order|A deferred expensive question cannot affect a subsequent cheap answer or its work.|
|36 Budget|A smaller allowance can defer. Replaying with enough work gives the original answer.|
|37 Specialisation|An offset plan and the general copy agree. Only a single copy without exclusions can use that specialisation.|
|38 Reuse|Plans recheck the current object, including changed aliases and inherited members.|
|39 Layout|Dense, reordered and dictionary-backed storage preserve names, order, identity and failures.|
|40 Materialisation|Intermediate refitting, getter order, overwrites and early failure survive planning.|
|41 Query reuse|Repeated immutable queries preserve evidence, presence, types and logical work in either traversal order. Live queries recheck the current object. Budget retries retain the original question. Eviction and clearing release cached roots.|
|42 Fixed layouts|A byte offset can name the final field of a 256-key descriptor. Growth and relocation preserve presence, insertion order, aliases and back edges. Rejected relocation leaves the object intact.|
|43 Coverage|Permuting or duplicating union arms preserves resolved coverage, including inherited declarations. Compare against exhaustive fitting and occupied-key collection. Work and listing order can differ.|
|44 Getter assignment|Named and implicit dictionary members cannot grant writes to getter-only accessors. Values returned by accessors remain shared at every ownership level. Explicit declarations and exclusions override dictionary defaults.|

## Composition coverage in the extended profile

`Composition.cs` runs the full ordered product of 16 recipes, including same-kind controls. Each law except 7 gets 256 pairs. Law 7 gets 4,096 triples. The runner checks these counts and the presence of dictionaries, both exclusion kinds, unions, optional members and substituted formulas.

|Indices|Operands|
|---|---|
|0–2|Exact, Open, dictionary|
|3–4|Dictionary with z Absent or Unstated|
|5–6|Missing optional z or present undefined|
|7–9|Overlapping arms, one fitting arm, dictionary union|
|10–12|Deferred Omit, rest and mapped union with substitution|
|13–15|Exact text fields, Open exclusion with an optional field, generic rest followed by Join|

Binary laws use both descriptions directly. Unary and flow laws use their union, merged result or a nested view of the union. Law 2 tests simultaneous substitution and both partial substitution orders. Law 7 compares both groupings structurally and by concrete bindings, and checks flat spread order against the interpreter. Law 10 also compares membership against the conjunction of the model contracts. The order-sensitive laws compare actual key sequences. The finite product covers these recipes only.

## Additional verification

| Concern | Executable evidence |
|---|---|
| Law 7 structural associativity | `Composition.Triple` checks permitted members and unordered concrete bindings. |
| Grouping, flattening and allocation elimination | `SpreadObservations.cs` compares ordered left, right and flat evaluations and two buffered versions with model materialisations. A separate regression exercises union refitting. |
| Laws 1, 6, 11 and 12 | `Precision.cs` checks possible copy outputs in both directions, optional positions, repeated copies and transformations. |
| Law 2 and deep compositions | `Deep.cs` checks every prefix of 14 operations against direct substitution and a finite column model, then checks both partial substitution orders. |
| Relative positions | `RelativePositions.cs` checks both motivating examples, three boundary examples and 1,800 ordered cases. It compares the implementation with insertion trials in the model and records differences from the old ordinal policy. |
| Symbolic copy membership | `UnionCost.cs` retains the unexpanded source. `Precision.cs` compares membership with reachable outputs on finite three- and four-arm domains. The separate cost run measures five workload families. |
| Dictionary conversions | Exact required wrappers carry the leaf decision through nested named or dictionary targets. Compare concrete failure paths and deny shared writes even with a fresh outer wrapper. |
| Fault detection | `Mutations.ps1` mutates an isolated snapshot. Only a failing test assertion counts as detection. |

## Law matrix

Each row describes the generated domain and comparison. Numbers 1–10 are stated and 11–21 derived. Standalone substitutions for compiler transformations use abstract bindings. The original law names below are interpreted according to the [accepted clarifications](SEMANTICS.md), including the [spread optimisation constraint](SEMANTICS.md#law-7-and-spread-optimisation).

|#|Law|Domain and oracle|
|--|--|--|
|1|**Truth.** The result of an operation on real values fits the shape the algebra gave|successful concrete copies and joins fit inferred result|
|2|**Early or late.** Filling in `T` and then working a formula out equals working it out and then filling in `T`|generic views and keys, direct vs substituted ordered descriptions|
|3|**Visibility.** Two objects made in the same order, that agree on the members a view names, enumerate the same through it|same named observations, order and legitimate arm-fitting results, vary other hidden values|
|4|**Stability.** Assignment, naming, optimisation and a better checker leave every view as it is|assignment, naming and improved facts preserve chosen view|
|5|**Each.** An Each operation on `A \| B` equals the operation on `A` or on `B`|distribute transformations, compare arm views|
|6|**Visible is a set.** The order of the arms, and repeating one, change nothing|permute arms and repeat observational duplicates, compare ordered keys|
|7|Joining is grouped any way: `(a, b), c` equals `a, (b, c)`. Joining with `{}` changes no members|structural result and present bindings, empty identity on members, separate order counterexample|
|8|Keeping names twice, or removing them twice, equals doing it once|repeat selection or exclusion, compare shapes|
|9|A copy that keeps `K` and a copy that removes `K`, joined again, give every visible member back|partition an enumeration and compare present bindings ignoring order|
|10|Meet does not depend on the order, for data members|data intersections, structural equivalence|
|11|Copying twice through one view equals copying once, for plain data|plain data, ordered observations after re-fit|
|12|Listing an object and listing its copy give the same names in the same order|ordered visible names|
|13|The order of a copy depends only on its operands’ views, unless several arms fit|single fixed-order arm at equal presence, dictionary insertion order and multiple-arm construction order|
|14|Adding an arm to a union never hides a member|visible key set inclusion, excluding order|
|15|A test that rules out an arm changes nothing that is shown; only a test that names something shows more, or less|eliminate impossible arm, same enumeration|
|16|One operation reads each member at most once, however many arms name it|overlap, per-slot counts|
|17|Inlining, constant propagation and specialisation keep the view of every enumeration|fixed parameter view, compare outputs|
|18|What a variable shows does not depend on the type of the expression assigned to it|equal values, different source facts, destination observations|
|19|After `const w = u`, `w` shows what `u` shows; an inferred type argument does the same|local and generic view observations|
|20|`JSON.stringify(x)` equals `JSON.stringify(Json.project(x))`, wherever the projection is allowed|projectable values, identical JSON text|
|21|Objects that agree on what their views show, at every level, have equal projections|recursive visible agreement, ordered JSON trees|
