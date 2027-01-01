# One algebra for object shapes in Caldril

Dec 24, 2026 @Robert

Caldril describes every object type in one way, called a **shape**, and defines each operation on object types once, on shapes. What an object shows is decided by one definition too, called **Enumerate**.

Objects behave as dictionaries, a set of names each with a value. They are stored as fixed fields.

## Principles

1. **Knowledge does not grant visibility.** What an object shows is chosen in the source: by an annotation, a parameter’s type, or a test. What the compiler or the runtime finds out changes which operations are valid, and never what is shown.
2. **One description.** A plain object, a dictionary and a generic `T` are the same kind of thing.
3. **One definition of each operation.** A language feature names the operations it uses, and has no rules of its own about members.
4. **Never claim more than is known.** A guess is not an answer.
5. **Generic code means what ordinary code means.**
6. **Meaning first, storage second.** How a value is stored never changes what it means.
7. **The rules can be tested alone**, with no compiler and no VM.

## Terms

| Concept | The question it answers |
| --- | --- |
| **Declared type** | what may be assigned here? |
| **Current type** | which operations can the compiler prove valid at this point? |
| **View** | which members has the programmer chosen to show, and in what order? |
| **Shape** | which members exist, and what is true of them? |
| **Layout** | how is the value represented? |

Every expression has a current type and a view. A value of the current type always fits the view. A view is a shape and an order, so several views can share one shape, and several shapes one layout.

### Three answers

Every operation gives one of three answers:

- **Proven:** a shape that is known to be right.
- **Check:** a shape, and a test to make when the program runs. If the test fails, the program stops, and names the member and both types.
- **Refused:** no test can tell, or the program has not chosen to show what the operation would show. The message names the member and says what to write instead.

A check is preferred to a refusal wherever a test can tell.

## Shapes

A shape is a set of members, and one statement about everything else, called the **tail**.

### Members

| Part | Meaning |
| --- | --- |
| Name | a text or a symbol |
| Type | what a present value is |
| May be missing | the object may not have the member at all |
| May be `undefined` | the member can be there and hold `undefined` |
| Readonly | this shape may not be used to write it |
| Kind | data, method or accessor |

“May be missing” and “may be `undefined`” are separate, because a copy treats them differently. A missing member leaves an earlier value alone; a present `undefined` replaces it. In TypeScript `k?: number` means both.

### Tails

| Tail | Meaning | Example |
| --- | --- | --- |
| Exact | nothing else | an object made here |
| Open | possibly other members, and nothing is said about them | any object type that is written, such as `{ a: number }` |
| Dictionary(V) | any other member has type `V` | `Record<string, number>` |
| Variable(T) | decided when `T` is filled in | `T extends { id: string }` |

A written object type is Open, because TypeScript lets `{ a: 1, secret: "s" }` be passed as `{ a: number }`. Exact comes only from making the object.

### Exclusions

A tail that is not Exact can exclude a name, in one of two ways:

| Exclusion | Meaning | Where it comes from |
| --- | --- | --- |
| Absent | the object does not have the member; no test is needed | `rest` in `const { secret, ...rest } = dictionary` |
| Unstated | the type says nothing about it; the object may still have it | `Omit<T, "secret">` |

An unstated name cannot be read through the shape, and nothing may rely on its being missing. A key variable, such as the `K` in `Omit<T, K>`, can be excluded in the same way as a name.

### Rules every shape keeps

1. A name appears once: as a member, or as an exclusion.
2. If it is not known whether a member is there, the shape says “may be missing”.
3. A dictionary’s named members fit its type for any name.

`unknown` and `object` are not shapes. They name no members, and do not say that there are none.

## Views

### Where a view comes from

| Construct | View |
| --- | --- |
| Variable, member, parameter or result with an annotation | the declared type |
| Type argument that is written | the type supplied |
| Variable, result or type argument that is inferred | the view of the expression it is inferred from |
| Assignment | the destination’s declared view |
| A test on the list below | the narrowed view, where the test holds |
| `x as T` | `T`, once the value is checked |
| `x satisfies T` | the view of `x` |

