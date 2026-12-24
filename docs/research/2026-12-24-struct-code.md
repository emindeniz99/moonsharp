# Code as structs

Date: 2026-12-24. Branch: `perf/struct-code`, compared with its base `59fcf6d3`. It ports the patch of the
register VM study (branch `spike/register-vm-2`), whose measurements were made on `a14a943`, to the instruction loop of
today. Every statement was measured here unless it is marked [U].

## What changed

An instruction is a struct of 32 bytes without a reference (`CodeInstruction`). What it refers to (constants, field
accesses with their inline caches, names, symbols, source positions) is in arrays of the `ByteCode`. The compiler writes the
structs; `Instruction` objects are left for dumps and for the text of the code. A garbage collector has no object per
instruction to visit.

Four things differ from the patch:

- The compiler appends to the code itself. The patch built each chunk in arrays of its own, which doubled, and copied them.
  Those cost `load` 3 to 11% more instructions than the base. Now it takes 0.73 to 1.04 of them, by where a collection or a
  growing array falls.
- The loop forms the reference to an instruction after its checkpoint. Before, the JIT stored and reloaded it for every
  instruction, because it was live across the calls of the checkpoint. The nine game programs as NativeAOT code went from
  1.016 to 1.005 of the instructions of the base.
- A dump gives the number of its instructions, so the array grows once, and no object is made per instruction. With what the
  first point does this is the "one array of instructions instead of two" of [2026-12-24-game-start.md](2026-12-24-game-start.md).
- A load that fails removes its entries from every array, not only from the code.

## Memory

`ops.lua` of [VmLoops](../../src/DevTools/Research/VmLoops/README.md), 172 functions:

| | Before | After |
|---|---:|---:|
| Memory per loaded copy, .NET 8 | 982 KB | 513 KB |
| The same, Mono 6.8 | 1,055 KB | 533 KB |
| Full collection with 200 copies loaded, .NET 8 | 120 to 186 ms | 27 ms |
| The same, Mono | 124 to 128 ms | 20 to 25 ms |
| Allocated while 1 MB of bytecode loads, .NET 8 | 21.3 MB | 12.6 MB |
| The time of that, optimised code | 24 to 26 ms | 22 to 24 ms |
| `load`, best of 400, .NET 8 | 1.7 to 2.6 ms | 2.3 to 2.4 ms |
| The same, Mono | 3.2 ms | 3.2 ms |

The collections are .NET's without the concurrent mode and Mono's SGen. Unity's Boehm collector was not measured. It
need not look into an array of structs without references [U].

`Script.MemoryLimit` counts the arrays by their size: 36 bytes per instruction, 88 per field access with its cache, 24
per constant, 56 per symbol, 64 per source position. For 12 kinds of source the count was 0.80 to 1.42 times the memory
held after the load: the arrays have room to grow, up to half of their size, which is not counted, and a field access counts a
cache that it gets when it runs. The old 116 bytes per instruction were 0.70 to 0.99 of it. `ops.lua` counts 490 KB instead of 806 KB, besides its text.

## Speed

x86-64 instructions counted by callgrind, new / old. .NET 8 ran without tiered compilation:

| | NativeAOT | Mono | .NET 8 |
|---|---:|---:|---:|
| 96 small loops, geometric mean | 1.004 | 1.001 | 0.994 |
| 9 game programs, geometric mean | 1.005 | 1.003 | 0.998 |
| The game program that lost most (`game_entities`) | 1.018 | 1.024 | 1.030 |

Loops that take more than 3% more instructions:

- NativeAOT: `while_loop` 1.047, `str_eq` 1.038, `grid2d_read` 1.033, `nested_field` 1.032, `global_rw` 1.031,
  `compare_if` 1.031
- Mono: `str_eq` 1.058, `nested_field` 1.045, `grid2d_read` 1.044, `while_loop` 1.041, `field_get` 1.040,
  `field_add` 1.040, `global_rw` 1.037, `pcall_error` 1.036, `field_set` 1.034, `div_mod` 1.033, `type_check` 1.032,
  `array_read` 1.031
