# MoonSharp, a fork

A Lua interpreter in C# for .NET and Unity, for Lua 5.5 and Lua 5.2: a fork of [MoonSharp](https://github.com/moonsharp-devs/moonsharp) by
Marco Mastropaolo and contributors, with its namespace and API.

```csharp
using MoonSharp.Interpreter;

var script = new Script();
script.Globals["roll"] = (System.Func<int, int>)(sides => 4);
System.Console.WriteLine(script.DoString("return roll(6) * 2").Number);   // 8
```

**Coming from MoonSharp 2?** A new `Script` runs Lua 5.5 now. This line, before the first one, keeps your scripts as they are:
`Script.DefaultOptions.LanguageVersion = LuaVersion.Lua52;`. [What else such a program meets](https://github.com/emindeniz99/moonsharp/blob/master/docs/upgrading.md) is
on one page.

- [First steps in a .NET project](https://github.com/emindeniz99/moonsharp#first-steps-in-a-net-project)
- [What is different from the original](https://github.com/emindeniz99/moonsharp/blob/master/CHANGELOG.md)
- [Limits for scripts you do not trust](https://github.com/emindeniz99/moonsharp/blob/master/docs/safe-scripts.md)
- For Unity there is a package of its own: [First steps in Unity](https://github.com/emindeniz99/moonsharp#unity-package-upm)
