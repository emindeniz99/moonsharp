# Research harnesses

Which tool answers which question, with a command for each: [../README.md](../README.md).

The programs and scripts behind the measurements in [docs/research](../../../docs/research/README.md), kept
so that a later session can reproduce or extend a published number from the repository alone. Each folder
has a README with what it measures, the note that cites it, its inputs and the exact commands.

The programs stay on `net8.0`, because most published numbers come from .NET 8, while the rest of the repository moved to
.NET 10 on 2026-12-24. `mise install` does not bring that runtime: install .NET 8 beside the SDK to compare with a published number,
or set `DOTNET_ROLL_FORWARD=Major` to run them on .NET 10.

Scripts run as Lua 5.5 since that became the default on 2026-12-24. A program that names no version measures Lua 5.5 now, where the
notes from before that change have numbers of Lua 5.2.

| Folder | Measures | Cited by |
|---|---|---|
| [LuaCSharp](LuaCSharp/README.md) | MoonSharp against Lua-CSharp on the fork's workloads, Lua-CSharp versions against each other, Lua-CSharp's own BenchmarkDotNet suites | lua-csharp-measured.md, lua-csharp-own-bench.md, wattlescript-measured.md, PLAN.md |
| [UpgradeFrom2](UpgradeFrom2/README.md) | A host and the tutorials of 2016 on MoonSharp 2.0.0 from NuGet, then on this library: what differs | [docs/upgrading.md](../../../docs/upgrading.md) |
| [PageNumbers](PageNumbers/README.md) | One command that measures the speeds of the pages again, with WhichOne, Rivals, GameStart and FrameGarbage: MoonSharp, xLua-NG and Lua-CSharp | choosing.md, frame-garbage.md, game-start.md, unity-setup.md |
| [Rivals](Rivals/README.md) | MoonSharp with both engines, Lua-CSharp, Lunil and NovaSharp in one program, as IL2CPP code and on .NET | its README |
| [CompileBisect](CompileBisect/README.md) | `Script.LoadString` time and GCs per build; the bisect to `a700bca` | lua-csharp-own-bench.md |
| [OneEngine](OneEngine/README.md) | Nothing: the lines that go with the stack engine, and a script that takes them out when the owner says so | 2026-12-25-one-engine.md |
| [OtherEngines](OtherEngines/README.md) | MoonSharp fork and upstream builds against WattleScript and its history | wattlescript-measured.md, other-managed.md |
| [RegisterVm](RegisterVm/README.md) | The register VM spike on .NET, NativeAOT and Unity's Mono; instruction counts and coverage | register-vm-spike.md |
| [BindingSize](BindingSize/README.md) | Bytes of program for each bound type and kind of member | 2026-12-25-binding-size.md |
| [PartSize](PartSize/README.md) | What a part of the library adds to an IL2CPP program: `json`, LINQ, the debugger's hooks and 17 others | 2026-12-25-binding-size.md |
| [UnityLocal](UnityLocal/README.md) | The Unity test bed compiled with Unity's own compiler; workloads on Unity's Mono | register-vm-spike.md |
| [Profile](Profile/README.md) | CPU samples and allocation sites per workload; the prototype A/B | moonsharp-profile.md, PLAN.md |
| [TableOrder](TableOrder/README.md) | Table iteration order: probes, fuzzers, variant builds and A/B runs | table-order.md, PLAN.md |
| [Lua52](Lua52/README.md) | Lua 5.2 conformance: the runner, the library fuzzer, format and `bit32` diffs | lua52-conformance.md |
| [UnityEnhancedPoc](UnityEnhancedPoc/README.md) | Experiment A of the moonsharp-unityenhanced review and its probes | unityenhanced.md |
| [Browser](Browser/README.md) | Lua speed per browser build and cross-build loading | docs/hosting.md |
| [VmLoops](VmLoops/README.md) | 82 small loops of common operations against Lua 5.2 and between two builds, in time and in instructions, on .NET 8 and Mono | 2026-12-23-values-in-place.md |
| [KnownNumbers](KnownNumbers/README.md) | How many number instructions have operands that one function proves to be integers or floats | 2026-12-24-known-numbers.md |
| [ListAccess](ListAccess/README.md) | Which way reads and writes of lists go: in the array, a list of numbers, an append, a key of the hash part | 2026-12-25-list-access.md |
| [Lua55](Lua55/README.md) | Lua 5.5 mode: the cases of the number model with what Lua 5.5.1 gives, and the generator of their unit tests | 2026-12-24-lua-5.5.md |
| [GameStart](GameStart/README.md) | The first `new Script`, 50 registered types and 200 KB of Lua from source and bytecode, in time, garbage and kept memory, on IL2CPP, NativeAOT, .NET 8 and Mono | 2026-12-24-game-start.md |
| [CollectionLength](CollectionLength/README.md) | The time of a full collection by kind of object and for the heap of a game, a census of that heap, and the steps of the incremental collector | 2026-12-24-collection-length.md |
| [FrameGarbage](FrameGarbage/README.md) | A small game written twice: bytes in a frame by part, type and line, and the longest of 10,000 frames, on IL2CPP and .NET 8 | 2026-12-24-frame-garbage.md |
| [Hostile](Hostile/README.md) | Scripts that try to end, hang or break the host: written cases, random library calls, changed sources and dumps, on any stack size | 2026-12-23-hostile-scripts.md |
| [Algorithms](Algorithms/README.md) | Doubling tests: the time of about 240 operations at n, 2n, 4n and 8n with the fitted exponent, against Lua 5.2, and the longest time without a call of the interrupt handler | 2026-12-24-algorithms.md |
| [Parser](Parser/README.md) | What a load costs per KB of source: instructions by phase, bytes by type, time against Lua 5.2; and the dumps and errors of whole and damaged sources, to compare two builds | 2026-12-24-parser.md |
| [Debugger](Debugger/README.md) | The debug servers from another process: scenarios, random requests, and every test and program with a debugger attached | 2026-12-24-debuggers.md |
| [ClrInterop](ClrInterop/README.md) | Random C# classes and the scripts that use them, compared between the binding modes, .NET and Mono, and with C# | 2026-12-23-clr-interop-hunt.md |
| [LibraryLimits](LibraryLimits/README.md) | Library calls of a hostile script: how long a time limit waits and what one call allocates, on both engines | its README |
| [Sandbox](Sandbox/README.md) | What the defaults of `Script.CreateSandboxed` cost, when they stop a script, and the memory of the process until then | docs/safe-scripts.md |
| [AotExceptions](AotExceptions/README.md) | Whether a method keeps its locals across a caught exception in NativeAOT code; on ARM64 with .NET 8 it loses doubles | 2026-12-24-nativeaot-arm64-doubles.md |
| [MemoryLimit](MemoryLimit/README.md) | `Script.MeasureMemory` against the managed heap, and the time a memory limit costs | 2026-12-23-memory-limit.md |
| [Interop](Interop/README.md) | Random snippets on random C# types: call forms, warm call sites, binding modes, threads and conversions compared; the overloads C# picks | 2026-12-23-clr-interop-hunt.md |
| [WhichOne](WhichOne/README.md) | The nine game programs and calls to and from C# on this interpreter and on xLua-NG, both as IL2CPP code on one machine | choosing.md |
| [ClrCalls](ClrCalls/README.md) | 98 kinds of call between Lua and C#, in instructions, time and bytes, per binding mode, on .NET 8, Mono and IL2CPP | 2026-12-24-clr-calls.md, 2026-12-24-host-calls.md |
| [AfterStop](AfterStop/README.md) | Whether a script that was stopped in the middle of random work behaves like a new one | 2026-12-24-errors-and-hosts.md |
| [HostFuzz](HostFuzz/README.md) | The JSON hosts under broken requests, and their JSON readers against Python's | 2026-12-24-errors-and-hosts.md |
| [AwaitHarness](AwaitHarness/README.md) | Scripts that wait for C# against the same scripts without a wait | none |
| [EngineScan](EngineScan/README.md) | Six programs on this library, xLua's library and real Lua | 2026-12-24-unity-scripting-scan.md |
| [StackReserve](StackReserve/README.md) | How much stack an endless recursion leaves untouched on .NET 8 and .NET 10 | 2026-12-24-stack-net10.md |
| [CheckedBytecode](CheckedBytecode/README.md) | The check of a dump's code: every dump of the repository's scripts accepted and run, changed dumps (random bytes, and changes by a tool that knows the format) in a sandbox with canaries, the cost of the check at a load, and a patch that compares the real stack depth with the checked one | 2026-12-24-checked-bytecode.md |
| [WeakTables](WeakTables/README.md) | What `WeakReference` and `ConditionalWeakTable` give a weak table on .NET, Mono and IL2CPP, and one collection's time | 2026-12-24-weak-tables.md |

Rules for this folder:

- Nothing here is part of a solution, a test runner, the `Dockerfile` or a workflow. Each project builds
  on its own with `mise exec -- dotnet build -c Release <folder> -o <scratch dir>`, and the MoonSharp build
  to measure is a property (`MoonSharpDll`, `MoonSharpProject`, `MoonSharpSrc` or `EngineDll`), so the same
  harness measures any commit.
- Third-party code is not committed: Lua-CSharp, WattleScript and the Lua test suite are inputs that each
  README says how to fetch at a pinned commit or hash. Lua scripts copied from Lua-CSharp's benchmark live
  in `src/DevTools/Benchmarks/LuaCSharpScripts.cs` with their MIT notice, and the projects compile that
  file in.
- Timing scripts take the shared benchmark lock (`BENCH_LOCK`, default `/tmp/moonsharp-bench.lock`) and
  give every process a timeout. Build outside the lock.
- Results are not committed, except small aggregates that a note quotes (`results/` folders and
  `RegisterVm/b1/result.txt`).
