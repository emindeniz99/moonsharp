# A fast start in Unity

What a game pays before its first frame of Lua, and what to do about it. Two things matter most:

1. **Ship bytecode instead of source,** if loading is what your players wait for. 200 KB of Lua load in 20 ms instead of 32, and take two
   thirds of the memory. The scripts run on the same [engine](register-code.md) as source.
2. **[Generate the bindings](source-generator.md)** of your C# types. 50 types are ready in 4.5 ms instead of 13.

Measured on 2026-12-25 on IL2CPP code from Unity 6000.0's own tools, on a Linux x64 desktop, without the engine, with the incremental collector on.
The first time in a process, medians of 40. "At first" is the package before the changes of 2026-12-24, measured that day with the incremental
collector off. **A phone takes longer:** on a Moto G Play (2024) a script of 199 KB loads in 80 ms from source, in 54 from bytecode, and in 33 from
bytecode that your game has verified itself ([`LoadVerifiedDump`](script-updates.md)); medians of 160 loads.

| | Time, ms, at first | Now | Memory taken, MB, at first | Now |
|---|---:|---:|---:|---:|
| the first `new Script`, default preset | 7 | 2.7 | 0.5 | 0.3 |
| register 50 types by reflection, and use each once | 18 | 13 | 3.0 | 1.9 |
| register 50 types with generated bindings, and use each once | 7 | 4.5 | 1.4 | 0.8 |
| load 200 KB of source | 52 | 32 | 21 | 12 |
| load the same as bytecode | 16 | 20 | 10 | 7.4 |

Bytecode takes longer to load than at first because it holds the code of the register engine too, and each function of it is
[checked](safe-scripts.md) before it runs. In return its scripts run in about two thirds of the time.

Since that measurement the first `new Script`, the first script and its first step together take about three quarters of the time
([measurements](research/2026-12-25-start-and-text.md)); the table does not have it yet.

Two copies of one program differed by up to 2%. The numbers of "Now" come from [PageNumbers](../src/DevTools/Research/PageNumbers/README.md).

How it was measured, and what the memory is made of: [research/2026-12-24-game-start.md](research/2026-12-24-game-start.md).

## Compile the scripts when you build

**Turn on MoonSharp > Compile Scripts at Build.** From then on, while Unity builds a player, every `.lua` file of the project is
imported as bytecode in place of its source. `script.DoFile("main.lua")`, `require 'util'` and `TextAsset` fields work as before.

- **The player gets no source** of these files, and errors still name the file and the line.
- **The editor and play mode have the source,** so breakpoints work. Unity imports the files again after the build.
- **Nothing is written into the project,** so nothing old can stay there after you change, rename or delete a script.
- **A script with an error stops the build,** and the message has the file and the line of each. Files in folders called `Editor` do not count:
  they are not in a player.
- **Bytecode that a player would refuse stops the build too.** The build loads what it compiled, with the check that a player runs. The
  message is `the bytecode of this script would not load in a player`, with the reason. No script is known that meets it; if one of
  yours does, keep it out of the build's bytecode, in a `.txt` file for example, and report it
  ([safe-scripts.md](safe-scripts.md), "Dumps are checked").
- Unity imports the `.lua` files twice for that, once before and once after the build.

The menu item makes the file `ProjectSettings/MoonSharpBytecode.txt`. Commit it, and a build machine compiles too. With `lineNumbers = false` in
it the bytecode is smaller, and errors say `main.lua:(0,0)`.

