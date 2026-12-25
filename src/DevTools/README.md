# Which tool answers which question

One page over `src/DevTools`, `src/DevTools/Research` and `tools`. The tests that every change needs are in
[AGENTS.md](../../AGENTS.md), "Tests". The research folders with the notes that cite them:
[Research/README.md](Research/README.md). Each folder's own README has the options and what to install.

Commands run from the repository root with mise active. Many programs are built for .NET 8: `export DOTNET_ROLL_FORWARD=Major`
runs them on .NET 10. `r=src/DevTools/Research`, and `$o` is a scratch folder outside the repository. The times are of a machine
with 4 cores, builds included. **All commands with a time ran on 2026-12-24**, some twice as fast or slow as it
says; those without were not tried on that day.

## Is it still right?

| Question | Command | Time |
|---|---|---|
| Do the official tests of Lua 5.5.1 pass, or stop, as listed? | `python3 $r/Lua55/official-suite.py` | 15 s |
| Do random programs give what Lua 5.5.1 gives? | `$r/Lua55/programs/against-lua.sh 1` | 20 s |
| Do the limits hold, and is a script in order after a stop? | `$r/Lua52/programs/limits.sh 1` | 40 s |
| The same after 300 stops of one script | `dotnet build -c Release $r/AfterStop -o $o/after && dotnet $o/after/AfterStop.dll 1 300 memory` | 20 s |
| Can a script end or hang the host? | `dotnet build -c Release -f net8.0 $r/Hostile -o $o/hostile && python3 $r/Hostile/run.py "dotnet $o/hostile/Hostile.dll" cases 1536 3000 1 9999 $r/Hostile/cases/recursion.txt` | 54 s |
| Do all ways to bind a C# member agree, on fixed types? | `src/DevTools/BindingMatrix/run.sh` | 43 s and 10 s per binding for threads |
| ... on random types? | `SHORT=1 $r/Interop/run.sh 4` | 52 s |
| Does a script that waits for C# get what it gets without a wait? Its 27 known differences make the exit code 1 | `dotnet run -c Release --project $r/AwaitHarness -- $r/AwaitHarness/corpus.lua` | 3 s |
| Do the JSON hosts survive broken input? Read the output | `python3 $r/HostFuzz/worker.py src/Hosting/MoonSharp.Hosting.Cli/bin/Release/net10.0/moonsharp-host.dll` | 8 s |
| Do the debuggers survive random clients? | `dotnet build -c Release -f net8.0 $r/Debugger -o $o/dbg/core && DBG_OUT=$o/dbg python3 $r/Debugger/fuzz.py vscode 1 2` | 31 s |
| Does the library survive trimming in a browser? | `src/DevTools/TrimTest/run-smoke.sh` | 12 s |
| Does a long game lose memory? | `dotnet run -c Release -f net10.0 --project src/DevTools/Soak -- 100000 5000` | 16 s; 1,000,000 frames without the numbers |
| Do the tools of this page still build and run? A new project has to be in it | `python3 tools/check-devtools.py` | 40 s |
| Do 30 libraries from LuaRocks give what they give in real Lua? ([libraries.md](../../docs/libraries.md)) | `python3 src/DevTools/Libraries/run.py` | 10 minutes, its page says |
| Do the links between the documents work, and does the index of MIGRATING have every entry? | `python3 tools/check-docs.py` | 1 s |
| Would the tests notice a known fault? | `python3 tools/controls/check.py` | 104 s |

## How fast, and how much memory?

