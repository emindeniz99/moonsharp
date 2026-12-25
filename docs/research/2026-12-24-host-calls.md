# What a call from C# into Lua costs

Written on 2026-12-24, branch `perf/host-calls`. `Update`, `OnHit` and `OnClick` in a script are calls from C# with no script
running. [choosing.md](../choosing.md) gave them 309 ns with two numbers and 904 ns with an object as IL2CPP code, against 38 and
66 ns in xLua-NG. This note says where that went, what was cut and what is left. The harness is
[ClrCalls](../../src/DevTools/Research/ClrCalls/README.md): its 13 `host_` cases, counted by stepping through the machine code
that runs.

## Result

x86-64 instructions per call, the loop in C# around it included. IL2CPP: Unity 6000.0.85f1's tools, clang 18, generated
bindings. .NET 8.0.33 with its tiers, Mono 6.8, bindings by reflection.

| Call | IL2CPP | .NET 8 | Mono |
|---|---:|---:|---:|
| `Action()`, `OnClick` | 1,308 to 1,012 (0.77) | 964 to 859 (0.89) | 1,747 to 1,458 (0.83) |
| `Action<float>`, `Update` | 3,165 to 1,482 (0.47) | 1,100 to 972 (0.88) | 2,082 to 1,770 (0.85) |
| `Action<Table, float>` | 3,896 to 1,862 (0.48) | 1,378 to 1,309 (0.95) | 2,614 to 2,303 (0.88) |
| `Func<int, int, int>` | 3,723 to 1,868 (0.50) | 1,446 to 1,276 (0.88) | 2,730 to 2,424 (0.89) |
| `Func<string, string>` | 3,008 to 1,447 (0.48) | 1,331 to 1,261 (0.95) | 2,407 to 2,125 (0.88) |
| `Func<Obj, int>`, `OnHit` | 12,832 to 2,043 (0.16) | 2,082 to 1,575 (0.76) | 3,552 to 2,467 (0.69) |
| `f.Call<double, double, double>(a, b)` | 3,690 to 1,831 (0.50) | 1,403 to 1,244 (0.89) | 2,667 to 2,359 (0.88) |
| `script.Call(f)` | 1,795 to 1,132 (0.63) | 1,094 to 907 (0.83) | 1,974 to 1,557 (0.79) |
| `script.Call(f, 1.5)` | 4,904 to 2,017 (0.41) | 1,634 to 1,402 (0.86) | 2,764 to 2,265 (0.82) |
| `script.Call(f, 1.5, 2.5)` | 7,745 to 2,600 (0.34) | 1,957 to 1,701 (0.87) | 3,335 to 2,826 (0.85) |
| `script.Call(f, obj)` | 12,409 to 2,292 (0.18) | 2,263 to 1,569 (0.69) | 3,775 to 2,528 (0.67) |
| `script.Call(f, x, y)`, two `DynValue`s | 2,474 to 1,924 (0.78) | 1,540 to 1,476 (0.96) | 2,833 to 2,559 (0.90) |

.NET optimizes for what it saw while it warmed up, so its counts differ by a few percent from run to run. The others do not.

Time as IL2CPP code, ns per call with the loop in C# (5 ns). Each build was linked in four orders, because the order alone moves a
time by up to 16%; a cell is the mean of the four, each the best of 8 runs on a quiet core. In every row the slowest order after is
faster than the fastest before.

| Call | Before | After |
|---|---:|---:|
| `Action()` | 122 | 93 |
| `Action<float>` | 295 | 130 |
| `Action<Table, float>` | 368 | 166 |
| `Func<int, int, int>` | 355 | 173 |
| `Func<string, string>` | 286 | 124 |
| `Func<Obj, int>` | 1,304 | 198 |
| `f.Call<double, double, double>(a, b)` | 343 | 156 |
| `script.Call(f)` | 178 | 102 |
| `script.Call(f, 1.5, 2.5)` | 830 | 313 |
| `script.Call(f, obj)` | 1,271 | 222 |

The geometric mean of the 13 `host_` cases is 0.41. The 11 cases where a script calls C# that calls Lua again are at 0.29, and the 72
calls from Lua into C# at 0.82, because objects that C# returns take the same way. With bindings by reflection: 0.45, 0.31, 0.72.
No case was slower in all four orders; the highest mean is 1.05 (`list.Count`), within its spread.