A view keeps every arm of a union, and the order in which members are written.

### Assignment and inference

```typescript
const u: A | B = a;   // view A | B, current type A
const w = u;          // view A | B, as u has
```

An assignment changes the current type and never the view. Inference passes on the view, not the current type; otherwise the assignment to `u` would narrow what `w` shows.

### Which tests establish a fact

A test narrows a view because the programmer wrote it. The tests that do so are a fixed list. Each one either **proves** that an arm of a union does not fit, or **names** something to show.

| Test | When it holds | When it does not |
| --- | --- | --- |
| `x.kind === "circle"`, `switch (x.kind)` | rules out arms whose `kind` cannot be `"circle"` | rules out arms whose `kind` can only be `"circle"` |
| `typeof x === "string"` | rules out arms of another kind | rules out arms of that kind |
| `x === null`, `x === undefined`, `x == null` | leaves only the absent value | rules it out |
| `x instanceof T` | shows `T` | rules out arms that are the class `T` |
| `"name" in x` | rules out arms where `name` is absent; if no arm names it, shows `name` as `unknown` | rules out arms that require `name` |
| `isFoo(x)`, declared `x is Foo` | shows `Foo` | nothing |
| `assertFoo(x)`, declared `asserts x is Foo` | shows `Foo`, once it returns |  |

Negated comparisons and swapped sides count as the same test. The `default` of a `switch` has what all its cases rule out.

- **`in` establishes presence, not type.** An object of type `{ a: number }` can hold a `b` of any type. So `"b" in x` does not rule that arm out, and does not make the object a `{ a: number; b: number }`.
- **A predicate is a claim, not a proof.** When it says yes, each member it shows is checked against its type before it is shown. When it says no, it rules out nothing, because the object may fit all the same.
- **No test shows a dictionary** unless the view already accounts for every member. This covers `x is JsonValue`.

### How facts travel

These rules are the same for every test:

| Construct | The view |
| --- | --- |
| `!t` | swaps the two outcomes of `t` |
| `t && u` | `u` starts from what `t` established; both hold afterwards |
| `t \|\| u` | `u` starts from `t` having failed; afterwards, either may hold |
| `if`, `?:`, `while`, `switch` | each branch has its own outcome |
| `return`, `throw`, `break`, `continue`, or a call that never returns | what follows has the other outcome |
| Branches that meet | the views of the branches that reach that point, joined |
| Assignment to `x`, or to a member that was tested | ends the fact, and the declared view is back |
| A function made in the branch | keeps the fact only if `x` is never assigned again |

```typescript
if (x === null || x.kind !== "circle")
    return;

return { ...x };   // view Circle
```

A fact can go out of date when other code changes the object. Enumerate still checks that an arm fits, so the program stops instead of showing something wrong.

### What changes only the current type

Truth tests such as `if (x)`, comparing two variables, a test kept in a variable, predicates that the checker infers, functions that only return a boolean, and assignments. A checker can become better at all of these without changing what a program shows.

Leaving them out costs little. After `if (user)`, the view of `user` may still have the arm `undefined`, but that arm does not fit the object and shows nothing. The result is the same. The list matters only where a test would show **more**.

### Types are part of the program

Types decide what is shown, so they have a meaning when the program runs. Changing an annotation can change the output. A program with its types removed is a different program.

How views are worked out is therefore part of the language, and a change to it gets a version. The compiler can list a program’s views, so two versions can be compared.

The view is fixed for each place in the source before any optimisation, and is not worked out again. Inlining a function keeps the view that its parameter declares.

## Enumeration

**Enumerate(view, value)** gives the members of an object that a view shows, in order. It is the only definition of what is visible.

1. It gives a member when the view names it and the object has it. A dictionary’s view names every member.
2. The object’s own description never adds a member.
3. It calls no getter. Whoever uses it reads each member at most once, in order.

| Operation | What it does |
| --- | --- |
| Spread | enumerate, and copy |
| Rest | enumerate, exclude, and copy |
| `Object.keys`, `values`, `entries` | enumerate, and take the names, the values or the pairs |
| `JSON.stringify` | enumerate, and write each value, going into nested objects through the types of their members |
| `Json.project` | the same, but copy each value |

