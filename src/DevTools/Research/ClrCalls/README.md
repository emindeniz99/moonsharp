# What a call between a script and C# costs

85 small loops (`calls.lua`) over the kinds of call between Lua and C#: static and instance methods with 0 to 4
arguments, numbers, strings, structs, enums and userdata, overloads, constructors, properties, fields,
operators, indexers, delegates, events, and C# that calls Lua functions. `Types.cs` holds the C# side.

Each loop runs with the members bound in one of four ways: `LazyOptimized` (the default), `Preoptimized`,
`Reflection` (what IL2CPP gets) and `Generated` (the source generator).

Cited by [2026-12-24-clr-calls.md](../../../../docs/research/2026-12-24-clr-calls.md).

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

`count.sh` needs gcc, valgrind and its headers. It counts .NET without tiered compilation, so without PGO:
compare two builds with it, not .NET with Mono. The number of operations is in the times and counts of a case,
the loop around them is too (`empty_loop`).
