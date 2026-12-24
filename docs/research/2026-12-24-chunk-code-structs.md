# A chunk with its own code, on struct code

Date: 2026-12-24. Against `f3093699` (batch i). It renews [the chunk-code plan](2026-12-24-chunk-code-plan.md) for today's engine,
where code is an array of structs with side arrays. The prototype is [a patch](2026-12-24-chunk-code-structs.patch), to throw
away. It really has one `ByteCode` per chunk and frees it. Marks: [S] measured, [C] read, [U] an estimate.

## Answer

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
git apply docs/research/2026-12-24-chunk-code-structs.patch
P=src/DevTools/Research/Lua52
python3 $P/programs/chunks.py 1 4000 > /tmp/programs.lua
LUA_LOCATIONS=1 dotnet <msrun.dll> $P/programs/chunks.lua /tmp/programs.lua split     # on both builds
```

The loops are `VmLoops/ops.lua` with `count.sh`. For another chunk, a case makes its function with
`load("return function() end")()`. IL2CPP: `UnityLocal/unity-il2cpp.sh` with `VmLoops/Program.cs`, then `count` under callgrind.
