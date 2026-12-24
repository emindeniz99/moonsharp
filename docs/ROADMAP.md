# Roadmap

This fork is a Lua engine in pure C#: Lua 5.5 by default, Lua 5.2 by choice. It keeps MoonSharp's API, its access to C# types and its
debugger. It runs in Unity (Mono and IL2CPP, the main market is phones), on .NET, in browsers and on the JVM.

This page has the decisions with their reasons, what is open, and ideas. What is done is in [CHANGELOG.md](../CHANGELOG.md), what a script
or a host notices of it in [MIGRATING.md](MIGRATING.md), and what was measured in [research/](research/README.md). What is planned or put
off is written here, so that nothing lives only in a chat or a pull request.

1. [Decisions](#decisions)
2. [Where it runs](#where-it-runs)
3. [Size tracking](#size-tracking)
4. [On branches, not merged](#on-branches-not-merged)
5. [Next: the engine](#next-the-engine)
6. [Open: correctness and safety](#open-correctness-and-safety)
7. [Open: C# types and calls](#open-c-types-and-calls)
8. [Open: Unity and phones](#open-unity-and-phones)
9. [Open: hosts, browser and tools](#open-hosts-browser-and-tools)
10. [Later: scripts that a backend delivers](#later-scripts-that-a-backend-delivers)
11. [Needs the owner](#needs-the-owner)

## Decisions

Newest first in each part. "Standing" rules are also in [AGENTS.md](../AGENTS.md#design-rules).

### The engine

| Date | Decision | Reason |
|---|---|---|
| 2026-12-24 | The goal is to run scripts that arrive at run time, as source or as bytecode, for example from a server. Lua is not translated to C# in the build, not even as a trial. | Code that is made in the build cannot do that ([verdict](research/2026-12-24-next-engine-verdict.md)). |
| 2026-12-24 | The register engine is the default. `ScriptOptions.RegisterVm = false` turns it off, and CI keeps running the stack engine. This replaces "not now" of 2026-10-29. | It passes every suite in both versions of Lua, and nine game programs take 0.65 to 0.72 of the stack engine's time as IL2CPP code ([plan](research/2026-12-24-register-engine-plan.md#the-way-to-the-default)). |
| 2026-12-24 | A debugger runs stack code. Debugging on register code itself (decided on 2026-10-29) waits until the stack code is to go. | While the stack code exists it brings the user nothing ([plan](research/2026-12-24-register-engine-plan.md#the-way-to-the-default)). |
| 2026-12-24 | Lua 5.5 is the default, Lua 5.2 is one setting. This replaces "64-bit integers are a library type" of 2026-10-28; that type stays for Lua 5.2 scripts ([int64.md](int64.md)). | A 5.2 script pays almost nothing for it, and a new script gets integers ([lua-5.5](research/2026-12-24-lua-5.5.md)). |
| 2026-10-29 | A value takes 24 bytes in a table. A 16-byte value is not tried yet. | Tables of fractions, strings and tables shrank by a third, tables of small integers grew to 1.9 times. The smaller value costs a type test at every read ([row A](research/2026-12-24-next-engine-verdict.md)). |
| 2026-10-28 | Modernise MoonSharp in place, one measured step at a time, and do not start again from Lua-CSharp. | Lua-CSharp cannot call C# types that you do not own, and had no debugger and no synchronous coroutines. |
| standing | Safe C# only, no `unsafe` and no `Unsafe`. Public Unity mechanisms only. | A bug must stay an exception and not become memory corruption. The `Unsafe` package also fails to load in some Unity 6 setups ([Lua-CSharp#337](https://github.com/nuskey8/Lua-CSharp/issues/337)). |

### The language and its library

| Date | Decision | Reason |
|---|---|---|
| 2026-12-22 | Error positions keep MoonSharp's format, `script:(3,5-9): message`. `ScriptOptions.UseLuaErrorLocations` gives Lua's, `script:3: message`. | Hosts read the format, and the columns help. |
| 2026-12-22 | A number prints enough digits to read it back, also in Lua 5.2, which prints 14. In a Lua 5.2 script `string.char` takes codes above 255. | Lua 5.5 and Luau print them too; strings are UTF-16. |
| 2026-10-28 | Where MoonSharp differed from Lua without a reason, it follows Lua, also when that breaks a script. Each change is in MIGRATING.md. | Breaking changes are allowed when they buy speed or correctness. |
| 2026-10-28 | `pairs` goes in the order in which keys were added. | It costs 0.7% ([measured](research/table-order.md)), and JSON keeps its order from run to run. |
| 2026-10-28 | `sin`, `cos`, `exp`, `log`, `pow` and `^` use the platform's maths library, so their last bit may differ between platforms. | `+ - * /`, `sqrt` and `floor` are exact everywhere. Nobody has met a problem that a library of our own would solve. |
| 2026-10-28 | Functions that the VM calls without a frame may be missing in a traceback while they run, and closures without captured variables may be one object. | Each buys speed and changes no result. |

### C# and scripts

| Date | Decision | Reason |
|---|---|---|
| 2026-12-24 | A type that derives from a class of Unity or Godot does not show scripts the inherited members that reach C# by a name in text, nor the static ones ([MIGRATING](MIGRATING.md#scripts-do-not-see-what-unitys-classes-call-by-name)). | `hero:SendMessage("Secret")` ran private methods. |
| 2026-12-22 | No cache that gives the same C# object the same userdata, not even as an option. | It saves 56 bytes for a known object, and a new one takes 1.7 to 2.1 times as long ([measured](research/2026-12-22-userdata-identity-cache.md)). A host that passes one object often keeps its `DynValue`. |
| 2026-10-29 | A callback that the host wrote gets a new `ScriptExecutionContext` for each call. `CallbackFunction.UsesArgumentsOnlyDuringCall` is off until the host sets it. | A host that keeps its context must never see another call's data. The price is 48 bytes a call. |
| 2026-10-28 | Hosts register the types that scripts may use; nothing registers itself. Generated bindings register when the host calls `RegisterAll()`. | A downloaded script must not reach other native APIs. |
| 2026-10-28 | The source generator references Microsoft.CodeAnalysis 3.8 and is an `ISourceGenerator`. | One build has to load in every supported editor ([source-generator.md](source-generator.md#roslyn-version)). |
| 2026-10-28 | Scripts see static members of base classes, but not those of `object`, `ValueType` and `Enum` ([#175](https://github.com/moonsharp-devs/moonsharp/issues/175)). | As in C#, without `Equals` and `ReferenceEquals` in every list. |
| 2026-10-28 | Per-script type registries ([#181](https://github.com/moonsharp-devs/moonsharp/issues/181)) are put off. | A large change of the static `UserData` API that nobody needs today. |

### Hosts and the browser

| Date | Decision | Reason |
|---|---|---|
| 2026-12-24 | What we ship and run is on .NET 10. The library stays `netstandard2.0` and `net45`, and the unit suite also runs on .NET 8. | .NET 8 and 9 get no security fixes since 2026-11-10. Game servers will run .NET 8 for a while. |
| 2026-10-29 | The browser package has two builds: interpreted (the default) and AOT, for pages that run heavy scripts. | The first load matters most; the AOT build runs Lua 2.6 to 6 times faster and is twice as large ([hosting.md](hosting.md#two-browser-builds)). |
| 2026-10-29 | The first load of the browser build is accepted as it is. `InvariantTimezone` stays off. This replaces the target of 2026-10-28, under 5 s on a mid-range phone with slow 4G. | No .NET WebAssembly build reaches 5 s there ([hosting.md](hosting.md#the-5-s-target)). `os.date` has to give the user's local time. |
| 2026-10-28 | JSON for JavaScript carries 64-bit integers as text; hosts that ask for it get all digits. | JavaScript numbers are exact up to 2^53. |

### How we work

| Date | Decision | Reason |
|---|---|---|
| 2026-10-29 | Size and load time are reported and warned about. They never fail CI. | The owner follows the size and does not want it to hold work up. |
| 2026-10-28 | No unnecessary code: nothing speculative, no unused helpers. A change reports the size of the DLL before and after. | The size of an APK or IPA matters to mobile games. |
| 2026-10-28 | Work collects on `next` and lands on `master` in batches with `git merge --no-ff`. | Fewer CI runs. |
| 2026-10-28 | Tools are pinned in `mise.toml`; clang and zlib come from the distribution. | Local and CI builds use the same versions. mise has clang only through conda, whose files fail the NativeAOT link. |
| 2026-10-28 | No pull requests to the original project without the owner's approval. | The owner's call. |
| standing | A performance change carries numbers from before and after. A fix carries a test that fails without it. | [upstream.md](upstream.md#rules-for-changes) |

## Where it runs

| Target | State |
|---|---|
| Unity 2021.3, 2022.3 and 6, IL2CPP | A benchmark ran in an Android player in October 2026 ([comparison](comparison-xlua-ng.md)). **Neither the tests nor today's engine have run in a player or an editor.** Without the engine, on Linux x64, the suite runs as IL2CPP code of 2021.3, 2022.3 and 6000.0, with register code and both versions of Lua: about 2,260 tests pass and 2 to 4 fail, for reasons outside the library ([numbers](research/2026-12-24-incremental-collector.md#result), [reasons](research/2026-12-24-il2cpp-older-unity.md#result)). On emulated ARM64 6 of 2,007 failed, before the register engine ([ARM64](research/2026-12-24-il2cpp-arm64.md)) |
| Unity 7 (CoreCLR, .NET 10, C# 14) | Not run in an editor. Code reload and play mode without a reset of static fields are checked on plain .NET 10 in CI ([unity7.md](unity7.md)) |
| .NET 8, 10 and 11; Mono (`net45`) | The unit suite runs on each in CI |
| NativeAOT on .NET 10 | The unit suite runs in CI on Linux x64. On ARM64 Linux it passes; on ARM64 macOS .NET itself loses numbers after a caught error ([note](research/2026-12-24-nativeaot-arm64-doubles.md)) |
| ARM64: Linux server, Apple silicon | The suites and speed tests of [tools/arm64](../tools/arm64/README.md), started by hand |
| Browser (.NET WebAssembly) | Both builds run the corpus in CI in Chromium, Firefox and WebKit. No real phone and no Safari |
| Java 17 and later | The worker process, and in process on Linux x64, both in CI ([hosting.md](hosting.md)) |

## Size tracking

| What | Where |
|---|---|
| `MoonSharp.Interpreter.dll`, `netstandard2.0` Release, as `tools/size/size.sh` builds it | Job `size` of `ci.yml`. It warns when the size is more than 512 bytes away from `tools/size/interpreter-dll.baseline` |
| What MoonSharp adds to a NativeAOT program: `tools/size/probe` against `tools/size/hello` | The same job, a report without a baseline |
| What MoonSharp adds to a Linux IL2CPP player, for each Unity version: `src/Unity/SizeProbe` | `unity.yml`. **Not run yet**, it needs the Unity secrets |

| branch `fix/upgrade-from-2` | What `docs/upgrade-from-2` found for the code. A DLL compiled against 2.0.0 and not compiled again runs: the five methods that got an optional parameter (`Script.Dump`, `SerializeObjectToDynValue`, `DoStringAsync`, `DoStreamAsync`, `DoFileAsync`) have their old signature too, hidden from the editor's list; `src/TestRunners/BinaryCompatCheck` compiles a plugin against the NuGet package 2.0.0 and runs it with this library in CI (3 seconds; without the overloads: `MissingMethodException` for `Script.Dump`). Size 704,512 bytes, +512. MIGRATING has an entry for what the original changed between 2.0.0 and the fork's base. The study is kept: `src/DevTools/Research/UpgradeFrom2` with `run.sh` and its six outputs. Open, with the session that does number texts: Lua 5.2 mode prints `100 * 1.1` as `110.00000000000001` on every runtime; when it prints `110` again, the first row of part 2 of [upgrading.md](upgrading.md) goes. |
| branch `chore/quick-check` | [src/DevTools/README.md](../src/DevTools/README.md): which developer tool answers which question, with a command that ran for each. The switch to Lua 5.5 had broken four of them unseen (the self-check of Benchmarks, TrimTest, Interop and the debugger fuzzer); repaired. |
| branch `chore/quick-check` | `tools/quick-check.sh`, 3 to 4 minutes to run before every push: the checks that found most red CI runs of 2026-12-24. All suites of AGENTS.md take 22 minutes one after another. `docker-ci` is two jobs, Mono and .NET, because it was the longest at 8 minutes. |
| branch `research/debugger-traps` | [research/2026-12-24-debugger-traps.md](research/2026-12-24-debugger-traps.md): what an attached VS Code debugger costs, measured with `src/DevTools/Research/Debugger/cost.py` as NativeAOT code and on Mono, stack and register engine. Attached, with or without a client or a breakpoint: 6 to 12 times the time; a conditional breakpoint in a hot line 15 to 25 times; with `Script.DebuggerEnabled = false` nothing. The register engine keeps none of its gain while attached. A third to two thirds of the time is one array per instruction (branch `perf/debugger-no-copy` removes it: 9.5 times becomes 4.6). Also: what breakpoints as traps and a stop that suspends a script would take. The host of the debugger tools compiles again (`GetSessionsByPortAndName` is gone since `530aac2d`). Not measured: Unity, IL2CPP. |
| branch `perf/debugger-no-copy` | With a debugger attached the loop made an array of one instruction for every instruction, to run its plain opcode: 448 bytes for one pass of a small loop. Now the copy is a local variable of the loop. "Client, no breakpoint" of `src/DevTools/Research/Debugger/cost.py` (branch `research/debugger-traps`), loop, calls, tables: 1.318, 0.324, 1.101 s to 0.725, 0.231, 0.339 s as NativeAOT code (9.5 to 4.6 times no debugger), 2.226, 0.485, 0.830 s to 1.173, 0.285, 0.529 s on Mono. Without a debugger nothing moved beyond the noise of an A/A run. A budget test keeps it at no garbage. Size unchanged, 704,000 bytes. Not measured: IL2CPP, where each collection stops the game. |
| branch `ci/shorter-phone-check` | `PhoneCheck` takes 41 to 44 s instead of 93 with the same 38 checks and 18 tests: the app's three starts are processes of their own beside each other, as are three groups of the tests of `phone.py`, and the benchmarks, whose times nobody reads there, run for 1 ms at a time instead of 40. |
| branch `ci/shorter-hosting` | `hosting.yml` took up to 10 minutes in one job. Now .NET with Java, the interpreter build for browsers and the AOT build are three jobs, and the three browsers of a build run beside each other. Two cases of `memory-limit.suite.json` took most of the time of that suite in a browser: 40 MB of garbage instead of 200, and a result of 20 MB in half a million pieces instead of 50 MB in four million. |
| branch `docs/upgrade-from-2` | [upgrading.md](upgrading.md): one page for a game that comes from MoonSharp 2.0.0, found by doing it and not from MIGRATING. The 32 tutorials of the original and a host of 400 lines with a script of 120 ran on the NuGet package 2.0.0 and then on this library, on Mono and .NET 10, as Lua 5.2 and as Lua 5.5: of 233 lines of output 164 and 134 are the same. Two members did not compile (`MoonSharpVsCodeDebugServer.Current`, `IDebugger.Update`). What MIGRATING does not have, because the original changed it after 2.0.0 and before the fork: a fraction for an `int` is rounded and no longer cut off, strings compare by their characters, a number outside `byte` is an error. Found for the code, not repaired: a DLL compiled against 2.0.0 gets `MissingMethodException` for `Script.Dump(function, stream)`, `SerializeObjectToDynValue` and `DoStringAsync`, which got an optional parameter where an overload would have kept them. Not done: Unity. |
| branch `ci/shorter-run` | `ci.yml` took 23 minutes and 40 seconds, of them `docker-ci` 17.6. The unit suite on .NET 10 ran twice: now only in `nativeaot-unit`, which needs it to compare with. `upm-artifact` and `devtools-build` no longer wait for `docker-ci`; a release takes artifacts only from a run in which all jobs passed, as before. A new push to a pull request ends the runs of the one before it. |
| branch `test/faster-suite` | The unit suite on Mono takes 2.7 minutes instead of 6.3 on an idle machine. `MemoryLimit_EveryNewStringOfTheLibraryCounts` stops after 100 caught limit errors instead of about 99,970 (158 s, now 3), `Lua55_NoLuaCodeRunsAfterAStopByTheHost` stops at 24 looks of the handler instead of 40 instruction counts (27 s, now 4), and four other tests repeat less. Each planted fault that the old tests noticed the new ones notice too. |
| branch `feat/await` | A script waits for C# work ([await.md](await.md), design in [research/2026-12-24-await.md](research/2026-12-24-await.md)): a method, delegate, callback or generated binding that returns `Task`, `Task<T>` or anything with `GetAwaiter` (`ValueTask`, Unity's `Awaitable`, UniTask, found by pattern, no reference) stops the script at the call and goes on with the result; `DoStringAsync` and `CallAsync` run it on the caller's thread with a `CancellationToken`, or the game's loop resumes the coroutine. A wait is a forced yield, so the instruction loop has no new instruction and no new check. No garbage for a task that is done, 80 bytes for a wait; the DLL grew by 9,728 bytes to 620,544. Tests on .NET 10, Mono, NativeAOT and the embedded runner, Hardwire and the source generator; a fourth sample in the Unity package on a stub with `Awaitable`. Breaking: the `...Async` methods no longer use the thread pool. Not run in Unity or on IL2CPP |
| branch `fix/unity-async-overloads` | Unity's C# compilers refused `CallAsync(token)` and `ResumeAsync(token)` without Lua arguments (CS0121 between the two overloads with `params`; Roslyn 3.8 to 4.8 refuse, 4.11 and the SDK's take it), which stopped the test sources in Unity 6000.0 and no job here. Three overloads without `params`; `NoArgumentOverloadTests` calls every such pair without arguments. The gap: `UnityTestSources`, `UnitySamplesCheck` and `UnityImporterCheck` take `-p:UnityCompiler=VERSION` (`src/TestRunners/UnityCompiler.props`, Microsoft.Net.Compilers.Toolset from NuGet), and CI builds them with 3.8.0 and with 4.3.0 too, the compiler of Unity 6000.0.85f1 (file version 4.300.122.52613 of its csc.dll). The doc samples were compiled with Roslyn 3.8 already. Control: without the overloads both versions stop at `AwaitEdgeTests.cs(90,35)`. Unity 2021.3 has 3.9.0 (file version 3.900.21.12008), one above our floor. 2022.3.62f3 has the same 4.3 as 6000.0. |
| branch `feat/frame-scripts` | A script over many frames without C# tasks ([frames.md](frames.md)): `routines.lua`, a scheduler of 150 lines of Lua in the new sample "Scripts over many frames" (`src/Unity/Samples/Routines`), with `routines.start(f, owner)`, `wait(seconds)`, `wait_until(condition)`, `routines.stop(owner)` and one `routines.update(dt)` in a frame; nothing in the library. 0 bytes in a frame where the scheduler of `careful.lua` has 54.7 (`FrameGarbage`, .NET 10), since a function that has ended leaves its coroutine to the next start. `UnitySamplesCheck` plays the sample and the scheduler in both Lua versions. Found on the way and fixed in the interpreter: a coroutine of such a scheduler that waits for a task now fails in its own line instead of breaking the scheduler in every frame. Not run in Unity. |
| branch `docs/first-game` | A new user's game once more, with all of 2026-12-24 in: a tower, waves and a shop in 54 lines of Lua and 117 of C#, written from README, game-start.md and frames.md only, played without Unity on the stub. It ran at the first try. Repaired: a script loaded again left the old functions waiting beside the new ones, and no page said so ([frames.md](frames.md#a-new-version-of-the-script)); `wait_until(door.Open)` waited one frame and said nothing; a wait in a function that C# calls, or `routines.start(waves())`, failed in a line of `routines.lua`; the C# samples of frames.md had no `using MoonSharp.Interpreter`; the README's Unity part had no call from C# into a script. `routines.lua` now gives each of these an error in the game's line; still 0 bytes in a frame. Samples 541 checks (553 with lua-language-server), doc samples of frames.md and README pass. |
| [#1](https://github.com/emindeniz99/moonsharp/pull/1) | A `Script` stays usable after a failed call or a stack overflow. |
| [#2](https://github.com/emindeniz99/moonsharp/pull/2) | Benchmarks: lifecycle, hot calls, A/B builds, native-Lua workloads. |
| [#3](https://github.com/emindeniz99/moonsharp/pull/3) | VM stacks grow on demand: `new Script()` 2.32 MB to 182 KB, a coroutine 2 MB to 2.9 KB. |
| [#4](https://github.com/emindeniz99/moonsharp/pull/4) | JSON numbers, string case and string order no longer depend on the process culture. |
| [#5](https://github.com/emindeniz99/moonsharp/pull/5) | Hosting: JSON host contract, browser build with a TypeScript API, Java worker, shared fixtures. |
| [#6](https://github.com/emindeniz99/moonsharp/pull/6) | Binary dumps keep source locations. |
| [#7](https://github.com/emindeniz99/moonsharp/pull/7) | Baseline measurements, upstream tracking, comparison with native Lua. |
| [#8](https://github.com/emindeniz99/moonsharp/pull/8) | The `io` module works on browser WebAssembly; trimmed apps keep the standard library. |
| [#9](https://github.com/emindeniz99/moonsharp/pull/9) | This roadmap. |
| branch `fix/aot-interop` | The unit suite runs as a NativeAOT executable in CI, against a known-failures file in both directions. Its first run failed 58 of 761 tests; fixed: NativeAOT detected as AOT, enum values without `Enum.GetValues`, `List`/`Dictionary` constructors and registered types' members kept for trimmed apps (`[DynamicDependency]`, `[DynamicallyAccessedMembers]`), generic extension overloads that cannot be instantiated skipped, property accessors rethrow their own exception in reflection mode, a repeated `RegisterType` builds no descriptor (`new Script()` 166 to 69 KB on NativeAOT, 92 to 70 KB under JIT). |
| branch `ci/unity-matrix` | Unity CI matrix (`.github/workflows/unity.yml`): 2021.3, 2022.3 and 6000.0, editor (Mono) and Linux IL2CPP player, each compared test by test with the .NET run. The test sources compile without NUnit (`src/TestRunners/EmbeddedTestRunner`, run on every push) and the fixtures are found by reflection, so no list can miss one. Exceptions from reflection calls keep their type. The UPM package requires 2021.3. |
| branch `feat/conformance-corpus` | Cross-host conformance corpus: 225 cases in 8 suites (numbers, strings, patterns, tables, errors, JSON, int64, logic) run by the .NET CLI (also from precompiled bytecode and under a decimal-comma culture), Chromium and the three Java transports, each checked against its own known-failures file in both directions. `moonsharp-host compile` writes bytecode with source locations; every transport can create int64 contexts. See [src/Hosting/fixtures/README.md](../src/Hosting/fixtures/README.md). |
| branch `feat/exact-int64` | Exact 64-bit integers: opt-in `int64`/`uint64` values (`CoreModules.Int64`), CLR `long`/`ulong` in both directions (`ScriptOptions.ExactInt64Interop` for CLR to Lua), exact JSON on request. See [int64.md](int64.md). |
| branch `perf/struct-values` | Struct call frames in a growable array; locals in a window of the value stack; Lua-style open/closed upvalues (closed on block exit, return, errors and coroutine recycling); values as an internal 24-byte struct (`LuaValue`) on the stack, in locals and upvalues, with `DynValue` (now 40 bytes) created only where a value leaves the VM. Zero bytes per iteration for empty_loop, function_call, int_math, float_math, fib and table_array_read (were 48 to 576). A/B against `next`, median of 21 interleaved rounds: Fib20 0.62x time, SumLoop100K 0.53x, CallEligibility 0.90x, StringFormatMix1K 1.10x (arguments of C# functions are now materialised). `Closure.SetUpvalue` added; see [MIGRATING.md](MIGRATING.md). |
| branch `perf/table-array-part` | Tables store integer keys 1..n in an array part and every other key in one compact hash part kept in insertion order, so `pairs` and JSON keep their order (decision above). Every dead key is forgotten at the next insert and hosts no longer see keys set to nil; upstream #308, #315 and PR #179 fixed. Against `next` with struct values (A/B, 21 rounds): `table_array_insert` 0.51, `record_build_read` 0.62, `gc_small_tables` 0.69, `table_sort_52` 0.74 (allocation 60 KB to 19 KB), `table_insert_len_10k` 0.79, `hash_delete_reinsert` 0.83, reads and `pairs` 0.93-1.02. Retained bytes per table: `{}` 264 to 136, 4 string keys 975 to 455, 16 array items 2407 to 287. See [MIGRATING.md](MIGRATING.md). |
| branch `perf/compiler-fusion` | Fewer instructions per operation (PLAN A16). A numeric `for` iteration ends with one `ForLoop` instruction (was 5). A pass after each compile (`InstructionFusion`) rewrites the first instruction of a comparison feeding an `if`/`while` branch (`JLt`..`JNe`) and of arithmetic on locals and number constants, with an optional store into a local (`AddF`..`PowF`); the rest of each sequence stays in place, so numbers and strings take the fused path and everything else (metamethods, coercion, errors, a debugger) runs the unfused code. Dumps are format 0x154/0x153; 0x152/0x151 still load and are fused on load. `goto` out of a `for` loop no longer leaves the loop's values on the stack. `workloads 7` against `next` a157f5c (with the inline caches; ns, better median of two runs each): empty_loop 31.5 to 7.6, int_math 103 to 44, float_math 178 to 71, fib_recursive 78 to 54 us, function_call 164 to 119, table_array_read 185 to 74; `ab` (15 rounds; A/A 0.97-1.01 on these rows): SumLoop100K 0.42, Fib20 0.73, TableInsertLookup1K 0.79. Interpreter DLL (netstandard2.0 Release) 423,936 to 429,568 bytes (+5.5 KB). See [MIGRATING.md](MIGRATING.md). |
| branch `feat/luacats-generator` | LuaCATS definitions generated from the registry and globals of a configured `Script` (`src/Tools/MoonSharp.LuaCats`, `moonsharp-luacats` CLI with `--check`), checked with lua-language-server 3.19.1 in a new workflow. Explicit registration for mobile hosts documented and tested; no runtime change was needed. See [luacats.md](luacats.md) and [registration.md](registration.md). |
| branch `feat/source-generator` | A Roslyn source generator writes userdata descriptors at compile time for `[MoonSharpUserData]` types and types listed with `[assembly: MoonSharpUserDataTypes]`: typed argument and result conversion, one `switch` per type, structs changed in place, per-member reflection fallback with a diagnostic, explicit registration (`GeneratedUserData.RegisterAll()`). Shipped in the UPM package. Results and error texts match reflection in the parity suite, and 20 interop fixtures pass on generated descriptors. See [source-generator.md](source-generator.md). |
| branch `feat/hosting-hardening` | Per-call instruction and time limits in the hosting contract (`instructionLimit`, `timeLimitMs`, error kind `interrupted`) on the CLI worker, the browser and Web Worker API, the Java worker, pool and both in-process backends; `limits` and `time-limit` corpus suites (244 cases on every host). The JVM crash probes rerun: recursion through `gsub` or `sort` callbacks is a "C stack overflow" error on CoreCLR and NativeAOT in process (it used to end the JVM), an endless loop with a limit returns `interrupted` in 22–126 ms, and an allocation without bound is a `host` error once `DOTNET_GCHeapHardLimit` caps the .NET heap. In process becomes a supported option; the worker stays the default ([hosting.md](hosting.md)). The corpus also runs in Firefox 155 and WebKit 26.6 (245/245 each), and a first-load budget check (`budget.json`, `test/budget.mjs`) reports bytes, desktop start and a slow-4G phone model in CI; the download fell from 1,948,632 to 1,774,807 bytes brotli (no `System.Text.RegularExpressions`, interpreter trimmed through its descriptor). |
| branch `fix/interop-decisions` | The owner's interop decisions: a fractional number picks a floating-point overload and the overload cache tells whole from fractional numbers ([#293](https://github.com/moonsharp-devs/moonsharp/issues/293); `overload_call` interop workload B/A 0.95 to 0.98 against `next` after the struct-value merge, inside noise); an exact type match beats a custom converter ([#294](https://github.com/moonsharp-devs/moonsharp/issues/294)); derived types expose their base classes' static members, except those declared in the core library ([#175](https://github.com/moonsharp-devs/moonsharp/issues/175)); lists and dictionaries become tables under automatic registration ([#274](https://github.com/moonsharp-devs/moonsharp/issues/274)). `MoonSharp.Interpreter.dll` (netstandard2.0 Release) 416,256 to 417,792 bytes (+1,536). The source generator follows the #175 rule. See [MIGRATING.md](MIGRATING.md). |
| branch `perf/inline-caches` | Runtime lookups and calls (PLAN A17 stage A, A18, A19, B7-lite). Library functions read their arguments in place on the value stack (`CallbackArguments.StackArguments`; host callbacks keep the list form); metatables remember the metamethods they lack (`Table.MetaAbsent`); field, method and global accesses with a constant name keep a per-instruction cache keyed by table shape and id, through up to four `__index` tables (`FieldCache`); `math.abs/ceil/floor/sqrt/sin/cos/exp/max/min`, `string.len/sub/byte`, `type`, `select('#')` and `table.insert(t, v)` run without a call frame when the argument types match, guarded by the registered `CallbackFunction`; coroutines reuse their yield request. Bytes per iteration: string_format 368 to 216, coroutine_switch 400 to 248, builtin calls 0. `workloads 7` medians, `next` a3f40d2 to this branch (one run each, about 10-20% noise): method_call 364 to 248 ns, coroutine_switch 611 to 416, oop_inherit 282 to 250, string_format 533 to 511, table_hash_set_get unchanged. A/B against `next`, 21 interleaved rounds (A/A within 0.99-1.05 for these rows): StringFormat1K 0.85, StringFormatMix1K 0.86 (allocation 507 to 275 KB), Concat1K 0.85, SumLoop100K 0.91, CallEligibility 0.91; `new Script()` allocates 50.7 to 51.8 KB (one cache field per instruction). `MoonSharp.Interpreter.dll` 417,792 to 423,936 bytes (+6,144). See [MIGRATING.md](MIGRATING.md). |
| branch `ci/size-tracking` | Size tracking ([Size tracking](#size-tracking)): a `size` job in `ci.yml` checks the interpreter DLL against a committed baseline and reports what MoonSharp adds to a NativeAOT binary; `unity.yml` reports what it adds to a Linux IL2CPP player per Unity version (not run yet). No runtime change. |
| branch `fix/require-package` | `require` and `package` follow Lua 5.2 where hosts depend on them: `package.preload` ([#285](https://github.com/moonsharp-devs/moonsharp/issues/285)), `package.path` searched by `ScriptLoaderBase` before the host's `ModulePaths` ([#332](https://github.com/moonsharp-devs/moonsharp/issues/332)), `package.searchers` (and `package.loaders`), a module's own `package.loaded` entry kept, and a "not found" error that lists what was tried at the caller's position. `require` stays Lua compiled on first use, so it still yields in coroutines and works under `pcall` and `Script.Call`. `MoonSharp.Interpreter.dll` (netstandard2.0 Release) 429,568 to 431,616 bytes (+2,048) against `next` with the inline caches. See [MIGRATING.md](MIGRATING.md). |
| branch `perf/lua-patterns` | `string.find`, `match`, `gmatch` and `gsub` run a port of Lua 5.2.4's `lstrlib.c` over string indices instead of KopiLua's `CharPtr` matcher (PLAN B11): one reused match state per thread, classes from a 256-entry table, text between `gsub` matches copied in one piece. Fixed: [#318](https://github.com/moonsharp-devs/moonsharp/issues/318) (trim idiom "pattern too complex"), [#187](https://github.com/moonsharp-devs/moonsharp/issues/187) (low-byte comparison), [#134](https://github.com/moonsharp-devs/moonsharp/issues/134) (`%p`), a `gmatch` iterator under `pcall`; Lua 5.2 rules for an init past the end and `'\0'` in patterns. Identical to `lua5.2` on 219,075 generated ASCII cases; against the old matcher over 228,000 cases only the listed differences. `workloads 7` string_pattern 23,913-27,115 to 4,736-4,773 ns (native Lua 3,199, Lua-CSharp 6,474), 48,840 to 968 bytes. `ab` against `next` 9695eb7 (15 rounds): StringPattern 0.18, Gsub 0.22, Gmatch 0.27, GsubCapture (Lua-CSharp's `patterns` case) 0.19 with 7.4 KB to 328 B; other rows 0.94-1.26, as in the A/A run (0.94-1.29, a build ran alongside). `LuaBase`, `CharPtr` and `LuaLBuffer` moved to the tests. `MoonSharp.Interpreter.dll` (netstandard2.0 Release) 431,616 to 423,936 bytes (-7,680). See [MIGRATING.md](MIGRATING.md). |
| branch `perf/browser-size` | Browser download 1,777,440 to 1,095,488 bytes brotli (-38%) and the slow-4G emulated load 10.2 to 6.5 s ([hosting.md](hosting.md), "Browser budget"): `dotnet.native.wasm` relinked with the `wasm-tools` workload (976 to 450 KB; CI installs workload set 10.0.402); `DynamicCodeSupport=false` with an `ILLink.Substitutions.xml` in the interpreter that drops `System.Linq.Expressions` and CoreLib's emit support (149 KB; the NativeAOT library for Java loses 646 KB too; interpreter DLL +1.5 KB); no native debug symbols (28 KB); `index.html` preloads the module graph and `dotnet.js` (two round trips fewer). Every option measured on its own, AOT and the rejected ones included. The budget check also reports first paint and a Chromium slow-4G emulation, the smoke test runs with a Turkish locale and a fixed time zone, and CI enforces 1,140,000 bytes. |
The sections of a DLL are padded to 512 bytes, so the size moves in such steps. Two builds of one source are the same byte for byte.
`size.sh` turns off the version stamp and maps the paths of the sources, because both change the bytes.

The DLL had 371,712 bytes at the fork point, 452,608 when the phone was measured in October 2026, and has 762,880 now.

Open:

- An Android ARM64 build of the size probe, and an iOS one. Android needs a second editor image of 7 GB, so a workflow that is started by
  hand for one Unity version is the cheap way; iOS needs a Mac with Xcode.
- A baseline for the NativeAOT number, once CI gives the same number as a local build.

## On branches, not merged

As of 2026-12-24, 22:20 UTC. The branch has the documents.

| Branch | What it brings |
|---|---|
| `feat/register-vm-dumps` | Register code in bytecode, so that a compiled script runs on the fast engine. Item 1 of the next part |
| `feat/checked-bytecode` | The code of a dump is checked when it is loaded |
| `perf/chunk-code` | A chunk is freed with its last function |
| `feat/weak-tables` | `__mode`, on top of `perf/chunk-code` |
| `perf/load-speed` | A load of source makes 18% less garbage on Mono |
| `docs/register-objects-il2cpp` | Members of C# objects without a detour in register code |
| `research/typescript-to-lua`, `feat/typescript-definitions` | A trial of TypeScript by way of TypeScriptToLua, and declarations for it. Not merged; it answers the trial that was planned on 2026-10-28 |

## Next: the engine

The plan is [the verdict](research/2026-12-24-next-engine-verdict.md#3-one-plan) on three studies. It has for each item what a player gets,
the days, the risk, and the cheapest experiment that could stop it.

1. **Register code in dumps, checked at load.** Until then a script that arrives as bytecode runs on the stack engine, and a game that
   compiles its scripts in the build loses the speed ([game-start.md](game-start.md#what-must-match)).
2. **Register against stack engine on real ARM64 processors**, with `arm64.yml`. One run on Linux exists
   ([numbers](../tools/arm64/results/2026-12-24-register-vm-linux.md)).
3. **One unit for limits**: counted for each block and weighted, so that a budget means the same in both engines and in later versions.
4. **The call from register code into C#** without the way through the stack engine.
5. **Lua calls**: a short case for a fixed number of arguments.
6. **Known floats and integers**: instructions that do not test the type again.

Not done, with the reasons there: C# from Lua in the build, a value of 16 bytes, a heap of our own, lists of numbers as `double[]`, fused
pairs, Lua functions inlined into Lua functions.

### Smaller costs that are known

Measured before the register engine unless a line says otherwise. Bytes are for 64-bit .NET.

- **A call from C#**: a function that ends without `return` takes the general way out, 70 instructions on IL2CPP, and `Update` and `OnClick`
  end like that ([what is left](research/2026-12-24-host-calls.md#what-is-left)).
- **Several results** into globals, fields, upvalues or C# make a tuple: 160 bytes for two.
- **`pcall` of a value with `__call`, and `xpcall` without a function as its handler** take the long way through the library.
- **Library functions** make a `DynValue` for each string, table or large number that they take: 40 of the 72 bytes of
  `string.upper('abc')`. `gsub` with a C# function, or with more than four captures, makes one for each capture.
- **A new closure** takes 152 bytes.
- **`pairs` and `ipairs` of a table with a metatable** make 128 to 168 bytes a loop, as does a host function that returns the three values
  of a loop as a tuple.
- **`rawget` and `rawset`** take 1.2% more instructions since they count their key for the time limit; most of it is not explained.
- **`a .. b .. c`** joins two strings at a time, so a long chain copies its text again and again. Lua joins them in one step
  ([algorithms](research/2026-12-24-algorithms.md)).
- **Inline caches**: a site that once met an `__index` function stops caching for good. Members of C# objects have no cache. Two to four
  entries for each site were measured and dropped ([note](research/2026-12-22-constants-and-method-caches.md)).
- **Lua 5.5 against 5.2**: `string.format("%02d:%02d")` takes 1.14 of the instructions; `string.rep`, `table.unpack`, `assert` and
  `table.remove` 1.06 to 1.07.
- **Loading**: each name is hashed again for every block around it, 5% of a load on Mono ([parser](research/2026-12-24-parser.md#left)).
- **Fusion of the stack code** gets no more work (upvalue operands, `repeat ... until`), because only functions without register code run
  it.
- **Collections**: the buckets of a table inside its entries make tables 11 to 14% smaller; positions as numbers take a quarter off the
  scripts' part of a collection, but the debugger must keep breakpoints by position
  ([note](research/2026-12-24-collection-length.md#three-proposals)).

### Tables

- The array part never shrinks: an array of a million elements that is emptied keeps 28 MB until the script takes a new table. Shrinking
  where Lua does was tried, and a table with one named field then grew and shrank in every cycle.
- An array with a named field allocates when it is emptied and filled again: 61 KB in a cycle of 1,000 elements.
- Integer keys that arrive from high to low, or in any order, stay in the hash part. Moving them would keep an entry of 60 bytes for the
  order.

## Open: correctness and safety

- **A damaged dump can end the process.** MoonSharp does not check bytecode. Until `feat/checked-bytecode` is merged, a host refuses it with
  `ScriptOptions.BinaryChunks` ([safe-scripts.md](safe-scripts.md)).
- **A `Script` keeps every chunk that it compiles**, about 50 KB for a module of 1.4 KB, so a `Script` that compiles in a loop grows without
  end ([measured](research/2026-12-23-chunk-memory.md)). The fix is `perf/chunk-code`.
- **Small stacks on IL2CPP.** Only the count of 200 levels protects a thread there. 200 levels need up to 637 KB on x64 and 705 KB on ARM64
  ([measured](research/2026-12-24-il2cpp-arm64.md#native-stack), before the register engine). Lower the count there, or tell hosts the size
  that a thread needs.
- **Memory limit:** `Table.CollectDeadKeys()` can raise "not enough memory", because it counts the new array before the old one is gone.
  `dynamic.prepare` counts about three times what it takes.
- **Time limit:** the time in a function of the host is seen only at the next check after it returns. The length of a table without an owner
  (`new Table(null)`) is searched without asking the interrupt handler: 3.9 s for a million keys and a script that wants it so. The VM and
  the library could pass their script to the search. A lookup through a chain of `__index` tables counts a long key once and hashes it in
  each table.
- **Threads:** two threads that load into one `Script` at the same time are not refused. Reading `Table.Length` writes the length that it
  found, so two readers on an ARM64 processor could get a shorter one once; finding it when `ReadOnly` is set would end that.
  `Script.WarmUp` cannot reach the generic conversions of a game's own types
  ([left](research/2026-12-24-arm64-publication.md#what-is-left)).
- **JSON hosts:** a script can still decide through `package.preload`, `package.searchers` and a global what a later `load` of the same
  context gets. One context for one stranger, or a `load` that does not ask `package` ([not fixed](research/2026-12-24-host-attack.md)).
- **Error texts:** at `a .. .. b` the lexer says `near '.'`, Lua `near '..'`. A cyclic `require` reports its stack overflow at the module or
  inside `require`, Lua at the call. `debug.traceback` and `debug.getinfo` list a function that ended in a tail call, whose frame the VM
  keeps.
- **Libraries:** 28 from LuaRocks ran against real Lua ([libraries.md](libraries.md)). Not tried: those with C parts, and four without a
  source rock (lume, moses, luafun, tween). The run is not in CI, because it downloads from luarocks.org and lua.org.
- **Tests:** run the official suite of Lua 5.2 in CI, with `suite/workarounds.txt` shrinking. Nothing measures that a coroutine with
  `AutoYieldCounter` gives the fast path back. After one failed assertion, `TestRunner` repeats its message in every later failure.
  `QueueOverGrowingIntegerKeysStaysSmall` failed as NativeAOT code on ARM64 macOS; its next run there prints the number. Dead code in the
  loop is listed in [planted faults](research/2026-12-24-planted-faults.md); remove it with the next measured change there.
- **Suites that say Lua 5.2:** ten of the seventeen corpus suites and 158 `[Lua52]` labels in the tests. Read the suites case by case for
  what holds in Lua 5.5 too. The benchmarks create scripts with the default version and cannot be told another.

### What Lua 5.5 mode still lacks

Each line was run against Lua 5.5.1 on 2026-12-24. Of the 32 files of [the official test
suite](../src/DevTools/Research/Lua55/official-suite.md) 12 pass, and most of the others stop at one of these. What is different on purpose
is in [lua-differences.md](lua-differences.md#lua-55-mode).

- **`<close>`:** a `__close` handler cannot yield, and a coroutine cannot close itself.
- **The debug library:** no hooks, no `getlocal` and `setlocal`; `getinfo` without the options `r` and `L`, without `extraargs`;
  `istailcall` is false after an ordinary tail call; level 0 of a suspended coroutine is its function, where Lua has `yield`; numbers take
  no metatable.
- **The rest:** no `io.popen`; `pairs(io)` does not list the standard streams; a file has no metatable that a script can see;
  `collectgarbage` takes the options of 5.5, but the collector is .NET's, so `"param"`, `"step"` and the generational mode change nothing; a
  code point above `10FFFF` is a syntax error.
- **Players for ARMv7:** `MOONSHARP_COMPACT_VALUES` has run on no device.
- Lua 5.2 conformance, from [research/lua52-conformance.md](research/lua52-conformance.md) (entry numbers there; `fix/lua52-batch1` fixed 1-4, 8, 9, 20-22, 24-26, 30, 31, 35 and part of 27, `fix/stdlib-compat` 10 and 29, `fix/lua52-conformance-batch` one part each of 19 and 27, `fix/lua52-conformance-batch-2` the numbers of 2^31 or more of 27, the nil handler of 11 and `loadfile`'s `env` of 30, `fix/xpcall-handler-error` the handler of 11 that raises an error, `fix/lua52-conformance-batch-3` 16, 17, 19, the rest of 30 and 31, part of 6 and 13, `fix/error-objects` 7 and the rest of 11):
  - `perf/table-layout` fixed the last host crash, `table.unpack({}, 2)` (15; `KnownCrashes` is empty), and `table.remove`/`table.insert` positions (14, 16). `fix/error-objects` did `error` with any value (7) and the rest of `xpcall` (11). An `xpcall` handler that raises an error gives "error in error handling" since `fix/xpcall-handler-error`, and a nil handler since `fix/lua52-conformance-batch-2` (11).
  - Left of the messages (13): a function that `pcall` calls itself is `'rep'`, not `'string.rep'`; errors that Lua raises inside a C function without a position have one here (`next` with an invalid key, a comparison in `table.sort`); `require` does not put "error loading module" in front of a compile error; `error("x", 2)` below a tail call names the function that made the tail call, whose frame the VM keeps. A message handler in Lua does not run for a stack overflow ("error in error handling"), where Lua runs it.
  - `loadstring == load` is false (Lua 5.2: true, one C function under two names). Not done on `fix/lua52-conformance-batch-3`: one callback under both names would name `load` in the errors of `loadstring`, which 5.2 names as the script called it.
  - `#t` of a constructor that lists a nil is 5.2's since `feat/table-length-holes` (owner's decision, 2026-12-23). After `t[2] = nil` in a full array the length is still 1, where 5.2 keeps the array size (18; both are borders the manual allows).
  - Owner question: whether `string.format("%c", n)` keeps giving the UTF-16 character for 256 <= n <= 65535 (Lua 5.2 gives the low byte); `string.char(256)` (27) waits for the same answer: it returns the same character, U+0100, which `string.byte` reads as 63 ("?"), where Lua 5.2 raises "value out of range".
  - Run the 5.2 suite in CI with `suite/workarounds.txt` shrinking as fixes land (`bitwise`, `constructs`, `events` and `math` now pass every assertion they reach; check which of their workarounds can go).
- **Garbage in each frame**, what `perf/frame-garbage` and `perf/loops-without-tuples` left ([research/2026-12-24-frame-garbage.md](research/2026-12-24-frame-garbage.md), [research/2026-12-24-loops-without-tuples.md](research/2026-12-24-loops-without-tuples.md)): `pairs` and `ipairs` of a table with a metatable (`__pairs`, `__ipairs`, or any other field) still make a tuple, 128 to 168 bytes a loop, and so does a host function that returns the three values of a loop as a `DynValue` tuple. Under a debugger a step that is a call makes a list of its results. The loops are measured on .NET 8 only, not as IL2CPP code. Structs from C#, 33 of the 37 KB that a normal script makes in a frame, are for the script to avoid ([frame-garbage.md](frame-garbage.md)).
- **Unity's incremental collector makes Lua slower, and what a collection looks at** ([research/2026-12-24-collection-length.md](research/2026-12-24-collection-length.md), IL2CPP on x64 without the engine). Tried in prototypes, not implemented:
  1. Write barriers: with the incremental collector, Unity's default, Lua takes 1.75 times as long. Asking before a store of null makes that 1.45, and costs 3 to 4% where there are no barriers.
  2. Buckets inside the entries of a table, and lists of numbers as `double[]`: tables 11 to 14% smaller, no price measured.
  3. Source positions as numbers, after `perf/chunk-code`: a quarter less of the scripts' part of a collection. The debugger must keep breakpoints by position.
  - Both settings of the collector on a phone: how much the barriers cost there is unknown. The phone test measures it ([PHONE.md](../src/Unity/PhoneTest/PHONE.md)).
- **Unity's incremental collector makes Lua slower, and what a collection looks at** ([research/2026-12-24-collection-length.md](research/2026-12-24-collection-length.md), IL2CPP on x64 without the engine). Write barriers are done (`perf/write-barriers`); left:
  1. Buckets inside the entries of a table, and lists of numbers as `double[]`: tables 11 to 14% smaller, no price measured.
  2. Source positions as numbers, after `perf/chunk-code`: a quarter less of the scripts' part of a collection. The debugger must keep breakpoints by position.
  3. Class checks of the other classes with static fields: measured, not worth a change ([numbers](research/2026-12-24-collection-length.md#the-other-class-checks)). Without them the nine games take 0.993 of the instructions and 98 calls between Lua and C# 0.991 to 0.994, where those of `LuaValue` were 9%. Calls of delegates with a string gain most (0.89).
  - Both settings of the collector on a phone: how much the barriers cost there is unknown.
- **ARM64 phones**, what [research/2026-12-24-arm64-frame.md](research/2026-12-24-arm64-frame.md) left:
  - An instruction for two field reads in a row (`self.pos.x`), so that the table between them needs no write barrier. A guess: 150 to 250 of the 465 barriers of `game_entities`.
  - Five places of the stack engine where clang computes the next address with a `csel` on ARM64. `next_address.py` of VmLoops finds them; the register engine has none.
- **Garbage in each frame**, what `perf/frame-garbage` left ([research/2026-12-24-frame-garbage.md](research/2026-12-24-frame-garbage.md)): a loop over `pairs` or `ipairs` makes 304 to 352 bytes when it starts. A version without them is in the patch of that note; it waits for `perf/struct-code`, and the note says what it needs ("What the loops need"). Structs from C#, 33 of the 37 KB that a normal script makes in a frame, are for the script to avoid ([frame-garbage.md](frame-garbage.md)).
- **The start of a game**, what `perf/game-start` left ([research/2026-12-24-game-start.md](research/2026-12-24-game-start.md)): `ByteCode` holds its instructions in a list and in an array. One array: 0.5 MB less kept per 200 KB of source, bytecode loads 14% faster. The port of the struct instructions does it. And a run of the build step of [game-start.md](game-start.md) in an editor.
- A `Script` keeps every chunk it compiles, so a long-lived `Script` that compiles in a loop grows without bound (a host that runs backend-delivered scripts in one `Script`). Not a dropped reference: all code of a `Script` is one instruction list (`Execution/VM/ByteCode.cs:17-19`, the `Processor`'s `m_RootChunk`, `Processor.cs:20`), a closure points into it by absolute address (`Closure.EntryPointByteCodeLocation`), and each chunk's text stays in `Script.m_Sources` (`Script.cs:37`, appended at `:144`, `:204`, `:245`), indexed by `SourceRef.SourceIdx`. Freeing a chunk therefore needs either per-chunk code arrays (each frame carries its code array; touches the instruction loop, dumps, the debugger's instruction listing and breakpoints) or reuse of dead address ranges (each closure keeps a handle to its chunk's range, released by a finalizer; +8 bytes per closure, and `GetCodeArray` must see in-place rewrites). Both change the call path and need `ab` numbers; the source text could be dropped separately but frees only part of it. Investigated on `fix/host-tail-calls-and-math`, not fixed. Measured and designed on `fix/hostile-scripts` ([research/2026-12-23-chunk-memory.md](research/2026-12-23-chunk-memory.md)): 50 KB per 1.4 KB module; per-chunk arrays held by the closures are the recommendation, and a prototype of their loop part takes 2.4% fewer instructions. The steps for today's loop, with a prototype that needs fewer instructions: [research/2026-12-24-chunk-code-plan.md](research/2026-12-24-chunk-code-plan.md).
- `TestRunner` invokes tests outside NUnit's per-test context, so after one failed assertion the message of every later failing test also lists the earlier failures ("Multiple failures or warnings in test"); passing tests are not affected. Seen on `fix/stdlib-compat` while its new tests failed first.
- **Public API**, what `chore/api-review` left for the time before the first release ([research/2026-12-24-public-api.md](research/2026-12-24-public-api.md)):
  - The remote debugger shows its web server (`Network`, `Threading`, `DebugServer`, `DebugWebHost`), as in 2.0.0. A host needs `RemoteDebuggerService`, `RemoteDebuggerOptions` and `Utf8TcpServerOptions`.
  - `IoModule.CloseFiles(script)` is where nobody looks for it; `Script` could have it.
- From `fix/vm-correctness`:
  - A cyclic `require` reports its "stack overflow" at the module's first statement or, depending on which stack fills first, inside `require`'s own Lua code (`libfunc_require:(7,1-30)`); Lua 5.2 reports "C stack overflow" at the `require` call. Counting `require` against the 200-level limit would match it.
- From `fix/hostile-scripts` ([research/2026-12-23-hostile-scripts.md](research/2026-12-23-hostile-scripts.md)):
  - A damaged dump can still end the process. `ScriptOptions.BinaryChunks` lets a host refuse the dumps of its scripts, and `ScriptHost` does (`fix/binary-chunks`); a verifier would let scripts load their own again.
  - On IL2CPP only the count of 200 levels protects a small stack. The 200 need up to 637 KB on Linux x64 ([measured](research/2026-12-24-vm-instructions.md#il2cpp)) and up to 705 KB on ARM64 ([under qemu](research/2026-12-24-il2cpp-arm64.md#native-stack)), so a thread of 512 KB is too small. Lower the count there, or document the thread size a host needs.
- From the review of the table's length, ordered prefix, runs of integer keys and string hash on `fix/review-findings-2` and `-3` (0740b347, ca1d70b9, aafef25f, e61135d6; a model of the documented rules agreed with the table over 7.8 million random steps, 11,656 of them refused by a memory limit; no wrong result found, and nothing against the string hash: Marvin's blocks and tail as in .NET, the secret made before any hash is taken):
  - The scan for the length of a table without an owner (`new Table(null)`, `DynValue.NewPrimeTable()`) does not reach the interrupt handler, because the table knows no script. A script that is given such a table with a million keys and repeats `t[1] = nil t[1] = 1 local n = #t` kept the handler waiting 3.9 s (x64, .NET 8); with an owner it is called every 0.35 ms. Before 0740b347 the same walk ran at the store, for every table. Smallest fix: the VM and the `table` library pass their script to the scan.
  - `Table.CollectDeadKeys()` raises "not enough memory" under a memory limit, although it frees memory: it charges for the new entry array before the old one is gone. The dead keys are forgotten by then; the entries are not compacted.
  - Reading `Table.Length` writes the table now (the length found, and a flag). Two threads that only read one table get the same answer on x64 (2,000 rounds of four threads); on a processor that reorders stores a reader could see the flag without the length and get a shorter length once. A `Script` belongs to one thread at a time, and the VM's field caches already write on reads, so this is a note, not a promise that broke. Finding the length when `ReadOnly` is set would make a frozen table's length a pure read.
  - A traversal that clears its current key and then gives a value back to a key it cleared earlier ends with "invalid key to 'next'", because that store forgets every cleared key; Lua 5.2 goes on (its manual calls the store undefined). Older than the two commits. One line for [lua-differences.md](lua-differences.md), or keep the keys of a running traversal.
- From `fix/arm64-publication` ([research/2026-12-24-arm64-publication.md](research/2026-12-24-arm64-publication.md#what-is-left)):
  - The `Threads` checks of the phone test have not run on a phone, the only place where a missing barrier shows ([PHONE.md](../src/Unity/PhoneTest/PHONE.md)).
  - `Script.WarmUp` cannot reach the generic conversions of a game's own types (`ClrToScript<T>`, `ScriptToClr<T>`, `TypeOf<T>`): their static constructors can still run first on a second thread, and IL2CPP's check for that has no fence.
- From `fix/review-findings-3`:
  - A load is refused while another thread is inside the `Script`, but two threads that load at the same time while no call runs are not: a load does not take the script. Taking it would need a way out for an interrupt handler that calls Lua during the load.
- From `fix/clr-interop-hunt` ([research/2026-12-23-clr-interop-hunt.md](research/2026-12-23-clr-interop-hunt.md)):
  - Owner decisions: equal scores of overloads (`F(object)` or `F(string)`). (Overloads that drop arguments come last since 2026-12-24.) Questions 5 to 10 of the note, from `fuzz/interop`: left out arguments and lossy numbers in overloads, comparison of proxied types, numbers in the flags functions, optional parameters of delegates. Points 11 to 15, from `fuzz/clr-calls`: `F()` against `F(int)` with too many arguments, and small limits of `Preoptimized`, converters, Hardwire and a first use through `StandardUserDataDescriptor`.
  - Owner decision: whether a registered interface shows the members of the interfaces it extends. `feat/base-interface-members` has it ready; it would show scripts more than before.
  - Hardwire: a write to a struct does nothing and members that are not public are left out; it warns about both.
- From `test/planted-faults` ([research/2026-12-24-planted-faults.md](research/2026-12-24-planted-faults.md)):
  - Decide whether `tools/controls/check.py` runs in CI: about two minutes with the SDK's setup, best only when `src/MoonSharp.Interpreter`, `src/Hosting` or a test changes.
  - Nothing measures that a coroutine with `AutoYieldCounter` gives the fast path of the VM back when it ends.
  - Dead code in the instruction loop and the coroutines, listed in the note; remove it with the next measured change there.
- Upstream bugs that reproduce in `string.format`, the VM core and the compiler: each has an ignored test in `UpstreamIssueTests.cs` that fails without the `Ignore` (list in [upstream-issues.md](upstream-issues.md)). Remove the `Ignore` with the fix.
- Found by the conformance corpus; each is a case with a `note`, so a fix updates its expectation. The owner decides which are bugs to fix (in `legacy` too) and which stay as documented differences:
  - `tostring` writes shortest round-trip digits where Lua 5.2 writes `%.14g`. Decided 2026-12-22: the digits stay, as Lua 5.5 and Luau print enough digits to read back too, and `string.char` keeps taking code points above 255.

## Open: C# types and calls

- **What still allocates**, each a budget in `InteropAllocationTests`: an object from C# 56 bytes, a struct 88; by reflection a box of 24
  for each number; `x = array[i]` 24, `grid[x, y]` 80; `obj.Method` without a call 296; `params` its array. Methods with `params`, `ref`, a
  `Script` or a context, and extension methods, take the older way in the optimized modes.
- **Values of a type with its own `Equals`**, every struct among them, share one hash for each type, so many of them as keys of one table
  are searched one by one. Their `Equals` may follow state that changes
  ([MIGRATING](MIGRATING.md#userdata-and-coroutines-no-longer-share-one-hash-code)).
- **NativeAOT, and IL2CPP before Unity 2022.1:** a table that becomes a `List<T>` or `Dictionary<K,V>` of a value type that the app never
  uses itself has no native code. 23 trim warnings remain ([hosting.md](hosting.md#nativeaot-and-trimming)).
- **While a debugger is attached** its table of coroutines grows on Mono and IL2CPP with every coroutine that ever ran.
- **Hardwire:** a script's write to a struct does nothing, and members that are not public are left out. It warns about both.
- **Typed calls** are on `Closure` only; `Script.Call<TResult>` for a value that may be a C# function or have `__call` is missing.
- **Error texts:** an argument that does not fit names its parameter, not the method, because the conversion does not know it.
- **Source generator:** a `link.xml` for the members that it binds by reflection; `void` delegates that drop the result without a `DynValue`
  ([follow-ups](source-generator.md#follow-ups)). A store into a generated member takes 4 to 8% more time on .NET than it did, for 40 bytes
  less, because generated code cannot see the VM's own value type.
- **Public API before the first release** ([note](research/2026-12-24-public-api.md)): the remote debugger shows its web server;
  `IoModule.CloseFiles(script)` is where nobody looks for it.
- **Numbers as text** ([what is left](research/2026-12-24-number-text.md#left)): `string.format` builds in a `StringBuilder`, whose calls are 30%
  of `format('%d', i)` on Mono; `tostring(x)` is two thirds call and one third digits; `print` of one number leaves 273 bytes.

**Scripts that wait** ([await.md](await.md)): the debuggers do not show "waiting". A host function of the JSON hosts cannot return a task; a
browser's `fetch` is the obvious use. A wait makes 80 bytes, and one request kept for each coroutine would make it none. A scheduler in Lua
stands still while one of its coroutines waits; a third kind of result of `coroutine.resume` would need a decision. When a script closes a
coroutine that waits, nobody takes the result of its work.

**Scripts over many frames** ([frames.md](frames.md)): the scheduler looks at every function in every frame, and a list sorted by time can
come when a profile asks for it.

## Open: Unity and phones

What nobody has run. [PHONE.md](../src/Unity/PhoneTest/PHONE.md) has one command for each phone and eight things to try in the editor; it
answers most of this list.

- The package in an editor: import, samples, the `.lua` importer, **Compile Scripts at Build** (does the refresh inside `OnPreprocessBuild`
  reach the player of the same build, and is the source back after a build that failed), **Generate LuaCATS Definitions**, the debugger.
- Any speed on a phone since October 2026: the register engine, Lua 5.5, both settings of the incremental collector, a measurement of the
  memory limit, `routines.lua`.
- The checks for threads, which only a phone's processor can fail.
- The sample for script updates with a real server, `UnityWebRequest` and two devices.
- `Awaitable` and UniTask through the generator and by reflection, in a player. Whether IL2CPP needs the typed delegate factories from
  2022.3 on.
- Unity 7: the list in [unity7.md](unity7.md#what-only-an-editor-can-show).
- `unity.yml`: a player at High stripping, which would show that the `link.xml` of the package arrives; Unity 6000.3; bindings made by
  Hardwire; Android and iOS players; the corpus through `ScriptHost`. Its IL2CPP legs will report [the known
  failures](research/2026-12-24-il2cpp-older-unity.md#result) as failed.
- The debugger's `link.xml` keeps the debug server in every player of a project that has its package (75 KB of IL), also when no code uses
  it. An entry for each message type that applies only when the type is used would end that.

## Open: hosts, browser and tools

- **JSON hosts:** no option for read-only libraries; cancelling a call from another thread; an int64 value of a Lua 5.2 context is an
  `output` error as a result; in-process builds for macOS and Windows; the bytecode run of the corpus on the browser and Java hosts; results
  per host over time.
- **Browser:** which assumption replaces the 5 s target; budgets for the desktop start from CI's own numbers; measure the download again,
  since it is from October 2026; `WasmEnableSIMD=false` when the Lua workloads change; a cached runtime for repeat visits; whether the exact
  rounding of `string.format` is worth the 25 KB of `System.Runtime.Numerics`.
- **What an attached debugger costs**, 6 to 12 times the time ([measured](research/2026-12-24-debugger-traps.md)), in this order:
  1. A local in place of the array that the loop makes for each instruction: 4.6 times in place of 9.5. The note
     says that this is done on `perf/debugger-no-copy`; no such branch is on GitHub.
  2. Do not look at each instruction while there is no breakpoint, no step and no pause. A day, and a development build with the server in
     it runs as without.
  3. Breakpoints as traps in the code, 2 to 5 days, when a game is too slow to debug with a breakpoint set.
  4. A stop that suspends a script that can wait and lets the game go on, 2 to 3 weeks, after a release.
- **Debugger** ([limits](debugging.md#limits)): source maps ([#244](https://github.com/moonsharp-devs/moonsharp/issues/244)); parameters in
  their order; the frames below a coroutine; watches that call functions and read C# objects.
- **LuaCATS:** `List<string?>` with its mark inside, if somebody needs it; lua-language-server 3.19.2 once its digests have been read.
- **Luau's syntax:** an error in `a.b.c(if x then 1 else 2)` does not name `c`.
- **Idea:** save and restore the state of a `Script`. No user has asked.

## Later: scripts that a backend delivers

For app or game logic that a server sends and every client runs. The owner wanted these written down and judged none of them urgent
(2026-10-29).

1. **The same results on every host**, byte for byte. In place: number text, the order of `pairs`, `string.format`, the numbers of
   `math.random`, no culture. Left: the maths functions of each runtime, whose last bit may differ [U]. Done when a CI job runs the corpus
   and a set of maths calls on every host and compares the output.
2. **Limits and a sandbox.** In place: [safe-scripts.md](safe-scripts.md), with a test for each attack and the suite `hostile` on every
   host. Left: read-only libraries in the JSON hosts.
3. **Signed bundles.** In place for Unity: the sample of [script-updates.md](script-updates.md), source with a signed manifest that names
   the app, the language and the API. Left: the same for the other hosts, and for bytecode, once it is checked. Which signature algorithms
   Unity, the browser and Java all have is not looked up [U].
4. **Finding faults on players' devices.** In place: errors that name the variable, tracebacks as in Lua. Left: the frames of a coroutine
   that died of an error (`perf/chunk-code` keeps them), and a profiler that says the time of each Lua function and is cheap enough for a
   development build.
5. **Memory against Lua-CSharp.** `coroutines` and `strings` of its own suite took 4 to 15 times its bytes in October 2026
   ([numbers](research/lua-csharp-own-bench.md)). Run that suite again before choosing what to cut.

## Needs the owner

**A first release** has a page of its own with the steps: [release-readiness.md](release-readiness.md). It covers the repository settings
(private vulnerability reporting among them), the names, the phone run and NuGet.

**To do, without a decision:**

- **The phone run and the editor**, on a Mac: [PHONE.md](../src/Unity/PhoneTest/PHONE.md). `phone.py doctor` says what is missing.
- **Unity secrets** for `.github/workflows/unity.yml`:
  1. Turn on two-factor sign-in of the Unity account (a Personal licence is enough) with an authenticator app, not email. Keep the setup
     key, the base32 text behind the QR code: that is `UNITY_TOTP_KEY`, not a six-digit code.
  2. Add the repository secrets `UNITY_EMAIL`, `UNITY_PASSWORD` and `UNITY_TOTP_KEY` (Settings, Secrets and variables, Actions).
  3. Start the Unity workflow by hand, or uncomment its push trigger. The three versions run one after another, about 30 to 45 minutes each.
  4. If "Activate Unity" fails with "did not return a licence": Unity's website no longer converts Personal activation files for every
     account ([game-ci#408](https://github.com/game-ci/documentation/issues/408)). Activate in Unity Hub on any machine, read the serial
     from its licence file (Linux `~/.local/share/unity3d/Unity/Unity_lic.ulf`, macOS `/Library/Application Support/Unity/Unity_lic.ulf`,
     Windows `C:\ProgramData\Unity\Unity_lic.ulf`) with this line, and add it as `UNITY_SERIAL`:

     ```text
     sed -n 's/.*DeveloperData Value="\([^"]*\)".*/\1/p' Unity_lic.ulf | base64 -d | tail -c +5
     ```
  5. Each job uploads `unity-<version>-results`, one line for each test. A red job lists the tests that failed. The input `bench` also times
     the Lua programs.
- **Renovate:** install the [GitHub app](https://github.com/apps/renovate) for this repository. It reads `.github/renovate.json`. Until then
  nothing updates the pinned actions.
- **Unity 7:** one session in its editor, for the list in [unity7.md](unity7.md#what-only-an-editor-can-show).

**To decide:**

- **What `new Script()` contains on .NET**: files and processes are in `Preset_Default`. A named safe preset beside it, or another default?
  Unity leaves them out already ([verdict, part 4](research/2026-12-24-next-engine-verdict.md)).
- **Bytecode from scripts:** `BinaryChunks` starts as `Allowed`. Should it start as `FromScriptLoader`, or stay once dumps are checked?
- **Decisions on Lua 5.5 that were taken without the owner**, to confirm or change
  ([list](research/2026-12-24-lua-5.5.md#decisions-taken-without-the-owner)): 5.5 and not 5.4; no `|x| expr`; a `ulong` above
  `long.MaxValue` becomes a float; `ToObject()` of an integer gives a `long`; no `int64` module; after a stop by the host no `__close`
  written in Lua runs.
- **Overloads and members** ([questions 2 to 10 and 13 to 15](research/2026-12-23-clr-interop-hunt.md#owner-questions)): with equal scores
  the alphabet decides (`F(object)` before `F(string)`), and some smaller ones.
- **Luau's library** for scripts that use its syntax: about 20 small functions such as `string.split`, `table.clear` and `math.clamp`, 4 to
  8 KB, behind a flag of their own?
- **`string.format("%c", n)`** gives the UTF-16 character for 256 to 65535, Lua the low byte. Keep it, as `string.char`?
- **.NET, first hour** ([left](research/2026-12-24-first-hour.md#left-by-how-many-users-it-stops)): should `require` find `?.lua` in a new
  project, and should `UserData.Create` throw for a type that is not registered?
- **Unity 7:** should the package dispose debug servers by itself when a play session starts or code unloads? Should `UserData` get a call
  that forgets the types of an assembly?
- **What to delete:** the remote debugger, Hardwire, old folders ([review](research/2026-12-24-independent-review.md)).
- **How Unity users get the package after a release.** From 6.7 on Unity blocks unsigned tarballs and registry packages by default, and a
  signature of ours would not help. A git URL and a folder in `Packages` are not in the list of what it checks
  ([note](research/2026-12-24-first-phone-build.md)).
- **Approval** before any pull request to the original project.