Each keeps its own rules for symbols, `undefined` and the like.

### Example

```typescript
function copy<T extends { id: number }>(value: T) {
    return { ...value };
}

const user = { id: 1, secret: "password" };
```

| Call | `T` | Result |
| --- | --- | --- |
| `copy(user)` | `{ id: number; secret: string }` | `{ id: 1, secret: "password" }` |
| `copy<{ id: number }>(user)` | `{ id: number }` | `{ id: 1 }` |

In the same way, a function that takes a `PublicUser` and calls `JSON.stringify` writes what `PublicUser` names. The parameter’s type is a serialization contract. It is not a confidentiality boundary: the object still has its other members, and code that tests for a `User` can read them.

### What can be enumerated

| Type | What is known | Enumerating it |
| --- | --- | --- |
| `unknown` | nothing about the value | refused |
| `object` | it is an object | refused |
| Open, naming no members | there may be members, and none is named | refused |
| Exact, with no members | there are none | empty |
| `Record<string, unknown>` | the names are texts, the values are unknown | allowed for one level; the values have no view |

A refusal is never replaced by an empty answer, which would look like a real one.

`console.log(error)` is allowed for an `unknown` error, because it does not enumerate. It gives a description for a person to read: a primitive’s value, an error’s name and message, or the kind of an object. It shows no hidden members, and programs do not depend on its form.

### Order

Order belongs to a view: the names as the type writes them. A new object is made in the order of its first operand’s view, followed by the new names of the next. A member that may be missing has a place kept for it. A dictionary’s entries come in the order they were added.

```typescript
const a: { x?: number; y: number } = { y: 1 };
const c = { ...a, ...{ x: 2 } };   // keys: x, y
```

JavaScript gives `y, x` here, and `x, y` if `a` had an `x`, because its order depends on the values. In Caldril the same code gives the same order.

## Unions

| Operation | Meaning | About |
| --- | --- | --- |
| Common | the members that every arm has | types |
| Each | do it to every arm, and join the answers with “or” | types |
| Visible | the members named by any arm that fits this object | values |

### Common and Each

The checker says which of the two a type means. Take a circle `{ kind: "c"; r: number }` or a square `{ kind: "q"; s: number }`, and remove `kind`:

| Way | TypeScript | Result |
| --- | --- | --- |
| Each | as in `Partial<A \| B>` | `{ r: number }` or `{ s: number }` |
| Common | as in `Omit<A \| B, "kind">` | `{}`, because `r` and `s` are not in both |

The second result is Open and names nothing, so copying through it is refused.

### Visible

Enumerate uses Visible. An arm **fits** an object that has all the members the arm requires, each at its type, and has none of its optional members at another type. An accessor is judged by its declared type.

| Union | Object | Arms that fit | Visible |
| --- | --- | --- | --- |
| `{ a: number } \| { b: number }` | `{ a: 1, b: 2 }` | both | `a`, `b` |
| `{ a: number } \| { a: number; b: number }` | `{ a: 1, b: 2 }` | both | `a`, `b` |
| `{ a: number } \| { a: number; b: number }` | `{ a: 1, b: "s" }` | the first | `a` |

- If no arm fits, the value is not of this type, and the program stops. If no test can tell, the operation is refused.
- When one arm fits, the order is that arm’s. When several fit, it is the order the object was made in, because arms have no order between them.
- Where two arms can fit the same object, each arm of a copy’s result says that the other’s members may be there.

`null` and `undefined` can be arms. They name no members, and never cause a refusal. Whether an operation is valid on a value that may be absent is a question for its current type.

### Simplifying a union

```typescript
type A = { id: number };
type B = { id: number; secret: string };
```

Every `B` is an `A`, so `A | B` accepts exactly what `A` accepts. But `A | B` shows `secret`, and `A` does not.

**An arm may be dropped only when no program can tell:** another arm fits every object that it fits, and names the same members in the same order. This holds wherever values are joined: a conditional, `??`, the elements of an array, several `return`s, and inference. TypeScript usually drops `B` there; Caldril keeps it.

