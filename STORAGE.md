# Standalone managed storage

The managed implementation lives in `Caldril.Storage`. Its only project dependency is `Caldril.Shapes`. The algebra supplies an `IObjectSlots` interface with construction-ordered keys, lookup and slot replacement. Both its simple `Obj` and the storage library's `ObjectRef` use the same observation algorithms. No graph conversion is required before fitting.

## Representation and plans

A reusable `Layout` maps keys to offsets. An indexed instance holds a nullable slot array. A dictionary instance uses a key-to-slot table and shares the store's `DictionaryLayout` across arbitrary key sets. Both maintain first insertion order separately. A missing slot differs from a slot holding null or undefined. Inserting an unknown key extends an indexed layout or adds a dictionary entry. Relocation can change representation and checks that every occupied name survives before installing a replacement. The managed reference stays stable, including through back edges. Slots carry ordinary CLR values and references. The CLR handles lifetime.

A third representation, `Store.FixedLayout`, shares a descriptor for up to 256 keys. Each instance records insertion order as byte offsets into the descriptor. The slot array already distinguishes absence from a present null or undefined, so there is no second presence bitmap. Replacing a key keeps its position. The first unknown key promotes that instance to a growable indexed layout in construction order. Other objects sharing the descriptor are unaffected. Explicit relocation can return the object to a fixed layout covering all occupied keys. The limit applies only to this representation.

A fixed single declaration allows `PlanCopy` to precompute source offsets. Execution revalidates the view, captures the current slots and then reads each selected slot once. A changed layout, a construction-ordered view, a reference, a union or a dictionary uses ordinary enumeration. A plan also falls back when an own field is supplied only through inheritance. Class methods and class accessors stay outside the slot array. Relocation keeps class identity and inherited declarations. A plain copy inherits neither. Dynamic copies and joins temporarily materialise an algebra object and transfer its occupied data into fresh storage. They never recursively copy nested objects. Projection produces the algebra's JSON value.

A shallow copy establishes at most `Ownership.Outer`. Its children can still be reached through other references. The storage interface is the low-level implementation of slots. A caller making writes through a typed view remains responsible for the algebra's write permissions and for keeping frozen JSON immutable. The raw managed slot API does not enforce ownership.

## Grouped expression plans

`Store.Prepare` takes a retained expression and a work allowance. The resulting `MaterialisationPlan` describes observations and copy boundaries without capturing values. `Store.Execute` supplies the current objects in left-to-right operand order. Each rest excludes names before reading. Each join observes its left result before starting its right subtree. An intermediate result is enumerated under its own view, allowing a different set of arms to fit. A failure stops later reads. The plan does not memoise successful fits or getter results across uses.

`Store.Specialise` accepts a single shallow copy with no excluded keys. It derives a layout-specific `CopyPlan`. A changed layout or inherited name can force ordinary enumeration. Dictionary layouts always use the general path. An attempt to specialise a grouped join as a single copy is rejected.

