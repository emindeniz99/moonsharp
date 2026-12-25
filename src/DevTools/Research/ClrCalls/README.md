# What a call between a script and C# costs

100 small loops over the kinds of call between Lua and C#. 85 are in `calls.lua`: static and instance methods with 0 to 4
arguments, numbers, strings, structs, enums and userdata, overloads, constructors, properties, fields,
operators, indexers, delegates, events, and C# that calls Lua functions. `Types.cs` holds the C# side. The 15 `host_`
loops are in `Program.cs`: C# calls a Lua function with no script running, as a game's `Update`, `OnHit` and `OnClick` do.

Each loop runs with the members bound in one of four ways: `LazyOptimized` (the default), `Preoptimized`,
`Reflection` (what IL2CPP gets) and `Generated` (the source generator).

Cited by [2026-12-24-clr-calls.md](../../../../docs/research/2026-12-24-clr-calls.md) and
[2026-12-24-host-calls.md](../../../../docs/research/2026-12-24-host-calls.md).

## Build and run

`WORK` is a scratch folder. `build.sh` builds the interpreter and the generator of the checkout it lies in, so
build the commits to compare from two worktrees that both hold this folder.

```sh
export WORK=/tmp/clrcalls
src/DevTools/Research/ClrCalls/build.sh old
src/DevTools/Research/ClrCalls/count.sh old core LazyOptimized              # instructions per operation
src/DevTools/Research/ClrCalls/count.sh old mono Generated prop_,index_     # some cases
python3 src/DevTools/Research/VmLoops/profile.py $WORK/count/old-core-LazyOptimized-1234/o.7 \
  $WORK/count/old-core-LazyOptimized-1234/map 25 1000

cd src/DevTools/Research/ClrCalls
dotnet $WORK/old/core/calls.dll time calls.lua LazyOptimized "" 5 1         # name, nanoseconds, bytes per operation
mono $WORK/old/mono/calls.exe time calls.lua Reflection prop_ 5 1           # the bytes are 0 on Mono
```

On Unity's IL2CPP, with [UnityLocal](../UnityLocal/README.md). It takes a program of one file:

```sh
cd src/DevTools/Research/ClrCalls
{ grep -h ^using Types.cs Program.cs | sort -u; grep -h "^\[assembly" Types.cs; grep -hv "^using\|^\[assembly" Types.cs Program.cs; } > $WORK/main.cs
../UnityLocal/unity-il2cpp.sh DATA $WORK/il $WORK/main.cs time $PWD/calls.lua Generated "" 5 1
```

[tools/arm64/speed.py](../../../../tools/arm64/README.md) compares the time of two commits in one command, as NativeAOT code and on Mono.

`count.sh` needs gcc, valgrind and its headers. Use it for Mono. Under valgrind the JIT of .NET 8.0.33 starts the
optimized code of a method, fails at a call instruction and falls back to `MinOpts`: 565 of 997 methods here
(`DOTNET_JitStdOutFile=<file> DOTNET_JitDisasmSummary=1` lists them). An `Action()` counted 3,509 instructions that way and
has 964. The number of operations is in the times and counts of a case,
the loop around them is too (`empty_loop`).

## Exact counts, and where they go

`steps.sh` counts the machine code that really runs, on .NET with its tiers, on Mono and as IL2CPP code. A child process
steps through the loop with `ptrace` and writes down every address; `steps.py` turns that into a tree of calls. It takes
about 30 us per instruction, so it runs 100 operations of a case. Neither a busy machine nor the layout of the code
changes the counts. Layout alone moves the times of IL2CPP code by up to 16%.

```sh
src/DevTools/Research/ClrCalls/steps.sh old core Reflection host_             # name and instructions
python3 src/DevTools/Research/ClrCalls/steps.py $WORK/steps/old-core-1234 host_action1 20   # parts of 20 and more
```

For IL2CPP build `main.cs` as above and copy its `build` folder to `$WORK/<name>/il2cpp`:

```sh
src/DevTools/Research/ClrCalls/steps.sh old il2cpp Generated host_
```
