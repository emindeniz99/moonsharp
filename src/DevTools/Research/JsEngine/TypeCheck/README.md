# Type errors in Unity's Console, without Node

The compiler of TypeScript is a program in JavaScript, and [our engine](../README.md) runs it. So the Unity editor can say what `tsc --noEmit` says, on a machine that has Unity and no Node.
It is an optional part of the [Unity package](../Unity/README.md#type-errors-in-the-console), off until somebody sets a tick. Tried in 2022.3.62f3 and 6000.3.27f2 in batch mode; nobody has looked at it in an open editor.

Nothing of TypeScript is shipped with the package or part of a game. The user brings it or clicks a button that says the address and the size; the download is compared with npm's hash (SHA-512).

**Versions:** 5.9 and 6.0. From 7.0 on (July 2026) TypeScript is a native program, and its package has no `typescript.js`; the message says so. 6.0.3 is the last one that works, and it will not learn the syntax of later versions.

## How it works

| Part | What it does |
|---|---|
| [CompilerPackage.cs](CompilerPackage.cs) | gives the files of the package, from the folder or out of the `.tgz` |
| [check.js](check.js) | asks the compiler for all messages. It keeps what it knows between two checks: the compiler's own `BuilderProgram` looks only at files that a change can reach |
| [TypeChecker.cs](TypeChecker.cs) | an engine on a thread of its own, through the public API. Its methods never wait. A change during a check ends that check (the compiler asks between two statements), and the next one goes on from there |
| [Editor/TypeErrors.cs](Editor/TypeErrors.cs) | tells the checker which `.ts`, `.tsx` and imported `.json` files Unity imported, deleted or moved, and gives the messages to the importer; the tick on the page of the settings |
| [Editor/CompilerDownload.cs](Editor/CompilerDownload.cs) | the button |
| [Trial.cs](Trial.cs) | an editor for tests: a main thread that must not wait |

The settings are those of `Assets/tsconfig.json`, else those of the package. The types of the engine, of Unity and of the game's own C# classes come from the same text that is written to `Assets/JsEngine.d.ts` for
code editors, but from memory, so nobody has to write that file.

**What was decided, and why**

- **A thread, not a process.** A second program would need Node or .NET on the user's machine.
- **Nothing before the first change.** Opening a project, or pressing Play, loads no compiler. Without the tick, or without a `.ts` file, nothing ever does.
- **A reload of C# ends it.** Unity throws away all managed state then, also at Play if Domain Reload is on. The next change of a script loads the compiler again, in the background. A check that a reload ended is made again.
- **A message stays in the Console until it is repaired**, also after Clear, Play and a reload of C#, and then goes by itself: [ScriptErrors.cs](../Unity/Editor/ScriptErrors.cs), for mistakes in the syntax too.
  Unity has no public way to take a line out. The messages of an import (`LogImportError`) stay as well; the documentation does not say it. Tried on 2026-12-25 in 2022.3 and 6000.3, in batch mode.
  So this one file calls two internal methods of `UnityEngine.Debug` by reflection, `LogSticky` and `RemoveLogEntriesByIdentifier`. **That is an exception to the rule "public Unity mechanisms only"**, for the editor alone:
  2021.3, 2022.3 and 6000.0 have both, and `Unity/check.sh` says it of each editor. Without them the messages are common ones, a line says when a file has no error any more, and the page of the settings says so.
- **What is wrong is kept** in `Library/JsEngine.Errors.txt`, so an editor that starts shows it without a check, and in `Library/JsEngine.TypeCheck.txt` the hash of each file that was checked. Unity imports files again that
  have not changed; those are no reason to load the compiler.
- **Errors in the declarations are not shown**, as with `skipLibCheck`: nobody could repair them. A project without Unity's physics has some.
- **After C# was compiled** the declarations are compared with those of the last check. Only if they differ is there a check, and only then the compiler is loaded.
- **The tick is a file in `ProjectSettings`**, not a scripting define symbol as for the modules: it changes nothing in a game, and all C# would be compiled again for it.
- **It stops nothing.** A script with type errors runs, as everywhere else with TypeScript.
- **Not while the game runs.** The compiler holds about 120 MB, in the heap of the editor, and each collection looks at them. So Play ends it, and what changed meanwhile is checked afterwards.

## What it costs

A folder with 16 scripts (a game of 14 and two others), the types of the engine and 53 files of TypeScript's library, on 4 cores of a server (x64), three runs of each. In ms:

| | Load the compiler | First check | After a change in one file | After a change in all | Memory in use | Process at most |
|---|---:|---:|---:|---:|---:|---:|
| Node 24 | 129 to 140 | 442 to 506 | 33 to 34 | 228 to 288 | | |
| .NET 10 | 852 to 1,209 | 1,447 to 1,898 | 27 to 39 | 688 to 836 | 74 MB | 286 MB |
| .NET 10, NativeAOT | 296 to 310 | 993 to 1,252 | 23 to 35 | 576 to 802 | 74 MB | 241 MB |
| **Unity's Mono**, Code Optimization: Release | 835 to 1,287 | 1,549 to 2,557 | 34 to 41 | 879 to 1,477 | 117 to 124 MB | 246 MB |
| **Unity's Mono**, Code Optimization: Debug | 2,339 to 2,955 | 7,207 to 9,518 | 154 to 206 | 4,622 to 4,946 | 117 to 127 MB | 249 MB |
| IL2CPP (6000.0, x64) | 593 to 735 | 1,298 to 1,571 | 30 to 35 | 926 to 1,146 | 115 to 117 MB | 195 MB |

- **An editor has Debug by default.** There the first messages come after 9 to 12 seconds, in the background, and those of a change in a fifth of a second. An engine that comes as a DLL, compiled with optimizations, takes a quarter less (2.0 and 6.0 seconds).
- **The main thread** of an editor on Mono waited 0.11 seconds at most in [Trial.cs](Trial.cs): that is a collection, 10 to 12 in the first check and none or one after a change. The editor's incremental collector was not tried.
- **Where the time is:** in the instructions of the program, evenly (19,069 million of the processor for all of the above, NativeAOT): the main loop 43%, calls 11%, the parser and our compiler for the 9 MB 9%, the garbage
  collector 7% without its write barriers. 5.5 million reads of a property missed their cache and cost 7.9% with what they call, since the nodes of a syntax tree have many shapes; 18.7 million
  questions whether a value is true went through a call, 2.8%.

**In Play mode, and after the compiler was let go.** `app typecheck-play` on Unity's Mono (6000.0.85f1, x64), a "game" with 500,000 live arrays and 20 KB of garbage in each frame, 2 scripts and the declarations. No editor, and Mono's collector
without its incremental mode, which an editor has:

| | Objects | A full collection |
|---|---:|---:|
| Before | 96 MB | 22 to 31 ms |
| The compiler waits for a change | 236 to 239 MB | 116 to 131 ms |
| It was let go, as at Play, at ten moments, twice in Debug and twice in Release | 96 to 97 MB | 22 to 41 ms |

- **So Play has none of it:** no object, no thread, and no call in a frame, since the check takes itself out of `EditorApplication.update`. A file that is saved in Play mode costs a flag.
- **The process** has 137 to 154 MB a second later, 117 before, and 291 to 295 while the compiler waits.
- **Play in the middle of the first check:** its thread ends some milliseconds to half a second later, once 1.2, for another thread can end a script (`Runtime.EndSoon`). Only the reading of the 9 MB cannot be ended. Who changes
  a script for the first time and presses Play in the next three seconds has a thread of low priority for up to 3.7 seconds more (Debug; 1.7 in Release). The longest frame of the "game" afterwards took 4.2 ms, most
  longest ones 0.1; frames while that thread ran were not measured.

## Is it right?

- **All 12,046 test cases of TypeScript 5.9.3** (`tests/cases/compiler` and `conformance`), each checked alone with the settings of [types](../types), give the same 64,280 lines in our engine and in Node.
- The game above gives the same after each change, on all six programs of the table. TypeScript 6.0.3 gives there what it gives in Node.
- One fault of the engine came up: a function could not have more than 32,767 instructions, and that around the whole compiler has 47,967. The limit is 65,535 now ([far-jumps.js](../Tests/far-jumps.js)).

```sh
Tests/unity-mono.sh UNITY_DATA OUT                                                      # the host on Unity's own Mono; Tests/il2cpp.sh for IL2CPP
OUT/app tsc PACKAGE types/tsconfig.json FOLDER TypeCheck/check.js                 # or a file that lists test cases, with absolute paths
node Tests/typescript-compiler/node.cjs PACKAGE types/tsconfig.json FOLDER        # must say the same
OUT/app typecheck typescript-6.0.3.tgz types/tsconfig.json FOLDER TypeCheck/check.js   # with an editor that must not wait
OUT/app typecheck-play typescript-6.0.3.tgz types/tsconfig.json FOLDER TypeCheck/check.js   # what a game notices of it; fails if memory stays behind
TYPESCRIPT_TGZ=typescript-6.0.3.tgz Unity/check.sh                                # the part in the editor, on stubs of Unity: Unity/Check/Types.cs
```

## Not done

- **No open editor.** In batch mode the check itself was right in both versions. What came of it, the messages that go when they are repaired, is played on stubs only (`Unity/Check/Types.cs`), and compiles with the
  compilers and against the DLLs of 2021.3, 2022.3 and 6000.0. The steps are in the message of the commit that added it.
- **Parts of the engine that a project leaves out** are missing for TypeScript's compiler too. Without big integers, `Proxy`, typed arrays, decorators,
  TypeScript, `WeakRef`, the texts of the console or the classes of Unicode it says the same as with them; without regular expressions, `eval` and `using` it was not tried, since the engine did not compile without them on the day of the merge.
- A reload that comes while the 9 MB are read waits for the thread, or ends it: up to 3.7 seconds in Debug, see above. A check of the time in our parser would end that too.
- `paths`, `include` and `references` of a `tsconfig.json` are not read: all `.ts` and `.tsx` files below `Assets` are one program.
- The types of packages are those in `node_modules` beside `Assets`, as TypeScript finds them, also in `node_modules/@types`. Another version that `npm install` brings counts from the next Play or start of the editor on.
- Loading could begin when a code editor gets the focus, or the 9 MB be compiled once and kept: loading is a third of the wait.
