# A plan: code arrays per chunk on today's loop

Date: 2026-12-24. Branch: `perf/load-and-results` at `f73ff8d`. It takes option C of
[2026-12-23-chunk-memory.md](2026-12-23-chunk-memory.md) up again, after the loop changed. A plan: nothing here is
implemented.

Marks: [C] read in the code, [S] measured, [U] an estimate or an assumption.

Newer: [2026-12-24-chunk-code-structs.md](2026-12-24-chunk-code-structs.md) has a prototype on struct code that frees chunks.

## Answer

Yes, at less than 1%: a prototype on today's loop needs **fewer** instructions, 0.982 on Mono and 0.991 on .NET 8 [S].
One loop is over 1%: creating a closure, about 1.02, because a closure is 8 bytes larger [S].

## The prototype

[2026-12-24-chunk-code.patch](2026-12-24-chunk-code.patch), against `f73ff8d`. A closure holds the array its code is in. The loop takes the array from the
running frame's closure, next to the base pointer, at its one place for that (`frame_changed`). Addresses are still absolute and all chunks still
share one array, so **it frees nothing**. It answers only what the loop pays.

Instructions per operation (`count.sh`, scale 0.04, 103 loops) against the same commit without the patch [S]:

| | Mono 6.8 | .NET 8 without tiering |
|---|---:|---:|
| Geometric mean without `closure_new` | 0.982 | 0.991 |
| `call_0` | 0.901 | 0.947 |
| `call_2_ret1` | 0.931 | 0.964 |
| `game_events` | 0.962 | 0.980 |
| `game_vectors` | 0.969 | 0.977 |
| `game_path` | 0.999 | 0.997 |
| Highest without `closure_new` | 1.005 (`new_empty`) | 1.007 (`new_empty`) |
| `closure_new` at scale 0.2 | 1.019 | 1.017 |

At scale 0.04 `closure_new` reads 0.43 on Mono, a garbage collection in one of the builds, and 1.033 on .NET 8. So it is counted apart.

Where the gain comes from [C]: `GetCodeArray` compares two counts each time a frame changes, and `ExecCall` checks that the callee is inside
the array it holds. Both checks go, because a closure's array is complete before the closure exists.

The unit suite passes in the prototype, 1,964 of 1,966. The other two are allocation budgets that see the 8 bytes [S].

**Not measured:** times, IL2CPP, ARM. A frame change reads two pointers more (frame, closure, array). That is a load that waits for a load, which
costs more on a phone than an instruction count shows [U]. Step 1 below can be measured alone for this reason.

## What is new since the older prototype

- The loop has one place that reads the frame again, not 15 [C]. That makes the change smaller.
- **Results cross chunks.** `FusedReturnMany`, `GiveResults`, `UseResults` and `ExecRet` read the instruction *of the caller* that takes the
  results. They get the array of the function that returns. With one array per chunk that is the wrong one when a function of
  another chunk is called, which `require` makes common. Each has to take the array of the frame it looks at. The prototype does this.
- `Internal_ExecCall` looks for a `Ret` after the call (tail calls past the threshold), in the running frame's chunk [C].

## One more reason: spare room and garbage

Added on 2026-12-24, on branch `perf/struct-code` at `1fd7d06`, where code is an array of structs
([2026-12-24-struct-code.md](2026-12-24-struct-code.md)) that all chunks still share. It grows by halves, so what it keeps spare depends on
where the last step fell. After 200 KB of source in modules, in 200 random loading orders of 46 scripts, the arrays of the `ByteCode` use 1,968 KB
and keep 487 KB spare in the middle case, 793 at the 90th percentile and 1,053 at worst; loaded from bytecode 473 and 957.
After 50 KB of source it is 104 and 291 beside 538 [S, 64-bit .NET 8]. Each step also leaves the old array as garbage: 46 scripts in one `Script`
allocate 5% more per KB of source than with an object per instruction, one large chunk 18% less [S].

Trimming the shared array was considered and not done. The smaller copy has to exist beside the old array, about 1.8 MB here, and Unity's
heap does not compact, so the peak could rise to save 0.5 MB [U]. An array per chunk has neither cost: nothing that is
loaded later copies it, and it can get its exact size when its chunk ends.

