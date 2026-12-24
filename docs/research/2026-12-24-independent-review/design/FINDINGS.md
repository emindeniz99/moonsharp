# Design review

Reviewed: branch `batch/2026-12-24` at `a14a943`, against `origin/master` `65b5f71`.
Method: read the docs and the code, then ran small programs on the built DLL (net8.0, Linux x64) and on `lua5.2`.
Each point says how it was checked: [read] = read in the code, [ran] = ran it. Probe sources are in this folder:

- `01-host-api-probes.cs`: what a C# host meets with default options.
- `02-dump-mutation-default-options.cs`: damaged dumps through a script's own `load`.
- `03-speed-spot-check.lua`: one noisy speed comparison with `lua5.2`.

Nothing in the repository was changed. Unity, Mono, NativeAOT, the browser and Java were not run by me.

## 0. The short version

1. The fork is for Unity first, and it has never run in Unity. Everything else in this review is smaller than that.
2. The interpreter core is in good shape. The defaults, the first-hour experience and the identity of the package are not.
3. The repository carries a lot that a Unity developer never uses (Java in three modes, a Flash debugger, Hardwire,
   10,973 lines of research programs). It costs attention on every change.
4. Work goes where measuring is easy (.NET JIT speed, Lua 5.2 message text). The users' risks are where measuring is
   hard (IL2CPP, devices, memory over hours of play).

## 1. Public API and defaults, as a game developer meets them

Ranked by how much a real user is hurt.

### 1.1 Never run in Unity [read]

- `README.md:67` says it: "Nobody has run the steps below in a Unity editor yet."
- `docs/ROADMAP.md` ("Platform targets"): not run in an editor or a player. The stand-in run (il2cpp without the
  engine) has 3 failures on each Unity version.
- The `.lua` importer, the `link.xml` injection, the debugger in play mode, `Resources.LoadAll` in the static
  constructor and domain reload behaviour are all untested where they run.
- It waits for three repository secrets from the owner since 2026-12-22 (`docs/ROADMAP.md`, "Needs the owner").
- A Personal licence and one afternoon in an editor would answer more than the last 236 commits.

### 1.2 `new Script()` is the unsafe choice on .NET, and half-safe on Unity [ran]

`Script()` uses `CoreModules.Preset_Default` (`src/MoonSharp.Interpreter/Script.cs:65`,
`src/MoonSharp.Interpreter/Modules/CoreModules.cs`). Probe 1 printed the globals of each preset.

- On .NET the default has `io`, `os.execute`, `os.exit`, `os.remove`, `os.getenv`, `load`, `loadfile`, `dofile`.
  - `os.exit(7)` in a script ends the host process with code 7 [ran: probe 1, argument `exit`].
  - `io.open(path, "w")` writes files; `os.remove` deletes them [ran with `ms`].
  - `os.execute` starts `cmd.exe` and nothing else (`src/MoonSharp.Interpreter/Platforms/StandardPlatformAccessor.cs:256`).
    On Linux it returned nil without a word [ran].
- On Unity `LimitedPlatformAccessor` removes `io` and the system part of `os`
  (`src/MoonSharp.Interpreter/Platforms/LimitedPlatformAccessor.cs:18`). `load`, `loadstring`, `dofile`, `require`
  stay. That is acceptable for the team's own scripts.
- The owner's stated case is scripts that a backend sends, and a server that runs the same rule again
  (`docs/ROADMAP.md`, decisions, 2026-10-28). That server is a .NET host. With `new Script()` it is open.
- The fork knows the safe set. `ScriptHost` uses `Preset_SoftSandbox | LoadMethods`, an interrupt handler and
  `BinaryChunks.FromScriptLoader` (`src/Hosting/MoonSharp.Hosting/ScriptHost.cs:40-63`). `docs/hosting.md:18` then
  says "Unity uses MoonSharp directly and does not need this layer". So the one host type the fork is for gets none
  of it, and no document shows the three lines.
- Proposal: do not change `Preset_Default` (too many hosts rely on it). Add one documented factory or one README
  block: sandbox preset, a time limit, refused dumps. Put it in the first sample.

### 1.3 Damaged dumps reach the host through `pcall`, with default options [ran]

- `ScriptOptions.BinaryChunks` defaults to `Allowed` (first enum member, `src/MoonSharp.Interpreter/Options/BinaryChunks.cs`).
- Probe 2: a script calls `load` on a dump with one or two characters changed, then `pcall(f, 2)`. Of 4,000 cases,
  89 let a CLR exception out to the host past `pcall`: 72 `IndexOutOfRangeException` (first one from
  `src/MoonSharp.Interpreter/Execution/VM/Processor/Processor_InstructionLoop.cs:640`), 13 `NullReferenceException`,
  2 `InvalidCastException`, 2 `NotImplementedException`. 16 more were `InternalErrorException`.
- The roadmap knows the bug ("A damaged dump can still end the process"). The design point is the default. A script
  author has no use for loading dumps from strings. `FromScriptLoader` should be the default; `Allowed` the opt-in.
- Real Lua has the same hole and its manual warns about it. That is no reason to copy the default.

### 1.4 A runaway script freezes the game, and the way out is hard to find [ran, read]

- `while true do end` with default options never returns [ran: probe 1, argument `hang`, killed by timeout].
  In the Unity editor that means killing the editor.
- The tool exists and is good: `ScriptOptions.InterruptHandler` (`src/MoonSharp.Interpreter/ScriptOptions.cs:127`).
  The count is the same on every platform. `pcall` cannot catch it. The script works afterwards [ran: probe 1].
- It is default off. `README.md` does not name it. It is in the XML comment, in `docs/hosting.md:95` (a page for
  Java and browser hosts), and in `docs/MIGRATING.md`.
