# Common operations, one loop each

105 small Lua loops (`ops.lua`): calls, methods, field and array access, arithmetic, closures, varargs,
metamethods, `pcall`, coroutines, strings, `table` functions, and nine game-style programs (`game_*`). They run
in Lua 5.2 as well, so the time per operation can be compared with the reference interpreter. Measured on .NET 8 and on Mono.

Cited by [2026-12-23-values-in-place.md](../../../../docs/research/2026-12-23-values-in-place.md) and
[2026-12-24-vm-instructions.md](../../../../docs/research/2026-12-24-vm-instructions.md).

## Build and run

`WORK` is a scratch folder. `build.sh` builds the interpreter of the checkout it lies in, so build the
commits to compare from two worktrees that both hold this folder.

```sh
export WORK=/tmp/vmloops
src/DevTools/Research/VmLoops/build.sh old        # in the worktree of the old commit
src/DevTools/Research/VmLoops/build.sh new

src/DevTools/Research/VmLoops/ab.sh old new 12 mono                      # all cases, 12 rounds
src/DevTools/Research/VmLoops/ab.sh old new 12 core method_,field_ 5     # some cases, 5 repetitions
src/DevTools/Research/VmLoops/count.sh old mono                          # instructions per operation
src/DevTools/Research/VmLoops/count.sh old core array_
src/DevTools/Research/VmLoops/count.sh old mono str_ 0.1 > /tmp/old.txt  # and new.txt: two builds side by side
python3 src/DevTools/Research/VmLoops/compare.py /tmp/old.txt /tmp/new.txt
python3 src/DevTools/Research/VmLoops/profile.py $WORK/count/old-mono-1234/o.7 $WORK/count/old-mono-1234/map 25 2000
lua5.2 src/DevTools/Research/VmLoops/ops.lua "" 5
```

[tools/arm64/speed.py](../../../../tools/arm64/README.md) builds two commits, runs these loops and the calls of ClrCalls as NativeAOT
code and on Mono, and prints one table.

`count.sh` needs gcc, valgrind and its headers. Two runs of one build agree to 0.5% or better, except where a
garbage collection falls into one of them: repeat a loop that allocates at another scale.
`sim.sh <build> <core|mono>` is `count.sh` with callgrind's cache and branch simulation: an estimate of cycles
per operation for a machine whose timings are too noisy. `LUA_VERSION=5.2` or `5.5` picks the version of Lua on a
build that has both; the default is that of the build.

`ab.sh` on .NET with few repetitions compares compilation tiers when the machine is busy. `TC=0` turns
tiering off.