## Operations

Some operations make a **new object**. The others change only the **type** through which the same object is seen.

| Operation | TypeScript | Members | Tail | New object? |
| --- | --- | --- | --- | --- |
| Join | `{ ...a, ...b }` | all names; the later one wins | Exact, unless an operand is a dictionary or a `T` | yes |
| Keep | `Pick<T, K>` | the names in `K` | Open | no |
| Remove | `...rest` | all but those in `K` | as Join, with `K` absent | yes |
| Remove | `Omit<T, K>` | all but those in `K` | not Exact, with `K` unstated | no |
| Mark | `Partial`, `Required`, `Readonly` | same names, one property changed | the same | no |
| Map | `{ [K in keyof T]: F<T[K]> }` | same names, new types | the same, a dictionary’s type mapped too | no |
| Meet | `A & B` | all names; a shared one satisfies both | what both tails allow | no |

### Join

For a name in both `a` and `b`:

| `b`’s member | The result’s type | May be missing |
| --- | --- | --- |
| always there | `b`’s | no |
| may be missing | `a`’s or `b`’s | only if both may be |

The result takes its shape from the views of the operands, and not from their current types. Readonly is dropped, because the copy is a new object. A class’s methods are left out, because they are not members of the object itself.

For example, `a: { k: number }` joined with `b: { k?: number }` gives a `k` that may be `undefined`, because `b.k` can be there and hold it. TypeScript says `number`. Where a `number` is wanted, the answer is a check.

### Join and Meet

TypeScript gives a generic `{ ...s, ...e }` the type `S & E`. That is true only when each shared member of `e` also fits `s`. The algebra compares the two, member by member: proven where the later type fits the earlier one, a check where it might, and refused where no value fits both.

### Changing only the type

Writes are shared, because it is the same object. A writable member must keep exactly its type. A readonly one may be seen as something wider.

## Dictionaries and JSON

### Seeing an object as a dictionary

A dictionary’s view names every member, so it shows whatever the object holds.

**An object can be seen as a dictionary when its view accounts for every member it has, and each can itself be seen as the dictionary’s type.** An Exact shape accounts for every member. An Open one does not, and is copied first.

```typescript
const user = { name: "Robert", password: "secret" };
const publicUser: PublicUser = user;                   // names only name

const a: Record<string, string> = publicUser;          // refused
const b: Record<string, string> = { ...publicUser };   // name, and nothing else
```

Both members are texts, so a check on their types would pass, and show the password. That is why the answer is a refusal and not a check.

The dictionary is readonly, unless the object is new and nothing else can see it, as in `b`. Otherwise a name added through the dictionary would make the object more than its Exact shape says.

### `JsonValue`

```typescript
type JsonValue =
    | null
    | boolean
    | number
    | string
    | JsonValue[]
    | { [key: string]: JsonValue };
```

`JsonValue` is a contract for exchanging data. A value gets it in one of two ways:

- **Where it is made.** `JSON.parse` returns a `JsonValue`, because it makes every object itself. A host that supplies JSON says so in its contract, as in `receive(): Promise<JsonValue>`.
- **By projection.** `Json.project` copies through the views, level by level.

```typescript
const envelope = { sender: publicUser };       // exact, but its sender is not

const a: JsonValue = { ...envelope };          // refused: sender is Open
const b: JsonValue = Json.project(envelope);   // { sender: { name: "Robert" } }
```

Projection leaves out a member that is `undefined`, and copies an object twice if it is reached twice. It is refused for a member with no view, such as an `unknown`, and for one with no JSON form, such as a function. An object that contains itself stops the program.

### `unknown`

`unknown` is a deliberate loss of visibility. The view was never part of the object, so no test can find it again. It can only be chosen anew, by naming what is expected:

| Test of an `unknown` value | Answer |
| --- | --- |
| Is it a primitive? | allowed |
| Does it have these named members, at these types? | allowed; it shows those members and no others |
| Is it a dictionary, or any JSON value? | refused |

The refusal covers every way of making the claim: `value as JsonValue`, a function that says `value is JsonValue`, and a schema whose `T` is filled in with a dictionary.