- `ScriptInterruptedException` is an `InterpreterException` but not a `ScriptRuntimeException`
  (`src/MoonSharp.Interpreter/Errors/ScriptInterruptedException.cs:8`). A host that catches
  `ScriptRuntimeException`, as every upstream tutorial shows, lets it through. Correct, but say it in the README.
- The older `Coroutine.AutoYieldCounter` still works [ran]. Two mechanisms; the docs should say which to use when.

### 1.5 `DoString` per event leaks about 2.7 KB each time, forever [ran]

- Probe 1: 20,000 calls of `DoString("local a = N return a + 1")` on one `Script` kept 54,690 KB after a full
  collection. `SourceCodeCount` was 20,001. `Script` is not `IDisposable` and has no unload.
- `docs/research/2026-12-23-chunk-memory.md` measured the same (2,343 bytes for one assignment) and frames it as
  "1,000 modules a day". The common Unity pattern is worse: `script.DoString("OnHit(" + id + ")")` per event or per
  frame. At 60 calls a second that is 10 MB a minute.
- Upstream has the same design (`m_Sources`, one code list, `src/MoonSharp.Interpreter/Script.cs:38`). It is still the
  memory problem a real game will meet first, and nothing in the README warns of it.
- Cheap first step: a README rule ("load once, then `Script.Call` the function") and a sample. Real fix: option C of
  the note (a code array per chunk).

### 1.6 `print` writes nowhere in Unity [read]

- `LimitedPlatformAccessor.DefaultPrint` calls `System.Diagnostics.Debug.WriteLine`
  (`src/MoonSharp.Interpreter/Platforms/LimitedPlatformAccessor.cs:159`). `README.md:118` tells the user to set
  `DebugPrint = Debug.Log`.
- Since the package tests `UNITY_5_3_OR_NEWER` and calls Unity's API itself (`docs/MIGRATING.md:3016`,
  `src/MoonSharp.Interpreter/Loaders/UnityAssetsScriptLoader.cs:38`), `UnityEngine.Debug.Log` under the same `#if` is
  three lines. A first script whose `print("hello")` shows nothing is the worst first minute a library can give.

### 1.7 The exception a host logs has no Lua position [ran]

- `ScriptRuntimeException.Message` is `attempt to index local 't' (a nil value)`. The position is only in
  `DecoratedMessage`: `main.lua:(2,5-10): attempt to index ...` [ran: probe 1].
- `Exception.ToString()` is not overridden (`src/MoonSharp.Interpreter/Errors/InterpreterException.cs`). So
  `Debug.LogException(e)`, any logger and an unhandled exception show the C# stack of the instruction loop and no
  Lua file, line or Lua call stack.
- The fork's own CLI shows it: `moonsharp file.lua` with a script error ends with ".NET Unhandled exception", 20 lines
  of C# stack and no Lua line [ran]. `src/MoonSharp/Program.cs:118` has no `try`.
- `README.md:25` says "messages start with `script:(3,5-9):`". True for `DecoratedMessage` only. And the default chunk
  name is `chunk_1`, not `script` [ran].
- Proposal: override `ToString()` to give `DecoratedMessage` plus the Lua frames from `CallStack`. `Message` stays, so
  nothing that parses it breaks.

### 1.8 A C# exception passes every `pcall` [ran]

- `pcall(f)` where `f` is a C# function that throws `InvalidOperationException`: the exception leaves `DoString`
  [ran: probe 1]. `docs/MIGRATING.md:3103` states it.
- For a game script this means one null reference in one host method aborts the whole Lua call chain, and the script
  author cannot guard it. Real Lua bindings turn host errors into Lua errors.
- It is upstream behaviour and hosts may rely on it. An option on `ScriptOptions` (wrap CLR exceptions as script
  errors under `pcall`) would serve Unity users more than most conformance fixes.

### 1.9 Identity: a different engine under upstream's names [read]

- NuGet: `PackageId` is `MoonSharp`, `RepositoryUrl` is upstream, `PackageProjectUrl` is moonsharp.org
  (`src/MoonSharp.Interpreter/MoonSharp.Interpreter.csproj:6-12`). `.github/workflows/upm-release.yml` packs and
  pushes `MoonSharp` and `MoonSharp.Debugger.VsCode` on a `v*` tag. Either the push fails (the id belongs to
  upstream) or a fork with 203 behaviour changes ships under upstream's name.
- UPM: `org.moonsharp.moonsharp`, kept on purpose (`docs/upstream.md:5`). Same assembly name, so the two cannot be
  in one project (`README.md:97`).
- Version: `Script.VERSION` is `3.0.0.0` (`src/MoonSharp.Interpreter/Script.cs:29`); upstream is at `v3.0.0-beta.1`
  (`CHANGELOG.md:6`). `_VERSION` prints `MoonSharp 3.0.0.0` [ran]. The built DLL has assembly version 0.0.0.0 [ran],
  since there is no tag.
- The README badge shows upstream's NuGet version (`README.md:1`). A reader thinks that package is this code.
- This is not in "Needs the owner". It should be the first line there: package id, display name, version line.

### 1.10 `DynValue` is still a class; the traps are in what the VM hands out [ran]

Good news first: `DynValue` did not become a struct (`src/MoonSharp.Interpreter/DataTypes/DynValue.cs:12`). The struct
is internal (`LuaValue`). So `default`, `null` and boxing are as before. What changed for existing hosts:

- `Assign` on any value from the VM throws "Assigning on r-value" [ran].
- A writable `DynValue` stored in a table is copied. `Assign` afterwards does not change the table [ran: stored 1,
  assigned 2, script read 1]. Upstream changed the table.
- `t.Get("x")` twice gives two objects: `ReferenceEquals` false, `==` false, `Equals` true [ran]. Code that used
  `==` on `DynValue` now silently gets false. An `operator ==` is missing on purpose or by accident; say which.
