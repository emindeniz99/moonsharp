# Common operations, one loop each

111 small Lua loops (`ops.lua`): calls, methods, field and array access, arithmetic, closures, varargs,
metamethods, `pcall`, coroutines, strings, `table` functions, and nine game-style programs (`game_*`). They run
in Lua 5.2 as well, so the time per operation can be compared with the reference interpreter. Measured on .NET 8, on Mono
and as a NativeAOT program. `numeric.lua` holds the seven numeric loops of the register VM notes; `OPS=<file>` runs it instead.
`library.lua` holds one call of a library function per case, `text.lua` a text function as a game calls it, `errors.lua` one kind of caught error. `vectors.lua` holds `game_vectors` alone, for the share of the garbage collector. `strings.lua` holds `game_parse` and seven more programs
that work on text as games do (CSV, a dialogue file, a HUD, joined texts, JSON, `find` and `sub`, characters); `lua strings.lua check` prints
their results, which every engine must give.

Cited by [2026-12-23-values-in-place.md](../../../../docs/research/2026-12-23-values-in-place.md),
[2026-12-24-vm-instructions.md](../../../../docs/research/2026-12-24-vm-instructions.md),
[2026-12-24-collection-length.md](../../../../docs/research/2026-12-24-collection-length.md),
[2026-12-24-string-scan.md](../../../../docs/research/2026-12-24-string-scan.md) and
[2026-12-24-register-vm-2.md](../../../../docs/research/2026-12-24-register-vm-2.md).

## Build and run

`WORK` is a scratch folder. `build.sh` builds the interpreter of the checkout it lies in, so build the
commits to compare from two worktrees that both hold this folder.

```sh
export WORK=/tmp/vmloops
src/DevTools/Research/VmLoops/build.sh old        # in the worktree of the old commit
AOT=1 src/DevTools/Research/VmLoops/build.sh new  # also the NativeAOT program (needs clang)

src/DevTools/Research/VmLoops/ab.sh old new 12 mono                      # all cases, 12 rounds
src/DevTools/Research/VmLoops/ab.sh old new 12 core method_,field_ 5     # some cases, 5 repetitions
src/DevTools/Research/VmLoops/aba.sh old new,other 12 mono game_         # several builds, and the old one twice
src/DevTools/Research/VmLoops/count.sh old mono                          # instructions per operation
src/DevTools/Research/VmLoops/count.sh old core array_
src/DevTools/Research/VmLoops/count.sh old mono str_ 0.1 > /tmp/old.txt  # and new.txt: two builds side by side
python3 src/DevTools/Research/VmLoops/compare.py /tmp/old.txt /tmp/new.txt
python3 src/DevTools/Research/VmLoops/profile.py $WORK/count/old-mono-1234/o.7 $WORK/count/old-mono-1234/map 25 2000
lua5.2 src/DevTools/Research/VmLoops/ops.lua "" 5
```

`chars.py` counts the calls of `string`'s indexer per operation, by the method that makes them. IL2CPP code calls a method for
each character it reads from a string, with a null check and a range check; the JITs read memory, so their counts do not show it.
Mono without intrinsics and without inlining makes the same calls, and callgrind counts them. With a part of a method's name as the
last argument it counts the calls of that method instead.

```sh
f=$(MONO_ENV_OPTIONS="-O=-intrins,-inline" LUA_VERSION=5.5 src/DevTools/Research/VmLoops/count.sh new mono game_parse | awk '{print $3}')
python3 src/DevTools/Research/VmLoops/chars.py $f $(dirname $f)/map 12                    # who reads characters
python3 src/DevTools/Research/VmLoops/chars.py $f $(dirname $f)/map 12 Table:HashString   # who has a string hashed
```

`dotnet $WORK/new/core/ops.dll profiler src/DevTools/Research/VmLoops/ops.lua game_` (or `mono $WORK/new/mono/ops.exe ...`) says what a
`ScriptProfiler` costs that is on ([docs/profiling.md](../../../../docs/profiling.md)).

`arm64.py` counts what a method such as `Processor_RegisterLoop` does per iteration of a small loop (`arm64.lua`) as IL2CPP code for ARM64:
instructions, and which variables the compiler keeps on the stack. It needs qemu, no ARM64 machine, and says nothing about time.
`arm64_games.py` counts the nine games in the same way, in the loop and the small methods it calls, and compares programs.

`barriers.sh` counts the write barriers that Unity's incremental collector brings into IL2CPP code, per operation of the calls and
the games, and fails when one has more than `barriers.txt` says. It needs Unity's editor files ([UnityLocal](../UnityLocal/README.md)) and
no licence; the first build takes about 5 minutes with four compilers. A barrier inside libil2cpp, such as those of `Array.Copy`, is not counted.
Do not set `INCREMENTAL` for it: the counters take the place of the barriers, and the incremental collector then frees objects in use.

```sh
JOBS=4 src/DevTools/Research/VmLoops/barriers.sh UNITY_DATA_DIR OUT                  # the check
TOP=10 src/DevTools/Research/VmLoops/barriers.sh UNITY_DATA_DIR OUT pairs,meta_      # other loops, and where their barriers are
```

`barrier-cost.c` measures what one costs on a processor: `cc -O2 -o cost barrier-cost.c && ./cost`.

`next_address.py PROGRAM` reads the ARM64 assembly of the instruction loops, from IL2CPP or NativeAOT, and fails when a conditional
select computes the address of the next instruction of the script; clang does that on ARM64 only, and the processor cannot predict it.
Run it after every change of either loop, on an ARM64 program of [UnityLocal](../UnityLocal/README.md). The stack engine has five such places,
known and left alone: phones run register code, which must print 0.

`instruction-map.py arm64|x64 BUILD` prints for each register instruction how often the nine games run it, its machine instructions and
its share of all of them, from an IL2CPP program of UnityLocal under qemu; no processor of that kind is needed. About three minutes.
[Results](../../../../docs/research/2026-12-24-instruction-map.md).

[tools/arm64/speed.py](../../../../tools/arm64/README.md) builds two commits, runs these loops and the calls of ClrCalls as NativeAOT
code and on Mono, and prints one table.

`count.sh` needs gcc, valgrind and its headers. Two runs of one build agree to 0.5% or better, except where a
garbage collection falls into one of them: repeat a loop that allocates at another scale. Every
case has a fixed cost of about 1.5 million instructions on Mono and 10 million on .NET, so do not make the scale small.
garbage collection falls into one of them: repeat a loop that allocates at another scale.
`sim.sh <build> <core|mono>` is `count.sh` with callgrind's cache and branch simulation: an estimate of cycles
per operation for a machine whose timings are too noisy. `LUA_VERSION=5.5` runs the cases as a Lua 5.5 script on a
build that has the mode.

`ab.sh` on .NET with few repetitions compares compilation tiers when the machine is busy. `TC=0` turns
tiering off.
