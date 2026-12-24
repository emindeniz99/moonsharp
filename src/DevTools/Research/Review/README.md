# Review programs of 2026-12-24

Programs of an independent review of the batches 2026-12-24-b and -c that found something. Each prints what it saw; none asserts.
All of it is fixed since batch 2026-12-24-e, and each has a test in the suites: run now, they print the right behaviour.
Run one with `dotnet run -c Release -p:Prog=<name>` in this folder (`DOTNET_ROLL_FORWARD=LatestMajor` without a .NET 8 runtime).

- `SharedBoxes`: the shared boxes of `true` and `false` reach host code as `object`: identity across scripts, a lock taken by two scripts, a callee that writes into the box.
- `NanArrayIndex`: a NaN, huge or string index of a C# array, read and written.
- `IndexerResults`, `IndexerReadWrite`: `o[f()]` with `f` returning two values, on a userdata with `this[int]` and `this[int, int]`; the second also stores and uses `...`.
- `ReadOnlyIndex`: whether `IUserDataDescriptor.Index` gives a value that `Assign` accepts.
- `ThreadGuard`: two threads call one script at once, then in turn, then a third thread; prints the entry depth (read by reflection, `Inv.cs`).
- `CompileMemory`: one `load` of 9 MB of calls under a memory limit of 64 MB; prints the time and the peak working set.
- `LuauCases <features> <cases.txt> [--mem=N] [--dyn]`: runs each case of a file; `luau-memory.txt` with `127 --mem=8000000`, `luau-continue.txt` with `127`, `luau-dynamic.txt` with `127 --dyn`.
