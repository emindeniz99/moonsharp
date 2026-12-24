# Unity 7 (CoreCLR)

Unity 7 runs the editor and the desktop players on CoreCLR with .NET 10 and C# 14, in place of Mono. Phones
and consoles stay on IL2CPP. This page says what that changes for MoonSharp, what was checked on plain .NET 10
on 2026-12-24, and what only an editor can show. **Nobody has run MoonSharp in Unity 7.**

Source: Unity's upgrade guide, <https://discussions.unity.com/t/path-to-coreclr-2026-upgrade-guide/1714279>,
pages 1 to 5 as read on 2026-12-24. The guide names the release "6.8" in places and "7.0" in others.

## What was checked

Two programs run in CI on the .NET 10 runtime (`ci.yml`, "Unity 7 checks on .NET 10"; commands in
[AGENTS.md](../AGENTS.md)):

- the embedded test suite, which is the test sources compiled as Unity compiles them;
- `src/TestRunners/CoreClrReloadCheck`: a host that loads the library and a small game assembly from bytes into
  an `AssemblyLoadContext`, runs scripts, C# calls, events, delegates, a coroutine and the debug server, unloads
  the context and asks whether it was collected. The game is compiled with C# 14.

| Unity 7 | What MoonSharp does | Checked |
|---|---|---|
| Static fields are not reset when play mode starts. | The registries of types and converters keep what the first session registered; registering again gives the same descriptors. `UnityAssetsScriptLoader` reads `Resources` again in each play session (it kept the old text of a changed script). | Play mode twice in one context gives the same output. The loader against a stub of Unity's API (`UnityImporterCheck`). |
| Code reload unloads a collectible `AssemblyLoadContext`; a static reference to a type of it keeps it in memory. | When the context of a registered type unloads, the registries drop its types: registered types, extension methods, delegate types, custom converters for those types. | Three reloads with the library reloading too, and three with the library kept: every context is collected. Without the fix none of the second three was. |
| A file that a script left open. | Its text is written when the collector finds the file, or when the context unloads; at the end of the process too. The library's one handler of `AppDomain.ProcessExit` is added only when the library itself cannot unload, because it would keep the context. | A file that was closed, dropped, or held by a static field: the context is collected and the file has its text, with the library reloading and with the library kept. |
| `AppDomain.DomainUnload` does not fire. | MoonSharp never used it. A debug server that is not disposed keeps its threads and its port; see below. | The check disposes the server and the context is collected; a server left running keeps it (printed as a note). |
| Static constructors run when a static field is first used, maybe on another thread. | `Script` has an explicit static constructor, which runs at the first use of `Script` on both runtimes. In Unity it reads `Resources`, so the first use of `Script` must be on the main thread, as today. The other static fields hold only objects of this library. | By reading the code. |
| An exception that leaves a callback from native code may end the process. | MoonSharp has no native callbacks. Its own threads (debug server, background optimisation) catch what their work throws. | By reading the code. |
| No Mono libraries. | No P/Invoke and no `Mono.*` reference. `Type.GetType("Mono.Runtime")` only chooses the stack probe for Mono; CoreCLR takes the path .NET takes today. | The unit suite on .NET 8 and .NET 10. |
| `Assembly.Location` is empty. | Not used. | The check loads every assembly from bytes. |
| C# 14: arrays convert to spans, which changes overload binding. | Nothing in the interpreter, the debugger or the tests binds differently. | The sources compile as C# 14 and as C# 9 against .NET 10 with the same 1,443 test results. |
| .NET 10 base library. | A cast of a number that does not fit an `int` saturates since .NET 9. `select`, `string.char`, `table.unpack` and `table.concat` gave other results than on .NET 8; they now give one result on every runtime ([MIGRATING.md](MIGRATING.md)). | 55 library calls with 14 out-of-range numbers on both runtimes; the embedded suite on .NET 10. |

## What a game has to do

- **Dispose the debug server** before its code unloads and when play mode ends. Unity 7 has `[BeforeCodeUnloading]`
  for the first (name from the guide, not compiled here); `OnDestroy` or `Application.quitting` do the second.
  A server left running holds its port, two threads and every attached `Script`.
- **Take back what you gave to static options.** `Script.DefaultOptions` (`DebugPrint`, `ScriptLoader`),
  `Script.GlobalOptions.Platform` and custom converters for types that are not yours keep your delegates, and
  with them your code. Set them again in every session, and clear them before your code unloads.
- **C# 14 in your own code:** `array.Reverse()` now means the span method, which reverses in place and returns
  nothing; write `Enumerable.Reverse(array)`. `array.Contains(x)` inside an expression tree fails to compile at run time.
- A prebuilt `MoonSharp.Interpreter.dll` has no reference to Unity: its loader does not see play sessions, and it
  finds out that it runs in Unity by looking at every loaded type, which Unity 7 warns about. Use the package.

## What only an editor can show

- That code reload in Unity 7 raises `AssemblyLoadContext.Unloading` for the context it unloads, and which
  assemblies share a context with the game. The fix depends on the first.
- That `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)]` runs before the first script loads in each play
  session of Unity 7, as it does up to Unity 6.
- Whether Unity reports MoonSharp in its "leaked context" diagnostics, and its Project Auditor findings for the package.
- The package compiled by Unity 7 itself: its defines, its analyzers, and the source generator in its compiler.
- Speed and memory under CoreCLR in the editor, and the IL2CPP players built with the .NET 10 base library.
- The debug server across play sessions and code reloads with a client attached.
