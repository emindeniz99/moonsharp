# Reads and writes of lists: `t[i]`, `t[i] = v`, `t[#t + 1] = v`

Date: 2026-12-25. Base: `cd8126b0` (`batch/2026-12-25-c`), register engine, Lua 5.5. Marks: [S] measured, [C] read in the code, [U] a guess.
The note stayed on `perf/list-access` until the branches were sorted, later that day. C, `perf/list-access-f` and `perf/list-pop` are in `next`; the numbers are those of then.

## Answer

1. A read or a write of a list that hits is a third of what the nine games do with tables, and most of its cost was the way there: a call from the loop into `Table`.
   **On IL2CPP the array read and write inside the loop bring the games to 0.962 of the time** [S]. They are in the engine (`cf5d575d`, "C").
2. Integer keys took a way over a float. Without it a read is 4 machine instructions shorter: nothing alone.
3. An append goes into the table directly when the keys came one after the other: 781 machine instructions instead of 940.
4. One instruction for `t[#t + 1] = v` was not built: 0.4% of the register instructions of the games, 0.00% of the libraries.

## What programs do

Percent of all register instructions [S], `src/DevTools/Research/ListAccess/count.sh`. The games at scale 0.1; 28 libraries with their own tests.

| | Nine games | Libraries |
|---|---:|---:|
| read, in the array | 7.49 | 1.12 |
| read, list of 8-byte numbers | 1.79 | 2.13 |
| read, no value | 0.13 | 0.00 |
| read, integer key in the hash part | 0.37 | 0.01 |
| read, key that is no integer | 0.55 | 0.25 |
| write over a value, in the array | 2.28 | 0.05 |
| write over a value, list of numbers | | 0.69 |
| append, there is room | 0.59 | 0.16 |
| append, first value or the list grows | 0.13 | 0.01 |
| any other write | 0.31 | 0.08 |
| of them written as `t[#t + 1] = v` | 0.39 | 0.00 |
| `#t` | 1.26 | 0.02 |

## Three candidates, one step apart

- **A** `28e6eeb7`: integer keys without the way over a float; `Table.TryAppend`.
- **B** `51f833e1`: A, and the read of an array is part of the loop (`AggressiveInlining`).
- **C** `cf5d575d`: B, and the write of an array too.

As IL2CPP code, timed by the lead session: Unity 6000.0, x64, 15 rounds in turn, against the base [S]:

| | A | B | **C** |
|---|---:|---:|---:|
| Nine games | 0.983 | 0.981 | **0.962** |
| Text programs | 0.997 | 0.989 | 0.992 |
| Loops: `write_append_tables` | 0.822 | 0.809 | 0.801 |
| `read_strings` | 0.959 | 0.944 | 0.930 |
| `write_numbers` | 1.065 | 0.928 | 0.904 |
| `write_tables` | | | 0.928 |
| `read_numbers` | | | 0.994 |
| `write_new` | | | 1.024 |

With C `game_particles` 0.856, `game_results` 0.921, `game_entities` 0.955. The program is 1.5 KB larger. `call_string` 1.070 and `call_method` 1.029: probably where clang put the code of the loop [U].

NativeAOT, in instructions, said 0.991, 0.997 and 0.991 for the games, and calls 2 to 3% dearer in B and C: it cannot tell the three apart. The reason is the border between files.
il2cpp writes `Table` and `Processor` into different C++ files, so clang has to call where .NET inlines or calls cheaply [U]. **A method of another class that the loop runs in every instruction is a
candidate for `AggressiveInlining`; NativeAOT does not show it.**

The strict reading of C found two things to know. The `long` forms of `TryGetArrayValue` and `TrySetArrayValue` also serve callers that converted the key to a double before: the stack engine, the
slow ways of the register engine and `TableModule`. Both forms agree for every key. And `TryAppend` clears `LengthOpenFlag` where the general way sets it: sound, because `m_Count == 0` says that no key is above
the new one.

The whole batch with C against the engine before it (`next`), IL2CPP [S]: the games 0.858, the text programs 0.601 (csv 0.44, parse 0.51, find 0.52, json 0.57), `t[#t + 1] = v` with numbers 0.49.

## After C

Three candidates on top of it. Machine instructions, NativeAOT, x64, without the loop around [S]; `d83276e2` for the first two, `2659a404` for the last:

| | with C | `perf/list-numbers` | `perf/list-access-d` | `perf/list-access-f` |
|---|---:|---:|---:|---:|
| read, 8-byte list | 109 | **93** | 109 | 109 |
| read, array | 119 | 116 | 119 | 119 |
| `t = {} t[1] = "text"` | 1,089 | 1,093 | 909 | **915** |
| `t = {} t[1] = 5` | 929 | 933 | 806 | **783** |
| a new table with 4 texts | 2,548 | 2,564 | 2,359 | **2,379** |
| a new table with 20 texts, by `t[#t + 1]` | 14,657 | 14,737 | 13,686 | 14,444 |
| one append with room, array | 754 | 758 | 734 | 755 |
| one append with room, 8-byte list | 636 | 640 | 653 | 637 |