| Question | Command | Time |
|---|---|---|
| Did my change make the common programs faster? `ab old.dll new.dll 21` compares two builds | `dotnet run -c Release --project src/DevTools/Benchmarks -- workloads 1` | 12 s; 7 rounds to compare |
| Which small operation changed? `count.sh` counts instructions, `barriers.sh` write barriers on IL2CPP | `WORK=$o/vm $r/VmLoops/build.sh new && WORK=$o/vm $r/VmLoops/ab.sh new new 1 core method_ 1`; build `old` in a worktree of the old commit | 19 s for this one round |
| Does .NET still inline the small methods in the loop of register code? | `python3 $r/VmLoops/inlining.py src/Hosting/MoonSharp.Hosting.Cli/bin/Release/net10.0/moonsharp-host.dll` | 1 s |
| How many operands of arithmetic could the compiler prove to be integers or floats? | `WORK=$o/kn $r/KnownNumbers/count.sh` | 20 s |
| ... on ARM64, between two commits | `tools/arm64/speed.py origin/next my-branch`, 15 minutes says its README | |
| What does a call between Lua and C# cost, for each binding? | `WORK=$o/clr $r/ClrCalls/build.sh new && WORK=$o/clr $r/ClrCalls/count.sh new core Generated prop_` | 41 s |
| What does loading cost per KB of source? | `WORK=$o/pa $r/Parser/build.sh new && dotnet $o/pa/new/core/loads.dll bytes . $r/Parser/sources.txt` | 27 s |
| What does a game pay before its first frame? | `WORK=$o/gs $r/GameStart/run.sh 1` | 57 s |
| How much garbage in a frame, and from which line? | `dotnet build -c Release $r/FrameGarbage -o $o/fg && dotnet $o/fg/framegarbage.dll $PWD/$r/FrameGarbage normal bytes` | 9 s |
| What is on the heap, and how long is a collection? | `dotnet build -c Release $r/CollectionLength -o $o/cl && dotnet $o/cl/collectionlength.dll $PWD/$r/CollectionLength census` | 11 s |
| Does an operation get slower than its input grows? | `WORK=$o/alg $r/Algorithms/build.sh new && dotnet $o/alg/new/core/doubling.dll $r/Algorithms/cases.lua concat` | 27 s for `concat` |
| Is `MeasureMemory` right? | [MemoryLimit](Research/MemoryLimit/README.md), `sizes` | 15 s |
| How much stack is left when a recursion is stopped? | [StackReserve](Research/StackReserve/README.md) | 10 s |
| How large are the DLL and a NativeAOT program? | `tools/size/size.sh --nativeaot` | 18 s |
| What does a part of the library add to an IL2CPP program? | [PartSize](Research/PartSize/README.md) | 1 minute for each part, with Unity's files |
| What does a bound C# type or member add to a program? | `python3 $r/BindingSize/size.py $o/size game 'int property'` | 70 s |

## Against other engines, and in Unity

| Question | Where |
|---|---|
| All numbers of the pages again, in one command | [PageNumbers](Research/PageNumbers/README.md) |
| xLua-NG, as IL2CPP code | [WhichOne](Research/WhichOne/README.md) |
| Lua-CSharp, Lunil and NovaSharp, as IL2CPP code and on .NET | [Rivals](Research/Rivals/README.md) |
| Does it work as IL2CPP code, without a Unity licence? | [UnityLocal](Research/UnityLocal/README.md), `unity-il2cpp.sh`; `gc-check.sh` looks for missing write barriers |
| On a phone | [PHONE.md](../Unity/PhoneTest/PHONE.md) |
| Which browser build runs Lua faster? | [Browser](Research/Browser/README.md) |

## Finished: kept only to repeat the numbers of a note

`LuaCSharp`, `OtherEngines`, `EngineScan`, `Profile`, `CompileBisect`, `TableOrder`, `UnityEnhancedPoc`, `RegisterVm` and
`AotExceptions`. Most need old commits, which their READMEs name.

## Removed

`Playground`, `PerformanceComparison`, `GeneratedInteropBench` and, of `Research`, `OneTest`, `Review`, `ChunkGrowth` and
`Loops`. The last commit with them is `a67f02f9`. To run one test: `DotNetCoreTestRunner.dll /unit /test:Fixture.Name`.
