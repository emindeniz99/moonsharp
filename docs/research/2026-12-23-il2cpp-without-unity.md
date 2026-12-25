# The package on Unity's IL2CPP, without the engine

Date: 2026-12-23. Branch: `fix/unity-package`, based on `next` `8a3cd0a`, the native stack with `ab46dd5`. Harness:
[src/DevTools/Research/UnityLocal](../../src/DevTools/Research/UnityLocal/README.md), `unity-link.sh` and
`unity-il2cpp.sh`.

Everything below was measured here on Linux x64 unless it says otherwise. No Unity editor and no player ran.
The linker (UnityLinker), `il2cpp`, libil2cpp, the class libraries and the engine assemblies are Unity's own, from the
editor images that `.github/workflows/unity.yml` pins. A stub of 40 lines stands in for the engine when a program runs.

## Result

The interpreter works as IL2CPP code, and five things did not. All are fixed on the branch.

| What a game would have seen | Where | Cause |
|---|---|---|
| `script.DoFile("main.lua")` and `require`: "Cannot load script" in every IL2CPP player, at every stripping level, unless the game itself calls `Resources.LoadAll` | 2021.3 and 6000.0 | The loader looked `Resources.LoadAll` up by name, because it tested `UNITY_5`; the linker removes it |
| `string`, `table`, `math` and the rest empty at Managed Stripping Level Medium and High | 2021.3 and 6000.0 | Unity reads `link.xml` under `Assets` only, not in packages |
| `array:Set(i, v)` and `array:Get(i)` on a registered array type end the player with a segmentation fault | 6000.0, and by its source 2021.3 | libil2cpp reads the bounds of an array that has none |
| 9007199254740991 arrives in a `long` parameter as 9007199254740992 | 6000.0, and by its source 2021.3 | IL2CPP's `Math.Round` adds 0.5, which a double from 2^52 on cannot hold |
| `obj.Event.add(f)` raises `MissingMethodException` at High | 6000.0 | `ConditionalWeakTable.GetOrCreateValue` needs a constructor that the linker removes |

## What the linker leaves

A game with one script that calls `DoString("return string.rep('ab', 2)")` and `DoFile("main.lua")`. "yes" is a
member that is still there after stripping. The same on 2021.3.45f2 and 6000.0.85f1.

| Level | `Resources.LoadAll` before, after | `string.gmatch` before, after | `file:setvbuf` before, after |
|---|---|---|---|
| Minimal (the default of IL2CPP) | no, yes | yes, yes | yes, yes |
| Low | no, yes | yes, yes | yes, yes |
| Medium | no, yes | no, yes | no, yes |
| High | no, yes | no, yes | no, yes |

- The linker reads the trimming attributes that the interpreter declares for .NET: all members of a type in
  `UserData.RegisterType<T>()`, in `UserData.RegisterType(typeof(T))` or with `[MoonSharpUserData]` stay at every level,
  while an unused method of another class of the game goes at High.
- The debugger package: at Minimal and Low the debug server is in every player of a project that has the package. At
  Medium and High an unused server goes, but a used one loses the properties of its messages. With its `link.xml` it
  stays whole in both cases. `ignoreIfUnreferenced="1"` changes nothing.
  Since 2026-12-25 it has no `link.xml`: the messages are written without reflection. A trimmed .NET 10 program that only names the server
  has 5,120 bytes of it, 77,824 before. Not run again with Unity's linker.

## The test suite as IL2CPP code

The test sources that `src/TestRunners/EmbeddedTestRunner` runs on .NET, in a console program, stripping Minimal. ARM64 has a
note of its own: [2026-12-24-il2cpp-arm64.md](2026-12-24-il2cpp-arm64.md).

| | Passed | Failed | Skipped |
|---|---:|---:|---:|
| IL2CPP 6000.0.85f1, before the fixes | ended by a segmentation fault, 4 tests had failed by then | | |
| IL2CPP 2021.3.45f2, with `next` `ab46dd5` | 1317 | 3 | 61 |
| IL2CPP 6000.0.85f1, with `next` `ab46dd5` | 1318 | 2 | 61 |
| IL2CPP 6000.0.85f1, with `next` `345f57b` | 1353 | 3 | 61 |
| .NET 8 (EmbeddedTestRunner), with `next` `345f57b` | 1414 | 0 | 3 |
| IL2CPP 6000.0.85f1, `batch/2026-12-24` at `9b4fffb` | 1423 | 3 | 64 |
| IL2CPP 6000.0.85f1, x64, `batch/2026-12-24-f` at `9d00839` with `e03f9f7` | 1971 | 4 | 69 |
| IL2CPP 6000.0.85f1, x64, `batch/2026-12-24-i` at `1bc8cdb` | 2003 | 4 | 73 |

What still fails comes from the runtime or the test:

