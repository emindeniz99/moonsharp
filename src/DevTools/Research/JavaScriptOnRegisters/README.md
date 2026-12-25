# JavaScript on registers

A trial of 2026-12-25: does the design of this repository's register engine run JavaScript as fast as it runs Lua? It is a small engine, 3,970
lines of C# 9 without `unsafe`, that compiles JavaScript source to register code. It has the part of the language that
[games.js](../VmLoops/games.js) uses and a little around it. Everything else is refused with a `NotSupportedException` or an error that says "this
trial". Nothing here is for use in a game.

**Answer: yes, also as IL2CPP code.** Over the nine games the trial takes 0.93 of the time of our Lua engine there, QuickJS-ng 0.96 and Jint 9.8. On .NET 10 and
NativeAOT it is further ahead of QuickJS-ng.

## Numbers

**As IL2CPP code**, which is what counts in Unity: Unity 6000.0.85f1, x64, stripping level Minimal, incremental collector on; commit `0eb978f8` with
[javascript.sh](../Rivals/javascript.sh), six rounds of four link orders, 40 repetitions, the best. Nanoseconds per step, in brackets the ratio to our Lua engine, which gave 1.00
when it ran a second time.

| Game | our Lua 5.5 | trial | QuickJS-ng 0.19.0 | Jint 4.18.2 |
|---|---:|---:|---:|---:|
| `game_entities` | 5182 | 3920 (0.76) | 4836 (0.93) | 45313 (8.74) |
| `game_vectors` | 785 | 479 (0.61) | 405 (0.52) | 4725 (6.02) |
| `game_particles` | 2941 | 2769 (0.94) | 3906 (1.33) | 50533 (17.18) |
| `game_path` | 102349 | 58100 (0.57) | 83293 (0.81) | 807174 (7.89) |
| `game_events` | 490 | 654 (1.33) | 933 (1.90) | 9931 (20.27) |
| `game_inventory` | 7717 | 6056 (0.78) | 5045 (0.65) | 20216 (2.62) |
| `game_results` | 167 | 382 (2.29) | 299 (1.79) | 2673 (16.01) |
| `game_behaviour` | 367 | 254 (0.69) | 242 (0.66) | 5692 (15.51) |
| `game_parse` | 1803 | 2286 (1.27) | 1644 (0.91) | 15990 (8.87) |
| **geometric mean** | **1.00** | **0.93** | **0.96** | **9.80** |

`game_results`, `game_events` and `game_parse` are behind the Lua engine. All three make many small objects or lists, and each of those is two allocations in the trial: the
object and the array of its values. That is a guess, nobody has profiled it; the first thing to try is an object with room for a few values in itself.

**On .NET 10 and NativeAOT:**

Nanoseconds per step, in brackets the ratio to our Lua engine. Lower is faster. The **median of 12 processes**, each the best of 40 repetitions, in a new order
each round, on one core of a shared virtual machine (Intel Xeon, 2.1 GHz); `DOTNET_TieredCompilation=0`.

