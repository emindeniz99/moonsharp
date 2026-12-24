# A fast start in Unity

What a game pays before its first frame of Lua, and what to do about it. Two things matter most:

1. **Ship bytecode instead of source.** 200 KB of Lua load in 16 ms instead of 45, and take two thirds of the memory.
2. **[Generate the bindings](source-generator.md)** of your C# types. 50 types register in 4 ms instead of 14.

Measured on IL2CPP code from Unity 6000.0's own tools, on a Linux x64 desktop, without the engine. **Not measured on a phone**,
where everything takes longer. The first time in a process, medians of 25. "Before" is the package before the changes of
2026-12-24:

| | Time, ms, before | Now | Memory taken, MB, before | Now |
|---|---:|---:|---:|---:|
| the first `new Script`, with any preset | 8 | 8 | 0.5 | 0.5 |
| register 50 types by reflection, and use each once | 18 | 17 | 3.0 | 2.3 |
| register 50 types with generated bindings, and use each once | 7 | 5 | 1.4 | 0.8 |
| load 200 KB of source | 52 | 45 | 21 | 15 |
| load the same as bytecode | 16 | 16 to 18 | 10 | 10 |

Two copies of one program differed by up to 7%.

How it was measured, and what the memory is made of: [research/2026-12-24-game-start.md](research/2026-12-24-game-start.md).

## Compile the scripts when you build

Keep the sources outside `Resources`, so that the player does not get them as well: here in `Assets/Lua`. Put this file into a
folder named `Editor`. It writes the bytecode to where `DoFile` and `require` look for scripts.

```csharp
using System;
using System.IO;
using System.Linq;
using MoonSharp.Interpreter;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public class CompileLua : AssetPostprocessor, IPreprocessBuildWithReport
{
	const string From = "Assets/Lua", To = "Assets/Resources/MoonSharp/Scripts";

	public int callbackOrder { get { return 0; } }

	// Before a build: all files, with the MoonSharp that goes into it. An error stops the build.
	public void OnPreprocessBuild(BuildReport report)
	{
		try { CompileAll(); }
		catch (InterpreterException e) { throw new BuildFailedException(e.DecoratedMessage); }
	}

	// When a file under Assets/Lua was saved, so that play mode runs what you wrote.
	static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
	{
		if (!imported.Concat(moved).Any(p => p.StartsWith(From + "/") && p.EndsWith(".lua"))) return;

		try { CompileAll(); }
		catch (InterpreterException e) { Debug.LogError(e.DecoratedMessage); }
	}

	static void CompileAll()
	{
		Directory.CreateDirectory(To);

		foreach (string file in Directory.GetFiles(From, "*.lua"))
		{
			var script = new Script(CoreModules.None);
			var dump = new MemoryStream();
			script.Dump(script.LoadString(File.ReadAllText(file), null, Path.GetFileName(file)), dump);

			// DoFile and require know this form. The file is text, because the loader reads TextAsset.text.
			File.WriteAllText(To + "/" + Path.GetFileNameWithoutExtension(file) + ".txt",
				"MoonSharp_dump_b64::" + Convert.ToBase64String(dump.ToArray()));
		}

		AssetDatabase.Refresh();
	}
}
```

`script.DoFile("main.lua")` and `require 'util'` work as before. Errors still name the file and the line. The bytecode is
written as text, because the default loader reads `TextAsset.text`; that costs no measurable time.

- The files under `To` are made by the script: leave them out of version control, and delete the one of a script that you delete.
- Only the files directly in `Assets/Lua` are compiled. The loader knows a script by its file name, not by its folder.

This compiles against the assemblies of Unity 6000.0 and its files load on .NET. Nobody has run it in an editor yet.

### What must match

- **The version of MoonSharp.** Compile again after each update of the package; a build does. An older version may refuse the
  bytecode of a newer one.
- **Options that change how code is compiled:** `ScriptOptions.LuauFeatures` and `UseLuaErrorLocations`. Set them on the
  `Script` that compiles as on the one that runs.
- Bytecode holds stack code only, so a chunk loaded from it does not run on the faster [register engine](register-code.md) yet. A script that
  computes much can be worth more as source.

### Bytecode from a server

**MoonSharp does not check bytecode. A file that somebody changed on purpose can end the player or do what no script can.**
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
// On Unity's thread: the first Script reads Resources, and so does this.
var script = new Script();
string text = Resources.Load<TextAsset>("MoonSharp/Scripts/main").text;

// On another thread. Until it is done, nothing else may use this Script.
DynValue main = await Task.Run(() => script.LoadString(text, null, "main.lua"));

// On Unity's thread again: a script calls your C# code, and that may call Unity.
script.Call(main);
```

  - Create the first `Script` of the game on Unity's thread, as above. On another one its loader finds no scripts.
  - A module that `main` requires is loaded when it is required, on the thread that runs it.
  - Load only bytecode there. The compiler goes deep into nested source, and the stacks of other threads are small on
    phones: at the end of one, the player ends.
