# From MoonSharp 2.0.0 to this library, by doing it

What [docs/upgrading.md](../../../../docs/upgrading.md) says was found here, on 2026-12-24: code as a user of the original
writes it runs on MoonSharp 2.0.0 from NuGet, then on this repository with nothing else changed, and the outputs are
compared. Run it again before a release; a line of the page that no longer holds shows as a line that no longer differs.

| Folder | What |
|---|---|
| `tutorials` | The 32 tutorials of `src/Tutorial`, one after the other, without the one that opens a browser and the one that never ends. `X1.cs` is the tutorial's file with `IDebugger.Update` as 2.0.0 has it |
| `host` | A host of 400 lines: registered types, events, overloads, converters, a loader with `require`, coroutines, errors, JSON, bytecode (also a dump of 2.0.0 loaded here), a descriptor in the shape that Hardwire 2.0.0 wrote (`Wired.cs`), both debuggers, a module, proxies, `IUserDataType`, the options, an `IDebugger`, the REPL; and `game.lua`, 120 lines that try the language and the library, each in a `pcall` |
| `results` | The outputs: `*-2.0.0.txt`, `*-lua52.txt` (this library with `LuaVersion.Lua52`), `*-lua55.txt` |

```sh
src/DevTools/Research/UpgradeFrom2/run.sh
```

It builds for .NET Framework 4.7.2 and runs on Mono, because the remote debugger of 2.0.0 exists for .NET Framework only
and because Mono is what a Unity game of 2016 ran on. `NEW` is defined for the build against this repository: it guards the
two members that do not compile (`MoonSharpVsCodeDebugServer.Current`, the third parameter of `IDebugger.Update`) and the
line that sets Lua 5.2.

The result of 2026-12-24, at `78c509a4` with the five overloads of `fix/upgrade-from-2`, Mono 6.8 on linux-x64: the host
prints 233 lines on 2.0.0, of which 69 differ with Lua 5.2 set and 99 as Lua 5.5; of 86 lines of the tutorials 2 and 7. On
.NET 10 the lines of this library are the same but for the texts of two .NET exceptions and the name of the platform.

Not here: Unity, and a plugin that is not compiled again. The second is `src/TestRunners/BinaryCompatCheck`, which CI runs.