- **`perf/list-numbers`**: the read of an 8-byte list is part of the loop too. 22 of the 109 instructions were in the called method. The array is asked for first, so its read does not pay.
  As IL2CPP code [S]: the games 0.998, the text programs 0.998, inside the noise of up to 4% a line. **Left out.**
- **`perf/list-access-d`**: `TryAppend` starts and grows the list itself. Before, the first value of a new table went through it (38 instructions and 10 for the call), found no room, and took the general way
  as well. As IL2CPP code on top of C [S]: `write_new` 0.96, `write_append_tables` and `write_tables` 0.97, but `write_append`, which adds numbers, 1.08, and the games 1.009. **Left out.**
- **`perf/list-access-f`**: only the first value takes the new way, in a method of its own; an append with room keeps its two lines. Not timed as IL2CPP code yet.

## A stack of numbers

A list of numbers became an ordinary table with the first `t[#t] = nil`. On `perf/list-pop` it gets shorter by one, when the table has no other keys. The highest key that it has lost is kept until a new
one comes, so `next` goes on from it. Machine instructions, NativeAOT, x64, without the loop around, for one push and one pop, against `35e9c917` [S]:

| | before | after |
|---|---:|---:|
| 100 of each, a new table every time | 1,142 | 975 |
| 100 of each, one table | 1,115 | 931 |
| one of each, one table | 1,265 | 847 |
| 100 of each, `table.remove(t)` | 3,022 | 2,861 |
| `t[#t + 1] = table.remove(t, 1)`, 20 values | 6,953 | 6,487 |
| the same as the second, with texts | 1,115 | 1,117 |
| a queue, `t[a] = nil a = a + 1` | 1,663 | 1,661 |

Joined with `perf/list-access-f` on `5670f868`, both still gain what they did alone: 1,144 to 987, 1,117 to 947, 1,265 to 861, `table.remove` 3,067 to 2,920, `t = {} t[1] = 5` 916 to 770; the games 0.9994. The lead
session measured 0.67 for one push and pop and 0.84 for the first value.

The games 0.9999, the other loops 0.9997. A queue loses its first value, not its last, and is an ordinary table as before. The larger gain is memory: 8 bytes a value for good instead of 24. Not timed as IL2CPP
code yet.

`ListOfNumbers_IsLikeAnyOtherTableAfterRandomSteps` does the same random steps on a list and on a table that never was one, and asks both `next` for every key after each. With the tests beside it, it notices each of
twelve planted faults.

Under a memory limit, 24,000 random calls of `table.move`, `insert` and `remove` on lists of 4,000 numbers [S]: a refused call changes nothing, unless it writes past the end and the growth is refused, which leaves the part
that was done. That is as before, and the same calls do so. Twice as many calls fit under the limit.

## Proof

- `RegisterVm_AppendsLikeTheStackVm`: appends with holes, removed keys, other keys, read-only tables, `__newindex`, `__len`, on both engines. It notices a table with other keys that counts as a list, a removed key
  that is forgotten, and a list of numbers that goes on with a text in it.
- 32,000 random programs with tables (`numbers.py`, `keys,tables,steps,strs`) print the same as the build before, A and C; 40,000 for D, 32,000 for F.
- The unit suite as NativeAOT code on `d83276e2`: 2,619 passed, 0 failed, 22 skipped. On the build that moves the stack, 2,400 random programs print the same as on a normal build of it, without a report.

## Found on the way

- `StackStress/stress.py` no longer fitted the engine, and stopped after half of its changes. Nothing ran it but people. Repaired twice, because the engine moved on while the repair
  waited on a branch; `tools/check-devtools.py` applies and compiles it now.
- Since `f48431b5` a stack that grows measures the memory, and the build that moves the stack did so at the end of an instruction too, where the results of a call are in locals that nothing has begun to use:
  `pcall` lost its message. The engine cannot grow there, because a function gets its room when it starts [C]; an assertion for it never fired in the 2,639 tests of a normal build [S]. Repaired in the tool.
- On that build the tests of the memory limit do not end: each push measures the whole heap. Skip those whose name has `Memory`. Tests that count bytes, time or objects in free slots fail there.

## Again

```sh
WORK=/tmp/list src/DevTools/Research/ListAccess/count.sh        # LIBRARIES=1 for those too, 5 minutes
OPS=$PWD/src/DevTools/Research/ListAccess/list.lua WORK=/tmp/list LUA_VERSION=5.5 src/DevTools/Research/VmLoops/count.sh BUILD aot "" 0.05
```