| Game | our Lua 5.5, .NET 10 | trial, .NET 10 | trial again | trial, NativeAOT | QuickJS-ng 0.19.0 | Jint 4.18.2, .NET 10 |
|---|---:|---:|---:|---:|---:|---:|
| `game_entities` | 6104 | 4930 (0.81) | 4964 (0.81) | 4794 (0.79) | 6086 (1.00) | 22897 (3.75) |
| `game_vectors` | 716 | 350 (0.49) | 350 (0.49) | 339 (0.47) | 480 (0.67) | 2157 (3.01) |
| `game_particles` | 4403 | 4593 (1.04) | 4608 (1.05) | 4568 (1.04) | 4637 (1.05) | 20951 (4.76) |
| `game_path` | 111217 | 72065 (0.65) | 72437 (0.65) | 68268 (0.61) | 100863 (0.91) | 523723 (4.71) |
| `game_events` | 554 | 549 (0.99) | 553 (1.00) | 526 (0.95) | 1138 (2.05) | 5602 (10.12) |
| `game_inventory` | 6505 | 4332 (0.67) | 4394 (0.68) | 3908 (0.60) | 5964 (0.92) | 8463 (1.30) |
| `game_results` | 204 | 291 (1.43) | 292 (1.43) | 296 (1.45) | 360 (1.77) | 1481 (7.27) |
| `game_behaviour` | 400 | 335 (0.84) | 341 (0.85) | 329 (0.82) | 283 (0.71) | 2866 (7.17) |
| `game_parse` | 1368 | 1872 (1.37) | 1863 (1.36) | 1500 (1.10) | 1933 (1.41) | 6952 (5.08) |
| **geometric mean** | **1.00** | **0.87** | **0.88** | **0.83** | **1.09** | **4.58** |
| the same with the best process of each | 1.00 | 1.00 | 0.98 | 0.83 | 1.21 | 4.56 |

- The message of the first commit here says 0.80 of the Lua engine and QuickJS-ng 1.00. That was the best of three processes in a fixed order, and
  too kind: a second run of the same program in that way differed by 11%. The ratio of the trial to QuickJS-ng is steadier: 0.80 by the medians, 0.83 by the best.
- The comparison with our Lua engine is not fair to it. That engine counts instructions and memory for its limits, has coroutines, a debugger and two kinds of
  numbers. The trial counts loops and calls down for a time limit and has a limit for the depth, and that is all.
- NativeAOT has no numbers for the Lua engine here: the program that measures it did not build for it.

What the nine games do not ask, in [more.js](more.js), as a ratio to QuickJS-ng (best of three processes):

| | trial, NativeAOT | trial, .NET | Jint, .NET |
|---|---:|---:|---:|
| a loop over whole numbers; the same with `& ^ >>> \|`; with fractions | 0.53; 0.92; 0.63 | 0.46; 0.80; 0.56 | 4.0; 6.3; 5.0 |
| a sum over an array; insertion sort | 0.48; 0.97 | 0.42; 0.86 | 3.3; 5.0 |
| a method of one class; of four classes in turn at one place | 0.62; 0.91 | 0.57; 0.79 | 6.6; 6.6 |
| a name that is not there; keys cut from texts; characters of a text | 0.55; 0.76; 0.44 | 0.48; 0.74; 0.42 | 4.1; 2.3; 2.1 |
| new objects; new closures | 0.40; 0.50 | 0.39; 0.47 | 0.9; 4.8 |
| **recursion, `fib(18)`** | **1.27** | **1.13** | 11.2 |
| **`s = s + "ab"`, 1,500 times** | **6.2** | **6.3** | 1.4 |

**Loading.** games.js (7.8 KB) takes 0.42 ms, of which the parser has 0.24; QuickJS-ng needs 0.29 for all. For 156 KB: 11.4 ms, 6.6 and 6.7. NativeAOT, the best of 200.

**Size.** The DLL has 63 KB, Acornima 374 and Jint 2,692 (`netstandard2.1`). The parser is six times the engine. As IL2CPP code, nothing stripped, trial and parser add 2.1 MB of program
and 0.3 MB of metadata to an empty program, Jint 15.6 and 2.6, our Lua engine 3.9 and 0.7.

## Is it JavaScript?

For what it accepts, as far as the tests see. Node 22 and the trial gave the same results for the nine games, for the 47 lines of
[semantics.js](semantics.js) (closures for each iteration, order of evaluation, holes, `===` and `==`, numbers as text, `this`, constructors that return
something else), for 20,000 random regular expressions and for more than 28,000 random programs ([fuzz.py](fuzz.py)). The random programs found four faults that
the games did not: a register that an assignment inside a call kept, `(b += 1) * (b = 0.5)`, `Number("0b1")` and an array inside itself in `join`.
One difference was seen and left: `"ß".toUpperCase()` is `"SS"` in JavaScript, and .NET's method does not do that.

