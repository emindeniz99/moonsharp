# Type errors in Unity's Console, without Node

**A design and a prototype, in no package and promised to nobody.** The compiler of TypeScript is a program in JavaScript, and [our engine](../README.md) runs it. So the Unity editor can say what `tsc --noEmit` says, on a machine that has
Unity and no Node.

## What the user does

1. Puts `typescript-6.0.3.tgz` from npm into the folder of the project, beside `Assets`, as it is: `https://registry.npmjs.org/typescript/-/typescript-6.0.3.tgz`. Or they have `node_modules/typescript` there already.
2. Changes a script. The errors of all scripts are in the Console some seconds later, and those of later changes at once. A click on the place opens the file.

Without the package nothing happens, and nothing is loaded. Nothing of it is shipped with ours, downloaded by it, or part of a game: all of this is in the editor.

**Versions:** 5.9 and 6.0. From 7.0 on (July 2026) TypeScript is a native program, and its package has no `typescript.js`; the message says so. 6.0.3 is the last one that works, and it will not learn the syntax of later versions.

## How it works

| Part | What it does |
|---|---|
| [CompilerPackage.cs](CompilerPackage.cs) | gives the files of the package, from the folder or out of the `.tgz` |
| [check.js](check.js) | asks the compiler for all messages. It keeps what it knows between two checks: the compiler's own `BuilderProgram` looks only at files that a change can reach |
| [TypeChecker.cs](TypeChecker.cs) | an engine on a thread of its own, through the public API. Its methods never wait. A change during a check ends that check (the compiler asks between two statements), and the next one goes on from there |
| [Editor/TypeErrors.cs](Editor/TypeErrors.cs) | tells the checker which `.ts` files Unity imported, deleted or moved, and writes to the Console |
| [Trial.cs](Trial.cs) | an editor for tests: a main thread that must not wait |

The settings are those of `Assets/tsconfig.json`, which the package can write already (*Assets > Create > JavaScript Types for Code Editors*), and the types of Unity and of the game come from `Assets/JsEngine.d.ts`.

**What was decided, and why**

- **A thread, not a process.** A second program would need Node or .NET on the user's machine.
- **Nothing before the first change.** Opening a project, or pressing Play, loads no compiler.
- **A reload of C# ends it.** Unity throws away all managed state then, also at Play if Domain Reload is on. The next change of a script loads the compiler again, in the background. A check that a reload ended is made again.
- **Only new messages.** Unity has no public way to take a line out of the Console. So a message that was there after the last check is not said again, and "no errors any more" is.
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

## Is it right?

- **All 12,046 test cases of TypeScript 5.9.3** (`tests/cases/compiler` and `conformance`), each checked alone with the settings of [types](../types), give the same 64,280 lines in our engine and in Node.
- The game above gives the same after each change, on all six programs of the table. TypeScript 6.0.3 gives there what it gives in Node.
- One fault of the engine came up: a function could not have more than 32,767 instructions, and that around the whole compiler has 47,967. The limit is 65,535 now ([far-jumps.js](../Tests/far-jumps.js)).

```sh
Tests/unity-mono.sh UNITY_DATA OUT                                                      # the host on Unity's own Mono; Tests/il2cpp.sh for IL2CPP
OUT/app tsc PACKAGE types/tsconfig.json FOLDER TypeCheck/check.js                 # or a file that lists test cases, with absolute paths
node Tests/typescript-compiler/node.cjs PACKAGE types/tsconfig.json FOLDER        # must say the same
OUT/app typecheck typescript-6.0.3.tgz types/tsconfig.json FOLDER TypeCheck/check.js   # the prototype, with an editor that must not wait
TypeCheck/stage.sh OUT UNITY_DATA                                                 # a folder for Assets, compiled against the DLLs of that editor
```

## Not done

- **No Unity editor ran it.** The editor part compiles against the DLLs of 2021.3 and 6000.0 without a warning; the Console, the links and the events of Play and of a reload want a try by hand.
- A reload that comes while the 9 MB are read waits for the thread, or ends it: nothing in the engine stops a script from another thread, only the compiler's own questions do. A `Stop()` in the public API would do.
- `paths`, `include` and `references` of a `tsconfig.json` are not read, nor are types from `node_modules/@types`: all `.ts` files below `Assets` are one program.
- Loading could begin when a code editor gets the focus, or the 9 MB be compiled once and kept: loading is a third of the wait.
