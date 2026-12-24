# The public surface of the original's last release

Written by `ApiCheck list DLL`, for `ApiCheck compare`. These files do not change.

| File | From |
|---|---|
| `MoonSharp.Interpreter.txt` | NuGet `MoonSharp` 2.0.0, `lib/net40-client` (package SHA-256 `6be871a1c30b36503900737d0b2c5c769942286a6e865d96a2a6912ca45ae060`) |
| `MoonSharp.VsCodeDebugger.txt` | NuGet `MoonSharp.Debugger.VsCode` 2.0.0, `lib/net40-client` (package SHA-256 `b8e4ad4f5aeeacf41cf362ec7966164cebbc91f2f78d88649c695a29a88fc4b8`) |
| `MoonSharp.RemoteDebugger.txt` | never a package: built from the fork's base, `fbd03678`, whose only change of a public member since 2.0.0 is `DebugServer.Update` with its `stackFrameIndex` |

The other builds of 2.0.0 have other classes in `Platforms`, and no `AsyncExtensions`. So `compare` shows
`DotNetCorePlatformAccessor` as new, which the build for .NET Core had. `MoonSharp.Hosting` is new in this fork.
