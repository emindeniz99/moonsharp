# What makes a collection long, and what the incremental collector costs

Date: 2026-12-24. Interpreter: `batch/2026-12-24-i` 76dc1087. A survey with prototypes, to throw away:
[heap](2026-12-24-collection-length-heap.patch), [barriers](2026-12-24-collection-length-barriers.patch). Proposal 1 is implemented,
[below](#implemented-write-barriers); the rest is not.

Marks: [C] read in the code, [S] measured here, [U] an estimate or an assumption. IL2CPP means Unity 6000.0.85f1's own linker, il2cpp and
libil2cpp in a console program on Linux x64, without the engine. **No phone and no ARM processor was measured.** Harness:
[CollectionLength](../../src/DevTools/Research/CollectionLength/README.md).

## Answer

- **A collection looks at each object that lives and at each place for a reference in it.** A made-up game of 27 MB has 155,000 objects
  with 722,000 places, half of them null, and takes 5.0 ms here. Nearly half of the objects and about half of the time are tables.
- **Three changes of the heap make it 13% shorter**, and the heap 12% smaller: 5.0 to 4.3 ms.
- **With the incremental collector, Unity's default, the length matters less.** A full collection is split, only 0.2 to 1.4 ms at its end are not.
- **But that mode makes our own code slower: Lua takes 1.75 times as long,** because each store of a reference, also of null, marks its page.
  This was not known here. Asking before such a store brings it to 1.45. That is worth more than the rest of this note.

## What a game keeps

200 scripts (289 KB), 5,000 items of 8 fields with three small tables each, 500 lists of 100 numbers, 1,000 objects with three closures,
10,000 texts, 100 coroutines, 1,000 C# objects. Counted on .NET with the sizes of IL2CPP [S]; time by adding one part after the other, median of 7 runs [S].

| Part | Collection, ms |
|---|---:|
| items: 20,000 tables | 2.74 |
| 200 scripts | 1.20 |
| objects with closures | 0.31 |
| lists of numbers | 0.26 |
| texts | 0.25 |
| `new Script` | 0.09 |
| coroutines, C# objects | 0.05 each |

| Class | Objects | KB | Places for a reference | Null |
|---|---:|---:|---:|---:|
| `Table.Entry[]` | 21,217 | 7,900 | 252,400 | 118,112 |
| `CodeInstruction[]` | 1 | 4,040 | 0 | |
| `Table` | 26,723 | 3,340 | 160,338 | 84,675 |
| `LuaValue[]` | 5,708 | 3,229 | 105,079 | 80,345 |
| `String` | 28,669 | 2,598 | 0 | |
| `int[]`, nearly all buckets of tables | 21,220 | 2,000 | 0 | |
| `SourceRef` | 16,271 | 1,016 | 16,271 | 16,271 |
| `SymbolRef` | 12,045 | 564 | 24,090 | 12,044 |
| `SymbolRef[]` | 4,024 | 394 | 28,825 | 3,745 |
| `SourceRef[]` | 204 | 334 | 41,321 | 9,974 |
| closures, their upvalues and arrays | 11,201 | 738 | 30,403 | 6,602 |
| everything else | about 8,000 | about 900 | about 63,000 | |

## 100,000 objects of a kind

Milliseconds of one collection [S]. "Shuffled": the list that holds them is in another order than the memory, so the processor's cache helps less, as on
a phone or in an old heap. The machine has two speeds; two runs differ by up to 1.3, shuffled by up to 2.

| Kind | Bytes each | In order | Shuffled |
|---|---:|---:|---:|
| C# object with one null | 48 | 1.1 | 1.8 |
| `double[100]` | 1,365 | 1.9 | 2.3 |
| `object[100]` of nulls | 1,365 | 33 | 42 |
| string of 20 characters | 81 | 1.0 | 1.0 |
| userdata | 111 | 2.2 | 3.8 |
| `{}` | 128 | 3.6 | 3.4 |
| closure without, with one upvalue | 160, 208 | 5.2, 6.8 | 11.7, 21 |
| table with 2 or 4 fields | 465 | 10.5 | 29 |
| table with 8 fields | 720 | 12.6 | 20 |
| list of 4 numbers | 274 | 7.2 | 19 |
| **list of 100 numbers** | 4,224 | **126** | 135 |
| coroutine that waits | 4,184 | 80 | 134 |

A place costs about 10 ns in an array of structs (il2cpp has a function of its own for them, `GC_gcj_vector_proc`, `gc/BoehmGC.cpp`) and 3 ns in an
`object[]`, null or not. An array without a reference field costs nothing for its length [C, S].

## References that need not be there

- **The buckets of a table** are an array of their own: one object in seven of the heap.
- **A list of numbers** is an array of `LuaValue`, whose `Object` is null for each number. 100 numbers take 1.3 µs, a `double[]` 0.02.
- **Source positions** are an object each, held by the code and by the list for breakpoints: 16,000 objects and 41,000 places that nothing needs until
  there is an error, a call of C# or a debugger.
- **Pointers back to the `Script`** (27,000 in tables, 4,000 in closures) cost a look at a mark that is set already. Not worth a change alone [U].
- **Code** has none since `perf/struct-code`: 4 MB in one step.
- With code per chunk (`perf/chunk-code`) the same objects are there while a chunk lives, and go when it goes.

## Unity's incremental collector

`--incremental-g-c-time-slice=3`. As Unity does it, a frame asks for steps until 3 ms are used; Lua writes to its heap in between, and allocates nothing. 600 collections, three runs [S]:

| Tables written to in a frame | Full collection, ms | Its last step, median | Longest |
|---|---:|---:|---:|
| 0 | 3.6 to 4.6 | 0.2 to 0.3 | 0.5 |
| 200 | 3.7 to 6.2 | 0.3 to 0.4 | 0.5 |
| 2,000 | 4.4 to 7.6 | 0.6 to 1.0 | 1.6 |
| 10,000 | 4.7 to 7.8 | 0.9 to 1.4 | 1.6 |

- 19 of 20 collections are small ones: what lived before stays marked, and only pages that were written to are looked at again
  (`GC_full_freq`, `alloc.c`). They took less than 0.01 ms here, where nothing new was made.
- A step takes 5 µs, so nothing of ours is too large to split, not a large array either [S].
- **What it cannot split is the last step:** the world stops, all pages written to since the start are looked at again, and
  the lists of free memory are made new (`GC_stopped_mark`, `GC_finish_collection`) [C]. It grows with the pages a frame writes to.

## The price of write barriers

In this mode il2cpp puts a call after every store of a reference, and after every copy of a struct that has one. It does not look at the
value [C]: `Il2CppCodeGenWriteBarrier` always marks the page, with an atomic `or`. Copying a number into a local is such a store. `LuaValue.SetNumber` says that "storing null
needs no GC write barrier"; on IL2CPP that is not so.

`VmLoops`, the same code built without and with the incremental collector, smallest of 6 to 8 runs [S]:

| | Without | With | With, prototype |
|---|---:|---:|---:|
| 9 games | 1 | **1.75** | **1.45** |
| `game_behaviour` | 1 | 2.14 | 1.68 |
| call without arguments | 1 | 3.17 | 2.14 |
| call with 2 arguments and a result | 1 | 3.49 | 1.92 |
| Instructions, 105 loops | 1 | 1.20 | not counted |

With the collector switched off (`GC_DONT_GC=1`) the games take the same 1.77: it is the barriers, not collections. Five instructions in six are the same, so the time is in
the atomic operation. What that costs on a phone's processor decides how much this is worth there [U].

One store of a reference on two ARM64 processors, in ns, `src/DevTools/Research/VmLoops/barrier-cost.c` with plain flags, 8 slots, measured on
2026-12-25 on GitHub's machines [S]:

| | Neoverse N2, gcc 13.3 | Apple M1 (virtual, macOS), Apple clang 17 |
|---|---:|---:|
| The store alone | 1.05 | 1.01 |
| Store and mark (relaxed) | 4.82 | 2.30 |
| Store and mark (sequentially consistent) | 6.24 | 7.52 |
| Store, look at the bit, mark if it is clear | 1.96 | 1.35 |
| Compare first, the same reference: no store | 1.06 | 1.10 |
| Compare first, another reference: store and mark | 4.94 | 2.27 |

So a store with a relaxed mark costs 3.8 and 1.3 ns more than one without, and to compare first costs nothing that can be measured. With 4 MB
of slots instead of 8, or with `-march=armv8.1-a`, no number moved by more than 0.5 ns. Neither is a phone, and both compilers can use one
instruction for the mark where clang writes a loop for a phone [U].

## Three proposals

In this order:

1. **Ask before storing null or the same reference.** `LuaValue.SetNumber`, `SetBoolean`, the copy of a value into a local or onto the stack, clearing a popped slot
   and a frame. About 50 lines, unit suite 2,183 of 2,183.
   - *Gain:* Lua in Unity's default mode 17% faster (1.75 to 1.45), calls of Lua functions 33 to 45%.
   - *Price:* where there are no barriers, 3 to 4% slower: IL2CPP without the incremental collector 1.04, Mono 1.03; on .NET 8 within the noise. `#if ENABLE_IL2CPP` would keep it
     out of .NET and Mono. DLL about 500 bytes.
   - *Breaks:* nothing found.
   - Not clearing popped slots until the call from C# returns gave 3% more (1.40) and keeps objects alive longer: not proposed.
2. **Tables with less to look at** ([implemented](#implemented-smaller-tables)). The buckets go into four bytes of an entry that are empty today, and a list that only has numbers is a `double[]`
   until something else is stored.
   - *Gain:* a table with 4 fields 465 to 401 bytes, with 8 fields 720 to 640; a list of 100 numbers 4,224 to 1,493 bytes and 126 to 6 ms for 100,000 of them.
   - *Price:* none in time: with 3, 0.99 of the time on IL2CPP and Mono, the same number of instructions. About 200 lines in `Table`, and a second form of the array part that each new
     function of `Table` must know. A list that starts with numbers and then gets something else is copied once.
     With 3, the DLL grows by 2 KB.
   - *Breaks:* what `MeasureMemory` counts. Four tests of sizes and two that read the private bucket array fail as expected.
3. **Source positions as numbers.** An array of structs without references, and a `SourceRef` when one is asked for.
   - *Gain:* 16,000 objects and 57,000 places less for 289 KB of source, the scripts' part of a collection 1.20 to 0.91 ms.
   - *Price:* loading a chunk of one line takes 10% more instructions, 5 KB 2%. The first call of a C# function from each place makes an object.
   - *Breaks:* the debugger, which marks breakpoints in the shared `SourceRef`: 59 of its tests fail in the prototype. It would have to keep breakpoints by position. `perf/chunk-code` changes the
     same arrays, so this comes after it.

2 and 3 together, median of 7 runs: collection 4.98 to 4.32 ms, heap 31.2 to 27.5 MB [S]. In the incremental mode a full collection took 3.6 to 4.6 ms before and 2.0 to 3.4 after.

Not proposed: **tables that share the names of their fields**, as other engines have them. The collector would need about half of the time for them (5.5 ms for 100,000 with 4 values, 10.5 today; shapes in C#
that stand in for them [S]), but it is a new `Table`, and every access goes through it.

## Implemented: write barriers

Branch `perf/write-barriers`, against 7d8e4ecb. The same machine and `VmLoops`; four programs in turn, the smallest of 8 runs, each linked once, so a mean says
little below 4% and one row little below 10% ([why](../../src/DevTools/Research/UnityLocal/README.md#comparing-two-builds)) [S]. Time against the old code without the incremental collector:

| | New, without | Old, with | New, with | With: new against old |
|---|---:|---:|---:|---:|
| 105 loops | 1.04 | 1.83 | 1.26 | **0.69** |
| 9 games | 1.05 | 1.82 | 1.27 | **0.70** |
| 3 calls and `fib18` | 1.00 | 2.98 | 1.31 | **0.44** |
| loading 5 KB of source | 1.00 | 1.63 | 1.66 | 1.02 |

A second build on another machine, against 27d64749, the mean of four link orders [S]: with the incremental collector nine games 0.689 (`game_results` 0.53,
`game_inventory` and `game_parse` 0.88), 96 small loops 0.697; without it 0.979, where the old code against itself gave 1.031, so no price that
can be measured. One round there had `pcall_error` at 1.32; 12 runs here gave 0.92 for the smallest and 1.16 for the median, so it is noise or close to it.

Barriers per operation, counted in the generated C++ (`barriers.sh`) [S]:

| | Old | New |
|---|---:|---:|
| empty loop, field read or write | 2 to 9 | 0 |
| call without arguments | 13 | 4 |
| `game_particles` | 1,519 | 176 |
| `game_entities` | 2,051 | 907 |
| `game_path` | 27,056 | 6,435 |

- What is left are nearly all stores where the reference changes. A call puts its function onto the stack and into the frame, and clears both.
- **A second cost came to light.** il2cpp asks in each method of a type with static fields whether the class is initialized, and `LuaValue` had four. With these questions
  the new code took 1.135 of the time without the incremental collector. Without them 1.04, and 1.002 of the instructions. `DynValue`, `Processor`, `Table` and `ValueStack` still have some,
  [worth less than 1%](#the-other-class-checks).
- The unit suite as IL2CPP code, in one order of the tests: 2,046 pass and 4 fail, the same 4 as before. With the incremental collector it was run in another order.
- **Outside IL2CPP the code is nearly the same.** Instructions, 28 loops: Mono 0.999, .NET 8 1.011. Time, 21 loops: Mono 0.99; .NET 8 without tiers 0.98 and
  1.00 in two series, with them 1.02 in one (the old build against itself was only run without tiers: 1.00 twice). The DLL grows by 512 bytes.

## Implemented: smaller tables

[C] Branch `perf/table-memory`, against 495e5bba, 2026-12-24. The second proposal, with Lua 5.5's integers. A list has one kind for all its values, floats or integers, and keeps their
eight bytes in a `long[]`. `LuaValue` has both numbers in the same bytes, so nothing is converted. Not a `double[]`: 32-bit Mono copies doubles through x87 registers, which can change the bits
of an integer.

Bytes a table, and one full collection with 16,384 of them, on .NET 8:

| | Before | After | Collection, ms |
|---|---:|---:|---:|
| `{x=1, y=2}` | 392 | 352 | 1.7 to 1.5 |
| eight fields | 632 | 576 | 2.3 to 2.2 |
| `{1, 2, 3}` | 224 | 160 | 1.2 to 0.9 |
| 100 numbers, appended | 3,200 | 1,152 | 10.4 to 2.0 |
| 1,000 numbers, appended | 24,704 | 8,320 | 72.5 to 1.7 |
| 100 strings, appended | 3,200 | 3,200 | 12.6 to 12.2 |

Time against before, register engine, Lua 5.5. IL2CPP: Unity 6000.0, x64, incremental collector, least of 21 to 40 runs in each of four link orders. Mono and .NET 8: instructions.

| | IL2CPP | Mono | .NET 8 |
|---|---:|---:|---:|
| 106 loops of VmLoops | 0.99 | 0.984 | 0.979 |
| nine games | 0.98 | 1.00 | 1.00 |
| `t[#t + 1] = i` | 0.58 | 0.79 | 0.44 |
| `table.insert(t, i)` | 0.81 | 0.89 | 0.61 |
| `ipairs`, 100 numbers | 0.90 | 1.02 | 0.92 |
| `table.sort`, 100 numbers | 0.97 | 0.94 | 0.92 |
| `table.concat`, 100 numbers | 1.02 | 1.03 | 1.08 |

- **A value in pieces is slow to copy.** `sort` first took 1.29 of the time on IL2CPP, with only 7% more instructions on Mono. A list writes a number into a `LuaValue` in three stores, and a copy of the whole
  reads it with a 16-byte load, which waits for them [S]. `sort` and `table.concat` take a number of a list by reference now (`TryGetListValue`): 1.08 to 0.97 and 1.09 to 1.02 of the time. Any other value they
  read by assignment to a local: through a reference every string costs a write barrier (`table.concat` of strings 1.10 that way).
- Random stores, losses and loops (`programs/tables`), 6,000 rounds a run and four runs, agree with a plain list in both versions and on both engines. Two planted faults, a number of the wrong kind stored and the
  kind forgotten, showed at once.

## The other class checks

On `batch/2026-12-24-o` 75597875, with Unity's `Il2CppEagerStaticClassConstruction` on the eleven classes whose checks run most: `DynValue`, `Processor`, `Table`, `ValueStack`,
`Closure`, `ScriptExecutionContext`, `CallStackItemHandlers`, `FieldCache`, `LuaPatterns`, `NumericConversions`, `TableIteratorsModule`. Their checks are gone from the C++ [C], so classes without static
fields could hardly gain more. Instructions as IL2CPP code of 6000.0, by callgrind [S]:

| | With the attribute |
|---|---:|
| 9 games | 0.993 (0.981 to 1.005) |
| 31 loops of `VmLoops`, the games among them | 0.989 |
| 98 loops of `ClrCalls`, generated | 0.991 |
| the same, `Reflection` | 0.994 |

- Not done: less than 1% for the games.
- Most of what il2cpp asks at the start of a method is something else, whether the method's metadata is loaded: 892 of 916 questions in `game_particles`. A cast to `Table` is enough for that one.
- **The attribute is dangerous.** The static constructors then run while il2cpp starts. With seven more classes, `Script` and `UserData` among them, one threw there, and the program ended before its first line.
- Not measured: the time it adds to the start of an app, and whether 2021.3 and 2022.3 know it.

## For a game

Until a phone has been measured, both settings are worth a try in a project: "Use incremental GC" off makes Lua about a fifth faster (1.27 against 1.05 here) and each collection one pause of its full length. A
collection behind a loading screen (`GC.Collect()`) costs nothing that a player sees.

## Not measured

A phone, whole programs on ARM, Unity's engine and its own calls of the collector, 2021.3 and 2022.3, Unity's Mono (its incremental mode has barriers too [U]), and a real game's heap.
