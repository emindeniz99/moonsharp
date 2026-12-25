# The garbage of a frame

A small game written twice, `normal.lua` as tutorials do it and `careful.lua` as we would recommend, and the C# around it.

Cited by [2026-12-24-frame-garbage.md](../../../../docs/research/2026-12-24-frame-garbage.md) and
[frame-garbage.md](../../../../docs/frame-garbage.md).

```sh
d=$PWD/src/DevTools/Research/FrameGarbage
dotnet build -c Release $d -o /tmp/framegarbage
dotnet /tmp/framegarbage/framegarbage.dll $d normal bytes           # or careful: bytes in a frame, by part
dotnet /tmp/framegarbage/framegarbage.dll $d normal types coroutines  # by type, .NET only; without a part: all
dotnet /tmp/framegarbage/framegarbage.dll $d normal idioms          # one line of a script at a time, idioms.lua
dotnet /tmp/framegarbage/framegarbage.dll $d normal times 10000     # and a .lua file to load as well, for a larger heap
```

`routines` as the script is the scheduler of the Unity sample ([frames.md](../../../../docs/frames.md),
`src/Unity/Samples/Routines/routines.lua`, which the program loads first) with the work of the part `coroutines`, and a part
`conditions` that only it has: ten functions in `wait_until`. On .NET 10, linux-x64: `coroutines` 61.3 bytes in a frame with
`normal`, 58.1 with `careful`, 0.0 with `routines`; `conditions` 0.0.

`times` prints the script, the collector, the heap, the usual frame, the frame that 1 in 1,000 passes and the longest in
microseconds, the frames that took 1 ms longer than usual, the collections and the KB of heap.

As IL2CPP code, with `U` as in [UnityLocal](../UnityLocal/README.md). `INCREMENTAL=3` builds with Unity's default collector and
needs a folder of its own. The larger heap was `game.lua` of [GameStart](../GameStart/README.md), and in the
table of the page a file of 1,500 small functions.

```sh
tools/upm/stage-local-package.sh
JOBS=4 src/DevTools/Research/UnityLocal/unity-il2cpp.sh "$U" /tmp/fg $d/Program.cs $d normal bytes
INCREMENTAL=3 JOBS=4 src/DevTools/Research/UnityLocal/unity-il2cpp.sh "$U" /tmp/fg-inc $d/Program.cs $d normal times
```