Each transition shares the unchanged branches of the offset map. The full list of layout fields is materialized on demand. Instance slot capacity doubles when needed. This keeps a long chain of additions from retaining a full copy at every step. Packed fields, specialised joins, native memory and concurrent writes remain open. See [storage measurements](DEFERRED.md#storage).

Occupied fields alone cannot reconstruct enumeration. The same value built as y then x lists x,y through a fixed {x,y} annotation and y,x when two distinct arms fit. A missing optional field can also affect a later spread despite having no occupied slot.

## Information that must survive

|Observation|Source of truth|Required behaviour|
|---|---|---|
|Construction order|The construction event, after resolving operand order and first introduction of each occupied key|Recover the actual order for this value when several arms fit or a copy follows construction order. A shared order descriptor is sufficient where all values share that order.|
|View-defined order|The view selected at the source location, including nested and substituted views|Preserve its declaration order and distinct arms through inference, calls, specialisation and lowering. Layout order is irrelevant.|
|Presence|The current value or a proof that presence is constant|Distinguish a missing slot from a slot containing undefined. A present undefined can overwrite an earlier value.|
|Reserved optional positions|Ordered declarations of the fitting views, actual presence and construction order|Reconstruct agreed gaps before a subsequent spread. A merged list of names can lose which arms actually agreed. The prototype retains contributing orders on joint copy views. Only visible names may participate.|
|Dictionary insertion order|The dictionary's logical insertion history|Enumerate inserted entries in order. Materialising a dictionary drops unoccupied reservations. Replacing an existing entry must preserve its position.|
|Arm refitting|The selected arm descriptions and the current value at the point of enumeration|Check required and optional fields, exclusions, tail constraints and accessor declarations without reading getters. Revalidate after a copy, assignment or alias mutation. Reuse a fit result only with proof that it remains valid.|

These are recoverability requirements. They impose no per-object field list, layout or representation. Shared view information can describe many values. Per-value facts need storage only where they cannot be derived or proven constant. A value's storage must never restore a view deliberately erased by unknown.

## Acceptance scenarios

1. Run the same value through reversed fixed views, a single fitting arm, multiple fitting arms and a dictionary. Compare ordered entries, read counts and serialised output with the standalone algebra.
2. Cross absent, present undefined and ordinary values with earlier and later overwrites. Include optional positions before, between and after occupied keys.
3. Replay both relative-position counterexamples in [the semantic notes](SEMANTICS.md) before and after copying. Include a joint arm whose contributors named different subsets of the present fields.
4. Run each spread grouping independently with optimisation enabled and disabled. Include both the dictionary and arm-refitting counterexamples. Check failures, getter evaluations and order, not only final fields.
5. Exercise alias writes, nested views, projected copies and late generic substitution across module boundaries. Verify that equivalent layouts can support different source views without exposing hidden fields.

The standalone suite covers managed execution, including fixed and dynamic copies, relative reservations, both grouping counterexamples, aliases and relocation. The level 1 interpreter in caldril-compiler (`Caldril.Hil.Run`) keeps its objects in this storage. The VM has storage of its own, which this suite does not cover.

## JavaScript objects

Use `Store.Create`, `Own`, `Lookup`, `Define`, `Delete` and `OwnKeys` for JavaScript.
The raw algebra API above still describes construction and must not be used for JavaScript writes.
The empty layout belongs to a store. A transition caches its successor weakly. A live object or copy plan keeps its layout strongly. Once a successor dies, another addition can rebuild it. The old reference cannot designate the new layout. A growing cache drops dead edges and their names, and symbol keys bypass the cache so a symbol can die.

The CLR traces the same references as the program, including cycles through prototypes, captured variables and live iterators. An object is its own identity. There is no number to recycle. The interpreter uses conditional weak tables for internal state, so even a value referring back to its owner cannot keep that owner alive by itself. Ordinary variables and temporary operands stay strong until their last use. This avoids a second collector that would also have to trace suspended calls and host callbacks.
The layout gives the offset, descriptor kind and flags. Check presence at that offset even after a layout hit.
A slot holds data or the getter/setter pair, since functions can close over different variables in each instance.
The dictionary representation keeps attributes per instance. Relocation transfers them along with the slots.
The caller completes partial descriptors, converts length to a number and invokes accessors with the original receiver.
Prototype and extensibility live on the object. Changing a prototype checks the chain for cycles.
OwnKeys stably orders array indices before strings and then symbols. Deletion removes the insertion record.
Arrays keep length and its writable bit beside a dense list with a private hole marker and a table for distant or unusual indices.
Shrinking visits present indices backwards. A permanent element stops deletion and sets the resulting length to its index plus one.

## ArrayBuffer storage

A `ByteBlock` holds the bytes shared by the views of one non-shared ArrayBuffer.
Its optional maximum distinguishes a resizable buffer from a fixed one. Shrinking
discards the tail and growing fills new bytes with zero. Detachment makes every
view out of bounds, including a view of length zero. A fixed block can become
immutable after initialization. A caller must release spans before changing
the block or running code that may do so.

Views keep their original offset and either a fixed byte length or no length.
`ViewLength` returns the current byte length or null when out of bounds. This lets
a fixed view become usable again when the buffer grows.
