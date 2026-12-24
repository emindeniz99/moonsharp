# The public surface of the original's last release

Written by `ApiCheck list DLL`, for `ApiCheck compare`. These files do not change.

| File | From |
|---|---|
| `MoonSharp.Interpreter.txt` | NuGet `MoonSharp` 2.0.0, `lib/net40-client` (package SHA-256 `6be871a1c30b36503900737d0b2c5c769942286a6e865d96a2a6912ca45ae060`) |
| `MoonSharp.VsCodeDebugger.txt` | NuGet `MoonSharp.Debugger.VsCode` 2.0.0, `lib/net40-client` (package SHA-256 `b8e4ad4f5aeeacf41cf362ec7966164cebbc91f2f78d88649c695a29a88fc4b8`) |
| `MoonSharp.RemoteDebugger.txt` | built from the fork's base, `fbd03678`, whose only change of a public member since 2.0.0 is `DebugServer.Update` with its `stackFrameIndex`. NuGet has `MoonSharp.Debugger` 2.0.0 (package SHA-256 `ef6414356f2cc253447b05165af7cba7b99eea758a54ecd62cf4f96ea4887c71`, for .NET Framework 3.5 and 4.0 only); this list was not made from it |

The other builds of 2.0.0 have other classes in `Platforms`, and no `AsyncExtensions`. So `compare` shows
`DotNetCorePlatformAccessor` as new, which the build for .NET Core had. `MoonSharp.Hosting` is new in this fork.