- `Table.Get` of a missing key gives `Nil`; `RawGet` gives `null`; the indexer gives `null` [ran]. Three answers.
- Each `Get` of a string, table or large number allocates 40 bytes. A host loop over a table allocates per read.
- All of this is in `docs/MIGRATING.md:680` and `:1396`, correctly. It is item 60 and item 120 of 203.

### 1.11 Smaller traps

1. `Script`'s static constructor creates the default loader, which calls `Resources.LoadAll` on Unity
   (`src/MoonSharp.Interpreter/Script.cs:57`, `src/MoonSharp.Interpreter/Platforms/PlatformAutoDetector.cs:130`).
   A `Script` in a field initializer or on a worker thread fails once, logs, and leaves an empty loader for the life
   of the process. `README.md:124` documents the trap. Lazy loading on first use removes it.
2. With domain reload off, the loader keeps old script text (`README.md:126`). Same cause, same fix.
3. Threading: one `Script`, one thread at a time; a second thread gets `InvalidOperationException` "Cannot enter the
   same MoonSharp processor from two different threads" [ran]. Separate scripts on eight threads worked [ran]. No
   page says this for a C# host. `docs/hosting.md:267` says it for Java contexts only. The type registry and
   `Script.GlobalOptions` are process-wide; say so.
4. Number to `int`: `f(1e20)` gives "cannot convert a number to a clr type System.Int32" [ran]. The message does not
   say "out of range".
5. `error({code=5})`: `Message` is "(error object is a table value)"; the table is in `ErrorValue` [ran]. Good, but
   undocumented outside MIGRATING.
6. `Preset_HardSandbox` has `error` and `assert` but no `pcall`; `Preset_SoftSandbox` has `string.dump` and
   `dynamic.eval` [ran]. Odd sets, inherited.
7. `collectgarbage("collect")` asks for a collection of the whole host process (`GC.Collect`, all generations)
   (`src/MoonSharp.Interpreter/CoreLib/BasicModule.cs:86`), in every preset. A script can stall a game with it.
8. Interop default is safe: `InteropRegistrationPolicy.Default` registers nothing by itself
   (`src/MoonSharp.Interpreter/DataTypes/UserData.cs:125`); an unregistered object gives "cannot convert clr type" [ran].
   `InteropAccessMode.LazyOptimized` falls back to reflection on AOT. `docs/registration.md` is accurate [ran: four
   of its claims].
9. Registered members also answer to `name`, `Name` and `hp` for `Hp` [ran]. Fuzzy matching is on by default
   (`src/MoonSharp.Interpreter/ScriptGlobalOptions.cs:11`). Convenient; also a second name for every member in a sandbox.

### 1.12 Docs against code: 22 claims checked

| # | Claim | Where | Result |
|---|---|---|---|
| 1 | README sample returns 120 | `README.md:184` | true [ran] |
| 2 | "99% compatible with Lua 5.2, only weak tables missing" | `README.md:10` | false: `docs/lua-differences.md` lists `__gc`, UTF-16 strings, `string.dump` with upvalues, number text, `{..., n=3}` |
| 3 | Runs on Xamarin, .NET 4.5 | `README.md:7,14` | Xamarin test bed is a dead project; net45 builds |
| 4 | "Runs on IL2CPP converted code", "iOS" | `README.md:15-16` | not run by this fork (1.1) |
| 5 | Messages start with `script:(3,5-9):` | `README.md:25` | `DecoratedMessage` only; name is `chunk_1` [ran] |
| 6 | Walkthroughs on moonsharp.org | `README.md:3,28,32,208` | they describe upstream 2.0; 203 changes since |
| 7 | NuGet badge | `README.md:1` | upstream's package |
| 8 | Without `DebugPrint`, `print` writes nothing in Unity | `README.md:118` | true [read] |
| 9 | Loader reads `Resources` once, for the first `Script` | `README.md:124` | true [read] |
| 10 | `require` finds `util.lua` and `util.txt` | `README.md:150` | true [read]: `ModulePaths` is `?.lua;?` |
| 11 | `MOONSHARP_NO_LUA_IMPORTER` | `README.md:166` | exists (`src/MoonSharp.UnityImporter/LuaImporter.cs:15`) |
| 12 | `new MoonSharpVsCodeDebugServer(41912).Start()`, `AttachToScript(script, name, finder)`, `ReplaceAttachedScript`, `Detach` | `docs/debugging.md` | all exist with those shapes [read] |
| 13 | Ten rows of "Same script, another result" | `docs/lua-differences.md` | 8 of 10 run and all match (`{..., n=3}`, `tostring`, `#"é"`, `string.char(256)`, `loadstring == load`, `math.random`, short lambda, `\u{48}`) [ran, both engines] |
| 14 | `loadstring`, `table.maxn`, `math.log10` exist | `docs/MIGRATING.md:1625` | true [ran] |
| 15 | `#t` of a constructor with nils follows 5.2 | `docs/MIGRATING.md:2350` | true: 4, 1, 3 on both [ran] |
| 16 | Empty result lists are no values | `docs/MIGRATING.md:1062` | true: `select('#', f())` is 0 [ran] |
| 17 | Recursion through `__index` is "C stack overflow", catchable | `docs/MIGRATING.md:587` | true [ran] |
| 18 | Corpus: 259 cases pass on .NET | task text, `docs/hosting.md` | true: "259 passed, 0 known failures" [ran] |
| 19 | "Each has an ignored test in `UpstreamIssueTests.cs`" | `docs/ROADMAP.md:243` | stale: the file has no `Ignore` attribute, only the old comment at line 362 |
| 20 | "CI fails when the DLL differs ... by more than 512 bytes"; sizes end at 431,616 | `docs/ROADMAP.md:27` | contradicted by row `:52` (never fails) and by the baseline, 501,248 (`tools/size/interpreter-dll.baseline`) |
| 21 | "Today MoonSharp runs the benchmark workloads 10 to 20 times slower than native Lua" | `docs/ROADMAP.md:178` | stale: probe 3 is 0.4x to 3x of `lua5.2` on .NET 8 (one noisy run) |
| 22 | `ci.yml` runs on "pull requests to `master`" | `AGENTS.md:289` | `ci.yml:10` says every base |