The bytes did not change: 0 for numbers, strings and tables, one `UserData` for an object, plus the arrays, boxes and the
`DynValue` that the untyped `Script.Call` makes.

Per commit, on IL2CPP:

| Commit | `Action()` | `Action<float>` | `Func<int, int, int>` | `Func<Obj, int>` | `script.Call(f)` | `script.Call(f, 1.5)` | `script.Call(f, obj)` |
|---|---:|---:|---:|---:|---:|---:|---:|
| before | 1,308 | 3,165 | 3,723 | 12,832 | 1,795 | 4,904 | 12,409 |
| no `typeof` per call | 1,308 | 1,791 | 2,176 | 3,250 | 1,795 | 2,626 | 3,790 |
| one thread static | 1,125 | 1,608 | 1,993 | 2,991 | 1,611 | 2,443 | 3,469 |
| the countdown starts armed | 1,060 | 1,543 | 1,928 | 2,928 | 1,546 | 2,378 | 3,468 |
| arguments by reference | 1,012 | 1,482 | 1,868 | 2,869 | 1,546 | 2,341 | 3,431 |
| the owner by its type | 1,012 | 1,482 | 1,868 | 2,769 | 1,132 | 2,017 | 3,017 |
| types that become userdata | 1,012 | 1,482 | 1,868 | 2,043 | 1,132 | 2,017 | 2,292 |

**With the rest of the batch** (7df1008d: code as structs, generic overloads of `Script.Call`) the counts of these calls stay within
2%, but for two kinds. `script.Call` with numbers needs no array and no box any more: 2,017 to 1,572 with one, 2,600 to 1,886 with
two, 1,924 to 1,836 with two `DynValue`s. `Func<Obj, int>` went from 2,043 to 2,249: the search for the type `Obj` meets one more
type in that program (127), and more of the 100 counted calls paid for a new block of the collector (50).

## Where it went

**`typeof` and `GetType` are not free on IL2CPP.** Each is a lookup in a hash map under a mutex, 260 to 390 instructions,
by how many other types the search meets. The JIT compilers turn `typeof` into a constant, so no profile of .NET or Mono shows
it. A call paid it for questions whose answer was mostly the same:

| Asked per call | Times |
|---|---:|
| Is there a custom converter for this type? The type was looked up before the map was seen to be empty | 1 for each argument, 1 for the result |
| Is the result a `DynValue`? | 2 |
| Is this object one of eleven numeric types? | 1 to 11, twice for an object |
| The type of the object | 4 for an object |

`Func<Obj, int>` made 32 such lookups, 9,664 of its 12,832 instructions. Now it makes one: the type of the object, which finds
its descriptor.

**Thread statics.** The level of native nesting was a thread static, read and written on the way in and out, and the id of the
thread is another lookup: 220 instructions on IL2CPP. One object per thread now holds both, and a call reads it once.

**The first instruction** went through the slow path of the countdown, to learn that no debugger is attached and when the
interrupt handler is due. The entry sets the countdown itself; the handler gets the same counts.

**Copies.** Four arguments of 24 bytes went by value through two or three methods, also for a call without arguments.

**The owner of a value** was found with a cast to an interface, a search of about 80 instructions, for numbers and strings too.

**The 44 bytes** of a call with an object are its `UserData`: the object, the descriptor, the user value, the bound members and the
reference id, 56 bytes on .NET. 44 is how much IL2CPP's heap grew per call. The wrapper stays
([2026-12-22-userdata-identity-cache.md](2026-12-22-userdata-identity-cache.md)).

## The parts of a call today

`Action()` on IL2CPP, 1,012 instructions:

| Part | Instructions |
|---|---:|
| The instruction loop: entering it, the start of the function, its end, handing the result over | 498 |
| The thread, the owner of the Script, nesting and the stack check, on the way in and out | 235 |
| The function value, the frame and two `try` blocks in `CallFromHost` | 216 |
| The question whether a stopwatch runs | 21 |
| The delegate and the loop in C# | 42 |

A number argument costs 143 to convert and 39 to push, a number as the result 152. An object costs 742 to convert: its type (264),
its `UserData` (168), the search for the descriptor (61) and the tests before that.

## What is left

In the instruction loop, which this branch did not touch:

- The end of a function without `return`, and `return` alone, take the general path (`ExecRet`, 73 instructions before
  `ReturnValue`, 70 with the code as structs). A fused form, as `return x` has, would skip it. `Update` and `OnClick` end like that.
