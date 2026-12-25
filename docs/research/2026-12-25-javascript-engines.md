# Jint from the inside, and the other JavaScript engines in C#

Date: 2026-12-25. Marks: [C] measured or read for this note, [S] said by the project, [U] judgement or not tested.

The question: should this project take [Jint](https://github.com/sebastienros/jint) and make it fast and small? On the nine games it takes 9.8 times as long as
this repository's register engine in an IL2CPP program, and 4.6 times on .NET 10 ([numbers](../../src/DevTools/Research/Rivals/README.md#javascript-engines-without-a-jit-2026-12-25)).

## Short answer

- **Jint can lose a fifth of its time with three small changes** (9.8 to 7.7 times, tried). The first is one line and gives 9%.
- **It cannot come near a register engine without becoming another engine.** 55% of its instructions are the design itself: the walk through the tree, variables, properties and calls.
  With a JIT, where nothing of IL2CPP is in the way, it is still 4.0 to 4.7 times as slow.
- **What is worth having in Jint is not its interpreter.** It is the library, 121,000 lines, checked against the official tests. Whoever starts anew writes that again; the loop is the small part.
- **Okojo shows the other way**: registers, values as structs, 2.2 times ours on .NET 10. It needs .NET 10 and 578 uses of `Unsafe` and `MemoryMarshal`, so it does not run in Unity.

## Where the time goes

Jint 4.18.2, the `netstandard2.1` DLL from NuGet, Unity 6000.0.85f1, incremental collector. Percent of the machine instructions inside the timed calls (callgrind) [C]:

| Share of the instructions | entities | vectors | particles | path | events | inventory | results | behaviour | parse | mean |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| the tree: statements and expressions | 31 | 16 | 22 | 28 | 15 | 19 | 22 | 24 | 8 | **20.6** |
| properties, shapes and arrays | 18 | 17 | 18 | 14 | 18 | 9 | 8 | 10 | 14 | **14.0** |
| variables: environments and identifiers | 9 | 11 | 15 | 28 | 15 | 5 | 19 | 19 | 4 | **13.9** |
| type searches of the runtime | 6 | 11 | 24 | 3 | 10 | 32 | 1 | 11 | 13 | **12.5** |
| allocation, clearing and collection | 5 | 12 | 8 | 7 | 12 | 14 | 14 | 1 | 23 | **10.6** |
| write barriers | 11 | 11 | 8 | 9 | 10 | 6 | 11 | 14 | 5 | **9.5** |
| calls and frames | 10 | 12 | 0 | 1 | 8 | 4 | 9 | 14 | 3 | **6.9** |
| strings | 3 | 3 | 0 | 3 | 4 | 2 | 6 | 3 | 8 | **3.6** |
| copying | 1 | 3 | 2 | 1 | 3 | 3 | 4 | 0 | 5 | **2.6** |
| numbers as objects (JsNumber) | 2 | 1 | 3 | 3 | 1 | 3 | 2 | 2 | 2 | **2.4** |
| other | 2 | 1 | 0 | 2 | 3 | 3 | 3 | 2 | 4 | **2.3** |
| regular expressions of the framework | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 11 | **1.2** |

The sorting is by function name, so a point or two can be in the wrong row. Jint runs 1.7 to 11 times as many instructions as our engine for a game (5.7 in the
geometric mean), and each takes longer: it makes a call every 16 to 23 instructions, our engine every 23 to 62 [C].

1. **The tree, 21%.** Each node is an object with a virtual `GetValue` or `Execute`. A step also notes which node runs, for error messages, and asks whether a generator or an `await` has
   suspended the function: that question alone is 4%.
2. **Properties, 14%, and variables, 14%.** Both have caches at the node (shapes, slots). A hit still compares the environments between the function and the variable, or the shape, before each read.
3. **Searches for a type, 12.5%, up to 32% in `game_inventory`.** See below. No design needs them.
4. **Allocation, clearing and collection, 11%.** Numbers beyond a cache of 10,240 integers are objects (`JsNumber`). It has fast ways for sums and comparisons that make none, so they are not the largest part.
5. **Write barriers, 9.5%.** 4 to 11 per 1,000 instructions, ours 0.2 to 6. They come with reference fields that change at every step: the current node, environments, call frames.
6. **Calls, 7%.** Frames, execution contexts and pools.

Exceptions and type checks play no part here: JavaScript errors are none of the games' business, and `is` on a sealed class is two compares in il2cpp's code (`Object::IsInst`: 0.15%).

## Why 4.7 on .NET becomes 9.8 in IL2CPP

The same `netstandard2.1` DLL takes 4.7 times as long as ours on .NET 10, the `net10.0` one 4.6. So it is not the older library that it is built against [C].

| What | How much | How measured |
|---|---|---|
| Write barriers and the incremental collector | Jint takes 1.40 times as long with them, ours 1.26 | both built without: 8.8 times instead of 9.8 [C] |
| `MemoryMarshal.GetArrayDataReference` | 1.10 | what-if A below [C] |
| The rest: calls that the JIT inlines or makes direct, and slower allocation | about 1.7 | what is left over [U] |

**The trick that turns against it.** To store into arrays without .NET's check of the element type, Jint calls `MemoryMarshal.GetArrayDataReference`. .NET turns that into nothing. `netstandard2.1` lacks it, so
`Polyfills.cs` has `ref MemoryMarshal.GetReference(array.AsSpan())`, and `AsSpan` compares `array.GetType()` with `typeof(T[])`. .NET's JIT folds that too. In il2cpp both are searches in hash tables under a lock: 24%
of `game_particles` and 32% of `game_inventory`. This repository had the same fault ([clr-calls](2026-12-24-clr-calls.md#third-part-no-search-for-a-type)).

What else needs a JIT: `static readonly` fields as constants (il2cpp asks whether the class is initialized at 13,932 places in Jint's code), and guarded direct calls from the profile, which take .NET
from 1.00 to 0.79 of the time. The 4.0 for `game_entities` is without that profile, so it is not the reason for the gap there.

## What could be won inside its design

Tried in the C++ that il2cpp wrote from the released DLL, not in Jint's source: building it from source needs a newer .NET SDK, and that was not permitted in this session. Each step contains the one before.
Five rounds, four link orders, all nine results unchanged [C].

| | Geometric mean, times ours | Jint = 1 |
|---|---:|---:|
| Jint 4.18.2 | 9.78 | 1.00 |
| A: `GetArrayDataReference` without a search for the type | 8.88 | 0.91 |
| B: and the current node stored without a write barrier | 8.08 | 0.83 |
| C: and no question about suspension | 7.72 | 0.79 |

- **A is one line** that its author would likely take [U]: `ref array[0]` for an array that is not empty, below .NET 5. It costs nothing elsewhere.
- **B and C are upper bounds.** C# cannot store a reference without the barrier; Jint would have to store a number of the node instead and look it up for an error. For C the function would have to know that it holds no `yield` or `await`;
  Jint already has a visitor that finds out (`MaySuspendVisitor`).
- **Further** [U]: fewer reference fields per call frame, and constructors of arrays without `GetType()` (1.2% of the instructions).

**The floor.** A tree walker in IL2CPP pays an indirect call and a few memory reads per node, whatever else it saves. With all of the above and more I would expect Jint at 6 to 7 times ours, and a new tree walker with values as structs
and variables resolved to slots at 3.5 to 5 [U]. NiL.JS, another tree walker, is at 16.4 [C].

## What Jint does well

Lines of C# in `Jint/` at v4.18.2, comments and blank lines included, 198,556 in all; the parser, Acornima, is a package of its own [C]:

| Part | Lines |
|---|---:|
| `Intl` (27,833) and `Temporal` (25,475) | 53,308 |
| The other built-in objects: Array, Object, Function, TypedArray, String, Date, JSON, Promise, Iterator and so on | 63,997 |
| Interpreter (tree, statements, expressions) | 21,798 |
| Calls into C# (`Interop`) | 13,080 |
| Regular expressions: its own engine (7,577) and the object (3,727) | 11,304 |
| Modules, environments, debugger, descriptors, call stack, constraints and the rest | 35,069 |

- **Test262.** The settings generate annexB, built-ins, intl402, language and staging with no feature excluded. 92 files are excluded by name, all from `staging`, each group with a reason in the file: endless recursion, loops too slow for an interpreter,
  `super()` in a direct `eval`, and old extensions that no standard asks for [C]. That the rest passes is the project's claim [S]; I did not run it.
- **Regular expressions** use .NET's engine where the meaning is the same, and its own where it is not.
- **Limits**: time, statements, memory, recursion, cancellation, and one's own through `Constraint`.
- **Calls into C#**: reflection with caches, delegates, generics, extension methods, tasks as promises.
- **Size.** 15.6 MB of x64 program when nothing is stripped; 4.9 MB more package on a phone ([measured there](2026-12-25-engines-on-a-phone.md)). `Intl` and `Temporal` are 27% of the lines, and a game rarely needs them. Whether they can be left out was not tried.
- **Licence**: BSD 2-Clause.

## The other engines in C#

Read at the commits below; their finished NuGet packages ran the nine games with the same results [C]. .NET 10 with `DOTNET_TieredCompilation=0`, best of three processes.

| Engine | Kind | Runs as IL2CPP code? | Times ours: IL2CPP | .NET 10 | Last commit |
|---|---|---|---:|---:|---|
| Jint 4.18.2 (`3670c1bd`) | tree walker | yes | 9.8 | 4.6 | 2026-12-24 |
| [Okojo](https://github.com/akeit0/okojo) 0.2.0-preview.2 (`f4173296`) | registers and an accumulator, after V8's Ignition | no: .NET 10 and C# 14 only | - | 2.2 | 2026-11-19 |
| [NiL.JS](https://github.com/nilproject/NiL.JS) 2.6.1725 (`40f10a16`) | tree walker | yes | 16.4 | 6.0 | 2026-11-22 |
| [YantraJS](https://github.com/yantrajs/yantra) (`466ab2d2`) | makes IL at run time | no: needs `Reflection.Emit` | - | not run | 2026-12-01 |

**Okojo** is the one to read. Its value is a struct of 16 bytes: a number, or a tag, and an object reference, as our `LuaValue`. Its code is bytes with feedback slots for properties. The core is
51,644 lines in `Okojo.JavaScript`, and 46,072 more for a regular expression engine of its own. It calls itself experimental and a prerelease, and says that it passes test262 except for direct `eval`, `with` and legacy parts [S]. To bring it to Unity one would have
to replace `InlineArray`, what else came after C# 9, and 578 uses of `Unsafe` and `MemoryMarshal`, which this project's rule of safe C# excludes anyway. The licence is MIT.

**NiL.JS** says ES2015 and has no `Unsafe` at all. It compiles expression trees for calls into C#, which il2cpp interprets.

## What follows for this project

- **No "Jint NG".** With everything that I can see it stays at several times our engine, and the fork would have to carry 198,556 lines.
- **A is worth offering to Jint**: one line, 9% in these games under IL2CPP. That is the owner's decision; nothing was sent.
- **If JavaScript is wanted on our engine**, the library is the work: 64,000 lines in Jint without `Intl` and `Temporal`. Its tests, test262, are free to use for anybody.
- **When a script must be JavaScript today** and C is allowed, QuickJS-ng is as fast as our engine on these games.

## How to repeat it

[src/DevTools/Research/Jint](../../src/DevTools/Research/Jint): `profile.sh` and `shares.py` for the table of causes, `what-if.sh` for the three changes, and the programs for Okojo and NiL.JS. Machine: x64 Linux, four cores of an Intel Xeon at 2.30 GHz,
as in the table of the engines. Timed runs on one core, 40 repetitions, the best per link order, then the geometric mean.

Not measured: phones, ARM64, Mono, memory, loading, calls into C#, test262.
