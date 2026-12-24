# A memory limit per script

Date: 2026-12-23. Branch: `feat/script-sandbox`, based on `8a3cd0a`, with `next` at `48ef511` merged in. Machine: 4-core x86-64 Linux VM shared with
other jobs; the times below were taken while those were paused. .NET 8.0.32, Mono 6.8.0.105.

Every number was measured here unless it says otherwise. Unity, IL2CPP and phones were not measured.

## Question

A backend sends game logic to phones. A script that grows a table forever or builds a huge string ends the
game with an `OutOfMemoryException` or an operating system kill. A host wants to say "this script may use
64 MB" and get an error from the script instead. .NET cannot measure one object graph, so MoonSharp has to
count.

## Designs

| Design | Limit it gives | Garbage | Cost | Verdict |
|---|---|---|---|---|
| 1. Count what is allocated, never give back | bytes allocated in total | never given back: a long-running script is stopped for nothing | one subtraction per allocation | no |
| 2. As 1, and a finalizer on each object gives its bytes back | about right, after the collector ran | given back when the collector finds it | 0.2 to 0.3 µs more per object on .NET 8, 0.4 to 0.5 µs on Mono, where a 104-byte object costs 0.04 to 0.1 and 0.02 µs | no: an empty table takes 0.06 µs today. Strings cannot have one |
| 3. As 1, set to zero at each full collection (`GC.CollectionCount(2)`) | what was allocated since the last collection | given back too early: a table that grows slowly is never stopped | as 1 | no |
| 4. The host polls `GC.GetTotalMemory` in `InterruptHandler` | the whole process, not one script | counted until it is collected | 0.1 µs per poll on .NET 8, 20 to 40 µs on Mono | works today without a change in MoonSharp, and answers another question |
| 5. A maximum size for one string or table | one value | none needed | near zero | weak: 1,000 values of the maximum size pass |
| 6. As 1, and when the count reaches the limit, walk over what the script can reach and count that | what the script holds | not reachable, so not counted | one subtraction per allocation, and the walk | chosen |

Design 6 is a tracing collector's mark phase without the sweep. It does not depend on when the .NET collector
runs, so the same script fails at the same place every time.

## How it works

- `Script.MemoryLeft` is what the script may allocate before the next walk. `Script.Charge` subtracts the size of an
  allocation before it happens. Without a limit it starts at `long.MaxValue`, so the comparison never succeeds
  and there is no second path.
- Tables charge when they are made and when a part grows; the VM charges closures, coroutines, stacks and concatenated
  strings; the strings and lists that a C# function returns are charged in one place, where the VM takes the
  result. Since 2026-12-24 a string that does not fit is looked up in the walk below, and costs nothing when the
  script can reach it; functions that only move values (`rawget`, `next`, `table.remove`) are not charged. Texts of caught errors
  and strings that `json.parse` puts into tables are charged where they arise. A list that a Lua function returns is not charged: its values come from the stack or from such a result.
- Functions that build a text larger than their arguments (`rep`, `gsub`, `format`, `concat`, `json.serialize`,
  `print`, a `load` reader) check the size of the buffer while it grows, so one call cannot pass the limit by far.
- When a charge does not fit, `Script.CheckMemory` walks (`MemoryMeter`) from the globals, the registry, the type
  metatables, the stacks of the main and the running coroutines, and the compiled code. If what it finds and the new allocation fit,
  the script gets the rest of the limit, or a quarter of it if that is more. Otherwise it raises
  "not enough memory". The quarter keeps a script close to its limit from being walked at each allocation.
- The walk marks tables with a 16-bit number in the table, in bytes that were padding, and keeps the other objects in a
  hash set by reference. A string referenced from a million places counts once.
- A script that catches the error and allocates again is walked again. The visited objects count as instructions,
  so an instruction limit stops that loop.

The first version kept every object in the hash set and grew it from empty. Marks in the tables, a check of
the last key seen at each position (records with the same fields share the key strings) and a set that starts
at the last size made the walk over 100,000 records 3 times as fast.