- A result for C# goes to the slot of the function on the value stack, and the loop pops it from there. The return address says
  that the caller is C#, so `ReturnValue` could hand it over directly.
- `Processing_LoopValue` asks three questions that are always false for a call that begins: a pending C# frame, waiting library
  work and a negative address.

Elsewhere:

- `obj.GetType()` for every object argument, 264 instructions. A sealed `T` in `Call<T, ...>` would know its type.
- `Table.CheckOwnership` still searches the interface at every store of a string, a table or a userdata.
- **Calls from Lua into C# have the same `typeof` problem**, with generated bindings. Counted in this build, instructions of one use
  and how many of them are type lookups: a property or field read 2,900 and 941 (`GeneratedUserData.FromInt32`,
  `DispatchingUserDataDescriptor.IndexUserData`), `o:Int2(i, 2)` 3,479 and 849 (`ToInt32`, `ReturnInt32`), a struct argument 3,170
  and 682, `list[i]` 3,586 and 1,277 (`AsMethod`), a delegate with two doubles 10,722 and 4,118 (`BuildArgumentList`).
  `CustomConvertersCollection.HasScriptToClr<T>` and `HasClrToScript<T>` ask first whether there are converters at all.

## Counting

`callgrind` was the first tool here and gave wrong numbers for .NET: under valgrind the JIT starts the optimized code of a method,
fails at a call instruction and falls back to `MinOpts`, for 565 of 997 methods. The .NET column of
[2026-12-24-clr-calls.md](2026-12-24-clr-calls.md) comes from that code, and so does every other .NET count made with `count.sh`.
Times are not affected, nor are the counts of Mono and IL2CPP. `Action()` counted 3,509 instructions that way and has 964.

The replacement steps through the loop with `ptrace` and writes down every address with the stack pointer, on .NET with tiers and
PGO, on Mono and in the IL2CPP program. `steps.py` turns that into a tree of calls. Two runs agree to the instruction where nothing
allocates.

IL2CPP times need care: `f.Call<double, double, double>` had looked 16% slower between two commits, and the same objects linked in
three other orders gave 1, 3 and 6%.

## Checks

- After the merge into the batch (7df1008d): unit suite 2,170 of 2,170, embedded suite 2,094 of 2,095 and Mono 1,990 of 2,060 (the
  others skipped, none failed), NativeAOT 2,161 of 2,161 (11 skipped), the hosting corpus in three modes, and random types and calls
  under every binding mode (`Interop/run.sh`, two seeds).
- `quick.sh`, seed 1: no difference from Lua 5.2.4 and none between the ways to run a program, the typed calls from C# among them.
- 18 planted faults, one or more for each guard that a cut could have lost: converters, the count of the interrupt handler, a
  debugger at the first instruction, nesting, owners, tuples, enums, registrations. Four went unnoticed at first and have a test
  now. A fifth showed that the search for the last types ended too early after a registration, so it found nothing. Two stay in
  [tools/controls](../../tools/controls/README.md).

**Not run:** a Unity player, ARM64, Unity's Mono. The IL2CPP numbers are x64 on Linux.

## Register code on Mono

Date: 2026-12-25. Branch `perf/host-calls-registers`, on 226b22c3. On ARM64 a call from C# into Lua had become 6% slower on Mono with
register code, and not as NativeAOT code (Neoverse N2, `tools/arm64`). [C] The same on x64 with Mono 6.8, generated bindings: the 26 loops
in which C# calls Lua, of [ClrCalls](../../src/DevTools/Research/ClrCalls/README.md), against the stack engine before.

| | registers before | registers now | stack engine now |
|---|---:|---:|---:|
| `host_*`, time, best of 7 runs in turn | 1.034 | 0.997 | 0.992 |
| `lua_*`, time | 1.027 | 0.982 | 0.983 |
| both and `lua_call2`, instructions | 0.993 | 0.985 | 0.996 |

- Where it went: a function of one parameter that returns it took 82 instructions more, in `Processing_LoopValue`, `RegisterStart` and
  `RegisterReturnOne`. With two parameters and an addition register code was ahead already.
- `Processing_LoopValue` looked for the chunk of the frame, then for the register code through the instruction at the entry. The function
  on top has both. `RegisterStart` asked three times whether the function has `...`.
- A function with one parameter and an empty body still takes 2 to 3% more instructions than on the stack engine.
- Not measured: ARM64, IL2CPP.
