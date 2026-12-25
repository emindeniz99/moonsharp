# What the call of a library function costs

Date: 2026-12-25. Branch: `perf/library-calls`, on `perf/strings-registers` 4cec17e9, which is "before" here. Harness:
[VmLoops](../../src/DevTools/Research/VmLoops/README.md) with `library.lua`, one call in a loop, and `strings.lua`. Machine: Linux x64, 4 cores
of an Intel Xeon at 2.3 GHz, NativeAOT code of .NET 8, Lua 5.5.

Marks: [C] measured or read here, [U] an estimate. **Not measured: IL2CPP code, ARM64, a phone, Mono.**

## Answer

- A library function that has no way of its own (`string.upper`, `format`, `gsub`, `table.concat`, a C# function of the host with
  `UsesArgumentsOnlyDuringCall`) paid about 830 instructions for the call, beside those of the loop. It pays about 490 now [C].
- The 18 cases take 0.85 of the time, those that go this way 0.72 to 0.89; the eight text programs 0.95 [C].
- With the short way of `string.format` below, `text_hud`, four texts of a game's screen, takes 0.60 of the time (0.64 as Lua 5.2) and 0.82 of that of Lua 5.5.1; the
  eight programs 0.92 [C].

## Where the instructions of a call go

Instructions of one call, `callgrind`, write barriers and `memset` counted where they are called [C]. "Loop" is the `for`, the loading
of function and arguments, and the assignment; an empty loop is 144.

| Before | `rawequal(i, 5)` | `char(65)` | `s:upper()` | `concat(t, ",")` | `format("%s: %s", ...)` | `s:gsub("o", "0")` |
|---|---:|---:|---:|---:|---:|---:|
| Loop | 479 | 413 | 388 | 493 | 564 | 583 |
| Enter: checks, fast calls, frame | 510 | 533 | 566 | 536 | 549 | 575 |
| The source line of the call | 78 | 78 | 78 | 78 | 78 | 78 |
| Context and arguments object | 94 | 94 | 94 | 94 | 94 | 94 |
| Leave: pops, result to its register | 151 | 151 | 151 | 158 | 165 | 0 |
| The function reads its arguments | 174 | 82 | 87 | 569 | 153 | 218 |
| It makes or asks `DynValue`s | 266 | 0 | 0 | 377 | 0 | 0 |
| It gives its result | 39 | 46 | 46 | 46 | 46 | 32 |
| Its work | 83 | 166 | 747 | 1,202 | 1,190 | 2,568 |
| **All** | **1,873** | **1,564** | **2,157** | **3,553** | **2,839** | **4,148** |

(`gsub` gives two results, whose way back is in "its work".) After: loop 80 to 130 less, enter 394 to 478, line and leave 0, the rest as it was; all 1,446, 1,141, 1,731,
3,123, 2,400 and 3,796.

## What was done

`Processor.RegisterClrFunction` (`Processor_ClrCall.cs`) is `Internal_ExecCall` for a call out of register code whose results have
registers (not `return f()`, not `g(f())`), of a function that reads its arguments where they are:

- The result goes from `CallResult` to its register. Before, it was pushed on the value stack, asked whether it is a tail call, and
  copied from there.
- The source line comes from the address that the loop has, without a search for the frame.
- No question for handlers, for the tail call optimisation and for a metamethod: such a call has none.
- The fast calls (`math.floor`, `table.insert`) end there too. `table.insert(t, v)` left through the slowest exit, as it has no result.

An error, a yield, a tail call and a `DynValue` as result take the old end, now `ClrCallReturned`, with the name and the parameters that it has on
`perf/clr-calls-registers`. What counts for the limits is the same: the first argument, the result, long lists of results.

It is no part of `RegisterLoop`: there it made each call of a Lua function 20 instructions longer, because the compiler stopped inlining two small methods. `find`, `sub` and
the others of `RegisterLibrary` are still called from the loop itself: one method more between them made `text_json` 3% longer [C].

## Times

ns for one operation, the least of the rounds (25 for the calls, 40 for the programs); "again" is the base a second time [C].