- `Interop_Event_SubscribedSenderCanBeCollected`: Boehm's collector scans the stack conservatively and keeps the sender.
- `StringFormat_MatchesGoldenFile`: the sign of nan, `nan` for `-nan`. The bits of a nan depend on the compiler.
- 2021.3 only, `Issue291_CompiledExpressionDelegateIsCallable`: the test compiles an expression tree itself.
- From `345f57b` on, `InteropModes_GenericExtensionMethodsThatDoNotFitAreSkipped`: IL2CPP's `MakeGenericMethod` does not
  check constraints. A script sees `OfStructs<T>(this List<T>) where T : struct` on a `List<string>`, where .NET and
  Mono say that the name does not exist. What a call does there was not tried.
- With `155419a`, `AppendMode_OpensAPipe`: the test starts `mkfifo`, and `Process.Start` fails there.

`.github/workflows/unity.yml` will report these five as failures. With `345f57b`, 52 of the 61 skipped
tests count allocated bytes, which IL2CPP does not report. Three of the others are skipped on .NET too.

## The debug server

A program with `MoonSharpVsCodeDebugServer`, stripped at High, and a small client over TCP: initialize, attach, a
breakpoint with a condition, stack trace, scopes, variables, evaluate, set a variable, step, disconnect. All worked, the
script went on with the new value, and it also went on when the client died at a breakpoint. 6000.0 only.

## A library tour at High

57 results over the standard library, registered classes, structs, enums, events, delegates in both directions, typed
calls, table conversions, JSON, coroutines and bytecode: the same as from the same program on Mono, after the fix for
events, also with `next` `345f57b` and with `batch/2026-12-24-b` at `6339e3b`. 6000.0 only.

`print` in the same program, for `feat/unity-defaults`: `print('one', 2, nil, true, 1.5)` is one call of `Debug.Log` with
tabs between the values, `print()` an empty line, `{0}` stays as it is. A `DebugPrint` of the script or of
`Script.DefaultOptions` gets the text instead, and `Debug.Log` nothing.

## Native stack

IL2CPP cannot catch a stack overflow: it ends the process. `RuntimeHelpers.EnsureSufficientExecutionStack` checks
nothing there, so only the limit of 200 nested C# levels protects the player. Measured after the merge of `next`
`ab46dd5`, with 6000.0.85f1, a Release build for x64, by lowering the stack of the main thread until the program died
(steps of 4 KB):

| A Lua function that calls itself through | Per level | Endless recursion ends with a Lua error from |
|---|---:|---:|
| a C# delegate with a delegate parameter | 2.6 KB | 601 KB |
| `table.sort` | 2.1 KB | 514 KB |
| `string.gsub` | 2.1 KB | 510 KB |
| a method of a registered class | 1.7 KB | 422 KB |
| `coroutine.wrap` | 1.3 KB | 338 KB |
| `ScriptExecutionContext.Call` | 1.0 KB | 294 KB |
| `pcall(string.gsub, ...)`, two levels each | 2.0 KB for both | 283 KB |

`stack.sh` measured it again with `next` `345f57b`: 605 KB for the delegate, none more than 11 KB away from the table.

The program without recursion needs 87 KB of that. The parser and JSON at their limits need no more than 99 KB, and
`tostring`, `xpcall` and `require` of a Lua function do not nest in C#.

So a thread of 1 MB has room for the 200 levels, and a thread of 512 KB does not: there a script can end the player. A
host that runs scripts on its own threads should ask for 1 MB (`new Thread(start, 1024 * 1024)`). ARM64 needs up to
705 KB ([measured](2026-12-24-il2cpp-arm64.md#native-stack)). Builds with other compiler settings were not measured. A script that a C# method of the game calls deep in its own stack has less.

`return pcall(f)` in `f` runs forever, as on .NET; Lua 5.2 ends it with an error.

## Speed against `master`

`origin/master` against this branch with `next` `ab46dd5`, 6000.0.85f1, stripping Minimal, the two programs in turn on
one shared machine with its other jobs paused. The best time of each operation counts. Two runs of one program differ
by 1% on average, single rows by up to 19%.

| | Cases | Runs each, `master` and branch | Time of the branch, geometric mean |
|---|---:|---:|---:|
| `src/DevTools/Benchmarks/LuaWorkloads.cs` | 33 | 3 and 6 | 0.95 |
| `VmLoops/ops.lua` | 82 | 7 and 14 | 0.98 |

Table reads and writes gain most: `numfor_len` 0.67, `field_set` and `array_read` 0.73, `table_array_read` 0.78, `nbody`
0.83. Ten of the 115 rows need 10 to 24% more time, all small loops or strings. Five of them ran again, three times each: the empty
`for` loop takes 1.3 ns more (6.6 to 7.9 ns a turn, 6% more instructions), `s:upper()` and joining two constants 6 to
10%, `s:sub(2, 5)` and appending to a table 2 to 5%.

## Not checked

The engine itself, players, the editor and its importer, phones, Windows and macOS, WebGL, 2022.3, faster
(smaller) builds, incremental garbage collection.