## 1. What could be used as it is

| Part of the Lua engine | For JavaScript |
|---|---|
| The value struct: 24 bytes, a store that looks before it writes (IL2CPP's write barriers) | As it is, with other types. `undefined`, `null` and the hole of an array each need one |
| Register code: 8 bytes, RK operands, compare and jump in one | As it is. Moves, arithmetic, jumps, calls and returns differ in the type tests only |
| Frames in one array, one loop for calls between scripts | As it is. `this` is register 0 |
| Upvalues that point into the stack | Simpler: the compiler knows which variables closures share, and only those live in a cell. `let` in a loop is a new cell |
| Caches at each access | The idea; not `FieldCache`. See below |
| `Table` | No. Order of keys, holes, `length`, prototypes and attributes are another object |
| Limits: countdown, depth, memory | The countdown and the depth are in the trial. Counting memory is the same work as for Lua and is not |
| The checks of a dump | The method and its tools: rules for each instruction, then an attack with changed files |
| Calls into C# (descriptors, converters, source generator) | The knowledge and the generator's front half. The descriptors speak `DynValue`, and a layer between would cost what the fast calls have won |
| Tests | The way: another engine as the judge, random programs, small faults planted on purpose |

## 2. What JavaScript needs, and what it costs in speed

Measured means in this trial. The others are what I expect from the design.

| | Cost |
|---|---|
| Prototype chains | **Measured: none against a direct field.** Objects have shapes. A cache keeps the shape and the object that has the method, and a counter of the engine goes up when an object that is a prototype gets a new name. A hit is two comparisons at any depth. The price: a script that keeps adding names to prototypes while it runs empties all those caches |
| Several shapes at one access | **Measured: 1.4 times one shape**, with a cache for one. Still faster than QuickJS-ng. A second entry can come later |
| Doubles against integers | **Measured: integers are not needed.** Loops, indexes and bit operations over doubles are as fast as or faster than QuickJS-ng, which has both. Leave them out: each instruction has one case less, and `-0` and overflow are right by themselves |
| Order of keys | None: names lie in slots in the order in which they came, whole numbers in an array beside them. `delete` needs a second form of object, a dictionary |
| Attributes, getters, setters, `Object.freeze` | None for plain fields: the shape says it, and an access that is not plain is not cached as plain. A getter is a call |
| Proxies | None for others: a proxy's shape is in no cache. Each trap is a call from C# into the script, so proxies themselves are slow |
| Generators, `async` | None for others. A frame is a piece of the register array, so `yield` copies it out and back. Do not give each its own stack as our coroutines have: `async` functions are many and short |
| Exceptions | None without a throw: a table of ranges for each function. A `throw` should find its `catch` inside the loop; a C# exception is only for the way through C# code |
| Reading a `let` too early | One comparison for variables of closures. The compiler proves the others |
| Texts | UTF-16 as in C#: no conversion. But **`s = s + x` in a loop copies the text each time, 6 times QuickJS-ng**: a text needs a second form that is joined when somebody reads it. That has to be in the design from the start, because every use of a text sees it |
| Tail calls | In the standard, in hardly any engine. Leave them out |

**Calls are the weak place.** One call of `fib` is 6.5 instructions of ours and 480 of the processor: each access to a register is checked against the end of the
array, and the loop's method has more variables than the processor has registers. Passing `this` without an instruction of its own changed nothing. The next
things to try are to capture variables that never change by value, and one instruction for `return a + b`.

## 3. The library: what could come from Jint

Jint's DLL has 1,052 KB of IL. **At least 98 KB of it use neither its `JsValue` nor its `Engine`**, directly or through others; most of that is data for `Intl`. (Counted by reading every
possible reference in the IL, which finds too many rather than too few.) By name space: `Temporal` 179 KB, `Intl` with its data 207, `Array` 35, `Iterator` 30, `RegExp` 47,
`TypedArray` 21, `String` 20, `Date` 20.

