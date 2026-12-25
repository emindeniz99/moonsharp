# The start of a game and the text functions, against the JavaScript core

Date: 2026-12-25. Branch: `perf/start-and-text`; "before" is `perf/smaller-tables` 1d52cd1b, "after" 9791a8ff. Machine: Linux x64, 4 cores of
an Intel Xeon at 2.3 GHz, IL2CPP code of Unity 6000.0.85f1's tools with the incremental collector on, without the engine; Mono 6.8 where it says so.
The JavaScript core is the one of the branch `research/javascript-speed` at 815ae9ad, built the same way.

Marks: [C] measured or read here, [U] an estimate. **Not measured: a phone, ARM64, Unity itself.**

## Answer

- `new Script()`, the load of a first script of 6.5 KB and its first step take 0.76 of the time [C]. The JavaScript core took between the two.
- The first use of a C# type takes about 0.5 ms more than before, because it now sets up classes that `new Script()` set up for it.
  A game that uses C# types still starts sooner [C].
- On Mono the first script that uses members of a C# type takes 7.8 ms instead of 54.9 [C]: `LazyOptimized` compiled each member at its first use.
- 39 text cases take 0.78 of the time, and the JavaScript core 0.80 of what we took before, both as geometric means [C]. Nine games take 0.98,
  the one that parses text 0.88 [C].

## The start

A fresh process for each value, medians of 20 to 40 in turn, ms [C].

| | Before | After |
|---|---:|---:|
| the first `new Script`, default preset | 3.44 | 2.17 |
| the first script, 6.5 KB, load | 4.40 | 3.64 |
| both, and the first step of nine games | 8.78 | 6.80 |

The JavaScript core took 7.8 ms for the same three on this machine; its own note says 5.2 for another [C]. The machine is slower at some hours: a last
run of 40 gave 11.7 and 8.9 for the last line, the same ratio [C].

What the time went to [C]:

- **Kinds of generic types.** il2cpp sets up a `List<X>` or a `Dictionary<X, Y>` with all its interfaces and enumerators when it is first used, for each `X`.
  Lists that only the interpreter sees are a `GrowingArray<T>` now, which has no interface. What a method uses is set up at its first
  call, also what is behind an `if` that is false: rare uses are in methods of their own.
- **Objects that nobody had asked for:** the maps of converters, the lists of the debugger, the descriptors of overloads, the text of the
  banner.
- **Tables that grew step by step** while the library was registered: their size is known.

What is left: the classes of the first C# type (1.9 ms), one `Dictionary<string, DynValue>` of a load (2% of it), `os.date` (0.55 ms at its first
call) [C]. On Mono nearly all of the 130 ms are the JIT, 2,100 methods; the loop of the stack engine is 5.4 ms of it and goes with that engine [C].

## The text functions

[text.lua](../../src/DevTools/Research/VmLoops/text.lua) through the `time` program of [VmLoops](../../src/DevTools/Research/VmLoops/README.md), as Lua 5.5: the least of
five runs in each of four orders of the methods, then the geometric mean. An A/A run of the cases that did not change is within 3% [C]. The time of the
empty loop, 7 ns, is in each number. "Before" is ee690b92 here, which has the start and not the text functions.

| | Before, ns | After | JavaScript core |
|---|---:|---:|---:|
| `tostring(i)` | 204 | 0.55 | 0.42 |
| `tostring(i * 0.25)` | 233 | 0.55 | 0.61 |
| `tonumber('12.5')` | 191 | 0.41 | 0.27 |
| `string.char(c)` | 134 | 0.27 | 0.44 |
| `s:upper()` | 281 | 0.39 | 0.43 |
| `a < b` of two names | 113 | 0.34 | 0.46 |
| `format('%d/%d', ...)` | 215 | 0.51 | 1.05 |
| `format('%s HP: %d/%d', ...)` | 317 | 0.63 | 0.80 |
| `format('%.2f', x)` | 246 | 0.52 | 0.66 |
| `format('%5d\|%-8s\|', ...)` | 409 | 0.36 | 1.23 |
| `s:gsub('o', '0')` | 880 | 0.85 | 0.53 |
| `s:gsub('%w+', function)` | 5,986 | 0.99 | 0.49 |
| `s:sub(i, i)`, `s:byte(i)`, `#s`, `a == b` | 44 to 79 | 0.97 to 1.00 | 0.62 to 0.68 |
| `'hp ' .. i`, a line of four parts | 70, 178 | 1.0 | 1.8, 1.7 |
| `s:find('lazy')`, `find('zebra')` | 106, 123 | 1.0 | 2.4, 2.1 |

What was taken over, and what each did:

- **No frame for the functions whose result is a text.** `tostring(5)` took 1,919 instructions, 700 of them for a frame, a context and a view of the arguments
  that it needs only for an error or a metatable. `RegisterLibrary` writes the result into the register, as it did for `sub` and `byte`. All
  that it does not cover goes the general way, so errors and metamethods are the same.
- **A short decimal is one division.** Up to 15 digits and a power of ten up to 10^22 are exact as doubles, so their quotient is the nearest double.
  In 300,000 random cases against whole fractions none was wrong. Mono's `double.Parse` was, for 72 of 200,000 [C].
- **Two texts compare in the loop**, not as copies on the stack.
- **`gsub`:** a replacement without `%` is appended as it is. A search looks at four characters and then calls `IndexOf`, when more than 24 are left. With 8
  instead of 24 the short searches took 1.03 to 1.09, so that was dropped.

The results of 195,000 calls with odd arguments are the same as before, in both versions of Lua and on both engines [C].

## `game_behaviour`, which another race had at 1.04

`next` 7b00a12c (the batch before this branch) against 121698ab (two batches earlier), IL2CPP code, four link orders [C]:

- **It runs the same instructions:** 6,781 for a step where it was 6,785, method by method the same. The game calls no library function in a step, so
  the tests before such a call and the start of a loop over `pairs` are not on its way.
- **The time is the same within the spread of the orders:** 0.996 as the mean of four. One program ranges from 523 to 541 ns by its order alone.
- So the 4% are where the linker puts the code [U]. This branch, with `refactor/one-engine`, takes 6,852 instructions (1.01) and 1.007 of the time [C].

The merge with `refactor/one-engine` keeps the start: 6.42 ms where this branch had 6.72 in the same run of 40; 4.86 and 5.31 without the collector [C].

## Left

- **A call from C# into Lua** is most of `gsub` with a function: about 3,400 instructions for each match, 1,100 of them to enter and leave, in a dozen
  methods. No single one is large. The frame of a call is a work of its own ([ROADMAP](../ROADMAP.md)).
- **`sub`, `byte`, `#`, `==`**: what they do is short, and the rest is the loading of the function and the arguments.
- The built-in `trim` and `split` of JavaScript are 4 to 8 times as fast as the same in Lua patterns. Lua has no such function [C].