| Call | Before | After | Ratio | Again | Lua 5.5.1 |
|---|---:|---:|---:|---:|---:|
| `rawequal(i, 5)` | 131 | 102 | 0.78 | 0.99 | 17 |
| `math.fmod(i, 7)` | 105 | 81 | 0.77 | 1.00 | 19 |
| `tostring("a")` | 153 | 122 | 0.80 | 0.97 | 34 |
| `s:upper()` | 133 | 101 | 0.76 | 0.97 | 34 |
| `string.char(65)` | 91 | 65 | 0.72 | 1.02 | 26 |
| `s:rep(3)` | 214 | 182 | 0.85 | 1.01 | 45 |
| `table.concat(t, ",")`, 3 values | 324 | 287 | 0.88 | 0.99 | 82 |
| `string.format("%d/%d", i, 100)` | 236 | 192 | 0.82 | 0.97 | 163 |
| `string.format("%s: %s", ...)` | 193 | 157 | 0.81 | 1.00 | 107 |
| `s:gsub("o", "0")` | 290 | 259 | 0.89 | 1.01 | 128 |
| `table.insert(t, i)` | 61 | 56 | 0.92 | 0.99 | 31 |
| `table.insert`, then `table.remove` | 255 | 227 | 0.89 | 0.99 | 47 |
| `math.floor(2.5)` | 34 | 34 | 1.00 | 1.01 | 14 |
| `f(i, 5)`, a Lua function | 39 | 39 | 0.98 | 1.01 | 13 |

`math.floor` and `math.sin` take 14 instructions more, 2%, which no time shows. Of the programs `text_hud` (four formats) takes 0.85, `text_bytes` 0.92, `text_concat` 0.94,
the others 0.98 to 1.00.

## string.format in one pass

Of the 13,566 instructions of `text_hud` about half were the formatter: `CheckSpec55` read each conversion, `FormatInto` read it again into a
struct, and four to six calls of a `StringBuilder` wrote it [C]. `LuaFormatter.FormatShort` now writes the start of the text into the buffer that `..`
uses too: letters, `%d` and `%.1f` with a width and `0`, `%s` of a string or a number, up to about 124 characters. At the first conversion that is anything else, or an
error, the way from before goes on from there, so nothing is written or read twice. It keeps no format taken apart, and runs no code of the script.

| | Instructions before | After | Time before | After | Ratio | Again | Lua 5.5.1 |
|---|---:|---:|---:|---:|---:|---:|---:|
| `text_hud`, Lua 5.5 | 13,566 | 10,042 | 1,033 | 622 | 0.60 | 0.99 | 760 |
| `text_hud`, Lua 5.2 | | | 981 | 631 | 0.64 | 1.00 | 688 (5.2.4) |
| `string.format("%d/%d", i, 100)` | 2,938 | 2,012 | 224 | 124 | 0.56 | 1.00 | 164 |
| `string.format("%s: %s", ...)` | 2,400 | 1,952 | 186 | 126 | 0.68 | 1.02 | 107 |

Instructions before are those after the first step, times before those of the base, in ns, the least of 40 rounds (20 as Lua 5.2, 25 for the last two).
The same text as before for 18,000 random formats, half of them in each version, with wrong and long ones among them: `"%.0s"` before a format sends it the other way [C].

## table.concat, and the join with the batch

`table.concat(t, ",")` made a `DynValue` for each of its four arguments, twice as Lua 5.5: 3,144 instructions and 216 bytes for three values are 2,281 and 136 now [C].

After the join with batch/2026-12-25-d (d0 = 310ad361), instructions against that batch: the 18 calls 0.82, `string.format("%d/%d")` 0.59, `text_hud` 0.66,
`text_concat` 0.96, the eight programs 0.93 [C]. A call out of register code does what the general call does there: every argument counts by its length, the clock
is looked at for the time limit, and while a profiler is on the general call runs.

## What is left

- **Enter**, 394 of the 490: the frame is cleared and then filled, the context and the arguments object are found by the depth of the call, the
  function is called through a delegate.
- **`rawequal` and `tostring`** read an argument as a `DynValue`: 266 and 157 instructions [C].
- **`string.upper`** shows 390 instructions for the case of five letters, but that is this program: it is built with `InvariantGlobalization`,
  where .NET reads its tables for each letter [C]. Its other builds have a short way for ASCII [U].
- **`return f(x)` and `g(f(x))`** of a library function take the way from before.
