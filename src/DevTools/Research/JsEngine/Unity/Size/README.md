# What each part of the engine costs a Unity game

`size.sh` measures what the package adds to a game; `WITHOUT="proxy eval"` leaves out parts of [parts.txt](parts.txt) with [PartSize](../../../PartSize/README.md). Below is what a game would save, in KB
of 1,000 bytes: IL2CPP of Unity 2022.3.62f3 for ARM64 with `-Os`, against 6,688 KB of machine code and 4,714 KB of download at Minimal, and 5,569 and 3,951 at High (the whole program with .NET, without
Unity's own C++). The program is a component with one script (`game` in `Program.cs`), of the package at 57e5109f and later at 4ebe529e. Two runs of the same input gave the same bytes.

| Part | code, Minimal | download | code, High | download | A script that uses it without it |
|---|---:|---:|---:|---:|---|
| debugger | 93 | **55** | 186 | **127** | nothing: no script uses it |
| new code while the game runs (`Reload`) | 46 | **24** | 48 | **31** | nothing: only the editor uses it |
| both | 142 | **84** | 237 | **156** | |
| typed arrays and `DataView` | 67 | 32 | 73 | 43 | `ReferenceError: Uint8Array is not defined` |
| big integers | 23 | 11 | 0 | 0 | `ReferenceError: BigInt is not defined`; `10n` is a mistake in the syntax. High drops them already if no C# names them |
| `Proxy` | 29 | 16 | 29 | 18 | `ReferenceError: Proxy is not defined` |
| decorators | 19 | 10 | 20 | 13 | a mistake in the syntax, with its place |
| `eval`, `new Function` and `with` | 13 | 7 | 13 | 9 | an error when it is called. `with` cannot be in a module, so not in a script of this package |
| these five | 148 | 80 | 134 | 81 | |
| TypeScript | 41 | 22 | 42 | 27 | each `.ts` file fails |
| the text of objects in `console.log` | 41 | 21 | 43 | 27 | `[object Object]` |
| regular expressions | 105 | 63 | 112 | 98 | mistakes in the syntax |
| `\p{L}` and its like in them | 7 | 6 | 8 | 29 | a mistake in the syntax of the pattern |
| `WeakRef`, `using`, methods of iterators and sets | 41 | 21 | 43 | 27 | `is not a function`, `is not defined` |

Emptied methods still stand there and throw, so to leave the source out saves a little more. The debugger takes .NET's sockets along: that is why it is so large at High, where nothing else of a game may need them.
The profiler was not measured: it is not in this package yet.
