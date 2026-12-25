# From MoonSharp 2.0.0 to this library, by doing it

What [docs/upgrading.md](../../../../docs/upgrading.md) says was found here, on 2026-12-24 and 2026-12-25: code as a user of the original
writes it runs on MoonSharp 2.0.0 from NuGet, then on this repository with nothing else changed, and the outputs are
compared. Run it again before a release; a line of the page that no longer holds shows as a line that no longer differs.

| Folder | What |
|---|---|
| `tutorials` | The 32 tutorials of `src/Tutorial`, one after the other, without the one that opens a browser and the one that never ends. `X1.cs` is the tutorial's file with `IDebugger.Update` as 2.0.0 has it |
| `host` | A host of 400 lines: registered types, events, overloads, converters, a loader with `require`, coroutines, errors, JSON, bytecode (also a dump of 2.0.0 loaded here), a descriptor in the shape that Hardwire 2.0.0 wrote (`Wired.cs`), both debuggers, a module, proxies, `IUserDataType`, the options, an `IDebugger`, the REPL; and `game.lua`, 120 lines that try the language and the library, each in a `pcall` |
| `silent` | 251 cases of one line, in Lua (`cases.lua`) and in C#. A number prints as its value and not as the script's text of it, so a line that differs is another result. `run.sh` lists those that differ without an error on either side: what a game does not notice by itself |
| `results` | The outputs: `*-2.0.0.txt`, `*-lua52.txt` (this library with `LuaVersion.Lua52`), `*-lua55.txt` |

```sh
src/DevTools/Research/UpgradeFrom2/run.sh
```

All three build for .NET Framework 4.7.2 and run on Mono, because the remote debugger of 2.0.0 exists for .NET Framework only
and because Mono is what a Unity game of 2016 ran on. `NEW` is defined for the build against this repository: it guards the
two members that do not compile (`MoonSharpVsCodeDebugServer.Current`, the third parameter of `IDebugger.Update`) and the
line that sets Lua 5.2.

The result of 2026-12-25, at `94247aa8` and the same at `a58f0e37`, Mono 6.8 on linux-x64, in the time zone of New York:

| | Lines on 2.0.0 | Differ with Lua 5.2 set | Differ as Lua 5.5 |
|---|---:|---:|---:|
| `host` | 233 | 72 | 102 |
| `tutorials` | 86 | 2 | 7 |
| `silent` | 251 | 87, of them 74 without an error on either side | 122, of them 102 |

On 2026-12-24 the host had 69 and 99. The three new ones are `io` in a plain `new Script()`, `os.time` in a time zone that is not UTC (the run had none before), and `near <eof>` without quotes.

`silent` was built for .NET 10 as well (`net10.0` in the project). This library prints the same there but for the text of one .NET exception. 2.0.0 does not: `%.2f`, the 15 digits and `1E+15` are of Mono.
The lines of the page that bring an old result back were each run beside 2.0.0.

Not here: Unity, and a plugin that is not compiled again. The second is `src/TestRunners/BinaryCompatCheck`, which CI runs.
