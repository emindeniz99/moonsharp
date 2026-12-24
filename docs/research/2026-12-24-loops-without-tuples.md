# A generic for without tuples

Date: 2026-12-24. Branch: `perf/loops-without-tuples`, compared with its base `f3093699`. It follows the measurement of
[2026-12-24-frame-garbage.md](2026-12-24-frame-garbage.md), which found 304 to 352 bytes for each loop over `pairs` or `ipairs`
as IL2CPP code and tried a prototype that gave the loop's state to the next loop. Every statement was measured here, on
64-bit .NET 8 and Mono 6.8 on Linux x64 (4 cores of a Xeon at 2.1 GHz, a virtual machine), unless it is marked [U].

## Where the bytes went

`AllocationBudget_AGenericForMakesNoGarbage` on the base, .NET 8, bytes for one loop over a table of three entries [C]:

| Loop | Base | State in slots | Results of `pairs` on the stack |
|---|---:|---:|---:|
| `for k, v in pairs(map)` | 248 | 128 | 0 |
| `for j, v in ipairs(list)` | 288 | 168 | 0 |
| `for k, v in next, map` | 280 | 0 | 0 |
| `for k in pairs(map)`, `for k, v, w in pairs(map)` | 248 | 128 | 0 |
| the same, left by `break`, `goto` or `return` | 248 | 128 | 0 |
| two nested loops, the inner one three times | 1,032 | 552 | 0 |
| a loop over an empty table | 248 | 128 | 0 |
| `for j in count, 3, 0`, an iterator in Lua | 248 | 0 | 0 |
| Luau's `for k, v in map` | 144 [U] | 0 | 0 |

Two objects made them. The loop kept its iterator, its state, its control variable and the second value of a step in an array of
four values, 120 bytes, which stood on the value stack as one value (`Processor_InstructionLoop.cs`, `PushIteratorState`, on the
base). And the three values after `in` arrived as a tuple: 128 bytes from `pairs`, 168 from `ipairs` (its `0` is a `DynValue`),
160 for the list `next, map`. The Luau number of the base is its array of five values, computed and not measured.

## What changed

- **Three slots.** The loop keeps the iterator, the state and the control variable in three places on the value stack, as Lua 5.2
  keeps them in three registers (`lvm.c`, `OP_TFORCALL`) [S]. `ForEachLoopStatement.Compile` compiles expressions that give one
  value each straight into them; for one expression, or a list that ends in a call or `...`, `IterPrep` takes the value apart. The
  head of an iteration copies the three for the call, `IterUpd` writes the control variable in place, and the end of the loop,
  `break` and `goto` pop three (`LoopStackValues`). There is nothing to give back when a loop is left, so a yield, an error or a
  `return` in the body cost nothing either. The prototype's list of free states is not needed.
- **`pairs` and `ipairs`** of a table without a metatable leave their three results on the stack (`LibraryResults.Results`), and
  `IterPrep` is one of the instructions that take the results of a call where they are (`GiveResults`).
- **The steps.** The fused step (`ForEachF`: `next`, the iterator of `ipairs`, Luau's walk) reads and writes the slots. The step
  that is a call, with three or more variables, leaves key and value as the results of the call instead of a tuple.
- **Luau's walk** kept its position in a fifth element of the array. It is now the number of the iterator's slot, which nothing
  reads in a function value, so that loop has three slots too. A call of that iterator from anywhere else, which only a damaged
  dump can make, is left to the library, which reports "invalid key to 'next'".
- `ExpTuple` is not compiled any more and its handler is gone.

## Instructions

x86-64 instructions of one pass over a loop, by callgrind, as the difference between runs of n and 2n passes
(`src/DevTools/Research/Loops`, removed since, last in `a67f02f9`: `build.sh`, then `count.sh <build> core` or `mono`); .NET without tiered
compilation. Base `f3093699`, new `6176128`. A second run of the new build gave 53,079 and 31,860 for the first two rows on .NET 8: two runs of one build differ by up to 1.2%
(where a collection falls), so the gains of 2 to 3% in the table are at the edge of what it shows and the others are not [C].

| Pass | .NET 8 base | new | ratio | Mono base | new | ratio |
|---|---:|---:|---:|---:|---:|---:|
| `pairs`, 50 keys | 55,447 | 52,424 | 0.945 | 58,844 | 57,143 | 0.971 |
| `ipairs`, 50 items | 34,500 | 31,702 | 0.919 | 31,638 | 29,350 | 0.928 |
| `next, t`, 50 keys | 54,626 | 50,484 | 0.924 | 58,204 | 55,182 | 0.948 |
| `pairs` and `ipairs` of 3 entries | 13,422 | 11,491 | 0.856 | 13,113 | 11,406 | 0.870 |
| `pairs` with three variables, 50 keys | 158,183 | 139,819 | 0.884 | 144,541 | 132,168 | 0.914 |
| an iterator in Lua, 50 steps | 124,582 | 115,821 | 0.930 | 112,158 | 106,155 | 0.946 |
| Luau's `for k, v in t`, 50 entries | 51,296 | 49,668 | 0.968 | 54,735 | 53,553 | 0.978 |
| calls of library and Lua functions, no generic `for` | 433,220 | 432,881 | 0.999 | 435,649 | 435,500 | 1.000 |

The short loops gain most: what is saved is the start and the end of a loop. The last row is there because the start of a call
of a C# function changed shape; it did not move beyond the noise.

## As IL2CPP code

Time, the batch with this change (`98e57a47`) against the one before it (`583abeb5`), which also has the
[cheaper type checks](2026-12-24-clr-calls.md#third-part-no-search-for-a-type). Unity 6000.0.85f1's linker and il2cpp, Linux x64, no engine, four orders of
the functions per side, best of 4 processes each (3 with 200 MB of other objects); the base against itself lies between 0.97 and 1.03.

| Loop of [VmLoops](../../src/DevTools/Research/VmLoops/README.md) | New / old |
|---|---:|
| `ipairs100` | 0.75 |
| `pairs20` | 0.84 |
| `str_gmatch` | 0.93 |
| `next_while20`, no generic `for` | 1.00 |
| `game_path`, path finding | 0.70; 0.86 with 200 MB of other objects |
| `game_parse` | 0.97; 0.92 |
| The other seven games | 0.97 to 1.03; 0.97 to 1.02 |

The bytes were not counted there [U]: the two objects that made them are gone from the code.

## What it costs

- The netstandard2.0 DLL: 596,992 to 597,504 bytes.
- The dump format moved to 0x15E, and a dump of an older format that holds a generic `for` is refused: its instructions keep one
  value on the stack where the loop now has three. Converting one would move jump targets and the pops of `goto`.
- A loop that is not fused counts two instructions more in each iteration (three copies where one instruction spread the state).

## What is left

- `pairs` and `ipairs` of a table with a metatable, with or without `__pairs`, still make their tuple, and so does a host
  function that returns the three values as a tuple.
- Under a debugger a step that is a call makes a list of its results.

## Tests

`AllocationBudget_AGenericForMakesNoGarbage` (14 loops, 0 bytes each; 12 of 12 failed on the base), `GenericForTests` (what the
expressions may give, the start value, the errors, the metamethods, Luau's order, and the stack below a loop after every way out of
it; these pass on the base too and guard the behaviour), `BinDump_RefusesAGenericForOfAnOlderFormat`, and the control
`tools/controls/faults/vm-loop-slots.patch`.