The pages written in the last weeks are accurate. The pages inherited from upstream (README top and bottom,
`src/README.md`, `src/release_readme.txt`) are wrong, and they are what a newcomer reads first.

"In progress" in `docs/ROADMAP.md:168`: three rows. Two are reports that exist in `docs/research/`
(`lua-csharp-measured.md`, `other-managed.md`, `moonsharp-profile.md`) and are done. The third waits for the owner.
So nothing is in progress; the table is stale.

## 2. Complexity that does not pay, and code that should go

### 2.1 Lines per area (tracked text files, `git ls-files`, lines)

| Area | Lines | Of which C# | Note |
|---|---:|---:|---|
| `src/MoonSharp.Interpreter.Tests` | 87,956 | 54,764 | 25,546 are the Lua 5.2 differential cases and expectations |
| `src/MoonSharp.Interpreter` | 47,153 | 47,012 | the product |
| `src/MoonSharp` (CLI) | 27,888 | 728 | 27,000 lines are checked-in Antlr packages (5.5 MB, 11 files), unused |
| `src/DevTools` | 14,095 | 5,008 | 10,973 in `Research` (15 folders) |
| `docs/research` | 12,508 | 0 | 36 files |
| `src/MoonSharp.RemoteDebugger` | 9,753 | 1,643 | Flash client |
| `src/Unity` | 8,832 | 698 | two test beds |
| `src/Hosting` | 6,636 | 1,944 | Java 2,286; browser 1,155; contract 1,000; CLI 726; JNI shim 477 |
| `docs` (without research) | 5,988 | 0 | MIGRATING 3,113 |
| `src/TestRunners` | 3,680 | 3,379 | five runners |
| `src/MoonSharp.VsCodeDebugger` | 3,321 | 3,254 | |
| `src/Tools` (LuaCATS) | 2,850 | 1,986 | |
| `src/MoonSharp.SourceGenerator` | 2,508 | 2,481 | |
| `src/MoonSharp.Hardwire` | 1,729 | 1,676 | |
| `src/Tutorial` | 1,465 | 1,387 | |
| `.github` | 1,377 | 0 | five workflows |
| all Markdown | 20,901 | | against 47,012 lines of interpreter |

Inside the interpreter: `Execution` 10,180, `Interop` 10,167, `CoreLib` 7,418, `DataTypes` 5,986, `Tree` 4,764.
The DLL: 372,224 bytes at the fork point, 501,248 now (+35%), under a rule named "No unnecessary code".

### 2.2 Every directory under `src/`

| Directory | State |
|---|---|
| `MoonSharp.Interpreter`, `.Tests`, `MoonSharp.VsCodeDebugger`, `MoonSharp.SourceGenerator`, `MoonSharp.UnityImporter` | built and tested in CI, shipped |
| `MoonSharp` (CLI/REPL) | built in CI; its `packages/Antlr4*` folder is dead (only `src/Xamarin` names Antlr) |
| `MoonSharp.Hardwire` | built in CI (`HardwireCheck`); see 2.3 |
| `MoonSharp.RemoteDebugger` | built in CI (referenced by both runners, `Dockerfile`); client is Flash; see 2.3 |
| `Hosting` | own workflow |
| `Tools` (LuaCATS) | own workflow |
| `TestRunners` | all five in CI |
| `DevTools/Benchmarks`, `PerformanceComparison`, `Playground`, `VsCodeDebugger_Testbed`, `TrimTest`, `GeneratedInteropBench` | `devtools-build` compiles some; `Playground` targets net45 and `PerformanceComparison` is described as "almost always in bad state" (`src/README.md`) |
| `DevTools/Research` | 15 one-off programs behind research notes; not in CI |
| `Unity/UnityTestBed`, `Unity/SizeProbe` | used by `unity.yml`, which has never run |
| `Unity/MoonSharp` | dead: a Unity 2019.4 project (`ProjectSettings/ProjectVersion.txt`) with Asset Store tools, 77 files, fed only by `src/rsync_unity_projects.sh` |
| `Xamarin` | dead: an Android test bed that points to `MoonSharpTests\bin\Debug\Antlr4.Runtime.dll`, a folder that is gone |
| `MoonSharp.Documentation` | dead: a Sandcastle project, in `moonsharp.sln` only |
| `Tutorial` | in `moonsharp.sln` only; not in CI; references the remote debugger |
| `moonsharp_netcore/moonsharp_netcore.sln` | dead: names three `.xproj` files that do not exist |
| `.vs/restore.dg` | an IDE file, tracked |
| `moonsharp.sln`, `moonsharp_ci.sln`, `moonsharp_core_all.sln`, `moonsharp_dev_minimal.sln`, `moonsharp_dev_minimal.userprefs` | four solutions; CI builds projects by path and uses none of them except through the `Dockerfile` copy |
| `README.md`, `release_readme.txt` | stale: name `Flash`, `MoonSharp.Debugger`, `MoonSharpTests`, `packages`, `deploy_release.cmd`, none of which exist |
| `keypair.snk` | ten copies of a private strong-name key |

`#if` symbols [ran: grep over the interpreter, debuggers, Hardwire, CLI]. No PCL, Silverlight, .NET 3.5 or
`NETFX_CORE` branches are left; that cleanup was done. What remains:

- `UNITY_5` in `!UNITY_5 || UNITY_STANDALONE`: `src/MoonSharp.Interpreter/Execution/VM/ByteCode.cs:66`,
  `Platforms/StandardPlatformAccessor.cs:242`, `Platforms/DotNetCorePlatformAccessor.cs:170`. Unity 2017 and later
  never define `UNITY_5`, so the test is always true. Delete the three.
