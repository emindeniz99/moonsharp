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

The collections are .NET's without the concurrent mode and Mono's SGen. Boehm's collector, which Unity has, is under
"[As IL2CPP code](#as-il2cpp-code)".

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
structs changed that by 0.6 points at most and was not kept. ARM64 can fold the shift and the addition into one instruction; on real ARM64 the loops still lose ([below](#on-arm64)).

Calls take less, because a frame no longer stores the location of its call and the names of its locals: `call_0` 0.96 on
.NET 8.

**The time on .NET and Mono could not be measured.** On this machine a second process of the same build took 0.68 to 1.41 of the time of the first,
row by row. The study before measured 0.96 on Mono and 0.99 as NativeAOT code for the same change on `a14a943`.

The DLL grows from 583,168 to 586,752 bytes, a NativeAOT program with the interpreter from 5,061,680 to 5,086,960.

**The number of instructions a host counts** can differ by a few: a field access has one inline cache where it had two, for its fused and
its plain form, so an access with different kinds of objects misses at other moments, and a miss counts one instruction more. A review found it
in 18 of 5,000 random programs.

## On ARM64

Time, `e7e4e67e` against `55e1762d` (batch h), on machines of GitHub: a server with Neoverse N2 and an Apple M1. Each is one run of
[speed.py](../../tools/arm64/README.md): 4 random orders of the functions per side, best of 10 processes. A/A is the base against itself in
other orders. NativeAOT is .NET 10. Full tables: [Linux](../../tools/arm64/results/2026-12-24-struct-code-linux.md),
[Mac](../../tools/arm64/results/2026-12-24-struct-code-mac.md).

| New / old (A/A) | Neoverse N2 | Apple M1 |
|---|---:|---:|
| Nine games, Mono | 0.953 (1.001) | 0.922 (1.019) |
| 96 small loops, Mono | 0.965 (1.003) | 0.954 (0.981) |
| Nine games, NativeAOT | 1.012 (1.007) | 1.025 (0.993) |
| 96 small loops, NativeAOT | 1.008 (1.001) | 1.029 (0.995) |
| 95% of the rows have an A/A within, Mono / NativeAOT | 1.8% / 1.5% | 6.8% / 3.0% |

- **Mono gains**, 5 to 8% in the games. Calls and varargs gain most: `vararg_unused` 0.85 and 0.68, `call_0` 0.86 and 0.93.
- **NativeAOT code loses a little**: at most 3% in a game on the N2 (`game_inventory` 1.034) and 7% on the M1 (`game_path` 1.066).
- **ARM64 does not hide the cost of the loops that lose on x64.** On the M1 the shortest loops lose most: `while_loop` 1.24, `div_mod` 1.20,
  `add_mul_local` 1.18, `compare_if` 1.15; on the N2 `compare_if` 1.08, `dyn_key_get` 1.08, `grid2d_read` 1.06, and `while_loop` 1.01.

The NativeAOT programs of the Mac are .NET 10, which loses doubles after a caught exception there
([why](2026-12-24-nativeaot-arm64-doubles.md)). So the rows that catch an error (`pcall_error`, `pcall_err`) are not to be relied on.

IL2CPP, what a phone runs, was not measured on ARM64. For x64 it is in the next section.

## As IL2CPP code

`b7ae3dbf` against its base `80ca9662`, with the compiler, linker, il2cpp and libil2cpp of Unity 6000.0.85f1, stripping Minimal,
a Release build for Linux x64 without the engine. Each build was linked in two or three orders of its functions
([why](../../src/DevTools/Research/UnityLocal/README.md#comparing-two-builds)), and all ran in turn on one core that only ran
measurements.

- **In a program with a large heap the nine games are equal: 0.989.** The one that loses most takes 1.02.
- **In a small program three games lose 10 to 13%**, because the collector runs more often. The nine together take 1.013.
- **A full collection with 200 loaded copies of `ops.lua` takes 24 to 33 ms instead of 115 to 117**, with 148 to 177 MB live
  instead of 292.

### Games

Ratios of the time, new to old. "Small heap": nothing but the benchmark in the program, best of 22 runs in each of two orders.
"Collections": how many fell into one run of that game. "No collector": the same program with `GC_DONT_GC=1`, best of 8.
"Large heap": 1,000,000 objects of 48 bytes live beside the script, each game alone in its process with 12 times the work, the mean
of 8 runs in each of two orders, collections included.

| | Small heap | Collections | No collector | Large heap |
|---|---:|---:|---:|---:|
| `game_entities` | 1.03 | 1 to 3 | 1.04 | 1.02 |
| `game_vectors` | 1.13 | 18 to 50 | 1.00 | 1.01 |
| `game_particles` | 0.96 | 0 to 1 | | 1.01 |
| `game_path` | 1.13 | 8 to 21 | 0.99 | 0.98 |
| `game_events` | 0.95 | 0 to 0 | | 0.98 |
| `game_inventory` | 1.10 | 14 to 37 | 1.00 | 0.98 |
| `game_results` | 0.99 | 0 to 0 | | 0.97 |
| `game_behaviour` | 1.00 | 0 to 0 | | 0.97 |
| `game_parse` | 0.86 | 6 to 15 | | 0.99 |
| Geometric mean | 1.013 | | | 0.989 |

**Why the small program loses.** In `game_path` a collection starts after 1.7 MB of garbage in the old build and after 0.66 MB in
the new one, whose heap is smaller (3 MB instead of 4.5). With the large heap both start one after 59 MB. The other loops that
allocate show the same: `pcall_error` 1.50, `pcall_err` 1.30, `tconcat_num` 1.28 and `array_append` 1.25 in the small program,
0.99 to 1.01 without the collector. The 96 loops together take 1.010.

A game with little on its managed heap can see the loss of the small program.

With the large heap `game_vectors` took 1.12 in one series, after four other cases in the same process. Alone it does not, and
the number of collections and their length were the same. What the earlier cases leave behind was not found.

### Loading and size

| `ops.lua`, 20 KB, best of 360 in each order | Old | New, `4bfddf8b` |
|---|---:|---:|
| `load` of the source | 2.90 to 3.02 ms | 2.31 to 2.41 ms |
| of its bytecode | 0.85 to 0.91 ms | 0.91 to 0.95 ms |

The new build here also has batch g, whose lexer is faster. `b7ae3dbf`, without it, was equal for the source (3.08 to 3.12 ms, the
old build 3.09 to 3.37 in the same series) and slower for the bytecode (1.00 to 1.03 ms, the old build 0.91 to 0.95).

The program grows from 12,025 to 12,081 KB, stripped, and `global-metadata.dat` from 2,190 to 2,193 KB. After `gzip -9` that is
10 KB more together.

### The bounds check of the fetch

The fetch of an instruction has a null check and a bounds check of the array, as before. The null check of the instruction
object is gone, there and at every field that is read: the loop has 102 null checks where the one before had 182 [C]. A build
without the bounds check (Unity's `Il2CppSetOption` on one method; the patch is in commit `b7ae3dbf`, and was deleted
after this measurement) gains nothing: the games take 1.044 of the time of the base and the loops 1.041. So the check stays. Without it a wrong
address, from a damaged dump for example, would read memory outside the array.

**Not measured:** IL2CPP on ARM64, a phone, the engine, Unity's incremental collector, Unity 2021.3, stripping above Minimal.

### Repeating it

`UnityLocal/unity-il2cpp.sh` builds [VmLoops/Program.cs](../../src/DevTools/Research/VmLoops/Program.cs) as its `main.cs`. Then, in
`OUT/build`:

```sh
./app time ops.lua "" 3 0.5                           # all loops and games
BALLAST=1000000 ./app time ops.lua game_vectors 1 12  # the large heap
GC_PRINT_STATS=1 ./app time ops.lua game_path 1 1     # what the collector does
./app collect ops.lua 200
./app load ops.lua 60
```

## Checked

- Unit suite, merged with the batch: .NET 8 2118 of 2118, NativeAOT 2113 of 2113, Mono 1947 of 2009 and the embedded runner 2043 of 2044,
  the rest skipped, none failed. Java: 1046 and 4 tests.
- Corpus: 331 of 331 from source, from bytecode, under a decimal comma, and through the three Java transports.
- 36,000 runs of 18,000 random programs (`pair.sh`, seeds 1 to 9), and 16,000 more on the merged code (seeds 21 to 24), give the output of the base, from source and from bytecode.
- 1,648 dumps of the Lua files of this repository and its test output, with and without positions, are the same byte for byte.

Not run: the test suite as IL2CPP code of this branch, Unity, ARM, Windows, macOS, a browser.

## Repeating it

```sh
export WORK=/tmp/vmloops V=src/DevTools/Research/VmLoops
$V/build.sh new                                    # and "base" in a checkout of the base
$V/count.sh base mono; $V/count.sh new mono        # or core
src/DevTools/Research/Lua52/programs/pair.sh <old msrun.dll> <new msrun.dll> 1 9
```

The programs for memory, collections and NativeAOT are `RegisterVm/load` and `VmLoops/aot` on branch `spike/register-vm-2`.
Intel Xeon, 4 cores, Linux x64, .NET 8 runtime, Mono 6.8, valgrind.
