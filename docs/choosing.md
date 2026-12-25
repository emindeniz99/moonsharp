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

**On a phone** (Moto G Play 2024, Android 14, 2026-12-25; [all numbers](research/2026-12-25-engines-on-a-phone.md)) the nine game programs take
MoonSharp 2.4 times as long as xLua-NG with Lua 5.5. The originals are far behind both: MoonSharp 2.0.0 takes 17.6 times as long as MoonSharp
here, and Tencent's xLua 2.9 times as long as xLua-NG.

| Added to the download, in MB | Unity's default build | Unity's "Faster (smaller) builds" |
|---|---:|---:|
| MoonSharp | 1.34 | 1.22 |
| xLua-NG, default; minimal preset | 0.80; 0.60 | 0.67; 0.53 |
| MoonSharp 2.0.0 | 1.20 | 1.04 |
| Tencent's xLua | 1.28 | 1.18 |
| Lua-CSharp 0.5.8 | 1.02 | 0.79 |

The smaller build costs the games of our two engines 1 to 8% of speed on that phone.

The rows below about calls and the start of a game are older: 2026-12-24 in the morning, Linux x64, with MoonSharp's stack engine and Lua 5.2. On the
phone, with today's engine, a script calls a C# method in 454 ns with MoonSharp and 283 with xLua-NG, and reads a property in 194 and 302.

A cell names its source. "M" is `docs/` here, "X" is xLua-NG's repository. A cell without a number says why. Rows without a
source have the one of the game programs: 2026-12-24, one machine, the best of 25 runs.