- `ENABLE_DOTNET` (the old .NET scripting backend of UWP, removed in Unity 2019): `Tree/Lexer/LexerUtils.cs:267`,
  `Platforms/PlatformAutoDetector.cs:115`, `Platforms/PlatformAccessorBase.cs:68`. Dead.
- `NETSTANDARD1_6`: `IO/UndisposableStream.cs:79`. No target defines it.
- `USE_DYNAMIC_STACKS`: `DataStructs/FastStackDynamic.cs:6`. Nothing defines it.
- `DEBUG_OVERLOAD_RESOLVER`: `OverloadedMethodMemberDescriptor.cs:220,588`. Debug aid, never defined.
- `PlatformAccessorBase.cs:77-121`: a chain for `UNITY_WII`, `UNITY_PS3`, `UNITY_XBOX360`, `UNITY_SAMSUNGTV`,
  `UNITY_TIZEN`, `UNITY_WP_8_1`, `UNITY_WSA_8_1`, `UNITY_WINRT_8_1`, `UNITY_IPHONE`. None exists in Unity 2021.3.
  It only builds a platform name string.
- `[Obsolete]` public API kept: `IScriptLoader.cs:30`, `InteropRegistrationPolicy.cs:29`,
  `CustomConvertersCollection.cs:194,205`, `PlatformAccessorBase.cs:142`. Five members. With 203 breaking changes
  already, these can go.

### 2.3 Surfaces, judged

Ranked from "remove" to "keep".

1. **`MoonSharp.RemoteDebugger`: remove.** Its page is `Main.swf`
   (`src/MoonSharp.RemoteDebugger/DebugWebHost.cs:17`). `docs/MIGRATING.md:2796` says "The debugging page needs Flash,
   which no current browser has", in the same entry that reports seven fixes to it and 1.5 MB more in its DLL. Work
   on code with no possible user. The VS Code debugger replaces it. 9,753 lines, plus a reference in both runners
   and the `Dockerfile`.
2. **Hardwire: freeze now, remove after one release.** Four interop paths exist: reflection, compiled expression
   trees (three modes: lazy, pre, background), Hardwire, the source generator. Hardwire needs a dump table from a
   running app and the CLI; it cannot write to structs and skips non-public members (`docs/ROADMAP.md:242`). The
   source generator does the same job at compile time on every supported Unity. Cost today: 1,729 lines, the CLI's
   `-W`, a test runner, a CI step, and entries in MIGRATING. Also drop `BackgroundOptimized`: a thread that compiles
   behind the game's back is the wrong default-adjacent feature for Unity, and it already caused "Background
   optimization no longer ends the process" (`docs/MIGRATING.md:130`).
3. **Java in process (CoreCLR and NativeAOT through JNI): remove or park on a branch.** Three Java modes for one
   backend. The worker process is the default and is enough (`docs/hosting.md`). The in-process modes are Linux x64
   only, need a C shim (`src/Hosting/native`, 477 lines), a NativeAOT publish and a capped heap, and the docs admit a
   stuck script holds the JVM thread. They are also why AGENTS.md needs a paragraph on "one heavy process at a time".
4. **Browser AOT build: remove until a page needs it.** Two browser builds, each run in three browsers in CI.
   No user is named for the second.
5. **`src/DevTools/Research` (10,973 lines): move out.** One-off programs that back research notes. They rot the
   moment the internals move (several reach into internals by reflection). Keep the notes, tag the commit, delete the
   programs, or move them to a `research` branch.
6. **Dead projects from 2.2: delete.** `src/Xamarin`, `src/Unity/MoonSharp`, `src/MoonSharp.Documentation`,
   `src/moonsharp_netcore`, `src/.vs`, `src/MoonSharp/packages`, three of the four solutions, `src/README.md`,
   `src/release_readme.txt`, `src/rsync_unity_projects.sh`, `src/Unity/ResynchAssets.*`. About 40,000 lines and 6 MB.
7. **Five test runners: three would do.** `ConsoleTestRunner` (Mono, net45) and `DotNetCoreTestRunner` run the same
   suite through a hand-made NUnit wrapper (`src/MoonSharp.Interpreter.Tests/NUnit2Compat.cs`,
   `EmbeddableNUnitWrapper.cs`, `TestRunner.cs`), so `dotnet test` and an IDE's test explorer do not work, and one
   failed assertion pollutes the messages of later tests (`docs/ROADMAP.md`, "Next: correctness"). `HardwireCheck`
   goes with Hardwire. Keep the embedded runner (it is what Unity runs).
8. **`net45` target: question it.** Unity 2021.3 takes the `netstandard2.0` DLL or the sources. net45 has been out
   of support since 2016. It stays only because the Mono runner is a net45 exe. Every interpreter change must build
   twice for it.
9. **LuaCATS generator (2,850 lines): keep, but it is ahead of need.** Good idea, own project, own workflow. Nobody
   can use it in Unity yet (no editor menu, `docs/ROADMAP.md` LuaCATS follow-ups).
10. **Size tracking: keep the number, drop the ceremony.** A baseline file that every growing change edits, a
    512-byte rule, a NativeAOT probe, a browser budget, a Unity size probe that never ran. Since "size never fails
    CI" the baseline only records that the DLL grew 35%. One line in the job summary does the same.
11. **int64 module, json module: keep.** Both opt-in or small, both tested in the corpus.
12. **Hosting contract, CLI, browser interpreter build, Java worker: keep if the owner's backend is on the JVM.**
    The corpus that runs on every host is the best test asset in the repository. But it is 6,636 lines that no Unity
    developer touches, and `docs/hosting.md` (876 lines) is the longest guide in a repository whose Unity guide is
    half a README.

### 2.4 The instruction loop and fusion

