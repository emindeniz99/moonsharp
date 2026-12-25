# MoonSharp in a Unity project

What the first steps in [README.md](../README.md#unity-package-upm) leave out.

## When scripts are read

The default loader, `UnityAssetsScriptLoader`, reads `Resources`, which Unity does not allow in the initialiser of a field:
create a `Script` in `Start` or `Awake`. It reads them once in each play session: when the game first uses `Script`, and in a later session
of the same process when it first loads a script. A
script that you save in the editor while the game plays goes on in the running game ([script-reload.md](script-reload.md)). With **MoonSharp >
Reload Scripts in Play Mode** turned off it is read in the next session, also when Domain Reload is turned off or does not exist
(Unity 7); `script.Options.ScriptLoader = new UnityAssetsScriptLoader()` reads at once.

## A project whose scripts are Lua 5.2

A new `Script` runs Lua 5.5. A project with scripts for MoonSharp 2 says so once, in a file of its own under `Assets`, and changes no
other line:

```csharp
using MoonSharp.Interpreter;
using UnityEngine;

static class LuaSettings
{
#if UNITY_EDITOR
    [UnityEditor.InitializeOnLoadMethod]
#endif
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void UseLua52()
    {
        Script.DefaultOptions.LanguageVersion = LuaVersion.Lua52;
    }
}
```

Unity calls it before the first scene loads, in players and in play mode, and in the Editor for your own tools. It counts for every
`Script` made after it, so make none in the initialiser of a static field. New scripts can move one by one:
`new Script(CoreModules.Preset_Default, LuaVersion.Lua55)`. [lua-5.2-to-5.5.md](lua-5.2-to-5.5.md) lists what an old script
sees in Lua 5.5. The samples of the package play the same in both. This has not run in a Unity editor yet.

## Generated bindings and reflection

In an IL2CPP player (every iOS game, every 64-bit Android game) a type registered with `UserData.RegisterType<T>()` instead
of `[MoonSharpUserData]` is reached through reflection. Generated bindings are about three times faster, up to five. As
IL2CPP code on Linux x64, not on a phone, in nanoseconds
([measured](research/2026-12-24-clr-calls.md#third-part-no-search-for-a-type)):

| Lua | Generated | Reflection |
|---|---:|---:|
| a static method | 146 | 424 |
| a method with two `int`s | 208 | 804 |
| set an `int` property | 145 | 580 |

In a development build, and in play mode when the project builds with IL2CPP, the Console names the first type that goes
through reflection. The scripting define `MOONSHARP_NO_REFLECTION_WARNING` turns that off. The rest is in
[docs/source-generator.md](source-generator.md).

## The incremental garbage collector

Player Settings > Other Settings > "Use incremental GC" is on in a new project. It splits a collection over several frames, and makes
C# code that stores references slower, MoonSharp's too. As IL2CPP code on Linux x64, not on a phone; the
first row on 2026-12-25 with the [register engine](register-code.md), the others before it ([measured](research/2026-12-24-collection-length.md#implemented-write-barriers)):

| | On | Off |
|---|---|---|
| Lua code, nine small games | takes 1.24 times as long; 0.93 to 1.48 for each | |
| A full collection of a made-up game of 27 MB | the longest step 0.2 to 1.4 ms | one pause of 5 ms |
| Managed memory of a made-up game with 76 MB of live objects ([measured](research/2026-12-24-incremental-collector.md#memory)) | 114 MB | 92 MB |

Leave it on unless Lua takes much of your frame and [the script makes little garbage](frame-garbage.md). Then try it off on
the slowest phone you support, and collect behind loading screens with `GC.Collect()`.

## Managed code stripping

The packages keep the standard library and the debugger at every Managed Stripping Level, and the public members of the
types you name in `UserData.RegisterType<T>()` or `UserData.RegisterType(typeof(T))` (measured with Unity's linker, not in
a player). At Low, Medium and High, a type that scripts get in another way, such as `RegistrationPolicy.Automatic`, needs
`[Preserve]` on its members or your own `link.xml` under `Assets`.

## IL2CPP of Unity 2021.3 and 2022.3

Two things that work in the Editor and in Unity 6 do not work in a player of these versions. Both are il2cpp's, not
MoonSharp's ([measured](research/2026-12-24-il2cpp-older-unity.md)):

- **2021.3 and 2022.3: an exception filter that says no** (`catch (Exception e) when (...)`) **loses the stack trace**: the log lacks the
  method that threw. MoonSharp repairs that for every C# exception that leaves a script, so look only at such filters in your own
  code. Seen with 2021.3.45f2 and 2022.3.62f3; 6000.0.85f1 keeps the trace.
- **2021.3: a delegate compiled from an expression tree over value types**, such as `Expression.Lambda<Func<int, int>>(...).Compile()`,
  throws `ExecutionEngineException` when it is called, from a script or from C#. One over reference types works. Write the
  function in C# instead.

And two things about speed, measured as IL2CPP code on Linux x64, not on a phone ([numbers](research/2026-12-24-il2cpp-older-unity.md#speed-20223-against-60000)):

| 2022.3.62f3 against 6000.0.85f1 | Time |
|---|---:|
| Nine small games in Lua, incremental collector on | the same, 0.99 to 1.02 for each |
| `pcall` around `error`, `assert`, or a script's own mistake | the same |
| `pcall` around a library function that throws, such as `string.rep()` without an argument | 1.9 times as long |

The last one is Unity's, and a C# method that throws goes the same way: 2022.3 searches its table of symbols for every method on the stack of an exception, on Linux and Android. So check arguments before the call where a script
would otherwise catch such errors in every frame.

## Scripts on a thread with a small stack

A script that calls itself through C# (`string.gsub` or `table.sort` with a Lua function, a delegate) stops with "C stack overflow" after 200
levels, and on a thread with a small stack earlier. Mono on ARM64, such as the Editor on an Apple machine, counts the levels by the size
of the stack ([why](research/2026-12-25-mono-arm64-stack.md)):

| Stack of the thread | Levels on Mono for ARM64 |
|---|---:|
| 256 KB | 13 |
| 512 KB, and every thread that Mono did not start and that is not the main thread | 50 |
| 1 MB | 123 |
| 2 MB and more, the main thread, `new Thread(...)` without a size | 200 |

In an IL2CPP player nothing protects a small stack but the 200 levels. They need up to 705 KB on ARM64, so give a thread that runs scripts 1 MB or
more there.

## Players for 32-bit devices

A value in a table or on the stack takes 24 bytes on a 32-bit device (ARMv7), because its fields are placed for
64-bit ones. Add `MOONSHARP_COMPACT_VALUES` to Project Settings > Player > Scripting Define Symbols of a build target
that includes ARMv7 and a value takes 16 bytes there. The same build runs on ARM64, where a value takes 24 bytes with
or without the define; a Lua 5.5 script then does a little more work per integer (about 1 percent more machine
instructions over a set of workloads on 64-bit .NET, 6 percent in a loop of integer arithmetic), a Lua 5.2 script
none. This build has not run on a device yet.

## Lua files as assets

With the package installed, Unity imports `.lua` files as `TextAsset`s. Scripts no
longer need the extension `.txt`: `Resources.Load<TextAsset>`, `TextAsset` fields in
the Inspector and `UnityAssetsScriptLoader` work as they do for `.txt` files.

```csharp
// Assets/Resources/MoonSharp/Scripts/main.lua and util.lua
var script = new Script();
script.DoFile("main.lua");   // main.lua may call require 'util'
```

- `UnityAssetsScriptLoader` knows a script by its file name, not by its folder, so give
  each script under the Resources folder its own name. `util.txt` next to `util.lua`
  counts as the same name, and which of the two runs is not defined: delete the copy.
- `require 'util'` finds `util.lua` and `util.txt`. To search other names, give the loader
  your own `ModulePaths`, or set `package.path` in Lua, which `require` tries first.
- The script gets the file's text as it is, line endings and a `#!` line included, without
  a byte order mark. Save scripts as UTF-8.
- When you rename a script from `.txt` to `.lua`, rename its `.meta` file with it, and
  assign the `TextAsset` fields that point to it again: Unity is expected to give the
  imported script another ID inside the file (not checked in an editor).
- A script that you save in Play mode goes on in the running game: [script-reload.md](script-reload.md). For that a script that you load from a `TextAsset`
  needs its name: `script.DoString(asset.text, null, asset.name)`.
- While a player is built, the files can be bytecode: [game-start.md](game-start.md#compile-the-scripts-when-you-build).
- Unity copies files in [`StreamingAssets`](https://docs.unity3d.com/2021.3/Documentation/Manual/StreamingAssets.html)
  as they are. A `.lua` file there is not a `TextAsset`; read it with `File` or, on Android
  and WebGL, with `UnityWebRequest`.

**Another importer for `.lua`.** When two packages claim an extension, Unity uses neither
and logs "Multiple scripted importers are targeting the extension 'lua' and have all been
rejected", with their names
([Unity's source](https://github.com/Unity-Technologies/UnityCsReference/blob/2021.3/Modules/AssetPipelineEditor/Public/ScriptedImporter.cs)).
To keep the other importer, or to turn this one off, add `MOONSHARP_NO_LUA_IMPORTER` to
Project Settings > Player > Scripting Define Symbols, for every build target you use.
MoonSharp then claims no extension. You can still choose `LuaImporter` for single files,
in the Importer menu of the Inspector or with `AssetDatabase.SetImporterOverride`
([Unity's documentation](https://docs.unity3d.com/2021.3/Documentation/ScriptReference/AssetImporters.ScriptedImporterAttribute-overrideFileExtensions.html)).

The importer has not run in a Unity editor yet. It compiles against the assemblies of Unity
2021.3 and Unity 6, and CI runs it against a small stub of Unity's API; the Unity workflow
will check it on 2021.3, 2022.3 and Unity 6 once it has its licence secrets.
