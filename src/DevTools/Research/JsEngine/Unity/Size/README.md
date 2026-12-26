# What each part of the engine costs a Unity game

`size.sh` measures what the package adds to a game, and `ticks.sh` what each tick of *Project Settings > JavaScript Engine* is worth: it compiles the game with and without the symbol and writes the difference
into `../Editor/JsSizes.cs`, where the page has its KB from. KB are 1,000 bytes of download: IL2CPP of Unity 2022.3.62f3 for ARM64 with `-Os`, the whole program with .NET, without Unity's own C++. The game is a
component with one script (`game` in `Program.cs`): 4,615 KB at Minimal and 3,881 at High.

| Tick | Minimal | High |
|---|---:|---:|
| Typed arrays | 49 | 48 |
| Objects in console.log | 23 | 24 |
| WeakRef and using | 12 | 13 |
| Proxy | 12 | 12 |
| Big integers | 17 | 19 |
| Decorators | 11 | 9 |
| eval and with | 8 | 8 |
| Regular expressions | 101 | 98 |
| `\p{..}` in regular expressions | 35 | 27 |
| TypeScript | 21 | 26 |
| **Small**: the first seven off | **135** | **130** |
| Temporal, which a new project does not have, like the rest | 97 | 94 |
| Bundled libraries (the module Package) | 13 | 11 |
| Web, with these in it, and without the texts of its parts, which are assets: 31 KB for all, with gzip | 29 | 29 |
| Atomics | 9 | 11 |
| DeterministicMath | 17 | 14 |
| JSX | 17 | 16 |
| Packages of npm | 28 | 29 |
| Debugger and profiler in release builds | 156 | 158 |
| CountHeap and WhoKeeps in release builds; High drops them if the game does not call them | 30 | 0 |

Package, Web, Atomics and DeterministicMath are measured with Unity 6000.0.85f1, where Temporal gives 96 and 95.

[PartSize](../../../PartSize/README.md) (`WITHOUT="proxy eval"` with [parts.txt](parts.txt)) empties the methods of a part instead. It needs no change in the engine and is good for a first look: before the ticks
were there it said 80 KB for five of these parts, 21 for the text of objects and 29 for `\p{..}`. It is too low where a class keeps its tables and types, and too high where others take the part's place.

**The parser and the compiler** together are 169 KB of download at Minimal and 220 at High, for a game that has nothing but [compiled files](../../Bytecode.md#measured), and what reads those files is 21 and 11 (Unity 6000.0.85f1). Neither is a tick: they are the parts `compiler` and `bytecode` of parts.txt.

## What a finished game does not have

The debugger, the profiler, `Engine.Reload` and the console are for the editor and for development builds. The same game at 1593637c2, before and after they left (the profiler was not there yet):

| | code, Minimal | download | code, High | download |
|---|---:|---:|---:|---:|
| with the debugger and `Reload` | 6,733 | 4,743 | 5,614 | 3,978 |
| their methods emptied | 6,595 | 4,661 | 5,379 | 3,824 |
| not compiled: a release build | 6,482 | **4,578** | 5,383 | **3,828** |

So a release build is 165 KB smaller to download at Minimal and 150 at High. The debugger takes .NET's sockets along, and at Minimal they stay as long as its methods are there, though empty. Of the DLL's members
5,505 have the same instructions as before; what changed or went belongs to the two.

## What waiting costs

`this.wait` and its like and `AbortController`, before (06eb18f70) and after (8987c3127), with Unity 6000.0.85f1 for x64 and not for ARM64: 30 KB of code and 16 KB to download at Minimal, 27 and 19 at High.