Numbers [ran: grep]: 83 opcodes in `src/MoonSharp.Interpreter/Execution/VM/OpCode.cs` (with `Invalid`), 27 of them fused or loop
forms (`ForLoop`, `JLt`, `JLe`, `JEq`, and 23 ending in `F`). `Processor_InstructionLoop.cs` is 3,374 lines;
`ExecuteInstructions` is one method of 662 lines with 126 `case` labels. `InstructionFusion.cs` is 620 lines.

What is good about the design [read]:

- A fused opcode is an overlay on the first instruction of a sequence. The original instructions stay in place, so
  no address moves and jumps into the middle still work (`InstructionFusion.cs:3-12`).
- When the operands are not plain numbers the fused opcode does nothing and the original runs. So metamethods,
  coercion and error positions have one implementation.
- Dumps hold only original opcodes, and an attached debugger runs only original opcodes.
- Fused arithmetic and compare share one block (`Processor_InstructionLoop.cs:296-371`). Little is duplicated per
  opcode. This is better than the usual "copy the handler per specialisation".

What worries me:

1. Operands of fused opcodes live in "fields that the original opcode leaves free" (`InstructionFusion.cs:14`,
   flags in `NumVal3`). It is a convention kept by comments in `OpCode.cs`. Nothing checks it. A new use of a "free"
   field by an original opcode breaks a fused one silently.
2. The guard is behaviour tests: 33 in `CompilerFusionTests.cs`, three of them good differential sweeps (compare,
   arithmetic, tables). No test names a fused opcode [ran: 0 test files mention any of the 27]. So no test fails
   when a pattern stops fusing, except the few that count instructions per loop iteration (six call sites).
3. The best oracle is free and unused: the unfused path already exists (it is what a debugger runs). Run the whole
   unit suite and the corpus a second time with fusion off (an internal switch, or a do-nothing debugger attached)
   and compare. That is one more leg in CI, like `--bytecode`, and it covers every fused opcode against every test.
4. The loop is at the size where one person holds it in their head. 2,398 changed lines in three days, by several
   parallel branches (`fix/vm-correctness`, `perf/vm-instructions`, `fix/debugger-hunt`), is how such a file gets a
   bug that no one author can see. The last commit on the branch before the merge is a VM fix (`f8823c5`).
5. Probe 2 shows the loop trusts its bytecode fully. With fusion, a damaged dump is fused before it runs
   (`Processor_BinaryDump.cs:242`), so the fuser trusts it too. A verifier at load (targets in range, symbol indexes
   in range, stack depth) would turn 1.3 into a closed question and is also the safety net for fusion bugs.

Verdict: the design is sound and maintainable by its author. It needs the fused-off leg and a bytecode verifier
before more opcodes are added. Stop adding fused forms until then.

## 3. Test gaps

What exists [ran: counts]: about 1,450 test attributes in `src/MoonSharp.Interpreter.Tests` plus the TestMore
files; 259 corpus cases over 10 suites, run from source, under tr-TR and from bytecode; 18 differential case files
against stored `lua5.2` outputs; 66 debug adapter tests (`src/TestRunners/DotNetCoreTestRunner/Dap`); allocation
budget tests; the NativeAOT run.

What is missing, ranked:

1. **Unity.** No editor run, no IL2CPP player run, no device. The NativeAOT stand-in is admitted to be unmeasured as
   a predictor (`docs/ROADMAP.md`, "Platform targets").
2. **Fused against unfused over the whole suite** (2.4).
3. **Fuzzing in CI.** The hostile-script and random-program hunts were one-off research
   (`src/DevTools/Research/Hostile`, 2,408 lines). They found real crashes. Nothing reruns them. Probe 2 found 89
   escapes in ten seconds with a 40-line program.
4. **Long-run memory.** No test loads chunks in a loop and checks the heap (1.5). No test for a `Script` that lives
   for hours.
5. **Performance regression.** Benchmarks exist and need a machine-wide lock; CI only compiles them. The allocation
   budget tests are the one automatic guard, and they are a good one. A timing gate is not realistic on shared
   runners; an instruction-count gate (the count is deterministic) is.
6. **Threading.** Tests use threads in places; none checks the contract (two threads on one `Script`, parallel
   registration during calls) as a stated guarantee.
7. **Dump round trip over the corpus on other hosts.** The bytecode leg runs on .NET only (`docs/ROADMAP.md`,
   "Later").
8. **CI on the working branch.** 236 commits sit on the batch with no CI run. See 4.

Known-failure files [ran: read all]:

- `src/Hosting/fixtures/known-failures/*.json`: nine files, all empty (`[]`).
- `src/TestRunners/DotNetCoreTestRunner/nativeaot-known-failures.txt`: empty. `AOT_SKIPLIST` in `Program.cs:85-92`:
  five tests that read resources or private members. Fine. Lines 94-112 are 19 commented-out names: delete them.
- No `[Ignore]` attribute anywhere in the tests. Six `Assert.Ignore` calls, all "this runtime lacks the API".
- `Lua52Differential/known-differences.txt`: 254 lines. 123 are number text (`%.14g`), decided. The rest by group:
  errors 20, syntax 19, getinfo 18, load 10, tables 8, coroutines 7, misc 6, metamethods 5, hostcrash 4, strings 4.
- `Lua52Differential/suite/workarounds.txt`: 51 lines of skipped parts of the official suite.

Parked items that a real user would hit:

1. `string.dump` of a function with upvalues is refused ("function arg has upvalues other than _ENV") [ran]. Any
   module-style function has upvalues. Bytecode shipping, a README feature, works for whole chunks only.
2. `coroutine.yield` inside a callback of a library function (`gsub` with a function, `table.sort` comparator) is
   "attempt to yield across a CLR-call boundary" [ran]. Lua 5.2 has the same limit, so this one is fair. Yield
   inside `pcall`, an iterator and `__index` works [ran].
