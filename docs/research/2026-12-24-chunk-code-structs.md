# A chunk with its own code, on struct code

Date: 2026-12-24. The plan and its prototype were against `f3093699` (batch i); the branch `perf/chunk-code` is on `fe811043`. It renews
[the chunk-code plan](2026-12-24-chunk-code-plan.md) for today's engine, where code is an array of structs with side arrays. Marks: [S] measured,
[C] read, [U] an estimate.

**Built.** ["As built"](#as-built) has what it costs and what the prototype did not show. The sections after it are the plan. The prototype's patch is
in the history (`155cb50f`).

## As built

New / old, x86-64 instructions; the base is `fe811043`. IL2CPP is Unity 6000.0's with the collector off [S]:

| | IL2CPP | NativeAOT | Mono |
|---|---:|---:|---:|
| 9 games | 1.006 | 1.001 | 1.000 |
| 96 loops | 1.005 | 1.000 | 1.000 |
| Call without arguments, another chunk | 1.016 | 1.032 | |
| Call with 2 arguments and a result, another chunk | 1.011 | 1.016 | |
| Call with 3 results, same chunk | 1.031 | 1.047 | 1.049 |
| The same, another chunk | 1.041 | 1.062 | |
| Function of a loaded module, `m.add(1)` | 1.006 | 1.012 | |
| `load` of one short line | 1.151 | 1.148 | 1.043 |
| Call from C#, 13 kinds | 0.990 to 1.036 | | |

A call from C# takes about 19 instructions more on IL2CPP: 10 save and restore the running chunk, 4 are in the loop. It was 27 until
`Closure.OwnerScript`, which reads the chunk now, was inlined again; the games were counted before that. The game that sorts with a function of its own (`inventory`) pays for that: 1.022 there. The game
with several results per call is at 1.020 to 1.030. Not measured: time, and ARM.

What one chunk keeps, in bytes on .NET 8 (`src/DevTools/Research/ChunkGrowth`, removed since; the last commit with it is `2a0cb1cb`) [S]:

| Functions, characters of source | Before | Held | Dropped |
|---|---:|---:|---:|
| none, 18 | 1,471 | 2,319 | 114 |
| 1, 361 | 7,404 | 8,080 | 121 |
| 4, 1,380 | 24,559 | 24,504 | 141 |
| 40, 13,563 | 268,388 | 225,828 | 2,778 in 100 chunks |

- Reloading a module and running a line keeps 168 bytes per round, 8,377 before.
- 146 KB of source in 39 modules: 48.3 bytes of garbage and code per character while loading, 62.5 before.
- A load makes exact copies of its arrays at the end. Without them a held chunk of 1.4 KB takes 27.9 KB, more than before the change; with them, a
  statement of a long chunk allocates 2,915 bytes instead of 2,482 (2,321 before).

**What the prototype did not show.** An error address means something only with its chunk, so the two have to change together. The prototype
entered the caller's chunk before the *handlers* of the call ran: when a C# function's continuation raised an error, its position was looked up in the
caller's code. 192 of 288 combinations of a C# function, a function in another chunk and a use of the result had the wrong line. The random
programs could not find it, because they have no C# functions of their own. `EnterCallerChunk` moves both now.

**Is it right?** 40,000 random programs with a chunk per function give the output of the base; 24,000 of them have loops whose iterator is in another chunk. Three planted faults of the switch are in
`tools/controls/faults` (`chunk-*`); one of them, a call from C# that leaves its chunk as the running one, went unnoticed until a test for it was written.

**Names.** The strings of identifiers were in one table of the `Script`, which only grew. Chunks need it: with one string per name, a field that
another module stored is found without comparing characters. So the table stays, and forgets. Each chunk lists the names it uses, 8 bytes each. A
measurement for the memory limit marks the names of the chunks that the script can reach and drops the others. Without a limit nothing measures; then a
load does it, with the chunks that the collector has not freed, when the names take 128 KB and twice what the last round left.

**A stop before the first instruction.** Work of caught errors is reported to the interrupt handler when the next function is entered. A coroutine that
never ran had no running chunk then, and a stop there was a `NullReferenceException` in the host. `limits.sh` found it, not the suites.

**What the review found.** Addresses that repeat are the trap of this design, and three places were left in it after all the tests above: an operator that
compared addresses to see whether a metamethod had started, a tail call that changed the running chunk in the middle of an instruction, and a debugger's
step. The random programs could not show the first: with one function per chunk no two addresses met. The rule since then: an error address belongs to the
running chunk, an address that is returned to belongs to the chunk of the frame on top, and everything else keeps a `CodeAddress`, chunk and address
together. The review also found chunks that dead coroutines kept, 1.3 GB under a limit of 16 MB, and texts lost when a debugger detached.

**Write barriers.** Unity's incremental collector makes every store of a reference cost an atomic instruction, 6 to 8 ns on x64. Counted as IL2CPP code against batch m
(`f9baf5e7`, `barriers.sh` and the same for `ClrCalls`) [S]: calls within a chunk, coroutine switches and all 13 kinds of calls from C# mark as often as before, a call into another
chunk and back 6.3 times instead of 4.3, `coroutine.create` 62 instead of 61. The two are the running chunk, set on the way in and on the way out.

**A short load is a gain:** counted alone, collector included, 63,906 instructions instead of 106,994 (NativeAOT, against batch k), because no shared array grows and is collected. In a run of all
loops it looks like 1.16, since that cost falls on other loops there. Without the collector it is 62,959 against 58,940; the difference is memory that is cleared for arrays of its own [S].

**Numbers of sources** are not used again. An exception can outlive its chunk, and its position names the source by number. So a `Script` keeps an
entry of 88 bytes and the name for each load.

## Answer of the prototype

**It costs nothing on average, and 1 to 5% for a call into another chunk.** On IL2CPP, NativeAOT and Mono the nine
games and the 96 loops take 1.000 to 1.003 of the instructions, the games on .NET 8 1.007. A `Script` that reloads a module and runs a line keeps 97 bytes per round instead of 8,377 [S].

## How it works

- A `Closure` holds its chunk **instead of** its `Script`, which the chunk knows. So it does not grow, and a call within one chunk needs no
  check of the owner.
- `Processor.m_RootChunk` means the chunk of the running function. It is set in one place, where a frame changes, when it differs. So almost
  every use of code, constants and side arrays stays as it is.
- Addresses count from 0 in each chunk. The chunk holds its `SourceCode`; the `Script` keeps a weak reference and the name.
- Nothing frees a chunk but the collector, when no closure, frame or coroutine reaches it.

12 files, 161 lines added, 66 removed.

## What it costs and gives

New / old. x86-64 instructions by callgrind; IL2CPP is Unity 6000.0's, with the collector off (`GC_DONT_GC=1`), because collections
fall elsewhere [S]:

| | IL2CPP | NativeAOT | Mono |
|---|---:|---:|---:|
| 9 games | 1.003 | 1.001 | 1.000 |
| 96 loops | 1.003 | 1.000 | 1.000 |
| Call without arguments, same chunk | 1.008 | 0.989 | 0.984 |
| The same, another chunk | 1.027 | 1.035 | 1.016 |
| Call with 2 arguments and a result, another chunk | 1.019 | 1.019 | 1.010 |
| Call with 3 results, same chunk | 1.030 | 1.032 | 1.037 |
| The same, another chunk | 1.047 | 1.046 | 1.050 |
| `m.add(1)` of a loaded module | 1.008 | 1.011 | 1.005 |
| `load` of one short line | 1.153 | 1.115 | 1.108 |

A call into another chunk and back is 16 to 63 instructions more on IL2CPP. Not measured: time, ARM. Finding the code takes two more
dependent loads for each call and return (frame, closure, chunk), which can cost a phone more than the count says [U].

| .NET 8 [S] | Shared | Per chunk |
|---|---:|---:|
| Kept per round of "reload a module, run a line" | 8,377 bytes | 97 bytes |
| 146 KB of source in 39 modules: allocated per character | 62.5 bytes | 44.6 bytes |
| The same: kept when all are loaded | 2,303 KB | 1,920 KB |
| Kept by a held `return 1` | 1,441 bytes | 2,187 bytes |

The 97 bytes are two entries in the list of sources. Hosts that hold thousands of one-line chunks pay 0.7 KB more for each.

## What becomes of

- **Dumps:** nothing changes. Addresses in a dump were relative already; 1,580 dumps are the same byte for byte [S].
- **Breakpoints:** they belong to the positions of a `SourceCode`, not to addresses [C]. With a debugger attached the `Script` has to hold the sources,
  or a breakpoint goes away with its chunk. `IDebugger.SetByteCode` can only show one chunk.
- **Stack traces:** an address means something only with a frame. A frame's call location is in the chunk of the frame **below** it. An
  error keeps names and positions, so its trace is right after the chunk is gone; only the text of the source is then empty [S].
- **A frame whose chunk is dropped:** it runs on, because it holds its closure. Tested: a function that removes its last reference and forces two
  collections, a suspended coroutine, an error in a dropped chunk [S].
- **Public addresses** repeat: `Closure.EntryPointByteCodeLocation`, `InterpreterException.InstructionPtr`, "(Function 0000002A)".

## Is it right?

The corpus passes, 346 of 346 from source and from bytecode. The unit suite: 2,147 of 2,154. The seven others are about memory: one
allocation budget (106 bytes more), and tests that load chunks, hold none and expect them to be counted.

**Results across chunks are the trap.** `return a, b` writes them where the *caller's* instruction says. A planted mistake there changes nothing in
4,000 random programs of one chunk and 348 of 4,000 with a chunk per function. So the new `chunks.py` and `chunks.lua` are part of the work;
16,000 of its programs give the base's output.

## The work

1. Rename `m_RootChunk` to `m_RunningChunk`. Code of another branch that uses the old meaning then does not compile.
2. The patch, cleaned up: `ChunkAt` for every address of a frame that does not run; one way to set the running chunk around a host call.
3. Memory: count a chunk when a closure or a frame reaches it. The prototype does this without tests. The main processor and
   each ended coroutine must let go of the last chunk they ran.
4. Hold the sources while a debugger is attached. Decide whether numbers of sources are used again.
5. Tests for freeing (`WeakReference`) and for holding, the seven above, MIGRATING, all suites.

The prototype took under half an hour. The rest is about two hours of a session like this one [U].

**Owner's decisions**, as in the old plan: a script that loads in a loop and keeps nothing no longer reaches its memory limit;
`GetSourceCode` of a chunk that is gone gives its name without text. The size of a closure is no longer one.

## Order

1. **`perf/loops-without-tuples` first**, if it is close. It was not pushed, so this is from its name [U]: it should touch `FusedReturnMany`, `GiveResults`
   and `UseResults`, where this patch has about 8 of its places. Those are easy to do again on top of it, and hard to merge into it.
2. **Then this.**
3. **Then Lua 5.5.** `feat/lua-5.5` (`9e1823d0`) has 12 regions in conflict with batch i in the interpreter, and the same 12 with
   the patch in it [S]. It uses the shared code in one line. With the rename above the compiler finds what it adds later. The other way round works too, with
   the same conflicts; but its merge is large, and this is small.

Per-chunk code also takes away the spare room of the shared array (about 0.5 MB after 200 KB of scripts) and its 5% of garbage.

## Repeating it

```sh
P=src/DevTools/Research/Lua52
python3 $P/programs/chunks.py 1 4000 > /tmp/programs.lua
LUA_LOCATIONS=1 dotnet <msrun.dll> $P/programs/chunks.lua /tmp/programs.lua split     # on both builds
```

The loops are `VmLoops/ops.lua` with `count.sh`. For another chunk, a case makes its function with
`load("return function() end")()`. IL2CPP: `UnityLocal/unity-il2cpp.sh` with `VmLoops/Program.cs`, then `count` under callgrind.