A schema can report that a member of an `unknown` value is missing or wrong, but not that it has extra ones, because that would show them. A schema that has to reject extra names takes a `JsonValue`.

## Generic types

Where `T` is unknown, an operation gives a formula instead of a list of members. `{ ...item, id: 7 }` is `join(T, { id: number })`.

### Filling in `T`

| When | How |
| --- | --- |
| The compiler sees the call | fill in `T`, and work the formula out as for known types |
| It does not, as in another project | the caller passes the view of its type, and the runtime library works it out |

Both run the same operations on the same description. A view that is passed holds, for each member in order: its name, how to read and write it, whether it may be missing, and how to test its type. For a union it holds one view for each arm. The runtime library owns this form, so every project reads it the same way.

### Comparing shapes

| Relationship | Question | Used for |
| --- | --- | --- |
| Structural equivalence | do they describe the same permitted members and values? | writable members, and telling whether two types are one |
| Assignability | can one safely be used as the other? | passing, returning and reading a value |
| Observational equivalence | can a program distinguish them? | simplifying a union, and replacing one way of making or storing an object with another |

`{ x: number; y: number }` and `{ y: number; x: number }` are structurally equivalent, and each is assignable to the other. They are not observationally equivalent, because a copy shows the order.

Most formulas come to a common form: a list of parts joined from left to right, each a set of known members, or `T` with names kept, excluded or mapped. The same form proves structural equivalence. Different forms prove nothing.

Nested maps, intersections and conditional types may not come to that form. They are kept as they are written, and worked out when `T` is filled in. An answer that is needed earlier and cannot be worked out counts as not proven.

## Laws

Ten laws are stated. The others follow from them and from the definitions, and are tested all the same, because code can break them separately.

### Stated

| # | Law |
| --- | --- |
| 1 | **Truth.** The result of an operation on real values fits the shape the algebra gave |
| 2 | **Early or late.** Filling in `T` and then working a formula out equals working it out and then filling in `T` |
| 3 | **Visibility.** Two objects made in the same order, that agree on the members a view names, enumerate the same through it |
| 4 | **Stability.** Assignment, naming, optimisation and a better checker leave every view as it is |
| 5 | **Each.** An Each operation on `A \| B` equals the operation on `A` or on `B` |
| 6 | **Visible is a set.** The order of the arms, and repeating one, change nothing |
| 7 | Joining is grouped any way: `(a, b), c` equals `a, (b, c)`. Joining with `{}` changes no members |
| 8 | Keeping names twice, or removing them twice, equals doing it once |
| 9 | A copy that keeps `K` and a copy that removes `K`, joined again, give every visible member back |
| 10 | Meet does not depend on the order, for data members |

### Following from them

| # | Law | Follows from |
| --- | --- | --- |
| 11 | Copying twice through one view equals copying once, for plain data | 3, and Visible |
| 12 | Listing an object and listing its copy give the same names in the same order | 3, and Order |
| 13 | The order of a copy depends only on its operands’ views, unless several arms fit | Order |
| 14 | Adding an arm to a union never hides a member | Visible |
| 15 | A test that rules out an arm changes nothing that is shown; only a test that names something shows more, or less | Visible |
| 16 | One operation reads each member at most once, however many arms name it | Enumerate |
| 17 | Inlining, constant propagation and specialisation keep the view of every enumeration | 4 |
| 18 | What a variable shows does not depend on the type of the expression assigned to it | 4 |
| 19 | After `const w = u`, `w` shows what `u` shows; an inferred type argument does the same | 4 |
| 20 | `JSON.stringify(x)` equals `JSON.stringify(Json.project(x))`, wherever the projection is allowed | Enumerate |
| 21 | Objects that agree on what their views show, at every level, have equal projections | 3 |

Law 11 holds even when the first copy changes which arms fit. For `{ a: number } | { a: number; b?: number }` and the object `{ a: 1, b: "s" }`, only the first arm fits. The copy `{ a: 1 }` fits both. The new arm adds nothing: whatever it names is already in the copy, or was left out of it.

### Looking true, and not

Each has a test that shows it does not hold:

