# The memory limit: how exact and how slow

`sizes` holds ten kinds of values and compares what `Script.MeasureMemory` counts with the growth of the
managed heap, and gives the CPU time of one measurement. `cost` runs two workloads with
`Script.MemoryLimit` set and without, while the script holds 2 to 90% of the limit.

Cited by [2026-12-23-memory-limit.md](../../../../docs/research/2026-12-23-memory-limit.md).

```sh
dll=/tmp/memlimit/dll/MoonSharp.Interpreter.dll
dotnet build -c Release -f netstandard2.0 src/MoonSharp.Interpreter -o /tmp/memlimit/dll
dotnet build -c Release -f net8.0 -p:MoonSharpDll=$dll -o /tmp/memlimit/core src/DevTools/Research/MemoryLimit
dotnet build -c Release -f net472 -p:MoonSharpDll=$dll -o /tmp/memlimit/mono src/DevTools/Research/MemoryLimit
dotnet /tmp/memlimit/core/memlimit.dll sizes
mono /tmp/memlimit/mono/memlimit.exe cost 5      # 5 rounds
```
