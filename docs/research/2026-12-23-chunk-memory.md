# The memory of chunks that a Script no longer uses

Date: 2026-12-23. Branch: `fix/hostile-scripts`, based on `next` 8a3cd0a. Research only: nothing here is implemented.

Marks: [C] read in the code, [S] measured, [U] an estimate or an assumption.

| Question | Answer |
|---|---|
| How much does a `Script` keep per chunk? | About 36 times the source text: 50,764 bytes for a module of 1,380 characters and 4 functions [S] |
| What does a host that loads 1,000 such modules a day lose? | 48 MB a day in one `Script`, never freed [S, 1,000 modules measured] |
| Does loading get slower? | No. A full collection gets slower, because it walks all instructions [S] |
| What helps today? | A new `Script` per chunk or per batch: 0.112 ms with the chunk, against 0.091 ms in one `Script`, and all of it can be collected [S] |
| What frees chunks in one `Script`? | An own code array per chunk, held by its closures (option C). A prototype of the loop part takes 2.4% **fewer** instructions, on .NET and on Mono [S] |

## Measured

`src/DevTools/Research/ChunkGrowth` (removed since; the last commit with it is `a67f02f9`): 1,000 different chunks each, loaded and run once in one `Script`, no
reference kept. Heap after a full collection. A part is what the heap loses when reflection takes that part away.

| Chunk | Characters | Instructions | Kept, .NET 8 | Text | Locations | Code | Kept, Mono 6.8 |
|---|---:|---:|---:|---:|---:|---:|---:|
| one assignment | 18 | 14 | 2,343 | 174 | 49 | 2,047 | 2,407 |
| 1 function | 361 | 98 | 14,349 | 1,975 | 768 | 11,542 | 14,780 |
| 4 functions | 1,380 | 350 | 50,764 | 7,075 | 2,784 | 40,608 | 53,170 |
| 4 functions, from a dump | 1,380 | 348 | 43,680 | 335 | 2,592 | 40,465 | 44,325 |
| the same, dump without locations | 1,380 | 348 | 41,136 | 324 | 48 | 40,476 | 41,364 |
| 40 functions | 13,563 | 3,374 | 497,316 | 67,690 | 27,259 | 399,487 | 507,414 |

- Code is 80% of it, about 116 bytes per instruction. An `Instruction` object has six references and four ints, 80
  bytes with its header [C]. It stands in a `List<Instruction>` and again in the array the loop reads, 16 bytes or
  more [C]. The rest is constants, symbols and lists of symbols.
- The text is kept twice, as a string and as an array of lines (`SourceCode`) [C]: 5 bytes per character [S].
- An empty `Script` with the default modules takes 24,064 bytes on .NET, 26,871 on Mono [S]. So a new `Script` per
  module costs less memory than half of what the module itself keeps.
- After 1,000 modules of 4 functions a full collection took 68 ms on .NET, after 1,000 single assignments 10 ms [S,
  one run each on a busy machine]. Loading time showed no growth that is larger than the noise [S].

## Why nothing is freed

All code of a `Script` is one list. A closure and a return address are positions in it, and jumps are absolute
(`ByteCode.Code`, `Closure.EntryPointByteCodeLocation`, `CallStackItem.ReturnAddress`) [C]. Texts are in
`Script.m_Sources`, at the index that each `SourceRef` holds [C].

## Options

| | Frees | Cost in the loop | Code size | Risk |
|---|---|---|---|---|
| A. The host makes a new `Script` | all | none | none | The host moves its state over. State in Lua tables cannot move, because a table belongs to its `Script` |
| B. Do not keep texts and locations | up to 20% | none | small | Errors without lines. The growth stays |
| C. A code array per chunk | all of a chunk when its last closure dies | 2.4% fewer instructions in the prototype | not measured; the change touches 40 uses of the list in 8 files [C] | Medium: dumps, debugger, error locations |
| D. Use the addresses of dead chunks again | the code | none in the loop, a finalizer per chunk | small | High: a loop that runs outside a nested call may hold the old array, and a wrong "dead" runs other code |
| E. `Script.Unload(chunk)` | what the host names | none | small | High: a closure that is still alive runs into removed code. A script can keep one anywhere |

### Option C in detail

1. `ByteCode` is one per chunk, not one per `Script`. Addresses count from 0 in each chunk. `string.dump` and
   `Undump` add the base address today, which becomes 0.
2. `Closure` gets a field `Code`, the chunk (8 bytes per closure). `Closure` instructions copy it from the running
   function.
3. A frame does not need a new field: it holds its `Closure` already. The loop reads `code` again at the places that
   read `basePointer` again after a call and a return, 15 today.
4. The fetch loses its check for a null slot and for an address past the end: a chunk is complete before it runs.
   This is where the 2.4% comes from.
5. The list goes away when the chunk is compiled, which also saves 8 bytes or more per instruction.
6. `m_Sources` holds weak references, and the chunk holds its `SourceCode`. The debugger takes strong references
   while it is attached, as it shows the list of all sources.
7. Then the garbage collector frees a chunk with its last closure and its last frame. Nobody has to call anything.

What a host can see: `Script.GetSourceCode(i)` can return null for a text that is gone, and
`Closure.EntryPointByteCodeLocation` counts from the start of the chunk, so two functions can have the same
value. `tostring(f)` does not use it [C].

### The prototype

[2026-12-23-chunk-code.patch](2026-12-23-chunk-code.patch): steps 2 to 4 in a copy of the interpreter: a closure holds the array, the loop reads it again after calls and
returns, and the fetch has no null check. Addresses stayed absolute, so it frees nothing. It answers only what the
loop pays. Instructions per operation, counted with `VmLoops/count.sh` (82 loops), prototype against this branch
[S]:

| | .NET 8 without tiering | Mono 6.8 |
|---|---:|---:|
| Geometric mean | 0.976 (67 loops, without strings) | 0.976 (82 loops) |
| `while_loop` | 0.933 | 0.937 |
| `field_get` | 0.959 | 0.949 |
| `call_ret3` | 0.970 | 0.980 |
| `pcall_ok` | 0.974 | 0.983 |
| Highest | 0.998 (`tostring_flt`) | 1.039 (`pairs20`) |

Instructions are not time, and IL2CPP was not measured. A load that depends on the frame can cost more than a
count shows [U]. The real change needs `ab` runs on .NET, Mono and IL2CPP.

A newer prototype and the steps, for the loop as it is since 2026-12-24: [2026-12-24-chunk-code-plan.md](2026-12-24-chunk-code-plan.md).

## Recommendation

1. Now: say in the hosting guide that a long-lived host should make a new `Script` per delivered chunk or per
   batch. It costs 0.02 ms and 24 KB more per chunk.
2. C, as a change of its own, when a host needs one `Script` for a long time. It is the only option that frees a chunk
   without a rule the host has to keep, and it makes the loop shorter. It should not run in parallel with other
   work on the instruction loop.
3. Not D and not E: both can run wrong code when they are wrong.