| Looks true | Why it is not |
| --- | --- |
| `{ ...a, ...b }` equals `{ ...b, ...a }` | the later one wins |
| `{ ...a, ...b }` is an `A & B` | a shared member may fit only one |
| `{ ...a, ...a }` has the same type as `a` | the copy is writable, Exact, and without class methods |
| Keep and remove, joined again, give the same object | the order can differ |
| `Required<Partial<A>>` is `A` | a member that could be missing in `A` no longer can |
| Removing a name from `A \| B` equals removing it from each | only Each does that |
| If every `B` is an `A`, then `A \| B` is `A` | `B` can name members that `A` does not |
| Structurally equivalent types behave the same | a copy shows their order |
| A name that `Omit` removed is missing | it is unstated |
| The members of an Exact object are Exact | a nested object keeps its own view |

## Testing

### The model

The model is a small, slow program in which every object is a dictionary. It is written from the definitions in this paper, and never asks the algebra anything. It works out the right **value**, and which **answer** is right, by trying values that represent the types taking part:

- each literal the types mention, and a value of the same kind that none of them mentions
- a value on either side of each constraint
- a missing member, an explicit `undefined`, and a value of another kind
- a member that no type names, at every level

| What it finds | What that shows |
| --- | --- |
| A value that does not fit | “proven” is wrong |
| Some fit, some do not, and a test can tell | the answer is a check |
| None fits, no test can tell, or a member would show that was not chosen | the answer is refused |
| Every value fits | “proven” stands, for the values tried |

**The model disproves; it does not prove.** For members made of primitives and literals, one value from each region that the types mark out is enough to be sure. For nested objects, text patterns and recursive types it is evidence, up to the size tried. The proof belongs to the algebra: every proven answer names the rule it follows from.

### What a program must do

| Answer | The program must |
| --- | --- |
| Proven | compile, and give the model’s value, with no check made |
| Check | compile, give the model’s value when the test holds, and stop at that member exactly when it fails |
| Refused | not compile, and report the expected kind of diagnostic |

Refusing too much is a bug, as accepting too much is. Where the algebra is knowingly stricter than the model, the case is on a short list with its reason. It is never looser.

### Three layers

| Layer | Proves | Time |
| --- | --- | --- |
| Algebra | the laws, on generated shapes | seconds |
| Storage | every accepted shape gets a layout that can hold its values | seconds |
| Compiler, on generated programs | the table above, order of evaluation, sharing, getters, and other projects | minutes |

## Boundaries

**The checker** says what the source means, following Microsoft’s design. It hands over the declared type, the current type and the view of each expression, once. An arm or an order that it has dropped cannot be recovered later. Where its type claims more than the algebra can prove, the algebra’s answer counts.

**Storage** is worked out from the shape. The algebra never asks how something is stored, so storage can change without changing what a program means. Whatever the algebra accepts can be built.

**The algebra** is a library of its own. It knows neither the checker nor the VM.

| Not covered | Why |
| --- | --- |
| Private members and class identity | a class is told by its name, not only by its members |
| Order of evaluation, and what a getter does | that is about running code, not about types |
| Functions | arguments and results have rules of their own; a shape only holds a function’s type |
| Async, generators, building strings | not about an object’s members |
| Arrays and tuples | a tuple could be a shape with numbered members, but not at first |

## Alternatives not taken

| In this design | The alternative |
| --- | --- |
| The view decides what is shown | show every member, as JavaScript does; types then never change the output |
| Everything that lists members uses Enumerate | only copies do; listing shows the whole object |
| A written type sets the view, and assignment keeps it | follow the current type, so that one type answers both questions |
| Joined values keep every arm | simplify as TypeScript does; types are shorter, and members can disappear without a sign |
| Order comes from the view | keep the order in which members were added, as JavaScript does |
| An Open shape is copied before it is a dictionary | check that every member fits; hidden members then show |
| `unknown` cannot be enumerated or become a `JsonValue` | keep a view beside every unknown value at run time |
| Check where a test can tell | refuse whatever is not proven |
| `k?: number` can hold an explicit `undefined` | forbid it, which saves a check |
