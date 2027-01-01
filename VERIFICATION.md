# Caldril.Shapes verification report

## Assessment

The [symbolic baseline](PLAN.md#production-baseline-and-readiness) now runs alongside standalone managed storage. The Shapes assembly remains independent of Storage. Compiler translation stays separate.

**The standalone runs passed. Structural associativity held across the tested triples. General spread reassociation and allocation elimination remain unsafe.** The relative-position investigation also found that a merged copy arm could invent agreement after refitting. The result view now retains the contributing orders. No unexplained failures remain in the tested domains.

The [relative rule](SEMANTICS.md#missing-optional-positions-across-copies) is adopted. [Symbolic evaluation](SYMBOLIC.md) now answers binding questions in production alongside the eager API. On the [five workloads](QUERY-COSTS.csv) coverage won every first pair. With preparation excluded, eager disjoint queries were faster. Complete descriptions can still require all alternatives. The [deferred evaluation audit](DEFERRED.md) covers the current query paths and storage measurements. [Storage obligations](STORAGE.md) record how each ordering and visibility fact can be recovered.

## Getter assignment through dictionaries

Law 44 checks 92 cases through both direct and symbolic assignment. These cover own and class accessors, all three ownership levels, named and implicit dictionary members, explicit overrides, concealed keys, changing union discriminants and nested writes. Run the focused suite with `--getters`.

The Release build, fast, recursive, extended and storage suites passed. The extended run with seed 24122026 covered 5,000 generated vectors and 181,883 finite cases. All five targeted getter mutations compiled and triggered assertions.

## Dictionary coverage regression

Law 43 checks all 84 triples from nine views, six permutations, two duplication patterns and 24 objects per triple, giving 24,192 comparisons. The reference shares individual arm fitting with production, then exhaustively collects visible occupied keys without coverage shortcuts. Each case compares both public coverage paths and checks symbolic copy membership against eager result fitting. Literal duplicates normalise at union construction. A separate case sends duplicate result rows through the streaming evaluator.

The inherited string counterexample failed before the coverage fix. The plain result of a class-constrained copy failed before the membership fix. The focused mutation run caught both faults plus the existing listing inheritance bypass and premature coverage faults. The earlier 39-fault run below predates these additions.

## Combined managed storage and algebra runs

Windows, .NET 10, Release. All six projects built with zero warnings or errors. Fast and extended profiles passed for seeds 24122026 and 123456. Each fast run covered 76 examples, 150 generated vectors and 36,756 finite cases. Each extended run covered 76 examples, 5,000 generated vectors and 181,883 finite cases, with zero discarded vectors.

* **Recursive fitting.** The queue tracks definitions and generic references and charges work to the query budget. Each extended run covered 6,002 systems and 432,144 values including 207,426 cyclic cases. A separate model checked 1,536 roots across all three-node graphs with one optional edge and two labels per node. The focused checks also exercise a union fallback, recursive dictionary bounds and mutual recursion through arrays.
* **Depth.** The evaluator previously deferred a 10,001-object cycle on this machine because of stack depth. The combined implementation accepts the cycle, defers with an allowance of 100, accepts a null-terminated chain and reports the full path after an invalid terminal write.
* **Projection.** An object pointing to itself through a finite nested summary produces finite JSON. Observing it through the recursive node view reports a cycle at `$.next`. The raw JSON cycle tests still pass.
* **Deferred operations.** The focused suite adds 3,584 comparisons across heterogeneous operand pairs. It checks ordered descriptions, membership, member presence and types, assignment, enumeration, coverage and projection, including refusal cases. Regressions cover duplicate transformed arms before copy, map substitution and replay after deferral.
* **Composition.** Each extended run checked every prefix of 5,000 sequences of 14 operations, giving 70,000 prefix checks and 1,400,000 model probes. Both groupings of 4,096 triples gave 8,192 planned executions. The 20 observed reassociation differences reinforce the requirement to preserve grouping. These counts, the focused comparisons and the 1,536 graph roots are reported separately from the finite-case totals.
* **Storage.** The separate storage runner checked 2,000 updates and shallow copies against the independent graph model. The same updates also compare rest followed by spread across the model, ordinary algebra execution, deferred plans and storage during relocation across indexed, fixed and dictionary layouts. Focused cases cover self-edges, sharing, aliases, relocation, getters, presence, reservations, spread groupings and inherited class members. A class can supply a member for fitting yet fail to provide an own slot for copying. Planned and ordinary copies preserve that distinction.
* **Query sessions.** For each seed, 128 generated expression nodes and three starting types were traversed forwards and backwards. The 262 comparisons check cached and direct member observations and logical costs. Each query deferred one unit short and resolved on retry at the measured cost. The runner also exercises mutually recursive generic binding, live mutation, repeated getter effects, nested refusal paths and weak references after eviction and clearing. See [workload measurements and cache policy](SESSIONS.md).
* **Fixed layouts.** Each of 65 ordered subsets of four keys ran through all three representations, giving 195 comparisons with ordinary objects. Checks cover visible order, projection and specialised copy. Further cases exercise promotion from a getter, offset 255, a self-edge during growth, failed relocation and reuse of one grouped plan across representations. Graph updates now include all three layouts.
* **Mutations.** All 39 injected faults triggered assertions. The session tests caught a stale membership answer, an entry retained after eviction and a discarded retry allowance. The three deferred algebra faults retain duplicate transformed arms, bypass inherited-member checks on a dictionary path and promise an optional member unconditionally. The obsolete recursive cache mutation was replaced by loss of failed-child propagation. A new mutation checks that projection considers the active view. Snapshot builds include all six projects.
* **Limits.** These runs cover the standalone managed implementation. They establish neither a proof of recursive assignability nor an arbitrary-depth guarantee for JSON traversal. The timing studies and runs below are historical.

## Recursive types, arrays and JSON

Linux, .NET 10, 25 December 2026. Two examples were added, which makes 72. The extended profile with seed 24122026 passed in 21.5 seconds. The runs further down are from before this change.

* **Recursive systems.** 6,000 random systems of three definitions that mention each other gave 432,000 fitting decisions, 207,342 of them on values that contain a cycle. `Fixpoint.cs` decides the same question another way. It accepts every pair of a type and an object, and strikes out pairs until none changes. There were no differences. The same systems check 54,000 assignment answers, the runtime test behind each Check, membership of each Meet, and that a type proven to be JSON never holds a cycle.
* **Faults.** `Mutations.ps1` now injects eighteen, and all are caught. The first run missed one, an assumption kept after its comparison failed. The random systems do not reach that case, so it has its own example.
* **Time.** Meets of recursive types first wrote nested results out in full, and three of the 6,000 systems took between 36 and 208 seconds. Nested results now have names, and no system took more than 0.3 seconds. The two slowest run in the fast profile.

## Guarantees that last

Linux, .NET 10, 25 December 2026. 76 examples. Both extended seeds passed, with 181,883 finite cases each, in about 26 seconds.

* **Model.** `Search.Classify` decides whether a check lasts from objects alone. If others hold the object, it can become any object of its source. If only the outer object is new, only the objects inside can change. A check is allowed when no object that passes can become one that fails. There were no differences from the algebra. For unions, all 4,096 choices of two source arms and two target arms from eight contracts agree exactly.
* **Recursive systems.** Where a check on a shared object is allowed, no two sampled objects of one arm give different results.
* **Faults.** `Mutations.ps1` injects thirty-two, and all are caught. It now runs all of them and lists what it missed. Two were missed at first, and each has an example now.
* **Changed expectations.** Tests that stated the earlier answers now say who holds the object. Copies and joins are marked as new. The checks that used `unknown` use `JsonValue` with a readonly schema, and assert that `unknown` is refused.

## Earlier Windows Release runs

Windows, .NET SDK 10.0.405, runtime 10.0.16. The solution built with zero warnings and errors. The assembly boundary checks passed. Both production and the executable model remain independent. [Run and replay instructions](README.md) and [law matrix](PLAN.md) accompany this report.

|Profile|Seed|Examples|Generated vectors|Finite cases|Proven|Check|Refused|Check passes|Expected stops|Seconds|
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
|Fast|24122026|70|150|27,362|258|243|661|832|1,725|4.624|
|Fast|123456|70|150|27,362|258|242|662|835|1,721|2.964|
|Extended|24122026|70|5,000|134,689|2,733|6,186|5,050|10,157|17,313|13.319|
|Extended|123456|70|5,000|134,689|2,720|6,190|5,059|10,198|17,276|14.349|

Zero discarded vectors. Timings exclude the build and vary with host load. The same finite cases run under each seed. Verdict counts are comparisons against the model. A single Check can run on many values. An expected stop means the check rejected precisely where the model predicted.

Each extended run executed 114,237 numbered law evaluations. Law 7 ran 9,097 times. Every other law ran 5,257 times. Each fast run exercised each law 151 times. The 70 examples include a fixed vector exercising all 21 laws plus 49 focused groups. The extended matrix adds 256 ordered pairs on 20 laws and 4,096 ordered triples on Law 7. Additional checks below are reported separately from numbered law totals.

## Symbolic composition

The `--queries` suite adds 3,040 finite cases to each profile. The 480 assignment cases here are separate from the verdict columns above. Five source families cross four additions through a generic rest followed by a join. The independent model enumerates concrete input pairs, applies visibility and overwrite rules and collects distinct result bindings. Both evaluators are compared to that image. The symbolic path binds types first and a key separately. The eager path substitutes both at once.

* **2,500 membership decisions** cover all 125 candidate bags per expression, including absent, zero, one, undefined and an invalid string for each key.
* **60 member summaries** compare possible absence and each present value. **480 readonly scalar assignments** compare Proven, Check and Refused. Check outcomes and failure paths are exercised on reachable outputs. Neither query visits joint combinations in these cases.
* **160 additional eager comparisons** cover dictionary, two-field, writable and JSON targets with shared and fresh ownership. Each is retried after deferral one unit short. The 4,096 extended triples also check symbolic containment of both grouped concrete results.
* **Work limits** at zero, one, halfway and one below completion retain the original question. An eight-arm disjoint miss accounts for 28 failed intersections. A 32-arm independent composition resolves a member query under 1,000 units while a negative membership search defers at that allowance.
* **Coverage** checks getters, empty objects, mixed dictionary bounds, partial arms, mutation of the candidate and a union of a retained copy with an Open view. A 32-key dictionary hit takes one row fit and 32 value fits.

## Spread grouping and allocation elimination

|Comparison on 4,096 ordered triples|Result|
|---|---|
|Left versus right structural result and present bindings|All equal|
|Left versus right enumeration order|20 differences|
|Left versus flat enumeration order|20 differences|
|Right versus flat enumeration order|0 differences in this matrix|
|Each grouping and flat spread versus its own model order|All matched|
|Test-only buffered evaluation without an intermediate object|8,192 matches in the matrix, one separate counterexample outside it|

The left dictionary example loses a reserved position when it materialises. A separate example with no dictionary changes which union arms fit after copying. Under the relative rule, an optional position then loses its reservation. Buffered evaluation produced `hole,x` where materialising the original grouping produced `x,hole`. The regression intentionally requires the two observations to differ. The test transformation remains in the test project. It does not establish a safe compiler rewrite.

**Compiler obligation.** Preserve source grouping unless the replacement preserves visibility, presence, values, order, arm fitting, checks, failures and observable reads for all permitted inputs. Compare optimised and unoptimised compiled outputs against each grouping's own expected results. See [minimal examples and the proposed rule](SEMANTICS.md).

## Defects corrected and evidence

|Finding|Correction and verification|
|---|---|
|Pairwise overlap could admit a field at an impossible discriminator value.|Retain viable joint intersections. Compare every candidate output with the model's reachable set in both directions.|
|A tie discarded a missing position even when all arms reserved it.|Preserve unanimous positions while retaining construction order for present keys.|
|Keep reset the order of a union copy even when it selected every key.|Carry the order rule through Keep. The failing case had reversed input and three successive copies.|
|The finite model reused a removed key's old dictionary position on reinsertion.|Maintain explicit field order. Seed 24122026 case 3 reproduced the issue, shrank and passed replay after correction.|

* **Three-arm precision.** Two focused recipes plus all 343 triples of nonempty subsets of three discriminator literals give 345 runs, including the two repeated controls. Each checks 24 bags, totalling 8,280. There were 193 inputs fitting all three arms and 842 unreachable fully populated candidate bags. The old widening accepted `{tag:0,a:1,b:1}` even though b required tag 1 or 2.
* **Four-arm precision.** Three recipes crossed with all 81 states of four keys, each missing, zero or one. All 243 input and output comparisons agreed, including five inputs fitting all arms. The recipes include named fields, dictionaries and both exclusion kinds.
* **Relative versus ordinal reservations.** The two motivating examples, three boundary cases and 1,800 permutation cases total 1,805 probes. The hole changed in 340 cases. It was reserved only by the ordinal rule in 183, only by the relative rule in 149, and at a different position in 8. The suite checks arm reversal and subsequent filling against independent insertion trials. The five focused examples also check the refitted copy.
* **Symbolic membership.** The production coverage path agreed with the eager description and finite images for all 8,523 three- and four-arm candidates. The [original prototype](UNION-COSTS.md) remains available for comparison.
* **Optional positions.** 144 observations covering three positions, both construction directions, duplicate or distinct arms, both fill directions and zero through five copies. The chain includes Mark, Map, Keep, Omit and substitution. These checks exercise agreed positions. The refitting counterexample covers disagreement separately.
* **Deep composition.** Each generated vector drives two permutations of Join, Keep, Omit, rest, Mark, Map and Meet. Every prefix compares direct and substituted descriptions, visible field order and 20 independent column probes. Each extended run checked 70,000 prefixes and 1,400,000 membership probes. Both orders of partial substitution were checked at depth 14. The probes cover a finite product of independent fields, not arbitrary correlated nested shapes.
* **Dictionary conversions.** Each extended run checked 390 decisions across one to five required singleton wrappers, named and dictionary targets, concrete and substituted descriptions. These comprise 240 base decisions plus 150 attempts to obtain shared nested writes through a fresh outer object. Concrete checks compare failure path and category. The leaf search covers Exact, Open, dictionary, Absent, Unstated and unknown-valued fields.
* **Mutation validation.** All twelve injected faults triggered assertions. They covered premature coverage, a work limit off by one, copy order, Keep order, loss of joint reservation evidence, optional position, rest versus Omit, hidden dictionary keys, invalidation after member writes, reassignment, closure capture and missing joint alternatives. An early hidden-key mutation caused a cast exception, which the harness correctly rejected as insufficient evidence. The new composition suite initially hit a constructor exception on the same fault. The harness rejected that run too. The direct hidden-name assertion now runs first and caught the mutation on replay. The script restores and verifies source hashes and cleans builds. Isolated snapshots remain under ignored `obj/`. Four earlier experiments also caught first-writer-wins, reversed enumeration, an unsafe proof and a truncated failure path.

## Limits and remaining work

Finite counts include classification pairs, concrete checks, projection and ordering cases and composition tuples. They count loop cases rather than unique objects. The generated membership probes are additional. The baseline extended domains still include 74 primitive/literal choices crossed with one another, 53 one-key contracts crossed with one another, writable and fresh variants, 729 structural triples, unions with an unexpected key in both orders, and generated JSON through five object levels.

The joint intersection approach can grow exponentially with independent Open arms. The search verifies small domains and does not establish a scalable bound. The model's bounded all-pass classifications remain Unexamined. Arbitrary nested correlations, recursive JSON and getter effects have limited evidence. The meter counts logical operations. General negative searches can still be exponential, and internal costs of individual safety and intersection calls vary. Retrying replays work. Priorities include reducing those searches and testing more nested correlations. Later integration must verify source view selection, lowering and optimisation, storage, getter evaluation, alias invalidation and cross-project substitution. Compiler, VM and module integration remain outside these runs.
