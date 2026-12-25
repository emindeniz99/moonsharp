# From MoonSharp 2.0.0 to this library, by doing it

What [docs/upgrading.md](../../../../docs/upgrading.md) says was found here, on 2026-12-24 and 2026-12-25: code as a user of the original
writes it runs on MoonSharp 2.0.0 from NuGet, then on this repository with nothing else changed, and the outputs are
compared. Run it again before a release; a line of the page that no longer holds shows as a line that no longer differs.

| Folder | What |
|---|---|
| `tutorials` | The tutorials of `src/Tutorial`, one after the other, without the one that never ends. `X1.cs` is the tutorial's file with `IDebugger.Update` as 2.0.0 has it |
| `host` | A host of 400 lines: registered types, events, overloads, converters, a loader with `require`, coroutines, errors, JSON, bytecode (also a dump of 2.0.0 loaded here), a descriptor in the shape that Hardwire 2.0.0 wrote (`Wired.cs`), both debuggers, a module, proxies, `IUserDataType`, the options, an `IDebugger`, the REPL; and `game.lua`, 120 lines that try the language and the library, each in a `pcall` |
| `silent` | 273 cases of one line, in Lua (`cases.lua`) and in C#. A number prints as its value and not as the script's text of it, so a line that differs is another result. `run.sh` lists those that differ without an error on either side: what a game does not notice by itself |
| `game` | A made-up game in C# and Lua as somebody finished it on 2.0.0: an item database, a fight, a dialogue in a coroutine, a saved game, tooltips as expressions, a mod with an environment of its own. Compiled with Unity's compiler of 2021.3 it has no error, and as IL2CPP code of 6000.0 on Linux x64 it printed what it prints on Mono (`game-lua52.txt`) |
| `calls` | 150 calls of the C# API as old code writes them (`calls.txt`), each compiled and run on both, with the compiler of the .NET SDK and those of Unity 2021.3 and 6000.0: a new overload can make an old call ambiguous or take it. `calls/calls.py`, a minute |
| `results` | The outputs: `*-2.0.0.txt`, `*-lua52.txt` (this library with `LuaVersion.Lua52`), `*-lua55.txt` |

```sh
src/DevTools/Research/UpgradeFrom2/run.sh
```

All four build for .NET Framework 4.7.2 and run on Mono, because the remote debugger of 2.0.0 exists for .NET Framework only
and because Mono is what a Unity game of 2016 ran on. `NEW` is defined for the build against this repository: it guards the
two members that do not compile (`MoonSharpVsCodeDebugServer.Current`, the third parameter of `IDebugger.Update`) and the
line that sets Lua 5.2.

The result of 2026-12-25, at `c35ab30c`, Mono 6.8 on linux-x64, in the time zone of New York:

| | Lines on 2.0.0 | Differ with Lua 5.2 set | Differ as Lua 5.5 |
|---|---:|---:|---:|
| `host` | 233 | 73 | 103 |
| `tutorials` | 84 | 2 | 7 |
| `silent` | 273 | 97: 78 without an error on either side, 8 new errors | 140: 104 without an error, 25 new errors |
| `game` | 61 | 8 | 21 |

The others give an error on both with another text, or work now. An error that a `pcall` of the case caught counts as one.

On 2026-12-24 the host had 69 and 99. The new ones are the debugger in the browser, which this library has no more, `io` in a plain `new Script()`, `os.time` in a time zone that is not UTC (the run had none before), and `near <eof>` without quotes.

`silent` was built for .NET 10 as well (`net10.0` in the project). This library prints the same there but for the text of one .NET exception. 2.0.0 does not: `%.2f`, the 15 digits and `1E+15` are of Mono.
Of the 150 calls 20 differ, the same with each compiler: 2 do not compile any more (`new Script(0)`, a class derived from `Table`), 11 are async calls, which this package of
2.0.0 did not have, and the others are errors that work now, or an empty list of arguments. The code of `tutorials` and `host` was also compiled as Unity compiles it (C# 9, Unity's
defines, the source generator of the package) with both of Unity's compilers: only the two guarded members stop it.

The `math.random` of the page gave the same 1,000 numbers as 2.0.0 for `random()`, `random(100)`, `random(1, 100)` and `random(-50, 50)`, and the same 20 for ten other forms (fractions, texts, limits
in the wrong order), for twelve seeds, on Mono and on .NET 10, with Lua 5.2 and 5.5.

The lines of the page that bring an old result back were each run beside 2.0.0.

Not here: a Unity editor, and a plugin that is not compiled again. The second is `src/TestRunners/BinaryCompatCheck`, which CI runs.
