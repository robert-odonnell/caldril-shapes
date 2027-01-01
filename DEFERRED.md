# Deferred shape algebra — audit and measurements

## What expands

The eager comparator in `Algebra.Apply` distributes operations across arms. `Copies` builds compatible intersections for partial views, join takes the product of the resulting alternatives, and meet compares operand pairs. `Algebra.Substitute` reduces closed formulas. These remain available to check complete results.

`Symbolic` records the operation and its operands. `Symbolic.Bind` substitutes arguments while retaining the grouping. Operations at the expression head are interpreted by the query. The library makes no attempt to decide arbitrary satisfiability or equivalence of expressions.

|Consumer|Work performed|
|---|---|
|Single member|Follow overwrites, exclusions and modifiers. Stop early when a required right field wins or one arm lacks a common name. Use per-arm evaluation for general mapping, required members and intersection.|
|Plain data copy membership|Check fitting arms and coverage. No joint rows.|
|General membership|Stream result rows until a witness is found or the alternatives are exhausted.|
|Coverage and listing|Pool the visible contributions. Coverage can stop when every occupied key is accounted for. Listing keeps the distinct fitting views.|
|Assignment|Use a single-column shortcut only where ownership and stability permit it. Stream general rest and join results. Other source transformations and retained targets can need a full description.|
|Complete description, common view and JSON projection|Collect the rows required by the operation. Nested expressions inside map templates use the request's meter.|
|Preparation|Retain operation boundaries. Determine the view needed at each subsequent observation. The root copy or join needs no result union. An intermediate may still require all rows.|
|Execution|Read the current operands in order. Refitting, projection and getters remain observable work.|

Exponential negative searches and large intermediate descriptions remain performance work. Budget exhaustion retains the question. A resolved answer does not depend on the order in which other questions were asked.

## Five families

Release .NET 10 on Windows. Each cell is the median elapsed time in microseconds for one operation after warm-up. The runner measures five calibrated batches. The member query asks for `k0` through a map that adds undefined to a copy. Preparation builds a reusable plain copy plan. Hit and miss are separate membership queries. Execution reuses the plan with the same input and produces a fresh object.

|Family|Arms|Member|Prepare|Hit|Miss|Execute|
|---|---:|---:|---:|---:|---:|---:|
|Disjoint|256|27.61|17.39|43.26|48.63|53.69|
|Independent Open|32|4.03|1.97|44.94|45.96|99.49|
|Overlapping|32|4.44|2.50|68.64|72.65|151.49|
|Dictionary|256|38.00|10.81|63.21|61.26|134.39|
|Nested|28|5.59|3.58|12.56|13.45|31.66|

All four metered operations in each family visited zero combinations. For 32 independent arms the eager representation could contain 4,294,967,295 alternatives. This profile does not construct that representation. The execution column has no query meter.

The first run exposed a cost in dictionary enumeration. A successful 256-arm copy took 21,009 µs and allocated 60,491,328 bytes. The same case took 134 µs and 320,112 bytes after the shortcut. It requires a fitting first arm and total dictionaries with identical value bounds, own declarations only, no exclusions or nominal requirements, and no inherited members on the object. Under those conditions all fitting arms yield the same ordered entries. Tests cover divergent bounds, an inherited member and a missing first required name. The measurements do not establish a universal speedup for dictionaries.

A member query under 128 modifiers took 263 logical work units. Binding a previously instantiated recursive generic took 0.43 µs. A 65-object shared graph and its cyclic variant each required 587 work units for membership. See [before](DEFERRED-COSTS-BEFORE.csv) and [after](DEFERRED-COSTS.csv) for times, work and current-thread allocations.

## Storage

32 available optional keys. Median execution time in microseconds across five batches of 128 calls. Each run uses a shared input layout and a reusable plan. The general path executes a semantic plan and imports its output. The specialised path can use source offsets on indexed and fixed objects. Relocation pairs pass through a dictionary for both offset layouts. A dictionary starts its round trip by moving to an indexed layout. Dictionary plans use the ordinary copy fallback.

|Layout|Occupied|General µs|Specialised µs|Relocate there and back µs|Approximate live bytes per object|
|---|---:|---:|---:|---:|---:|
|Indexed|1|6.112|2.793|0.268|725|
|Indexed|16|22.183|6.652|0.655|2004|
|Indexed|32|29.638|10.245|1.417|3408|
|Fixed|1|4.366|2.130|0.152|662|
|Fixed|16|16.862|6.186|0.935|1738|
|Fixed|32|28.874|10.302|2.982|2887|
|Dictionary|1|4.338|4.424|0.120|709|
|Dictionary|16|18.156|17.646|0.679|2488|
|Dictionary|32|39.095|29.188|1.440|4616|

With all 32 fields occupied the fixed layout retained about 15% less memory than the indexed layout. Specialised copy times were similar. Round-trip relocation was more expensive because the fixed layout converts the insertion history between keys and byte offsets. Prefer fixed storage for stable field sets where retained memory matters.

Live size estimates use the managed heap delta across forced collections with 2,000 retained instances, excluding the shared layout and reference array. They are sensitive to unrelated heap activity. Allocation figures in [the storage CSV](STORAGE-COSTS.csv) use current-thread counters. These results support explicit specialisation when a fixed layout is known. They do not justify choosing a storage representation purely from an occupancy threshold.

## Reproduction

```powershell
dotnet build Caldril.Shapes.slnx -c Release
$env:DOTNET_TieredCompilation = '0'
dotnet Caldril.Shapes.Tests/bin/Release/net10.0/Caldril.Shapes.Tests.dll --deferred-cost
dotnet Caldril.Storage.Tests/bin/Release/net10.0/Caldril.Storage.Tests.dll --storage-cost
```

The earlier CSV records the pre-shortcut implementation. The commands reproduce the current paths. Results vary with host load.