## How exact it is

`memlimit sizes`: the growth of the managed heap against `MeasureMemory`, and the CPU time of one walk.

| Held | Heap, MB | .NET 8 ratio | .NET 8 walk, ms | Mono ratio | Mono walk, ms |
|---|---:|---:|---:|---:|---:|
| 100,000 tables `{x, y, name}` | 42.4 | 1.00 | 4.5 | 0.91 | 10.5 |
| array of 1,000,000 numbers | 25.2 | 1.00 | 1.0 | 1.00 | 3.5 |
| one string 1,000,000 times | 25.2 | 1.00 | 4.5 | 1.00 | 26.5 |
| 200,000 strings | 15.8 | 0.97 | 8.5 | 0.97 | 21.0 |
| 100,000 string keys | 11.8 | 0.97 | 4.5 | 0.97 | 9.0 |
| 100,000 closures | 18.4 | 1.00 | 19.5 | 0.92 | 38.5 |
| 5,000 suspended coroutines | 16.2 | 0.96 | 1.5 | 0.80 | 2.0 |
| 15,000 frames deep | 3.2 | 0.85 | 0.5 | 0.82 | 1.0 |
| 100,000 `gmatch` iterators | 19.9 | 1.01 | 18.0 | 0.77 | 33.5 |
| 2,000 loaded chunks | 13.4 | 0.97 | 0.5 | 0.95 | 0.0 |

The sizes are constants of 64-bit .NET. Mono's objects are a little larger.

## What it costs

**Off.** x86-64 instructions per operation (callgrind) of the 91 loops of
[VmLoops](../../src/DevTools/Research/VmLoops/README.md) against `next` at `10ec04e`. The branch is the read-only
tables and the memory limit together.

| | .NET 8, no limit | .NET 8, limit of 64 MB | Mono, no limit | Mono, limit of 64 MB |
|---|---:|---:|---:|---:|
| All 91, geometric mean | 1.006 | 1.014 | 1.006 | 1.012 |
| Call of a function with 2 arguments | 1.003 | 1.003 | 1.004 | 1.004 |
| Read a field | 1.000 | 1.000 | 1.000 | 1.001 |
| Store to a field | 1.012 | 1.010 | 1.009 | 1.007 |
| Read an array element | 1.000 | 1.000 | 1.000 | 1.001 |
| Store to an array element | 1.005 | 1.005 | 1.003 | 1.002 |
| `{}` | 1.035 | 1.038 | 1.020 | 1.019 |
| `{x=, y=, z=}` | 1.021 | 1.026 | 1.033 | 1.031 |
| `..` of two short strings | 1.037 | 1.037 | 1.019 | 1.020 |
| `..` of a string and numbers | 1.041 | 1.041 | 1.016 | 1.017 |
| `table.sort` of 100 numbers | 1.017 | 1.017 | 1.023 | 1.023 |
| `game_inventory` | 1.018 | 1.020 | 1.017 | 1.017 |
| `game_vectors` | 1.011 | 1.022 | 1.010 | 1.020 |
| `game_particles` | 1.003 | 1.004 | 1.003 | 1.003 |
| `game_path` | 1.006 | 1.012 | 1.005 | 1.011 |

These loops hold almost nothing, so the columns with a limit are the counting without the walks. An empty table costs
22 more instructions on .NET 8, one `..` 44, a store to a field 10. 20 of the 91 loops are over 1.01 without a limit on
.NET 8 and 17 on Mono: all but the field store make tables, strings,
functions or coroutines, or go over the elements of a table in a library function.

Sixteen of the loops on .NET 8 and twelve on Mono were counted again after the merge with `48ef511`. The ratios
without a limit differ from the table by at most 0.6%, except `{x=, y=, z=}` on Mono, 1.017.

Tried and not kept: `Charge` that reads `MemoryLeft` once. It took 6 more instructions for `{}`. Skipping the call that
counts a short `..` as work saved 8 of its 42 instructions. What is left is the counting
itself. An idea that was not tried: compile instructions that count only when a limit is set before the code is loaded.