- Worth taking, with its copyright notice (BSD-2): shortest digits of a number (`Number.Dtoa`), parsing numbers, tables for Unicode, the exact sum.
- Worth reading, not taking: the built-in functions. They are written against `JsValue`, a class. Turning a file into our values is as much work as writing it from the standard,
  and test262 checks either.
- [RegExp.cs](RegExp.cs) here has 520 lines and agrees with Node for what it supports. It lacks look-around, back references, names and the flags `i s u v y`.

## 4. One engine for two languages, or a new one?

**A new one that takes the proven parts.** The loop, the compiler, the objects and the library are different; what is the same is the design and little
code (value struct, frames, limits, number formatting). With one loop for both, each language would pay for the other's cases in its fastest
instructions: `undefined` beside nil, 0 and `""` as false, tables beside shapes, metatables beside prototypes. And each repair would have to be proved in both.

Sharing makes sense at two other places: the source generator that binds C# classes, if its output speaks to an interface that both engines have, and the
tools: attack on dumps, comparison of random programs, benchmarks.

## 5. What a whole engine would take from here

An estimate, not a plan. A session is one agent working for some hours. The trial took part of one, with its tests.

| Part | Sessions |
|---|---:|
| Language: classes with `extends`, private names, destructuring, `try`, generators, `async`, modules, getters, `switch`, templates | 4 to 5 |
| A parser of its own, in place of Acornima, for size and loading | 2 |
| Objects in full: attributes, `delete`, proxies, symbols, typed arrays | 2 |
| Library without `Intl` and `Temporal` | 5 to 6 |
| Regular expressions in full, with Unicode | 2 |
| Limits, memory counting, errors with places, debugger | 3 |
| Binding to C# and Unity | 3 |
| What test262 finds, and speed on phones | 5 to 8 |
| **Together** | **26 to 31** |

With four or five sessions side by side I expect one to two weeks to an engine that a game could try, and as long again until it is as well proved as the Lua engine is now. The last
row is the least certain. For size I would aim at 500 KB with parser and library, 0.2 of Jint; the trial cannot prove that.

**Target in test262:** `language/` and `built-ins/` for ECMAScript 2023, in strict and sloppy mode. **Left out for good:** `intl402`, `Temporal`, `with`, direct `eval` (it takes from the
compiler what it knows about variables; `new Function` can stay), tail calls, `SharedArrayBuffer` and `Atomics`, and most of `annexB`.

**Would I do it?** Yes. My condition was that the trial is near QuickJS-ng as IL2CPP code, and it is. A binding to QuickJS-ng stays the cheaper way to a complete JavaScript: it is small and
exists. What a C# engine has over it: calls to C# without marshalling, one garbage collector, no native library for each platform, and a fault that is an exception and not a
crash. Not known yet: phones, where QuickJS-ng is compiled for ARM and nothing of this was measured, and what a complete object model and memory counting take from the speed.

## How

```sh
dotnet build -c Release -o out && dotnet out/app.dll check ../VmLoops/games.js      # what each game returns
DOTNET_TieredCompilation=0 dotnet out/app.dll games ../VmLoops/games.js 40 0.3       # best and median ns per step
dotnet out/app.dll load ../VmLoops/games.js                                          # the parser, and all of the load
dotnet out/app.dll run semantics.js                                                  # a text that Node gives too
python3 fuzz.py programs 2000 1 > f.js                                               # random programs, or regexp: for both, too
```

As IL2CPP code: `COLUMNS=jsreg` of [javascript.sh](../Rivals/javascript.sh), which also builds the other engines. The files: [Value.cs](Value.cs) values, shapes and objects; [Code.cs](Code.cs)
the instructions; [Scopes.cs](Scopes.cs) and [Compiler.cs](Compiler.cs) from the parser's tree to them; [Runtime.cs](Runtime.cs) the loop; [Library.cs](Library.cs) conversions and functions.
