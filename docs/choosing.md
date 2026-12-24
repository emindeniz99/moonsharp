# MoonSharp or xLua-NG

- **MoonSharp** (this repository) is a Lua interpreter written in C#: Lua 5.5, or 5.2 by choice. It has no native code.
- **[xLua-NG](https://github.com/emindeniz99/xlua-ng)** is Lua in C (5.5.1; 5.4, 5.3 or LuaJIT by choice) with a bridge to
  C#. It needs a native library for each platform.

Neither has a release: both are built from source today.

## One script in both

The Lua file is the same for both:

```lua
local wave, coins = {}, 0

function start(count)
    for i = 1, count do wave[i] = { hp = 10 * i } end
end

function shoot(tower)                 -- the game calls this for every shot
    local target = wave[1]
    target.hp = target.hp - tower:Fire()
    if target.hp <= 0 then
        table.remove(wave, 1)
        coins = coins + 5
    end
    if #wave == 0 then print(tower.Shots .. " shots, " .. coins .. " coins") end
    return #wave > 0
end
```

MoonSharp:

```csharp
using System;
using MoonSharp.Interpreter;

public class Tower
{
    public int Shots { get; private set; }
    public int Fire() { Shots++; return 7; }
}

public static class Level
{
    public static void Play(string lua)
    {
        UserData.RegisterType<Tower>();                    // a script reaches the types you name
        var script = new Script();
        script.DoString(lua);                              // InterpreterException for an error in the script
        script.Call(script.Globals["start"], 3);
        var shoot = script.Globals.Get("shoot").Function.ToDelegate<Func<Tower, bool>>();
        var tower = new Tower();
        while (shoot(tower)) { }                           // prints "10 shots, 15 coins"
    }
}
```

xLua-NG:

```csharp
using XLua;

[LuaCallCSharp]                                            // bindings, written when the project compiles
public class Tower
{
    public int Shots { get; private set; }
    public int Fire() { Shots++; return 7; }
}

[CSharpCallLua] public delegate void StartWave(int count);
[CSharpCallLua] public delegate bool Shoot(Tower tower);   // players need a marked type for each Lua function

public static class Level
{
    static readonly LuaEnv env = new LuaEnv();             // one for the whole game

    public static void Play(string lua)
    {
        env.DoString(lua);                                 // LuaException for an error in the script
        env.Global.Get<StartWave>("start")(3);
        var shoot = env.Global.Get<Shoot>("shoot");
        var tower = new Tower();
        while (shoot(tower)) { }                           // prints "10 shots, 15 coins"
    }
}
```

## Facts

A cell names its source. "M" is `docs/` here, "X" is xLua-NG's repository. A cell without a number says why. Rows without a
source have the one of the game programs: 2026-12-24, one machine, the best of 25 runs.

| | MoonSharp | xLua-NG |
|---|---|---|
| Size added to an Android app (APK, ARM64, IL2CPP, October 2026) | 1.37 MB ([M](comparison-xlua-ng.md#apk-size-over-an-empty-project)) | 0.58 MB (minimal preset) to 1.62 MB (default) (same source) |
| Size added to an iOS app | not measured: needs a Mac with Xcode | 0.39 to 0.77 MB, zipped `.app` ([X](https://github.com/emindeniz99/xlua-ng/blob/main/build/SIZE.md)) |
| Nine game programs, time per step, Linux x64, IL2CPP code ([numbers](../src/DevTools/Research/WhichOne/README.md)) | 2.5 to 4.6 times that of xLua-NG with Lua 5.5, **with "Use incremental GC" off**. Unity has it on, and MoonSharp then takes about 1.3 times as long again ([why](research/2026-12-24-collection-length.md#implemented-write-barriers)); xLua-NG was not measured with it | with LuaJIT 2.1 to 21 times faster than with Lua 5.5, in eight of the nine; 1.3 to 2.5 times with its compiler off, as on iOS |
| 18 small loops on an Android phone, October 2026 | 4.8 times that of xLua-NG, geometric mean; 0.8 to 13.8 ([M](comparison-xlua-ng.md#pure-lua-on-the-phone)) | LuaJIT not measured on a phone |
| Lua calls a C# method with two numbers | 266 ns, 0 bytes of garbage | 73 ns, 0 bytes |
| Lua reads, writes a C# number property | 173 and 176 ns, 0 bytes | 70 and 66 ns, 0 bytes |
| Lua passes a string to C# and gets one back | 213 ns, 0 bytes | 167 ns, 64 bytes |
| Lua passes a struct of three floats and gets one back | 369 ns, 96 bytes | 192 ns, 0 bytes |
| C# calls a Lua function: two numbers; an object | 163 ns, 0 bytes; 192 ns, 64 bytes | 55 ns, 0 bytes; 96 ns, 0 bytes |
| C# reads a number from a Lua table | 31 ns, 0 bytes | 82 ns, 0 bytes |
| Start of a game: 50 C# types with generated bindings and 204 KB of Lua, IL2CPP code on Linux x64, medians ([X](https://github.com/emindeniz99/xlua-ng/blob/main/docs/research/2026-12-24-game-start.md)) | 43.3 ms with source, 22.8 ms with bytecode | 15.3 ms with source, 10.7 ms with bytecode |
| Ran in a Unity player | Android phone, October 2026. No player since; as IL2CPP code on Linux, 2,003 tests passed and 4 failed on x64, 2,001 and 6 on emulated ARM64, on 2026-12-24 ([M](research/2026-12-24-il2cpp-arm64.md)) | Android phone, iOS Simulator, macOS, WebGL; not Windows or Linux ([X](https://github.com/emindeniz99/xlua-ng#supported-versions-and-platforms)) |
| Ran outside Unity | .NET, Mono, NativeAOT (Linux x64), browser, JVM (Linux x64) ([M](hosting.md)) | .NET and Mono, with a library built for the system |
| New Lua code after release | yes, as text or bytecode | yes, as text or bytecode |
| Replace C# methods after release | no | with Lua, methods that were prepared before release ([X](https://github.com/emindeniz99/xlua-ng/blob/main/Assets/XLua/Doc/Hotfix_EN.md)) |
| Limits for scripts you do not trust | time, instructions, memory, and which libraries, in the same `Script` that reaches your C# types ([M](safe-scripts.md)) | none in `LuaEnv`, which reaches C#. `LuaScript` (preview; Lua 5.4, 5.5) has time, instruction and memory limits and reaches only functions you register ([X](https://github.com/emindeniz99/xlua-ng/blob/main/Assets/XLua/Doc/LuaScript.md)) |
| Debugger | a server for VS Code ([M](debugging.md)) | none included |

## Other Lua engines in C#

The same nine game programs as IL2CPP code on Linux x64 with Unity's default collector, 2026-12-24; time as a multiple of MoonSharp's at noon of
that day, lower is faster. No phone was measured.

| MoonSharp | Lua-CSharp 0.5.8 | NovaSharp 3.0.0 | Lunil 0.22.2 |
|---:|---:|---:|---:|
| 1 | 1.77 | 4.45 | 8.8 |

Lua-CSharp loads a script of 5 KB in 0.6 of MoonSharp's time and writes a float as text in a third. On .NET 10 it needs 1.18 times MoonSharp's time
for the nine programs. Calls, garbage, sizes and correctness: [the report](../src/DevTools/Research/Rivals/README.md).

## What each cannot do

**MoonSharp**

- `__gc`, and weak tables that empty themselves: they do when a script or the game asks for it ([hosting.md](hosting.md#weak-tables)).
- Strings of bytes: a string is UTF-16 characters, so `#"é"` is 1.
- Load Lua modules written in C.

**xLua-NG**

- Run on a platform without a build of its native library.
- Stop an endless loop, or cap the memory, of a script in a `LuaEnv`.
- Turn a Lua function into most C# delegate types in an IL2CPP player without its source generator, which Unity 2021.3 on
  Windows and Linux cannot load.
- Pass a string without a copy: each Lua string that reaches C# is a new C# string.

A script moves from one to the other when it stays within what both have. Both run Lua 5.5 unless you choose another version;
[lua-5.2-to-5.5.md](lua-5.2-to-5.5.md) has the differences between the versions.
