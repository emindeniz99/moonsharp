# What each part of the engine costs a Unity game

`size.sh` measures what the package adds to a game; `WITHOUT="proxy eval"` leaves out parts of [parts.txt](parts.txt) with [PartSize](../../../PartSize/README.md). Below is what a game would save, in KB
of 1,000 bytes: IL2CPP of Unity 2022.3.62f3 for ARM64 with `-Os`, against 6,688 KB of machine code and 4,714 KB of download at Minimal, and 5,569 and 3,951 at High (the whole program with .NET, without
Unity's own C++). The program is a component with one script (`game` in `Program.cs`), of the package at 4ebe529e. Two runs of the same input gave the same bytes.

| Part | code, Minimal | download | code, High | download | A script that uses it without it |
|---|---:|---:|---:|---:|---|
| typed arrays and `DataView` | 67 | 32 | 73 | 43 | `ReferenceError: Uint8Array is not defined` |
| big integers | 23 | 11 | 0 | 0 | `ReferenceError: BigInt is not defined`; `10n` is a mistake in the syntax. High drops them already if no C# names them |
| `Proxy` | 29 | 16 | 29 | 18 | `ReferenceError: Proxy is not defined` |
| decorators | 19 | 10 | 20 | 13 | a mistake in the syntax, with its place |
| `eval`, `new Function` and `with` | 13 | 7 | 13 | 9 | an error when it is called. `with` cannot be in a module, so not in a script of this package |
| these five | 148 | 80 | 134 | 81 | |
| TypeScript | 41 | 22 | 42 | 27 | each `.ts` file fails |
| the text of objects in `console.log` | 41 | 21 | 43 | 27 | `[object Object]` |
| regular expressions | 105 | 63 | 112 | 98 | mistakes in the syntax |
| `\p{L}` and its like in them | 7 | 29 | 8 | 29 | a mistake in the syntax of the pattern |
| `WeakRef`, `using`, methods of iterators and sets | 41 | 21 | 43 | 27 | `is not a function`, `is not defined` |

Emptied methods still stand there and throw, so to leave the source out saves more, and `\p{L}` shows a trap: its cost is a table of Unicode, which Minimal keeps with its class when all methods are empty. The
tool said 6 KB for Minimal until the table went too.

**The parser and the compiler** together are 157 KB of download at Minimal and 192 at High, for a game that has nothing but [compiled files](../../Bytecode.md#measured), and what reads those files is 21 and 11 (Unity 6000.0.85f1). Neither is a tick: they are the parts `compiler` and `bytecode` of parts.txt.

## What a finished game does not have

The debugger, the profiler and `Engine.Reload` are for the editor and for development builds. The same game at 1593637c2, before and after they left (the profiler was not there yet):

| | code, Minimal | download | code, High | download |
|---|---:|---:|---:|---:|
| with the debugger and `Reload` | 6,733 | 4,743 | 5,614 | 3,978 |
| their methods emptied | 6,595 | 4,661 | 5,379 | 3,824 |
| not compiled: a release build | 6,482 | **4,578** | 5,383 | **3,828** |

So a release build is 165 KB smaller to download at Minimal and 150 at High. The debugger takes .NET's sockets along, and at Minimal they stay as long as its methods are there, though empty. Of the DLL's members
5,505 have the same instructions as before; what changed or went belongs to the two.