**Does your game run Lua 5.2 scripts, or change other `Script.DefaultOptions`?** The scripts must be compiled with the same options. The build reads
them, if the editor runs the code that sets them: [this file](unity-setup.md#a-project-whose-scripts-are-lua-52) does it for the version, and for
every other option that you set in it.

**When it is not enough:**

- **Asset bundles and Addressables** are not builds of a player. Run them inside `ForBuild`, in editor code that refers to the assembly
  `MoonSharp.UnityImporter`:

  ```csharp
  MoonSharp.UnityImporter.CompiledScripts.ForBuild(() =>
  	BuildPipeline.BuildAssetBundles("Bundles", BuildAssetBundleOptions.None, EditorUserBuildSettings.activeBuildTarget));
  ```
- **`.txt` files, files in `StreamingAssets`, and `.lua` files that another package imports** stay as they are. Rename `.txt` to `.lua`
  ([unity-setup.md](unity-setup.md#lua-files-as-assets)), or write the bytecode yourself:

  ```csharp
  static string Compile(string source, string name)
  {
  	var script = new Script(CoreModules.None);
  	var dump = new MemoryStream();
  	script.Dump(script.LoadString(source, null, name), dump);
  	return "MoonSharp_dump_b64::" + Convert.ToBase64String(dump.ToArray());   // what DoFile and require know
  }
  ```
- **A `Script` that refuses bytecode** (`Options.BinaryChunks = BinaryChunks.Refused`) refuses this too. The default, `FromScriptLoader`,
  takes it with `DoFile` and `require`, but not with `DoString(asset.text)`: a text is source.

This compiles against the assemblies of Unity 2021.3 and 6000.0 and ran on a stub of the editor. Nobody has run it in an editor yet.

### Scripts that come as text

A script from a server cannot be compiled in the build. [`ScriptCache`](script-updates.md#compile-a-script-once-on-each-device) keeps the
bytecode of its first start on the device.

### What must match

- **The version of MoonSharp.** The menu item always compiles with the one that goes into the build. Compile your own bytecode again
  after each update of the package: an older version may refuse the bytecode of a newer one.
- **Options that change how code is compiled:** `ScriptOptions.LanguageVersion`, `LuauFeatures` and `UseLuaErrorLocations`. The menu item takes them from
  `Script.DefaultOptions`, so set them there and not on single scripts. A script of the
  other version does not load: "the chunk was compiled for Lua 5.5 and this script runs Lua 5.2".
- **`ScriptOptions.RegisterVm`,** on by default: bytecode made with it off does not load where it is on ([register-code.md](register-code.md)).

### Bytecode from a server

MoonSharp checks the code of a dump when it loads it, and refuses one that the compiler could not have written
([safe-scripts.md](safe-scripts.md), "Dumps are checked"). The check is new, and it does not say who wrote a file.
So load downloaded bytecode only if you know that you made it: download over HTTPS, and check a signature or a hash that came
another way before you load it. The version must match too, and installed games have different ones: publish a file for each
version of MoonSharp that is still in use, or send source, which every version compiles itself. Never load bytecode from
players ([safe-scripts.md](safe-scripts.md)): a `Script` with `Options.BinaryChunks = BinaryChunks.Refused` loads none, also not with `DoFile`. A sample that does this with source: [script-updates.md](script-updates.md).

## Load where nobody waits

None of this needs a change in MoonSharp.

- **In a loading screen.** Create the `Script`, register the types and load the scripts there. The first use of anything is
  the slow one: every later `new Script` takes 0.03 ms.
- **In parts.** Load one file in each frame, and none has the whole cost. Ten files of 20 KB, one after the other: at most
  5 ms for one as bytecode, 6 as source. `script.LoadFile` loads without running.
- **On another thread, as bytecode.** The frames go on, except while the garbage collector works: the other thread stood still for
  at most 3 to 5 ms at a time. This was without Unity's incremental collector. WebGL has no threads.

```csharp
// On Unity's thread: the first Script reads Resources.
var script = new Script();

// On another thread. Until it is done, nothing else may use this Script.
DynValue main = await Task.Run(() => script.LoadFile("main.lua"));

// On Unity's thread again: a script calls your C# code, and that may call Unity.
script.Call(main);
```

  - Create the first `Script` of the game on Unity's thread, as above. On another one its loader finds no scripts.
  - A module that `main` requires is loaded when it is required, on the thread that runs it.
  - `LoadFile` and `require` take bytecode; `LoadString` and `DoString` refuse it.
  - Load only bytecode there. The compiler goes deep into nested source, and the stacks of other threads are small on
    phones: at the end of one, the player ends.