| | MoonSharp | xLua-NG |
|---|---|---|
| Download added to an Android app: bundletool's size for an arm64 phone from the AAB, 2026-12-25 (Unity 6000.3.27f2, an empty project, IL2CPP, release, incremental collector, one script and one bound type) | 1.34 MB with stripping level High, 1.21 MB with Medium ([its parts](research/2026-12-25-binding-size.md#its-parts)) | with Lua 5.5, at `b75ae0e1`: default 0.80 and 0.72 MB, minimal preset 0.60 and 0.50 MB |
| Size added to an iOS app | not measured: needs a Mac with Xcode | 0.39 to 0.77 MB, zipped `.app` ([X](https://github.com/emindeniz99/xlua-ng/blob/main/build/SIZE.md)) |
| Nine game programs on an Android phone, 2026-12-25 | 2.4 times the time of xLua-NG, geometric mean; 2.0 to 3.2 ([M](research/2026-12-25-engines-on-a-phone.md)) | with Lua 5.5 |
| The same, Linux x64, stack engine, IL2CPP code ([numbers](../src/DevTools/Research/WhichOne/README.md)) | 2.5 to 4.6 times that of xLua-NG with Lua 5.5, **with "Use incremental GC" off**. Unity has it on, and MoonSharp then takes about 1.2 times as long ([why](research/2026-12-24-collection-length.md#implemented-write-barriers)); xLua-NG was not measured with it | with LuaJIT 2.1 to 21 times faster than with Lua 5.5, in eight of the nine; 1.3 to 2.5 times with its compiler off, as on iOS |
| 18 small loops on an Android phone, October 2026 | 4.8 times that of xLua-NG, geometric mean; 0.8 to 13.8 ([M](comparison-xlua-ng.md#pure-lua-on-the-phone)) | LuaJIT not measured on a phone |
| Lua calls a C# method with two numbers | 266 ns, 0 bytes of garbage | 73 ns, 0 bytes |
| Lua reads, writes a C# number property | 173 and 176 ns, 0 bytes | 70 and 66 ns, 0 bytes |
| Lua passes a string to C# and gets one back | 213 ns, 0 bytes | 167 ns, 64 bytes |
| Lua passes a struct of three floats and gets one back | 369 ns, 96 bytes | 192 ns, 0 bytes |
| C# calls a Lua function: two numbers; an object | 163 ns, 0 bytes; 192 ns, 64 bytes | 55 ns, 0 bytes; 96 ns, 0 bytes |
| C# reads a number from a Lua table | 31 ns, 0 bytes | 82 ns, 0 bytes |
| Start of a game: 50 C# types with generated bindings and 204 KB of Lua, IL2CPP code on Linux x64, medians ([X](https://github.com/emindeniz99/xlua-ng/blob/main/docs/research/2026-12-24-game-start.md)) | 43.3 ms with source, 22.8 ms with bytecode | 15.3 ms with source, 10.7 ms with bytecode |
| Ran in a Unity player | Android phone, 2026-12-25. As IL2CPP code on Linux x64, about 2,260 tests pass and 2 to 4 fail, for reasons outside the library ([M](research/2026-12-24-incremental-collector.md#result)) | Android phone, iOS Simulator, macOS, WebGL; not Windows or Linux ([X](https://github.com/emindeniz99/xlua-ng#supported-versions-and-platforms)) |
| Ran outside Unity | .NET, Mono, NativeAOT (Linux x64), browser, JVM (Linux x64) ([M](hosting.md)) | .NET and Mono, with a library built for the system |
| New Lua code after release | yes, as text or bytecode | yes, as text or bytecode |
| Replace C# methods after release | no | with Lua, methods that were prepared before release ([X](https://github.com/emindeniz99/xlua-ng/blob/main/Assets/XLua/Doc/Hotfix_EN.md)) |
| Limits for scripts you do not trust | time, instructions, memory, and which libraries, in the same `Script` that reaches your C# types ([M](safe-scripts.md)) | none in `LuaEnv`, which reaches C#. `LuaScript` (preview; Lua 5.4, 5.5) has time, instruction and memory limits and reaches only functions you register ([X](https://github.com/emindeniz99/xlua-ng/blob/main/Assets/XLua/Doc/LuaScript.md)) |
| Debugger | a server for VS Code ([M](debugging.md)) | none included |

## Other Lua engines in C#

The same nine game programs as IL2CPP code on Linux x64 with Unity's default collector, 2026-12-24. The time is a multiple of the stack engine's
at noon of that day; lower is faster. On a phone Lua-CSharp takes 3.4 times as long as MoonSharp ([all numbers](research/2026-12-25-engines-on-a-phone.md)).


| MoonSharp, register engine, that evening | MoonSharp, stack engine, noon | Lua-CSharp 0.5.8 | NovaSharp 3.0.0 | Lunil 0.22.2 |
|---:|---:|---:|---:|---:|
| 0.44 | 1 | 1.77 | 4.45 | 8.8 |

Part of the way from 1 to 0.44 is the cheaper work for Unity's collector, which both engines have now. On .NET 10 Lua-CSharp needs 1.18 of the time
at noon, the register engine 0.81. Lua-CSharp loads a script of 5 KB in 0.6 of MoonSharp's time and writes a float as text in a third. Calls, garbage, sizes and correctness: [the report](../src/DevTools/Research/Rivals/README.md).

## Engines on iOS

Apple lets no app make machine code while it runs. An engine whose speed comes from a compiler of its own (a JIT) runs there as an interpreter,
if at all ([sources](research/landscape/platform-constraints.md)). So a number with a JIT says nothing about an iPhone, and this page
marks it.

| Engine | On iOS | Compare it with ours by |
|---|---|---|
| MoonSharp, Lua-CSharp | runs as on Android: C#, compiled by IL2CPP | the same game programs, on any phone |
| Jint 4.18.2 (JavaScript in C#) | the same | the same programs in JavaScript: 9.2 times the time of MoonSharp [on an Android phone](research/2026-12-25-engines-on-a-phone.md#javascript-and-compilers-at-run-time), 9.8 as IL2CPP code on Linux x64. Adds 4.89 MB to a download |
| xLua-NG with Lua 5.5 | runs as on Android | the same game programs, on any phone |
| xLua-NG with LuaJIT | without its compiler, which is 1.9 times faster than Lua 5.5 on an Android phone (with it 11 times), and Lua 5.1 as the language | the numbers with the compiler off |
| PuerTS with QuickJS | runs as on Android; QuickJS has no JIT anywhere | 1.7 times the time of MoonSharp [on an Android phone](research/2026-12-25-engines-on-a-phone.md#javascript-and-compilers-at-run-time), and it adds 1.26 MB. QuickJS-ng 0.19.0 alone, a program in C, takes 0.97 on Linux x64 |
| PuerTS with V8 | only as an interpreter (`--jitless`), and its library has 26 MB before the linker | without its JIT 0.48 of the time of MoonSharp [on an Android phone](research/2026-12-25-engines-on-a-phone.md#javascript-and-compilers-at-run-time), with it 0.06; adds 6.95 MB there. In PuerTS's own table `fib(40)` takes 17.5 s on an iPhone XS Max without the JIT, 20.6 s with xLua |
| Luau | its interpreter; its native code does not. The Unity package that we found has no iOS build | not compared |
| HybridCLR (C# as the script) | an interpreter inside IL2CPP, which it patches | not compared |

No engine here was measured on an iPhone by us yet.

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