3. `#"é"` is 1 and `string.byte` gives UTF-16 units [ran]. Any script or protocol that counts bytes differs.
   Decided; fine; but it is the top row a porting user needs and the README says "99% compatible".
4. No `__gc`, no weak tables [ran]. A cache table with `__mode` keeps everything: a slow leak in a ported script.
   The differential file notes that a test with a weak table "never collected -> loop hangs".
5. `tostring(1e15)` is `1000000000000000`, and exponent form uses `E+18`, not `e+18` [ran]. Scripts that print
   numbers into saved files or network messages differ from every other Lua. The capital `E` is a .NET habit, not a
   decision about digits, and is cheap to fix.

## 4. Process, as the repository shows it

1. **The whole fork is eight working days.** Commits per day [ran: `git log`]: 2026-10-28: 6, 10-29: 91, 10-30: 1,
   10-31: 1, 12-18: 48, 12-22: 116, 12-23: 96, 12-24: 108. The batch under review is 236 commits and
   +21,723/-3,486 lines in three days; 114 of the commit subjects are `fix`.
2. **No one can have read it.** That volume, in a VM loop, with parallel branches merging into each other
   ("Merge branch 'fix/debugger-hunt' into perf/vm-instructions"), is checked by tests only. The tests are good.
   They are also written by the same process, at the same speed.
3. **CI did not see it.** `ci.yml` runs on pushes to `master` and on pull requests. The batch branch has neither.
   The rule "prove it locally" replaces CI for exactly the code that changes most. Running the unit job on pushes to
   `next` costs a few runner minutes per push.
4. **Breaking changes against the stated goal.** `docs/ROADMAP.md:3` says the fork "keeps MoonSharp's public API".
   `docs/MIGRATING.md` has 203 sections. Most are bug fixes that no one could rely on. Perhaps 15 change what a
   working host or script sees (read-only values, tables copy values, empty results, `%` and `>`, `#t`, `pairs`
   order after deletes, `require`, error text, number text, overload choice, `Table.RawGet` null, exceptions from
   reflection calls). They are in one flat list, "newest last", with no summary. A user who upgrades cannot find
   the 15.
5. **Documentation volume.** 20,901 lines of Markdown against 47,012 lines of interpreter. In the batch: 2,850
   lines of docs for 4,933 added interpreter lines. `docs/ROADMAP.md` has lines up to 2,959 characters long and a
   "Done" table that is a changelog. The honest tone is a strength; the size hides the few facts that matter
   (1.1, 1.5).
6. **No release, no tag.** [ran: `git tag` is empty.] So no version a user can name, no package Unity can install
   from a URL, assembly version 0.0.0.0, and MIGRATING has no "from version X" anchor.
7. **"Needs the owner" is the real backlog** (`docs/ROADMAP.md:359`), nine items:
   Unity secrets; the register VM measurement on IL2CPP; Android and iOS devices; a public interface for generated
   descriptors; table memory (accept or 16-byte slots); the Renovate app; private vulnerability reporting; approval
   for upstream pull requests; per-script type registries. More owner questions are spread through other sections:
   `string.format("%c")` above 255, `params` overload ties, base interface members, which corpus notes are bugs.
   Missing from the list and more important than most of it: package identity (1.9) and the first release.
8. **Rules that fight each other.** "No unnecessary code" and "size is tracked" against +35% DLL size, a Flash
   debugger kept alive, and 11,000 lines of research programs. "Measure performance changes" is followed well;
   "measure on the target" is not possible yet.

## 5. Direction

### 5.1 The five things that help Unity developers most, ranked

1. **Run it in Unity, on a phone, and fix what falls out.**
   - Why: it is the product. Stripping, `Resources`, the importer, play-mode reload, IL2CPP generics and the stack
     guard (200 levels need up to 601 KB, `docs/ROADMAP.md`) are all guesses until then. Speed on IL2CPP decides
     whether any further VM work is worth doing.
   - Size: 1 hour for the owner; then 3 to 6 days of fixes; devices add 2 days.
   - First step: the owner adds the three secrets, or opens `src/Unity/UnityTestBed` in a local editor with a
     Personal licence and presses play. Do not wait for CI to be the first run.
2. **Make the first hour safe and pleasant.**
   - What: `print` goes to `Debug.Log` in the package build; `InterpreterException.ToString()` gives the Lua
     position and Lua stack; `BinaryChunks.FromScriptLoader` as default; lazy `Resources` loading; one documented
     "script from outside" setup (sandbox preset, time limit) as the README's first sample; the CLI catches script
     errors.
   - Why: 1.2, 1.3, 1.4, 1.6, 1.7. Each is small and each is what a new user meets before any VM speed.
   - Size: 3 days. First step: the `ToString()` override with a test, half a day.
3. **Give the fork a name, a version and a release.**
   - What: own NuGet id and UPM name (keep the namespace), a version line that cannot be taken for upstream's 3.0,
     a tagged preview, UPM branches so a git URL works. Rewrite the README from the top: what this is, how it
     differs from upstream, install, first script, limits, errors, threading. Delete the upstream feature list and
     the moonsharp.org links. Put a "the 15 changes that can break you" block at the top of MIGRATING.
   - Why: 1.9, 1.12, 4.4, 4.6. Today a user cannot install it, cannot name it, and reads docs for another engine.
   - Size: 2 to 3 days plus the owner's decisions on names. First step: the owner picks the package id.
4. **Stop the memory growth of loaded chunks.**
   - What: option C of `docs/research/2026-12-23-chunk-memory.md` (a code array per chunk, freed with its last
     closure). Before that, one README paragraph and a sample: load once, call functions.
   - Why: 1.5. A game runs for hours on a phone with a small heap. This is the first production incident waiting.
   - Size: README half a day; option C 5 to 8 days (40 uses of the code list in 8 files, dumps, debugger).
   - First step: a test that loads 10,000 chunks and asserts the heap returns. It fails today.
