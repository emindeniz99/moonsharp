# Notes for coding agents

This repository is a fork of [moonsharp-devs/moonsharp](https://github.com/moonsharp-devs/moonsharp),
a Lua 5.2 interpreter written in C#. The fork is a fast, fully managed engine for Lua 5.5
(the default) and 5.2, for Unity (2021.3, 2022.3 and Unity 6 LTS, Mono and IL2CPP), .NET,
browsers (.NET WebAssembly) and the JVM. Read [CONTRIBUTING.md](CONTRIBUTING.md) first; this
file adds what an agent needs on top of it.

## Where things are

| What | Where |
|---|---|
| Interpreter (`netstandard2.0` and `net45`) | `src/MoonSharp.Interpreter`: `Tree/` (parser and compiler), `Execution/` (register code: `RegisterProto.cs`, `Processor_Registers.cs`), `DataTypes/` (values, `Table`), `CoreLib/` (standard library), `Interop/` (CLR userdata), `ILLink.*.xml` (trimming) |
| Unit tests | `src/MoonSharp.Interpreter.Tests` (`EndToEnd/`, `Units/`, `TestMore/`), Lua 5.2 differential cases in `Lua52Differential/` |
| Test runners | `src/TestRunners`: `DotNetCoreTestRunner` (.NET 10 and .NET 8, also NativeAOT through `nativeaot.sh`), `ConsoleTestRunner` (Mono, `net45`), `EmbeddedTestRunner` (the sources compiled as Unity compiles them), `UnityTestSources` (compiles the interpreter and the tests with Unity's defines and framework, runs nothing), `Il2cppInstructions` (searches those assemblies for IL that Unity 2021.3's il2cpp cannot convert, and the interpreter for collections of structs, 17 to 29 KB of a player each), `UnityImporterCheck` (the `.lua` importer and the LuaCATS menu item against a stub of Unity), `CoreClrReloadCheck` (code reload and play mode as Unity 7 does them, on .NET 10), `DebugServerCheck` (the debugger package in release and development builds of Unity), `HardwireCheck` (compiles and runs what Hardwire generates), `ApiCheck` (the public API against its lists), `LibraryLoops` (reads the source of the standard library for loops and buffers that ask no limit), `BinaryCompatCheck` (a DLL compiled against MoonSharp 2.0.0 from NuGet, run with this library), `HostCheck` (what `ScriptHost` and the worker do that only C# can ask), `PhoneCheck` (the phone test app of `src/Unity/PhoneTest` against a stub of Unity), `UnitySamplesCheck` (plays the samples of the Unity package, `src/Unity/Samples`, on the same stub), `DocSamples` (compiles and runs the samples of the documentation) |
| Source generator | `src/MoonSharp.SourceGenerator` ([docs/source-generator.md](docs/source-generator.md)) |
| Hardwire generator, REPL and CLI | `src/MoonSharp.Hardwire`, `src/MoonSharp` |
| Debuggers | `src/MoonSharp.VsCodeDebugger`, `src/moonsharp-vscode-debug` (VS Code extension) |
| Hosting: JSON contract, CLI, browser, Java, JNI shim | `src/Hosting` ([docs/hosting.md](docs/hosting.md)) |
| Conformance corpus run by every host | `src/Hosting/fixtures` ([README](src/Hosting/fixtures/README.md)) |
| LuaCATS generator, and the list of what a script can reach (`ReachReport.cs`) | `src/Tools/MoonSharp.LuaCats*`, `tools/luals` ([docs/luacats.md](docs/luacats.md)) |
| Unity test bed, size probe, package | `src/Unity`, `tools/upm` (`check-package.sh` checks the staged package) |
| Unity importer for `.lua` files (editor code of the package) | `src/MoonSharp.UnityImporter` ([docs/unity-setup.md](docs/unity-setup.md#lua-files-as-assets)) |
| Benchmarks and other developer tools | `src/DevTools` ([which tool answers which question](src/DevTools/README.md), [Benchmarks README](src/DevTools/Benchmarks/README.md)); memory over 1,000,000 frames of a made-up game: `Soak` ([README](src/DevTools/Soak/README.md)) |
| Size tracking | `tools/size` (ROADMAP, "Size tracking"); `il2cpp-generics.py`: what each generic class costs in an IL2CPP program |
| Tests and speed of two commits on ARM64 machines (or on any other) | `tools/arm64` ([README](tools/arm64/README.md)) |
| Standing controls: planted faults that a test must notice | `tools/controls` ([README](tools/controls/README.md)) |
| Plans, decisions, open work, "Needs the owner" | [docs/ROADMAP.md](docs/ROADMAP.md) |
| Every change a script or host can observe | [docs/MIGRATING.md](docs/MIGRATING.md) |
| Upstream relationship and upstream issues | [docs/upstream.md](docs/upstream.md), [docs/upstream-issues.md](docs/upstream-issues.md) |
| Research behind decisions | [docs/research/](docs/research/README.md) |
| Toolchain versions | [mise.toml](mise.toml) |
| CI | `.github/workflows` (table under [CI](#ci)) |

## Design rules

The decisions table in [docs/ROADMAP.md](docs/ROADMAP.md) is the source; these are
the standing ones.

- **Safe C# only.** No `unsafe` and no `System.Runtime.CompilerServices.Unsafe`.
  A bug must surface as an exception, not as memory corruption.
- **Public Unity mechanisms only.** No libil2cpp patches and no code generated
  against IL2CPP internals.
- **Unity 2021.3 sets the floor.** The interpreter builds for `netstandard2.0`
  and `net45`. Code that Unity compiles stays within C# 9. No code generation at
  run time on AOT paths (`Reflection.Emit`, compiled expression trees). The source
  generator references Microsoft.CodeAnalysis 3.8 so that every supported
  editor's compiler loads it.
- **No unnecessary code.** Nothing speculative, no unused helpers, no
  reimplementation of what the platform already does well. New tools go into
  their own projects so the interpreter DLL does not grow.
- **Size is tracked, never a gate.** Report the size of the `netstandard2.0`
  Release `MoonSharp.Interpreter.dll` before and after any change to the
  interpreter (`tools/size/size.sh`). CI warns when the DLL moves more than
  512 bytes from `tools/size/interpreter-dll.baseline`; a change that grows it
  on purpose updates the baseline in the same commit.
- **Breaking changes are allowed** when they buy speed or correctness. Every
  change a script or host can observe goes into
  [docs/MIGRATING.md](docs/MIGRATING.md) in the same branch: what changed, what it
  was before, who is affected.
- **Hosts register the types they choose.** Mobile hosts use explicit
  registration; do not add automatic registration paths they would pay for.
- **Measure performance changes.** A performance change carries A/B numbers from
  `src/DevTools/Benchmarks` (`ab` mode). A fix carries a test that fails without it.
- **No `typeof` and no `GetType()` in code that runs in every call.** On IL2CPP
  both search a hash table under a lock: about 300 instructions, 25 ns. A reflected
  call with two numbers did it 24 times; without them it takes 804 ns instead of
  1,408 ([measured](docs/research/2026-12-24-clr-calls.md#third-part-no-search-for-a-type)).
  Ask an object with `is`, which compares two pointers for a sealed type. Compare a
  `Type` with `TypeOf<T>.Value`. Ask first whether there is a custom converter at
  all (`HasClrToScript`, `HasScriptToClr`), and keep what a constructor can know.
  Both are cheap on .NET and Mono, so only an IL2CPP build shows them.
- **No throw inside a catch block that can be on the stack once per level** of a recursion. Since .NET 9 each keeps about
  15 KB of stack until the exception is caught for good, and 200 levels end the process
  ([measured](docs/research/2026-12-24-stack-net10.md)). Use a filter or a `finally`, or throw after the block. A new way
  for C# to call itself gets a line in `EndlessRecursions.cs`.
- **Look before you store a reference in code that runs in every call.** With Unity's
  incremental collector, its default, il2cpp marks the page after each store of a
  reference, also of null, and after each copy of a `LuaValue`, also of a number: Lua
  took 1.8 times as long, now 1.3 ([measured](docs/research/2026-12-24-collection-length.md#implemented-write-barriers)).
  Copy a value into a slot, a field or an array element with `LuaValue.Set`, `SetNil`
  or `SetNumber`, not with an assignment; into a local variable an assignment is free.
  For any other field see `WriteBarrier`. `src/DevTools/Research/VmLoops/barriers.sh`
  counts them and fails when a call or a game has more than before.
- **No `volatile` field and no `Volatile` in code that runs in every call.** il2cpp makes a full memory barrier of each read and write, about 20 ns on x64; .NET
  and Mono on x64 do not, and instruction counts do not show it. One flag that a call from C# asked was a fifth of its time.
- **Code in `RegisterLoop` can end the inlining of another instruction.** .NET stops when a method has inlined enough, and then a call per
  instruction can appear somewhere else: `pcall` took 9% longer after one change to `<`, and nothing after another. `src/DevTools/Research/VmLoops/inlining.py` (in `quick-check.sh`) shows it
  and says what to do. Put what is rare into a method of its own.
- **No static fields in a type whose small methods run in every instruction.** il2cpp
  asks in each method of such a type whether the class is initialized. Four of them in
  `LuaValue` were 9% of the instructions of a script.
- **No upstream pull requests** to moonsharp-devs/moonsharp without the owner's
  approval.

When a rule gets in the way of a better technical route, write down the cost and
the alternative and ask the owner. Do not decide alone.

## Git

- **Conventional Commits:** `type(scope): summary` in English, imperative,
  lowercase, no trailing period, header at most 72 characters. The body explains
  why, with the evidence (measurements, test counts, issue links).
- **Types:** `feat`, `fix`, `perf`, `refactor`, `test`, `docs`, `build`, `ci`,
  `chore`, `revert`.
- **A scope is always required.** Use the narrowest one that covers the change:

  | Scope | Covers |
  |---|---|
  | `vm` | Parser, compiler, bytecode, dump format, instruction loop, stacks, coroutines |
  | `runtime` | `Script`, execution contexts, callbacks and module registration: the interpreter outside the VM, the library and interop |
  | `table` | `Table` and its storage |
  | `stdlib` | The standard library in `CoreLib`; `stringlib`, `io`, `json` or `debug` when only that module changes |
  | `interop` | CLR userdata: descriptors, converters, overloads, delegates |
  | `trim` | Trimming and AOT annotations (`ILLink.*.xml`, trimming attributes) |
  | `sourcegen` | `src/MoonSharp.SourceGenerator` |
  | `hardwire` | `src/MoonSharp.Hardwire` and the CLI's `-W` code generation |
  | `cli` | `src/MoonSharp` (REPL and command line) |
  | `debugger` | The remote and VS Code debuggers and the VS Code extension |
  | `hosting` | `src/Hosting`: contract, CLI, browser, Java, JNI shim, fixtures |
  | `luacats` | The LuaCATS generator and `tools/luals` |
  | `unity` | `src/Unity` and Unity-only code paths |
  | `upm` | Unity package staging (`tools/upm`) |
  | `tests` | Shared test harness: `src/TestRunners`, `nativeaot.sh`, known-failures files |
  | `conformance` | The Lua 5.2 differential cases and their tooling |
  | `benchmarks` | `src/DevTools/Benchmarks` and the other developer tools |
  | `size` | `tools/size` and its baseline |
  | `research` | `docs/research/` |
  | `deps` | Renovate configuration and dependency updates |
  | `repo` | Repository-wide files (`README.md`, `AGENTS.md`, `CONTRIBUTING.md`, `mise.toml`, `docs/ROADMAP.md`) and changes that span several parts |

  - Tests and docs about one part take that part's scope: `test(vm): ...`,
    `docs(hosting): ...`.
  - `ci` commits take the workflow's name (`ci(hosting)`, `ci(unity)`,
    `ci(luacats)`, `ci(upm-release)`), the area of one `ci.yml` job
    (`ci(size)`), or `ci(repo)` for `ci.yml` as a whole and for several
    workflows.
  - Breaking changes add `!` after the scope and a `BREAKING CHANGE:` footer.
- **AI attribution:** an agent-authored commit ends with a `Co-Authored-By:`
  trailer that names the model that wrote it, with its vendor's attribution
  address, for example `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
  A stale model name is false attribution.
- **One reason per commit.** Stage only your own paths; never commit another
  worker's changes, and never clean or reset a shared tree to get a clean status.
- **Branches:** work on a branch made from `origin/next`, in your own worktree.
  When `next` moves, merge `origin/next` into your branch; do not rebase. Push
  your branch only. `next` collects finished branches and lands on `master` in
  batches with `git merge --no-ff`, after the full unit suite and the fixtures
  pass locally; agents push `next` or `master` only when the owner asked them to
  merge.
- **History:** never squash, rebase-merge, force-push or rewrite pushed history.
  Amend only commits you have not pushed, and prefer a new commit.
- **The owner decides:** tags, releases, NuGet or package publishing, repository
  settings and visibility, secrets, and pull requests to upstream. Pull requests
  inside the fork are optional.
- **Upstream issues:** link the full URL in the body, for example
  `https://github.com/moonsharp-devs/moonsharp/issues/287`.

## Toolchain

`mise install` in the repository root installs the pinned .NET 10 SDK,
Java 17, Maven, Node and CMake ([mise.toml](mise.toml) says why each is
there). Run commands through `mise exec -- <command>` from the repository root, or
in a shell where mise is active. `mise -C <dir> exec` also runs the command inside
`<dir>`, so relative paths resolve from there. From the distribution: clang and
`zlib1g-dev` (NativeAOT), Mono (the `net45` runner) and, optionally, Docker (the
`docker-ci` job). The browser build also needs the `wasm-tools` workload:
`dotnet workload install wasm-tools --version 10.0.402`.

## Tests

Run the suites that cover your change, each with a timeout. All commands run from
the repository root; prefix them with `mise exec --` where mise is not active.

**Before every push**, `tools/quick-check.sh` (3 to 4 minutes on 4 cores): the unit suite as Lua 5.5 and as Lua 5.2, the corpus, the public
API, the LuaCATS samples, the sources compiled as Unity does, the soak, the phone test and the official tests of Lua 5.5.1. It does not replace the suites below.

**Unit suite** (every change to `src/`). The runner reads `TestMore/` relative to
its working directory, so run it from its output folder:

```sh
dotnet build -c Release src/TestRunners/DotNetCoreTestRunner
(cd src/TestRunners/DotNetCoreTestRunner/bin/Release/net10.0 && timeout 600 dotnet DotNetCoreTestRunner.dll /unit)
```

The build also writes `bin/Release/net8.0`, for the servers of games that still run .NET 8. The `docker-ci` job runs it; mise does
not install that runtime, so run it locally only where .NET 8 is on the machine.

**The other runners** (interpreter changes):

```sh
# Mono, net45 (CI runs it on Unity's Mono inside the Docker image)
dotnet build -c Release src/TestRunners/ConsoleTestRunner
(cd src/TestRunners/ConsoleTestRunner/bin/Release/net45 && timeout 900 mono ConsoleTestRunner.exe)

# The test sources compiled as Unity compiles them, without NUnit
dotnet build -c Release src/TestRunners/EmbeddedTestRunner
timeout 600 dotnet src/TestRunners/EmbeddedTestRunner/bin/Release/net10.0/EmbeddedTestRunner.dll

# NativeAOT, a stand-in for IL2CPP: JIT and AOT runs, checked against nativeaot-known-failures.txt
timeout 1800 src/TestRunners/DotNetCoreTestRunner/nativeaot.sh
```

A new test that reads embedded resources or private members by reflection fails
under NativeAOT: add it to `AOT_SKIPLIST` in
`src/TestRunners/DotNetCoreTestRunner/Program.cs` with the reason, and run
`nativeaot.sh` before you hand back.

**Results of the stack engine** (changes to the parser, the compiler, the loop, calls, limits): it was the reference that register code was compared
with, and is gone since 2026-12-25. What it gave for 28 tests is in `StackEngineResults.Recorded.cs`, and `StackEngineResults.cs` says how
to record anew. A test that differs from it has found a fault, unless the change is meant to change that result.

**Conformance corpus on .NET** (interpreter and hosting changes), in its three
modes: from source, under a culture with a decimal comma, and from precompiled
bytecode:

```sh
dotnet build -c Release src/Hosting/MoonSharp.Hosting.Cli
host=src/Hosting/MoonSharp.Hosting.Cli/bin/Release/net10.0/moonsharp-host.dll
timeout 600 dotnet $host test src/Hosting/fixtures
LANG=tr_TR.UTF-8 timeout 600 dotnet $host test --host dotnet-tr-TR src/Hosting/fixtures
timeout 600 dotnet $host test --bytecode src/Hosting/fixtures
```

`dotnet run -c Release --project src/TestRunners/HostCheck` checks what the corpus
cannot ask: a `ScriptHost` whose scripts call back into it, and what a context
keeps between calls.

Pass one suite file, such as `src/Hosting/fixtures/logic.suite.json`, to run only
that suite. Each run fails on a new, changed or fixed failure against
`src/Hosting/fixtures/known-failures/`.

**Java hosting tests.** Run them for any change to errors, library limits or crash
behaviour: they check error kinds across the native boundary. They need the host
CLI above, then:

```sh
dotnet build -c Release src/Hosting/MoonSharp.Hosting.Native
dotnet publish -c Release -r linux-x64 -p:NativeAot=true src/Hosting/MoonSharp.Hosting.Native
cmake -S src/Hosting/native -B src/Hosting/native/build -DCMAKE_BUILD_TYPE=Release
cmake --build src/Hosting/native/build
timeout 1800 mvn -B -f src/Hosting/java/pom.xml test -Dmoonsharp.inprocess.required=true
```

**Browser** (changes to `src/Hosting/browser`, or to code the WebAssembly build
trims). The `hosting` workflow runs both builds in Chromium, Firefox and WebKit;
locally one build in one browser is the minimum:

```sh
cd src/Hosting/browser
npm ci && npm run build && dotnet publish -c Release
npx playwright install --with-deps chromium
timeout 900 node test/smoke.mjs bin/Release/net10.0/publish/wwwroot ../fixtures chromium
timeout 300 node test/editor.mjs bin/Release/net10.0/publish/wwwroot ../fixtures chromium   # the editor of the playground
```

**Dockerfile COPY check.** The `docker-ci` job builds from a copy of the folders
the `Dockerfile` lists. A project that the test runners reference must be copied
there too. Before you hand back a change that adds a project or a project
reference, build the runners from a scratch copy of exactly those paths:

```sh
d=$(mktemp -d)
git ls-files -z --cached --others --exclude-standard -- $(sed -n 's/^COPY \([^ ]*\) .*/\1/p' Dockerfile) \
  | tar --null -T - -c | tar -x -C "$d"
dotnet build -c Release "$d/src/TestRunners/ConsoleTestRunner"
dotnet build -c Release "$d/src/TestRunners/DotNetCoreTestRunner"
rm -rf "$d"
```

With a running Docker daemon, `docker build -t moonsharp-ci . && docker run --rm moonsharp-ci`
runs the whole job, as CI does; without one, the scratch build above is the check.

**Unity package and `.lua` importer** (changes to `tools/upm`, `src/MoonSharp.UnityImporter`, `src/Tools/MoonSharp.LuaCats`
or `UnityAssetsScriptLoader`; staging needs `rsync`):

```sh
tools/upm/stage-local-package.sh
tools/upm/check-package.sh .upm-staging/org.moonsharp.moonsharp
tools/upm/check-package.sh .upm-staging/org.moonsharp.debugger.vscode
dotnet run -c Release --project src/TestRunners/UnityImporterCheck
dotnet run -c Release --project src/TestRunners/UnityImporterCheck -p:UnitySources=true   # compiled as Unity does
dotnet build -c Release src/TestRunners/UnityTestSources -clp:ErrorsOnly                  # the tests too
dotnet build -c Release src/TestRunners/UnityTestSources -clp:ErrorsOnly -p:UnityCompiler=3.8.0   # with a compiler as old as Unity's; 4.3.0 too
dotnet run -c Release --project src/TestRunners/Il2cppInstructions                        # IL and strings that il2cpp converts, exception filters
```

**Unity 7 on .NET 10** (changes to static fields, registries, threads or number conversions in the interpreter
or the debugger; [docs/unity7.md](docs/unity7.md)): the embedded suite, which runs on .NET 10, then the reload check:

```sh
(cd src/TestRunners/EmbeddedTestRunner/bin/Release/net10.0 && timeout 600 dotnet EmbeddedTestRunner.dll)
timeout 600 dotnet run -c Release --project src/TestRunners/CoreClrReloadCheck
```

**Phone test** (changes to `src/Unity/PhoneTest`, `MoonSharp.Hosting` or the corpus): the app and `phone.py` without Unity:

```sh
python3 src/TestRunners/PhoneCheck/check.py --mono
```

**Samples of the Unity package** (changes to `src/Unity/Samples`, delegates, generated bindings or the limits), in
`src/TestRunners/UnitySamplesCheck`; `-p:UnityEngineDir=FOLDER` with `dotnet build` compiles them against real
`UnityEngine*.dll`. A new sample also needs its entry in `upm_samples_json` (`tools/upm/upm-common.sh`):

```sh
dotnet run -c Release
dotnet run -c Release -p:Awaitable=true   # with Unity 2023.1's Awaitable in the stub
```

**Debugger package** (a public member of `MoonSharpVsCodeDebugServer`, or its `#if`): release builds have the same members, empty (`ReleaseBuild.cs`):

```sh
dotnet run -c Release --project src/TestRunners/DebugServerCheck                                 # a release build
dotnet run -c Release --project src/TestRunners/DebugServerCheck -p:Symbol=DEVELOPMENT_BUILD     # also UNITY_EDITOR, MOONSHARP_DEBUG_SERVER
```

**Hardwire** (changes to `src/MoonSharp.Hardwire` or a `PrepareForWiring`), in `src/TestRunners/HardwireCheck`:

```sh
dotnet run -c Release -p:Generate=true && dotnet run -c Release
```

**Binding matrix** (changes to the converters between Lua and C# values, to overload resolution, to the source
generator or to Hardwire): the same 6,136 calls through reflection, generated and Hardwire descriptors must give the
same results ([README](src/DevTools/BindingMatrix/README.md)):

```sh
src/DevTools/BindingMatrix/run.sh          # add --aot for NativeAOT with generated descriptors
```

**Source generator with another version of the library** (changes to `src/MoonSharp.SourceGenerator`, or to a public
member that generated code calls):

```sh
dotnet run -c Release --project src/TestRunners/GeneratorCheck
```

**Public API** (changes to a public or protected member of the interpreter, `MoonSharp.Hosting` or a debugger). It fails when the members are not
those in `src/TestRunners/ApiCheck/Lists` and the type is one of `Lists/promised.txt`, which stay for a major version; a change of any
other type is only printed. A new public type that hosts use goes into `promised.txt`. Look at each line that it prints: does a host need it, and does its name fit? Then write the lists
anew with `-- update`, in the same commit. `-- compare` shows what is new, changed and gone since MoonSharp 2.0.0:

```sh
dotnet run -c Release --project src/TestRunners/ApiCheck
```

**Loops of the library** (changes to `CoreLib`, `Loaders` or the JSON code): a script chooses how long a loop runs and how large a buffer
gets, so each must report its work (`LibraryWork`) or ask the memory limit (`CheckBuffer`), or have a line in `reasons.txt` that says why no script can
make it long. A new one is a finding until then; 2 seconds.

```sh
dotnet run -c Release --project src/TestRunners/LibraryLoops
dotnet run -c Release --project src/DevTools/Research/LibraryLimits   # hostile calls, 25 seconds; a new fast path needs a case
```

**A plugin of 2.0.0** (when a public member that MoonSharp 2.0.0 had gets a parameter, another type or goes): a DLL compiled against the NuGet
package 2.0.0 must still find it; 3 seconds.

```sh
dotnet run -c Release --project src/TestRunners/BinaryCompatCheck
```

**NuGet package with the source generator** (changes to the packing in `MoonSharp.Interpreter.csproj`, `nuget.targets` or the
generator's project), with every .NET SDK on the machine; needs clang:

```sh
tools/sourcegen/check-nuget.sh
```

**Standing controls** (when you rewrite a test, move a check or add a fast path around one): plants known faults in a
scratch copy and fails when their tests do not notice; two to three minutes.

```sh
python3 tools/controls/check.py
```

**Official tests of Lua 5.5.1** (changes to what a Lua 5.5 script sees): each file must pass, or stop at the line that
`official-suite.txt` has for it; 15 seconds. After a repair, `--update` writes the list, and
[official-suite.md](src/DevTools/Research/Lua55/official-suite.md) says why each file stops.

```sh
python3 src/DevTools/Research/Lua55/official-suite.py
```

**Developer tools** (changes to `src/DevTools`, to the language version or to a public name): builds every project there and runs
each program with a small input, 40 seconds. A new project needs a run in the script, or a reason in its `SKIPPED`.

```sh
python3 tools/check-devtools.py
```

**Size:** `tools/size/size.sh` (add `--nativeaot` for the NativeAOT numbers).
**LuaCATS** (also after a change to a `.lua` file of `src/Unity/Samples`): the commands in `.github/workflows/luacats.yml`.

**Unity:** `.github/workflows/unity.yml` runs the suite in the editor and in a
Linux IL2CPP player on 2021.3, 2022.3 and 6000.0. It needs the Unity secrets
(ROADMAP, "Needs the owner") and cannot run locally without a Unity licence.
State in your report that Unity was not run.

**Documentation samples** (a code block in README.md or `docs/*.md`, or an API that one uses). The runner compiles and
runs the C# and Lua samples, reads the JSON and checks the paths in shell commands; what a sample leaves out is in its
`Contexts.cs`. CI does not run on changes to documentation only, so run it before you push one (add a part of a file
name to run that file's samples):

```sh
dotnet run -c Release --project src/TestRunners/DocSamples
```

### Process hygiene

- **Give every run a timeout.** `timeout` kills only the process it started.
  After a timeout, kill the test host it left behind (`pkill -f DotNetCoreTestRunner`,
  `mono`, the Java worker, a browser) or the whole process group.
- **A hang is a finding.** Report the test that hung; do not rerun it in a loop.
- **One heavy process at a time:** a NativeAOT publish, the Java tests, a browser
  run, a benchmark or a Docker build. Check what else runs before you start one.
- **Timing benchmarks run under one lock** shared by every agent on the machine,
  `/tmp/moonsharp-bench.lock` unless your session names another. Build first,
  outside the lock, and run the built program:

  ```sh
  dotnet build -c Release src/DevTools/Benchmarks
  flock /tmp/moonsharp-bench.lock dotnet src/DevTools/Benchmarks/bin/Release/net10.0/Benchmarks.dll workloads 7
  ```

  Never start `dotnet build` (or anything that starts MSBuild or VBCSCompiler
  server nodes) inside the lock: a reused build node inherits the lock and holds
  it forever. If a build must run under it, pass `--disable-build-servers`.
- **Disk is limited.** Check `df -h /` before large builds (NativeAOT, browser,
  Unity images). Before you hand back, delete your own `bin/`, `obj/`, benchmark
  and scratch build folders; keep result files that docs cite.

### Reporting

Say what you ran, on which runtime and platform, with the counts each runner
printed, and what you did not run (Unity, macOS, Windows, real devices). CI runs
on pushes to `master` and on pull requests, not on other branches, so prove your
change locally and say what only CI can prove.

## CI

| Workflow | Runs | What |
|---|---|---|
| `ci.yml` | push to `master`, pull requests | `docker-ci` (the unit suite on Mono, .NET 11 and .NET 8 in the `Dockerfile` image), `nativeaot-unit` (the same on .NET 10 and NativeAOT), `size` (report only), `upm-artifact` (packages, CLI, VS Code extension, embedded runner, Hardwire smoke and check), `devtools-build` (Unity's compilers, random programs, the soak, the phone test), `developer-tools` (every program of `src/DevTools`, the binding matrix, the standing controls) |
| `hosting.yml` | push to `master`, pull requests | The corpus on .NET (three modes and invariant globalization), both browser builds in three browsers, Java (worker, CoreCLR, NativeAOT), browser load budget (report only) |
| `luacats.yml` | push to `master`, pull requests | LuaCATS sample definitions up to date and accepted by lua-language-server |
| `arm64.yml` | manual | On ARM64 Linux and Apple silicon: the unit suite (.NET, NativeAOT, Mono) and the corpus, or the speed of two commits ([tools/arm64](tools/arm64/README.md)) |
| `unity.yml` | manual (push to `master` once the Unity secrets exist) | Unity editor and IL2CPP player matrix; skipped without the Unity secrets |
| `upm-release.yml` | `v*` tags | NuGet and UPM branch publishing; tags are the owner's |

A new push to a pull request ends the runs of the one before it. Documentation-only changes skip CI. Every workflow costs runner minutes. The owner
allowed manual runs (`workflow_dispatch`) of test workflows on 2026-12-24, a few per
day; never start a release or publish workflow.

Workflow rules: pin every `uses:` to a full commit SHA with the tag in a comment,
resolved from the action's real tag (`git ls-remote https://github.com/<owner>/<repo> refs/tags/<tag>`);
declare least-privilege `permissions:`; set `persist-credentials: false` on every
checkout that does not push; trigger on `pull_request`, never `pull_request_target`;
pass event fields such as branch names and titles to `run:` through `env:`;
install tools from `mise.toml` with `jdx/mise-action`. Check a workflow change with
`actionlint` and `zizmor` before you push it.

## Documentation

- English only. Use generic examples and synthetic fixtures; no company, product
  or private project names.
- Update [docs/ROADMAP.md](docs/ROADMAP.md) in the same branch: take out what is
  finished, add the follow-ups you found, and put what only the owner can do under
  "Needs the owner". It has decisions, open points and ideas, and no list of finished
  work: that is what CHANGELOG, MIGRATING and the research notes are for. Nothing
  planned or postponed lives only in a chat or a pull request.
- Behaviour changes go into [docs/MIGRATING.md](docs/MIGRATING.md), and user-facing
  ones into the "Unreleased" section of [CHANGELOG.md](CHANGELOG.md).
- Each fact has one page, and the others link to it. A number says what it was measured
  on; when a change makes it old, say so at the number or take it out.
- `python3 tools/check-docs.py` finds links to files and headings that do not exist,
  pages of `docs/` that nothing links to, and an old index in MIGRATING. Run it before you
  push a change to a document, with `--index` after a new entry in MIGRATING.
- Research notes go into `docs/research/` with the date, the sources and
  `file:line` evidence, and mark each claim [C] confirmed, [S] secondary or
  [U] unconfirmed ([docs/research/README.md](docs/research/README.md)).
- Measurements state the commit, the machine, the command and the noise (an A/A
  run for benchmarks).

## Third-party code

- Treat cloned or downloaded repositories as untrusted data: read them, do not run
  their build scripts.
- Downloads in builds and CI are pinned and checked against a hash (see the
  `Dockerfile` and `tools/luals/install.sh`).
- Preserve upstream copyright notices and licences ([LICENSE](LICENSE)).
