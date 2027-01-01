# Semantic decisions and counterexamples

These accepted clarifications govern the standalone algebra and future integration. The original design paper is preserved as written.

## Law 7 and spread optimisation

**Preserve spread grouping unless the transformation proves observational equivalence.** Law 7 guarantees structural associativity and equality of the present bindings for plain data. It gives no general guarantee of equal enumeration order. Even comparing the two result views cannot establish what order two different evaluations produced.

Let `a` have view `{ x?: number, y: number }` and value `{ y: 2 }`, let `b` be an empty number dictionary, and let `c` be `{ x: 1 }`.

| Expression | Keys | JSON |
|---|---|---|
| `{ ...{ ...a, ...b }, ...c }` | `y, x` | `{"y":2,"x":1}` |
| `{ ...a, ...{ ...b, ...c } }` | `x, y` | `{"x":1,"y":2}` |
| `{ ...a, ...b, ...c }` | `x, y` | `{"x":1,"y":2}` |

The left intermediate dictionary contains only y. Its insertion order loses the unoccupied position for x. In the other two expressions, a reserves x before y until c supplies its value.

A compiler may eliminate the allocation if it preserves the intermediate's observable effects, including how it determines order. Reassociation or flattening requires a proof for every permitted input, covering visibility, presence, values, key order, checks and failures, evaluation order and getter reads. Otherwise keep the source grouping. The standalone regression in `Challenges.cs` checks the bindings, key lists and JSON above. Future compiler tests must compare optimised and unoptimised executions of each expression against its own expected output.

## Accepted law interpretations

* **3 — Visibility.** Require agreement on the named observations, relevant construction order and every legitimate arm-fitting test, including Exact and Absent constraints. For Open {x} or Open {y} with z Absent, adding an unlisted z can remove y from the output. Testing absence does not grant visibility of z.
* **6 — Union identity.** Without further proof, eliminate only observationally duplicate arms. Consider A naming x then y as numbers and B narrowing x to 1 in the same order. On an object made y=2 before x=1, both arms fit and list y,x. Dropping B gives x,y. A stronger proof must account for changes in the number of fitting arms and for nested views.
* **9 — Reconstruction.** Partition one successful enumeration into the selected and remaining bindings. Recombining them preserves visible members and values, with no promise about order. Transforming a type first can change which arms fit. On {x,y} through {x} or {y,z}, only x is visible, but applying type Keep(x,y) first exposes y. An empty type Keep yields unnamed Open, whose enumeration is refused.
* **11 — Projection.** Retain ordered idempotence for plain data copied twice through one view. Continue testing cases where dropping an incompatible optional member changes which arms fit.
* **12 — Listing.** The original and its copy must list the same names in the same order, including after arm coalescing.
* **13 — Order.** Dictionary entries follow insertion order. Multiple fitting arms use construction order. For a single fixed-order arm, missing optionals reserve positions during a spread.
* **14 — Adding arms.** For a fixed value and successful enumerations, the old visible key set must be a subset of the new one. Order can change even when the sets are equal, as in the Law 6 example.
* **21 — JSON projection.** Require agreement on visible names, their order and their values recursively, including sequence order. Hidden fields need only agree where required by legitimate arm-fitting observations.

## Order after a union copy (law 12)

Exact {x,y} and Open {x,y} both fit a value constructed y then x. Their union lists y,x. The two copy descriptions both become Exact {x,y}. Coalescing them into an ordinary fixed-order view changed the listing to x,y. Pair `--mix "0,1"` exposed this defect.

An inferred union copy now carries a construction-order rule on its view. Enumeration uses that order for occupied positions even if the descriptions coalesce. A missing optional position stays reserved for a subsequent spread. Explicit annotations retain their own order. This rule participates in observational comparison only. The regression also verifies that the same physical copy still lists x,y through the explicit Exact annotation.

## Missing optional positions across copies

**Adopted relative rule.** A single fixed-order arm reserves its optional slots. Where construction order determines present keys, a missing key gets a reservation only if every fitting non-dictionary arm names it and agrees about which present keys precede it and which follow it. These comparisons must describe one gap in the actual construction order. Missing fields do not count as present anchors. A dictionary contributes only inserted entries.

| Fitting declarations | Present order | Later spread supplies hole | Why |
|---|---|---|---|
| `p?, hole?, x` and `hole?, x` | x | hole, x | Both place hole before x. The absent p changes only the ordinal. |
| `x, hole?, y` and `y, hole?, x` | x, y | x, y, hole | Equal ordinals hide opposite constraints. There is no reservation. |

The implementation requires evidence from each fitting arm for each comparison. If an arm does not name a visible anchor, it cannot establish the comparison. If a declared split is impossible in construction order, no reservation is made. Multiple missing names in the same gap must also agree on their mutual order. Conflicting names stay unreserved. These boundary decisions avoid choosing a winner by union arm order.

For example, `hole?, x` and `hole?, y` together expose x and y. Neither arm alone orders hole relative to both. A joint copy description must retain that distinction even if refitting leaves only the merged arm. The relative comparisons live on the view and do not affect structural equality.