The DLL has 531,968 bytes, `next` 500,224. About 5.6 KB are this branch. The other 26 KB come from the names in the
metadata, which pass 64 KB together (65,588 bytes, `next` 65,032): each reference to a name then takes 4 bytes instead of 2.

CPU time of 22 of these loops before the merge with the faster VM (`next` at `ab46dd5`), median of alternating processes: .NET 8
1.004 without a limit and 1.026 with one, Mono 1.009 and 1.015; two copies of one build differed by 1.002 and 1.001.
Against `10ec04e` the machine was too busy for times: two copies of one build differed by up to 78% in single loops.

Bytes per operation did not change in any allocation budget of the unit suite. A coroutine grew from 2,624 to 2,632 bytes.

**On.** `memlimit cost`, before the merge with `ab46dd5`: a limit of 32 MB, by how much of it the script holds.

| Held, share of the limit | Only new tables, .NET 8 | Only new tables, Mono | Game loop, .NET 8 | Game loop, Mono |
|---:|---:|---:|---:|---:|
| 2% | 1.02 | 1.03 | 1.00 | 0.98 |
| 10% | 1.12 | 1.04 | 1.00 | 1.00 |
| 26% | 1.30 | 1.14 | 1.02 | 1.00 |
| 51% | 1.87 | 1.48 | 1.02 | 1.01 |
| 75% | 2.18 | 2.11 | 1.09 | 1.05 |
| 88% | 2.42 | 2.31 | 1.06 | 1.05 |

The game loop moves 50 objects per tick and makes two tables and one string. The first workload does nothing but
allocate, the worst case. A walk is one pause: 10 MB of records take 1 ms on .NET 8 and 2.5 ms on Mono here. A phone
will need several times that [U].

## What it misses

- C# objects behind userdata, and script values that only C# code refers to.
- The memory of a function while it runs: the compiler's tokens and syntax tree, the buffer of `gsub` or `format` next to
  its result (each is checked alone against the limit). `json.parse` is covered: it registers the
  tables it is filling.
- Objects of a few bytes that a C# function of the host makes and stores itself; a table it fills is counted.
- A quarter of the limit, between two walks of a script that is close to it.
- Memory that is garbage and not collected yet. The heap of the process can be larger than the limits of its scripts.

## No false stops

`MemoryLimitTests` runs ten loops that allocate far more than 1 MB under a limit of 1 MB and hold little, and 41
scripts that need too much in one way each. `FusedGuardTests` runs 29 more both fused and one instruction at a time
under a debugger; both stop in the same iteration with the same message.

The whole unit suite also ran with a build that walks after every 0 to 4 KB allocated, under a limit no test reaches,
to look for walks that crash or change a result (before the merge). 1,431 of 1,445 tests passed. The 14 others are expected: 11 measure allocated bytes and saw
those of the walks, one checks that the limit is off by default, and two share prime tables between scripts.

## Decision

Implemented, off by default. It meets the three conditions set for it: without a limit 0.6% more
instructions on average, at most 4% for a short `..` or an empty table, and 0.1 to 1.8% for the nine game loops; 0 to 2% for a game loop with a limit
four times what the script holds (14 to 30% for a loop that does nothing else but allocate); and no stop of a script that only makes garbage.

## Commands

[MemoryLimit](../../src/DevTools/Research/MemoryLimit/README.md) has the harness of the two `memlimit` tables. The VmLoops rows:
`new_empty,new_xyz,new_arr3,closure_new,concat2,concat_num,str_sub,str_rep,str_format_d,str_gsub,tconcat,array_append,tinsert,object_new,coro_create,call_2_ret1,field_set,array_write,tostring_int,fib18`,
0.5 of the default counts, 3 repetitions. The build with a limit sets `MemoryLimit` to 64 MB in the constructor of
`Script`. The finalizer numbers come from a loop that allocates 3,000,000 objects of 104 bytes and keeps the last 1,000 (not kept).
