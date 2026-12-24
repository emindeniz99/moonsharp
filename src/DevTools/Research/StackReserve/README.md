# StackReserve

How much of a thread's stack an endless recursion leaves untouched when the guard (`Processor.HasStackLeft`) has ended it, on .NET 8
and .NET 10. Cited by [2026-12-24-stack-net10.md](../../../../docs/research/2026-12-24-stack-net10.md). Linux only, and it needs both runtimes.
The recursions are those of the unit suite (`EndlessRecursions.cs`); the leaves are things done for the first time near the end.

```sh
dotnet build -c Release src/DevTools/Research/StackReserve
b=src/DevTools/Research/StackReserve/bin/Release
python3 src/DevTools/Research/StackReserve/sweep.py --sizes 256,1024 8="dotnet $b/net8.0/StackReserve.dll" 10="dotnet $b/net10.0/StackReserve.dll"
python3 src/DevTools/Research/StackReserve/sweep.py --kind leaf --sizes 256,1024 8="dotnet $b/net8.0/StackReserve.dll" 10="dotnet $b/net10.0/StackReserve.dll"
```

`DIED` is a process that ended. `--mode Reflection` or `Preoptimized` binds the C# types in another way, `LUA_ERROR_LOCATIONS=1` in the
environment turns on `UseLuaErrorLocations`, and `--sizes 16384` shows what all 200 levels take. The first 8 KB of the stack are not looked at.
For ARM64 give a command that starts the ARM64 `dotnet` under `qemu-aarch64`.