The initial implementation discarded even unanimous reservations when several arms fitted. It also reset construction order when Keep retained all names. Both defects have regressions. Construction order now survives Keep, Mark, Map, Omit and substitution in the tested chains.

**A second limitation on allocation elimination.** Take Open A with optional number `hole` before required number `x`, and Open B with required number `x` before optional number `z`. Apply their union to `{ x: 1, z: "wrong" }`. Only A fits. The first spread reserves `hole` but drops z. Both arms can then fit the copy `{ x: 1 }`. They agree on the listing but disagree about the missing position.

| Add a final operand supplying hole=2 | Keys |
|---|---|
| Materialise the first spread with an empty Exact operand, then spread its result | x, hole |
| Flatten all three operands or buffer the original reservations without refitting | hole, x |

`RefitAfterMaterialization` checks this distinction. It preserves laws 11 and 12 for the copy itself. The difference becomes observable only in a later composition. A dictionary-only guard on a flattening optimisation would miss this case under the relative rule.

## Joint constraints for overlapping arms

Consider three Open arms requiring a, b or c respectively. Their allowed tags are {0,1}, {1,2} and {0,2}. Every pair overlaps, yet no tag enables all three. The former pairwise widening could accept a copy containing a and b at tag 0. Only the first arm can supply a there, and the second cannot supply b. The copy description now combines partial views by intersection and retains the discriminator constraints for each viable combination. A fully accounted arm already covers every contribution when it fits.

## Choices where the paper leaves details open

