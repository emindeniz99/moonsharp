# Jint from the inside, and the other JavaScript engines in C#

Date: 2026-12-25. Marks: [C] measured or read for this note, [S] said by the project, [U] judgement or not tested.

The question: should this project take [Jint](https://github.com/sebastienros/jint) and make it fast and small? On the nine games it takes 9.8 times as long as
this repository's register engine in an IL2CPP program, and 4.6 times on .NET 10 ([numbers](../../src/DevTools/Research/Rivals/README.md#javascript-engines-without-a-jit-2026-12-25)).

## Short answer

- **Jint can lose a fifth of its time with three small changes** (9.8 to 7.7 times, tried). The first is one line and gives 9%.
- **It cannot come near a register engine without becoming another engine.** 55% of its instructions are the design itself: the walk through the tree, variables, properties and calls.
  With a JIT, where nothing of IL2CPP is in the way, it is still 4.0 to 4.7 times as slow.
- **What is worth having in Jint is not its interpreter.** It is the library, 121,000 lines, checked against the official tests. Whoever starts anew writes that again; the loop is the small part.
- **Okojo can be brought to Unity, and takes 4.0 times ours there**, against 2.2 on .NET 10. It is 2.4 times as fast as Jint and
  4.3 times as slow as the core of an engine of our own on the same day.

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
| [Okojo](https://github.com/akeit0/okojo) 0.2.0-preview.2 (`f4173296`) | registers and an accumulator, after V8's Ignition | after a port, below | 4.0 | 2.2 | 2026-11-19 |
| [NiL.JS](https://github.com/nilproject/NiL.JS) 2.6.1725 (`40f10a16`) | tree walker | yes | 16.4 | 6.0 | 2026-11-22 |
| [YantraJS](https://github.com/yantrajs/yantra) (`466ab2d2`) | makes IL at run time | no: needs `Reflection.Emit` | - | not run | 2026-12-01 |

**Okojo** is the one to read. Its value is a struct of 16 bytes: a number, or a tag, and an object reference, as our `LuaValue`. Its code is bytes with feedback slots for properties. The core is
51,644 lines in `Okojo.JavaScript`, and 46,072 more for a regular expression engine of its own. It calls itself experimental and a prerelease, and says that it passes test262 except for direct `eval`, `with` and legacy parts [S]. The licence is MIT.

### Okojo as IL2CPP code

A scratch copy of its core, six projects with 179,697 lines, compiled for `netstandard2.1` by the .NET 10 compiler (C# 14). IL2CPP takes the DLL; only the compiler has to be new. Nothing of it is in this repository. **The port was
less than two hours' work**, not days, for what the nine games need [C]:

- 22 files changed, 65 lines added and 92 removed. By hand: `InlineArray` (3 structs), dictionaries whose values are taken by reference (3), lookups by a span as the key, a `ref` field in the frame, `UInt128`,
  delegates over `ref struct`s (2), regular expressions made by a source generator (8).
- 121 long lines of stand-ins for what .NET added after Standard 2.1: attributes, `FrozenDictionary`, `SearchValues`, `Lock`, `Rune`, `BitOperations`, string interpolation. They are simple, not fast.
- Untested: everything outside the nine games. `CollectionsMarshal.AsSpan` gives a copy in this port, which is wrong wherever the engine writes through it; the data files of `Intl` are missing. A real port has to
  repeat test262 on Mono and IL2CPP, and that is the long part [U].

Five rounds of four link orders, 40 repetitions, the best; nanoseconds per step and times ours [C]. "Our core" is `src/DevTools/Research/JsEngine` on the branch `research/javascript-on-registers` at `74f6bf3d`, which has only a part of the language.

| Game | our Lua 5.5 | our core | Okojo | Okojo again | QuickJS-ng | Jint |
|---|---:|---:|---:|---:|---:|---:|
| `game_entities` | 5204 | 4100 (0.79) | 26829 (5.16) | 26840 (5.16) | 4941 (0.95) | 45356 (8.72) |
| `game_vectors` | 779 | 480 (0.62) | 1935 (2.48) | 1925 (2.47) | 407 (0.52) | 4739 (6.08) |
| `game_particles` | 2942 | 2893 (0.98) | 8019 (2.73) | 7983 (2.71) | 3914 (1.33) | 50641 (17.21) |
| `game_path` | 101670 | 58831 (0.58) | 224691 (2.21) | 224782 (2.21) | 83960 (0.83) | 809064 (7.96) |
| `game_events` | 489 | 662 (1.35) | 5963 (12.19) | 5963 (12.19) | 934 (1.91) | 10002 (20.45) |
| `game_inventory` | 7790 | 5801 (0.74) | 9334 (1.20) | 9293 (1.19) | 5059 (0.65) | 20336 (2.61) |
| `game_results` | 167 | 366 (2.20) | 1155 (6.93) | 1154 (6.92) | 300 (1.80) | 2677 (16.06) |
| `game_behaviour` | 368 | 263 (0.72) | 2225 (6.05) | 2222 (6.04) | 239 (0.65) | 5691 (15.48) |
| `game_parse` | 1803 | 2308 (1.28) | 10898 (6.04) | 10868 (6.03) | 1642 (0.91) | 16062 (8.91) |
| **geometric mean** | **1.00** | **0.94** | **4.04** | **4.03** | **0.96** | **9.83** |

Where it loses, in three games (callgrind) [C]: searches for a type are 16% of the instructions in `game_events` and 18% in `game_entities`, none in `game_behaviour`; write barriers 9 to 14%. Its loop is 13 to 41%. `AsSpan` on an array of
references asks for the type of the array under a lock, and the loop has it in many places: that is the likely source of the searches, not proven call by call. The barriers come from values that are stored without a look first.

At stripping level High it adds 23.7 MB of x64 program and 2.6 MB of metadata to an empty one, `System.Text.Json` and its other packages included, and gives the right results there too [C].


**NiL.JS** says ES2015 and has no `Unsafe` at all. It compiles expression trees for calls into C#, which il2cpp interprets.

## Our core: values, objects and the collector

The same programs and rounds, engine of our own at `74f6bf3d` [C]. Asked by its author.

| Variant | Times our Lua engine | |
|---|---:|---|
| values of 16 bytes | 0.94 | twice in a round: 0.94 and 0.94 |
| values of 24 bytes | 0.97 | 2 to 3% slower; more in `game_inventory` and `game_path` |
| 16 bytes, and room for four values inside each object | 0.91 | `game_results` -16%, `game_parse` -12%, `game_events` +11% |

An array was an object too and carried the four places without using them, the likely reason for `game_events` [U]. Its author then gave arrays a class of their own, and added errors and limits (`08f10a07`, six rounds, with the build of before in the
same rounds): 0.91 with the four values and 0.96 without them, and in `game_events` they no longer make a difference (731 and 732 ns). The mean stays at 0.91, but not the parts: `game_parse` takes 16% more, `game_path` 10%,
what works on texts 6 to 20%; `game_vectors`, `game_results` and `game_entities` 5 to 6% less.

**Why the three slowest games are behind our Lua** (`08f10a07`, instructions per step, callgrind, without `memset` and `memcpy`) [C]:

| | results: core | results: Lua | events: core | events: Lua | parse: core | parse: Lua |
|---|---:|---:|---:|---:|---:|---:|
| the loop | 2447 | 2419 | 4287 | 5431 | 5725 | 3324 |
| allocation and the collector | 708 | 2 | 1700 | 9 | 6149 | 3091 |
| write barriers | 260 | 157 | 652 | 535 | 1679 | 1446 |
| calls | 184 | 111 | 1313 | 737 | 182 | 272 |
| patterns, texts and numbers | 58 | 0 | 325 | 174 | 10979 | 9374 |
| properties, elements and the rest | 397 | 482 | 1512 | 2074 | 3983 | 5711 |
| all | 4054 | 3170 | 9788 | 8960 | 28697 | 23218 |

- `game_results` returns two values as an object, where Lua returns two values. Nearly all of the difference is that object. QuickJS-ng takes the same 300 ns.
- `game_events` calls `emit(name, ...args)`, and each call makes an array that is only spread again. Lua keeps them on the stack. A compiler that sees that a rest parameter is only spread could do the same [U].
- `game_parse` spends twice as much as Lua on allocation and the collector, and 1.7 times as much in the loop. Which objects they are was not counted.

**After that** the engine got its own parser and most of the language (`a2fa430b`: 0.94, `08f10a07` in the same rounds 0.92), and three changes for speed, on the branch `research/javascript-speed`. Six rounds, the Lua engine again: 1.00 [C].

| Game | our Lua 5.5 | `a2fa430b` | with the three changes | QuickJS-ng |
|---|---:|---:|---:|---:|
| `game_entities` | 5193 | 4085 (0.79) | 4044 (0.78) | 4811 (0.93) |
| `game_vectors` | 778 | 399 (0.51) | 400 (0.51) | 405 (0.52) |
| `game_particles` | 2940 | 2918 (0.99) | 2943 (1.00) | 3910 (1.33) |
| `game_path` | 101907 | 62578 (0.61) | 62690 (0.62) | 83700 (0.82) |
| `game_events` | 489 | 767 (1.57) | 325 (0.66) | 932 (1.91) |
| `game_inventory` | 7621 | 6295 (0.83) | 6220 (0.82) | 5029 (0.66) |
| `game_results` | 167 | 313 (1.88) | 310 (1.86) | 300 (1.80) |
| `game_behaviour` | 368 | 270 (0.73) | 260 (0.71) | 241 (0.66) |
| `game_parse` | 1799 | 2430 (1.35) | 2398 (1.33) | 1643 (0.91) |
| **geometric mean** | **1.00** | **0.94** | **0.85** | **0.96** |

- **Arguments that are only passed on (`...args`) stay on the stack**: `game_events` takes half the time. This is the idea from the table above, now tried.
- **A shorter way to a key that a script made**, and a table of names that remembers the last one: `text_keys` 169 to 127 ns, `game_events` 381 to 327.
- **Runs of a set in a regular expression without a call per character**: `game_parse` 3%.
- The 2% between `08f10a07` and `a2fa430b` are in part more collections (in `game_inventory` 89 instead of 77, each as dear as before) and in part a longer way into a call. Why there are more was not found.
- Without Acornima the core adds 1.78 MB of program and 0.24 MB of metadata at stripping level High (`a2fa430b`).

**Then** (`680a748d` on the same branch, with the core's library, regular expressions and TypeScript merged in; six rounds, the Lua engine again 1.00) [C]:

| Game | our Lua 5.5 | our core | QuickJS-ng |
|---|---:|---:|---:|
| `game_entities` | 5156 | 4070 (0.79) | 4800 (0.93) |
| `game_vectors` | 782 | 354 (0.45) | 407 (0.52) |
| `game_particles` | 2947 | 2964 (1.01) | 3911 (1.33) |
| `game_path` | 102654 | 54896 (0.53) | 84155 (0.82) |
| `game_events` | 493 | 325 (0.66) | 934 (1.90) |
| `game_inventory` | 7734 | 5017 (0.65) | 5049 (0.65) |
| `game_results` | 167 | 147 (0.88) | 300 (1.79) |
| `game_behaviour` | 368 | 264 (0.72) | 240 (0.65) |
| `game_parse` | 1802 | 2277 (1.26) | 1651 (0.92) |
| **geometric mean** | **1.00** | **0.74** | **0.96** |

| Loop of more.js | our core, before | after | QuickJS-ng |
|---|---:|---:|---:|
| `closures` | 226 | 122 | 150 |
| `two_results`: `const [a, b] = f()` | 196 | 50 | 166 |
| `calls_fib` | 229000 | 227910 | 174399 |
| `text_build` | 69 | 67 | 50 |

- **`const {a, b} = f()` and `const [a, b] = f()` make no object** when `f` returns a literal. The call is followed by an instruction that says so, and the literal hands its values over: `game_results` 299 to 147 ns.
- **A closure takes the values that nobody assigns to**, in place of a cell for each: `closures` 198 to 142. A smaller function object gave 226 to 198 before.
- **The loop pays for everything that is in it.** One test more in the instruction that makes an array cost all games 2%, and nothing once it was an instruction of its own outside the loop. Moving rare instructions out made plain loops 3 to 5% faster.
- **Not kept**: long texts in a buffer that a chain of `s = s + x` shares. `text_build` took 111 ns in place of 74.
- **Unity's "Smaller builds"** (`-Os`, generics fully shared), x64: the games take 6% more. Shared generic code shows in the hot paths nowhere but in one place that is repaired, so what is left is the compiler's flag.

**What allocation costs under Unity's incremental collector.** At each slice the collector copies and clears tables of 256 KB, however small the heap is. Timed in the program that is 6 to 7% of the run in `game_results`, `game_events` and `game_parse`
of our core, and 0.5 to 2.7% in the Lua engine, which allocates less there [C]. callgrind shows it as 33 to 39%, because it counts `rep stosb` once per byte: leave `memset` and `memcpy` out of such a profile. The share for "copying" and
"allocation" of Jint above is therefore too high in part.

**Size at stripping level High**, a program that runs the nine games against an empty one, x64, with what each pulls in from the framework: our core with the parser Acornima 3.88 MB and 0.62 MB of metadata, Jint 16.36 and 2.56 [C]
(`javascript.sh high` on the branch `research/js-bench`).

## What follows for this project

- **No "Jint NG".** With everything that I can see it stays at several times our engine, and the fork would have to carry 198,556 lines.
- **A is worth offering to Jint**: one line, 9% in these games under IL2CPP. That is the owner's decision; nothing was sent.
- **If JavaScript is wanted on our engine**, the library is the work: 64,000 lines in Jint without `Intl` and `Temporal`. Its tests, test262, are free to use for anybody.
- **When a script must be JavaScript today** and C is allowed, QuickJS-ng is as fast as our engine on these games.

## How to repeat it

[src/DevTools/Research/Jint](../../src/DevTools/Research/Jint): `profile.sh` and `shares.py` for the table of causes, `what-if.sh` for the three changes, and the programs for Okojo and NiL.JS. Machine: x64 Linux, four cores of an Intel Xeon at 2.30 GHz,
as in the table of the engines. Timed runs on one core, 40 repetitions, the best per link order, then the geometric mean.

Not measured: phones, ARM64, Mono, memory, loading, calls into C#, test262.