5. **Lock down what exists: fused-off leg, bytecode verifier, a small fuzzer in CI, CI on `next`.**
   - Why: 2.4, 3. The VM changed by thousands of lines in days. These four checks are cheap and each covers a class
     of bug rather than an instance.
   - Size: fused-off leg 1 day; CI on `next` 1 hour; fuzzer job 1 to 2 days (reuse `src/DevTools/Research/Hostile`
     with a fixed seed and a time box); verifier 3 days.
   - First step: add the push trigger for `next` to `ci.yml`.

Where I disagree with the roadmap:

- "Next: the VM, in order" is the first "Next" section. It should be the last. On .NET the fork is already within
  about 3x of `lua5.2` (probe 3) and near Lua-CSharp by the roadmap's own numbers. No user has asked for more.
- The register VM decision should be closed as "no", not left open. The roadmap itself says the gap that is left is
  calls and table access, which a register VM does not change. An open decision keeps two branches and a workflow
  mode alive.
- "Later: features for scripts that a backend delivers" lists a sandbox and a memory limit as later. If scripts
  really come from a backend, the sandbox setup is item 2 above, not later.
- More Lua 5.2 message-text conformance is low value. A Unity user never compares with `lua5.2`. The differences
  that matter are the ten rows of `docs/lua-differences.md`, and that page is done.

### 5.2 Stop doing

1. Performance work on .NET JIT numbers, until IL2CPP numbers exist.
2. The register VM prototype and its two branches.
3. Fixing the remote debugger. Delete it.
4. Java in-process hosting and the browser AOT build.
5. New fused opcodes, until the fused-off leg and the verifier exist.
6. Bug hunts whose result is a research note and a one-off program. Turn each hunt into a CI job or do not do it.
7. One MIGRATING section per bug fix. Split into "breaks working code" (short, at the top) and "fixed" (changelog).
8. Growing `docs/ROADMAP.md`. Cut "Done" (the changelog has it), cut measurements (the research notes have them),
   keep decisions, next steps and owner items on two screens.
9. Parallel branches that all edit `Processor_InstructionLoop.cs`. One writer at a time for that file.
10. Size baselines and budgets that warn and never fail. Report the number; drop the files.
11. Keeping Hardwire, `BackgroundOptimized`, net45 and the obsolete members "for compatibility" in a fork that has
    already broken compatibility 203 times.

## 6. What is good

1. **`DynValue` stayed a class; the struct is internal.** The VM got struct values and allocation-free arithmetic
   without changing the type every host uses. That was the hard, right call.
2. **The fusion overlay** (2.4): original code stays, fused code falls back, dumps and the debugger see one
   instruction set. Clean idea, compactly written.
3. **`InterruptHandler`**: deterministic count, not catchable by `pcall`, script usable afterwards, also polled in
   long library loops. Better than what most embedded Lua engines offer.
4. **A `Script` survives its errors.** Stack overflow, interrupt and runtime errors all left the script usable in my
   runs. Recursion ends in a Lua error, not a process crash.
5. **Explicit registration is the default**, and `docs/registration.md` is short, correct and gives a working
   allow-list policy.
6. **The corpus with known-failure files checked in both directions**, on .NET, three browsers and Java, under a
   Turkish culture and from bytecode, with every list empty. This is the repository's best asset.
7. **`docs/lua-differences.md`**: 46 lines, every row I ran is true on both engines. It is the model for what the
   other user docs should be.
8. **Error messages name the variable** ("attempt to index local 't' (a nil value)") and
   `UseLuaErrorLocations` gives Lua's form. Small, and users feel it daily.
9. **The docs do not lie about gaps.** "Nobody has run this in Unity yet" is in the README in bold. That honesty
   made this review fast.
10. **Supply-chain hygiene**: pinned toolchain in `mise.toml`, actions pinned to commit SHAs, downloads checked by
    hash, least-privilege workflow permissions.
11. **Allocation budget tests** as a performance guard that does not depend on timing.
12. **The old `#if` jungle is mostly gone.** No PCL, Silverlight or .NET 3.5 branches remain in the interpreter.

## 7. What I looked at, and what I did not

Looked at: `AGENTS.md`, `README.md`, `CHANGELOG.md` (headings and top), `docs/ROADMAP.md` (decisions, targets, size,
in progress, next, needs the owner), `docs/MIGRATING.md` (all 203 headings, eight sections in full),
`docs/lua-differences.md`, `docs/registration.md`, `docs/debugging.md`, `docs/hosting.md` (top, limits, threads),
`docs/source-generator.md` (top), `docs/research/PLAN.md` (top), `2026-12-23-chunk-memory.md`,
`2026-12-23-hostile-scripts.md` (parts). Code: `Script.cs`, `ScriptOptions.cs`, `ScriptGlobalOptions.cs`,
`CoreModules.cs`, the platform accessors, `UnityAssetsScriptLoader.cs`, `InterpreterException.cs`, `DynValue.cs`
(structure), `OpCode.cs`, `InstructionFusion.cs` (top), `Processor_InstructionLoop.cs` (structure, the fused
arithmetic block, the error path), `ScriptHost.cs`, the workflows' triggers, `Dockerfile`, the solutions, the
known-failure files, `CompilerFusionTests.cs` (parts).

Ran: probes 1 to 3; `ms` and `lua5.2` on about 40 one-line cases; the corpus on .NET (259 passed).

Did not get to: the source generator's output; the LuaCATS generator; the VS Code extension; the browser and Java
code beyond line counts; `Table.cs` internals; the coroutine implementation; the unit suite as a whole (not rerun);
Mono, NativeAOT, Unity. The speed check is one run on a shared machine and proves only an order of magnitude.
I did not verify whether upstream's packages use the same UPM name today; `docs/upstream.md:5` says the id is kept.