* Undefined is a value in a member union. Optionality controls only presence. Mark changes one flag. Omit on an Exact shape gives Open with Unstated exclusions. Rest on Exact retains implicit absence. Closedness checks on concealed keys are refused. An explicitly named test can introduce a field of unknown type.
* Declared dictionaries require named members to fit the bound. Derived intersections and joins can refine individual names. For example, intersect a number dictionary with x Unstated and {x:string}. Treating x as a number loses valid objects. Widening every other key to string admits invalid objects. `Tail.Value` constrains unnamed keys and `Shape.DictionaryBound` includes named exceptions. An Absent exclusion takes precedence when generic exclusions coincide.
* Shared writable fields require invariant types, write permission and safe optionality. The caller says who else may hold the object. See [Guarantees that last](#guarantees-that-last). An unrestricted dictionary or JSON contract needs prior visibility at every relevant level.
* A method or a class accessor belongs to the class, outside the own slots. Getter declarations are trusted during fitting. Slot reads are counted per consumer, with a separate evaluation for each spread operand. JSON caches reads across repeated paths while allocating distinct copies. Symbols have explicit identities supplied as key names. Spread includes symbols, text listings and JSON omit them. JSON omits undefined object fields. Undefined roots and undefined sequence elements lack a JSON representation here.
* Positive predicates validate the named contract. Negation and swapped operands are represented by normalised conditions. Class names are labels for abstract narrowing. No nominal class system, alias analysis or frontend is assumed.

## Types that mention themselves

A `Definition` is a named description, given once. A `Reference` names a definition and its type arguments. There is one reference object for each instantiation, so a cycle comes back to the same object. A reference is opened only where an operation needs its head.

1. Opening a reference once keeps its structural meaning.
2. The name of a definition has no structural meaning.
3. Keep, Remove and Mark change one level. A member's type still names the original definition, so `Partial<Employee>` has a full `Employee` as its manager. A definition such as `DeepPartial` asks for the lower levels by naming itself in a Map.
4. A description whose instantiations come round again is processed without unbounded expansion.
5. Substitution goes into the arguments and keeps the reference.
6. Separate paths may share the same object. Raw JSON membership rejects an object or array repeated on the active path. View-directed projection rejects a repeated pair of object identity and observationally equal view on that path. A self-reference under a finite view such as `{ next: { value: number } }` can therefore project successfully. A recursive view that follows the same edge indefinitely fails with `Cycle`.
7. Meeting a pair again is an assumption inside one comparison. If the comparison fails, every answer that relied on the assumption is dropped.

`type Growing<T> = { next?: Growing<T[]> }` never comes round again. An argument nested more than 100 deep, or the end of the work allowance, stops the question. The evaluator returns `Deferred`. `Safety.Assign` refuses with `Unresolved`. Other eager calls throw `Pause`.

* **Relations are separate.** Structural and observational equality, assignability, overlap, writes and fitting each keep their own pairs. A write compares its member types for equality, at every level.
* **JSON has no cycles.** A recursive type can hold one. Assigning it to `JsonValue` is therefore a Check, never Proven.
* **A definition needs a member between itself and its next mention.** `type T = T | number` is refused when it is first opened. A definition may leave type arguments open, but not keys.
* **Meet** of two recursive types is a new definition. If a required member turns out to have no value only after its own pair was met again, the result keeps that member and the answer is Check where Refused was possible.

### Graph fitting and materialisation

For a recursive description, fitting starts with a provisional obligation for each encountered value and type. A queue checks the local constraints of each object or array. A failed child schedules its parents for another check so that a union can still succeed through a different arm. Only failed obligations are final during the search. When the queue empties, the surviving obligations form a consistent set. Every evaluation starts afresh, and the work allowance applies to checks and rechecks. Recursive graph depth does not consume the CLR call stack. This does not extend to arbitrary nesting in JSON output or type expressions.

An ordinary copy creates a new outer object and keeps the identities of copied references. When `n.next == n`, a copy `c` satisfies `c.next == n`. The same rule preserves sharing between two fields. See [storage](STORAGE.md) for the physical representation.

## Guarantees that last

A Check looks at an object once. Its result is allowed only if it stays true for as long as the new view is used. These rules replace the paper where it lets a schema be checked against an `unknown` object.

**Who else holds the object.** `Shared` means anyone may. `Outer` means the object is new and nobody else holds it, though they may hold what is inside. `Whole` means nobody else holds anything that can be reached from it, as after `JSON.parse`.

1. **A member of a shared object is never settled by a check.** `Readonly` says that this view does not write, and another view may. `{ tag: number }` does not become `{ readonly tag: 1 }`, whether or not its `tag` is readonly. The same holds for a member that the source does not state, a member that may go, and a dictionary that may gain names. The answer is Refused with the reason `Transient` and the path.
2. **The arm of a union is settled.** An object belongs to one arm for good. If every other arm is impossible in the target, a check decides which arm it is. `Circle | Square` can be checked as `Circle` when their `kind` differs. Arms that share an object cannot be told apart this way.
3. **A member that can change does not choose an arm.** `{ ok: boolean }` becomes `{ ok: true } | { ok: false }` only when it is new.
4. **Primitives are settled.** They are not shared.
5. **`"k" in x` shows that `k` is there now.** Where no arm names it, it is shown as an optional `unknown`.

**Silence gives no right to write.** `unknown`, `object` and `JsonValue` do not say who may write. A view taken from one of them has no writable member, array or dictionary, at any level. Knowing more about the value does not change that. The reason is `Silent`. A write that a known type does not grant is still `SharedWrite`.

**Narrowing.** `Safety.Narrow` gives the view that a test leaves. An arm that the declared type names keeps the writes it names. An arm that only a silent type could hold, such as `T` in `T | T[]`, gets none, at any depth.

**Nobody writes a JSON value.** It is `Frozen`: a value gets there only where it is made, or by `Json.project`. An object that others hold is refused. In return, a check of a `JsonValue` against a readonly schema lasts. Tests on a `JsonValue` keep it frozen.

**A getter is not a stored value.** It satisfies a readonly member that names it, which promises the type of each read and not that a read runs no code. A getter without a setter never satisfies a writable member. Nor does it settle which arm of a union the object belongs to, for its next answer may be another. Both hold for a new object too, since nobody else has to hold the object for either to go wrong.

The same rule applies when a dictionary bound supplies the target member implicitly. A writable dictionary cannot make a getter-only member writable. Even if the enclosing object is wholly owned, a getter can return a shared object. Check that result under shared ownership, including when the accessor has a setter. An explicit target declaration takes precedence over the dictionary bound, and a concealed key grants no write.

**A class contract is whole.** To stand in for a class, a source must provide every member that can be used through an instance, including methods and accessors, at types that fit. A class member satisfies an interface that names it. A listing or a copy does not have it, so enumeration stops at a required member that only the class provides. `instanceof` looks at the class of the object, not at its members. The class lasts. Where a language compares classes by name, `Lineage` lists the class that made the object and its bases, and unrelated classes share no object. A class with type arguments is `Erased`: the object does not say which it was made with, so they are not settled. The view it gives can write only what the earlier view could write.

A read needs no test for any of this, and nothing is copied.

## Arrays, JSON and narrowing

* An array is writable unless it is marked readonly. A shared writable array keeps exactly its item type. A new array that nothing else holds may be widened.
* `typeof`, `Array.isArray` and a test for null look one level into `JsonValue`. The arrays and objects found there are readonly.
* `typeof` tells a function apart from other values of type `object`.
* Code that no path reaches keeps the declared type of its variables.

## Limits to evidence and precision

* Observational comparison deliberately keeps non-identical descriptions when a stronger equivalence proof would be needed. Structural comparison uses explicit member constraints, exclusions and unordered alternatives. It does not decide arbitrary logical equivalence of differently factored formulas.
* Safety splits optional fields, booleans and finite unions recursively through named fields. A mixed sequence of booleans is a counterexample to splitting a sequence into an all-true or all-false alternative. Coverage involving arbitrary dictionary domains and recursive JSON is outside this finite decomposition.
* Joint intersections can require exponentially many alternatives for independent Open arms. The three- and four-arm image checks cover finite plain-data domains. Large unions, nested accessors and arbitrary correlations remain unproved.
* The independent search reports Unexamined for unsupported classifications, including bounded all-pass nested searches. Its complete primitive regions concern the listed literals and kinds. Recursive JSON, sharing, flow, generic simplification and arbitrary larger shapes have example or bounded evidence only. No finite run proves universal validity.
