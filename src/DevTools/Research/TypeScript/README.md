# TypeScript by way of TypeScriptToLua

For [2026-12-24-typescript-to-lua.md](../../../../docs/research/2026-12-24-typescript-to-lua.md). Needs Node, npm and the .NET 10 SDK.

```sh
src/DevTools/Research/TypeScript/run.sh /path/outside/the/repository
```

It installs the compilers there, with their versions pinned, and prints which of the 45 programs do not print what node prints, the calls to
C#, and the time and garbage of the nine games. All of `programs/`, `games.ts` and `use.ts` are our own.

- `host/Program.cs map DIR FILE` runs a bundle whose `update` fails, and gives the position in the TypeScript by the `.map` file.
- `host/Program.cs load FILE` says what loading a file costs.
- The smallest project for a Unity game is now [the tested sample](../../../Tools/MoonSharp.LuaCats.Tests/typescript/sample).