- .NET 8: `field_set` 1.052, `field_add` 1.049, `str_eq` 1.041, `field_get` 1.039, `global_rw` 1.031

**A load**, of the 239 KB of scripts of [the parser study](2026-12-24-parser.md) into one Script, per KB of source and against batch g,
which has the faster lexer: 1,008 to 719 thousand instructions on .NET 8, 706 to 709 on Mono; 64.3 to 67.7 KB allocated, because
the array that holds all the code grows by halves and leaves the old one behind. A single chunk allocates less than before, 2,320 bytes
for a statement instead of 2,816: the compiler reserves 1.125 instructions per token before it emits (45 scripts have
0.86 to 1.5, eight in ten 0.92 to 1.22), and gives back an array that is less than half full.

**Loading bytecode.** `ops.lua` as a dump of 51 KB in a NativeAOT program took 11% more instructions than on batch g and 8 to 15% more time:
each instruction went through a carrier of 72 bytes that was copied twice, and got a position that the next step replaced. The
reader fills one carrier in place now: 1.036 of the instructions in a new Script, 1.014 in one that holds code already, and
0.77 to 0.81 ms at best against 0.76. The first load into a Script takes less than on batch g, 0.82 to 0.89 against 0.84 to 0.97 ms.

Two causes for the loops. An instruction is found by a shift and an addition where a pointer was loaded, two instructions each time.
A field access goes through two arrays to its cache, about three. Keys and caches in two arrays instead of one of
structs changed that by 0.6 points at most and was not kept. ARM64 can fold the shift and the addition into one instruction [U].

Calls take less, because a frame no longer stores the location of its call and the names of its locals: `call_0` 0.96 on
.NET 8.

**As IL2CPP code** (Unity 6000.0's il2cpp, C++ read, nothing timed): the fetch of an instruction had a null check and a bounds
check of the array before, and has the same two now. The null check of the instruction object is gone, there and at every field
that is read: the loop has 102 null checks where the one before had 182 [C]. A fetch without the bounds check is in
[2026-12-24-struct-code-no-bounds-check.patch](2026-12-24-struct-code-no-bounds-check.patch), with Unity's `Il2CppSetOption` on one
method; il2cpp writes `GetAddressAtUnchecked` for it [C]. It is for measuring only: with a wrong address, from a damaged dump for
example, the loop would read memory outside the array, against the rule that a bug surfaces as an exception.

**Time could not be measured.** On this machine a second process of the same build took 0.68 to 1.41 of the time of the first,
row by row. The study before measured 0.96 on Mono and 0.99 as NativeAOT code for the same change on `a14a943`.

The DLL grows from 583,168 to 586,752 bytes, a NativeAOT program with the interpreter from 5,061,680 to 5,086,960.

## Checked

- Unit suite, merged with the batch: .NET 8 2118 of 2118, NativeAOT 2113 of 2113, Mono 1947 of 2009 and the embedded runner 2043 of 2044,
  the rest skipped, none failed. Java: 1046 and 4 tests.
- Corpus: 331 of 331 from source, from bytecode, under a decimal comma, and through the three Java transports.
- 36,000 runs of 18,000 random programs (`pair.sh`, seeds 1 to 9), and 16,000 more on the merged code (seeds 21 to 24), give the output of the base, from source and from bytecode.
- 1,648 dumps of the Lua files of this repository and its test output, with and without positions, are the same byte for byte.

Not run: Unity, IL2CPP, ARM, Windows, macOS, a browser.

## Repeating it

```sh
export WORK=/tmp/vmloops V=src/DevTools/Research/VmLoops
$V/build.sh new                                    # and "base" in a checkout of the base
$V/count.sh base mono; $V/count.sh new mono        # or core
src/DevTools/Research/Lua52/programs/pair.sh <old msrun.dll> <new msrun.dll> 1 9
```

The programs for memory, collections and NativeAOT are `RegisterVm/load` and `VmLoops/aot` on branch `spike/register-vm-2`.
Intel Xeon, 4 cores, Linux x64, .NET 8 runtime, Mono 6.8, valgrind.