## Steps

Each is a commit that passes all suites. Only the third frees memory, and the first two can stay without it.

1. **The loop takes its array from the closure.** The patch, cleaned up. Measure times with `ab.sh`, and on a phone if one is there. Stop here
   when a device shows a loss.
2. **Addresses count from 0 in each chunk.** `ByteCode` becomes one object per chunk, which the compiler and `Undump` fill, and
   `Closure` points to it. 49 uses of the shared list in 8 files change [C]:

   | File | Uses | What it needs |
   |---|---:|---|
   | `Script.cs` | 14 | make a `ByteCode` per load. `RemoveFrom` for damaged dumps goes away: the object is dropped |
   | `Processor_BinaryDump.cs` | 8 | the base address is the function's address in its chunk; the format does not change |
   | `Processor_InstructionLoop.cs` | 7 | step 1, and the tail call check |
   | `Processor_Errors.cs`, `Processor_Debugger.cs` | 10 | an address has a meaning only with a frame: `GetCurrentSourceRef` takes the frame's closure, as do its 9 callers |
   | `Processor_CallInfo.cs`, `Processor_VariableNames.cs` | 6 | the closure is at hand |
   | `Processor.cs` | 4 | the processor holds no code any more |

   `InterpreterException.InstructionPtr` is an address without a chunk. The debugger reads it: it has to get the instruction while the frame is there.
3. **Let the text go.** `Script.m_Sources` holds a weak reference and the name; the chunk holds the `SourceCode`. With a debugger attached the
   `Script` holds the texts, as the debugger lists them. Now the collector frees a chunk after its last closure and its last frame. Frames are
   cleared when they are left (`CallStack.RemoveLast`, `Pop`) [C], so a finished call holds nothing.
4. **Count it.** `MemoryMeter` counts the code of all chunks as one number, and has to count each chunk that a closure or a frame reaches, once.
   `ChargeCode` stays.

What stays per load: an entry in `m_Sources` with the name, about 100 bytes [U], and new names in `Script.CompiledNames` [C]. Source numbers are not
used again, because old error objects hold them.

## Proof that it works

- A test that loads, runs and drops chunks, holds them by `WeakReference` and finds them gone after a collection: from source, from a dump,
  with an error that was caught, with a coroutine that ended, and with a debugger that was attached and detached.
- The other direction: a closure, a suspended coroutine, a `gmatch` callback and a `ToDelegate` delegate each keep their chunk.
- Results, `return ...`, `pcall` and errors across two chunks. The random programs put everything into one chunk, so `kinds.py` needs a mode that
  loads its functions one by one. **Without that mode the suites would not see the mistake described above** [U].
- `ChunkGrowth` (last in `2a0cb1cb`) at 1,000 and 10,000 chunks: flat, apart from the 100 bytes.
- `CompileChunks` and `load` of a small script: a `ByteCode` and an array per chunk cost something, but nobody fills one shared array and list twice any
  more. Not measured.

## Decisions for the owner

1. **A script that loads in a loop would no longer reach its memory limit.** `MemoryLimit_CompiledCode` expects "not enough memory" from
   `for i = 1, 1e6 do load('return ' .. i) end`. With freed chunks that loop is garbage, and the test has to hold its functions to keep its meaning.
2. `Script.GetSourceCode(i)` could return null, or a `SourceCode` without text. Suggested: the second, so that error positions keep the
   chunk's name.
3. `Closure.EntryPointByteCodeLocation` is public and would repeat between chunks. `DynValue.ToString()` and the VS Code debugger print it [C].
4. The 2% of `closure_new`: accept it, or let a closure reach its `Script` through the chunk, which removes a field and costs a load where the
   owner is checked. Not tried.

## Recommendation

Do it as one branch when no other work touches the instruction loop, step by step. Step 1 is worth it alone: it makes calls cheaper and frees
nothing yet. Until step 3 is done, the advice for long-lived hosts stays: a new `Script` per chunk or batch.
