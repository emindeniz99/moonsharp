# Library calls against the limits

One line of `cases.txt` is a call of the standard library that a hostile script makes long or large. `Program.cs` runs each under a memory limit of
16 MB, once and in a loop, as Lua 5.5 and 5.2, as register code and as stack code. It fails when the interrupt handler, and so a time limit, waits
longer than 0.5 s for its turn, when one call allocates more than 200 MB (or what its line says), when a call does not end, and when an exception of
.NET reaches the host. A run that fails is tried twice, because other processes take time too. About 45 s on 4 cores.

```sh
dotnet run -c Release --project src/DevTools/Research/LibraryLimits                       # both engines
REGISTER_VM=1 dotnet run -c Release --project src/DevTools/Research/LibraryLimits         # register code alone; 0 for stack code
dotnet run -c Release --project src/DevTools/Research/LibraryLimits -- searchpath         # some cases, with their numbers
dotnet run -c Release --project src/DevTools/Research/LibraryLimits -p:Repository=/path/to/another/checkout/
```

The last one tests a branch that does not have this folder. A new fast path in the library needs a line here that goes through it.
`LibraryLimitTests` has the same faults as unit tests that count and do not measure; `src/TestRunners/LibraryLoops` reads the source for new ones.

2026-12-24, .NET 10, 4 cores of a shared Xeon at 2.1 GHz: 110 runs for each engine, longest wait 134 ms. Before the repairs a pattern with a long set did not end in
20 s, `require` with a long path list allocated 3.5 GB, and `math.fmod(1, s)` in a loop waited 8.5 s.
