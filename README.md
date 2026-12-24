MoonSharp       [![CI](../../actions/workflows/ci.yml/badge.svg)](../../actions/workflows/ci.yml) [![Build Status](https://img.shields.io/nuget/v/MoonSharp.svg)](https://www.nuget.org/packages/MoonSharp/)
=========
http://www.moonsharp.org   



A complete Lua solution written entirely in C# for the .NET, Mono, Xamarin and Unity3D platforms.

Features:
* 99% compatible with Lua 5.2 (with the only unsupported feature being weak tables support)
* Support for metalua style anonymous functions (lambda-style)
* Easy to use API
* **Debugger** support via Debug Adapter Protocol e.g. Visual Studio Code ([docs/debugging.md](docs/debugging.md))
* Runs on .NET 4.5, .NET Platform (formerly Core), Mono, Xamarin and Unity
* Runs on Ahead-of-time platforms like iOS
* Runs on IL2CPP converted code
* No external dependencies, implemented in as few targets as possible
* Easy and performant interop with CLR objects, with runtime code generation where supported
* Interop with methods, extension methods, overloads, fields, properties and indexers supported
* Support for the complete Lua standard library with very few exceptions (mostly located on the 'debug' module) and a few extensions (in the string library, mostly)
* Async method support
* Supports dumping/loading bytecode for obfuscation and quicker parsing at runtime
* An embedded JSON parser (with no dependencies) to convert between JSON and Lua tables
* Easy opt-out of Lua standard library modules to sandbox what scripts can access
* Easy to use error handling (script errors are exceptions); messages start with `script:(3,5-9):`, or with Lua's `script:3:` when `script.Options.UseLuaErrorLocations` is true
* Support for coroutines, including invocation of coroutines as C# iterators 
* REPL interpreter, plus facilities to easily implement your own REPL in few lines of code
* Complete XML help, and walkthroughs on http://www.moonsharp.org

For the differences between this fork and standard Lua, see [docs/lua-differences.md](docs/lua-differences.md). A host can
also turn on [Luau's syntax](docs/lua-differences.md#luaus-syntax-as-an-option): `+=`, `continue`, `` `{x}` ``, `//` and types.

Please see http://www.moonsharp.org for downloads, infos, tutorials, etc.

## Building from source

Install the pinned tools with [mise](https://mise.jdx.dev/) first, then build and
run the unit tests:

```bash
mise install
dotnet build -c Release src/TestRunners/DotNetCoreTestRunner
cd src/TestRunners/DotNetCoreTestRunner/bin/Release/net8.0
dotnet DotNetCoreTestRunner.dll /unit
```

[`mise.toml`](mise.toml) lists the versions and why each tool is needed. Run the
commands in a shell where mise is activated, or prefix them with `mise exec --`.
clang and zlib for the NativeAOT build, and Mono for the net45 test runner, come
from the distribution. [docs/hosting.md](docs/hosting.md) covers the browser and
Java hosts. [docs/luacats.md](docs/luacats.md) generates LuaCATS definitions of a
host's C# API for lua-language-server, and [docs/registration.md](docs/registration.md)
shows how a host exposes only the types it lists.

## For contributors and agents

[CONTRIBUTING.md](CONTRIBUTING.md) covers setup, tests, commits and pull requests;
[AGENTS.md](AGENTS.md) adds the rules and exact test commands for coding agents.
Plans and decisions are in [docs/ROADMAP.md](docs/ROADMAP.md), behaviour changes in
[docs/MIGRATING.md](docs/MIGRATING.md) and [CHANGELOG.md](CHANGELOG.md), and
security reports go through [SECURITY.md](SECURITY.md).

## Unity Package (UPM)

Two packages, for Unity 2021.3 and later: `org.moonsharp.moonsharp` (the interpreter, the source generator and the
`.lua` importer) and the optional `org.moonsharp.debugger.vscode` ([docs/debugging.md](docs/debugging.md)).

**Nobody has run the steps below in a Unity editor yet.** Without an editor, the packages compile with the compiler and
the assemblies of Unity 2021.3.45f2 and 6000.0.85f1, for the editor and for players, with .NET Standard 2.1 and .NET
Framework, and Unity's linker keeps what MoonSharp needs at every stripping level
([src/DevTools/Research/UnityLocal](src/DevTools/Research/UnityLocal/README.md)).

For Unity 7, which replaces Mono with CoreCLR, see [docs/unity7.md](docs/unity7.md): checked on .NET 10, not in an editor.

This fork has no release and no `upm/...` branches yet, so Unity cannot install it from a git URL, and the packages of
[upstream](docs/upstream.md) do not have the changes of this fork. Use a tarball.

### Get the tarballs

From CI, with the [GitHub CLI](https://cli.github.com/). This takes the packages of the last green run for `next`
(GitHub keeps them for 90 days):

```bash
run=$(gh run list -R emindeniz99/moonsharp -w CI -b next -s success -L 1 --json databaseId -q '.[0].databaseId')
gh run download "$run" -R emindeniz99/moonsharp -n unity-package-tgz -n unity-package-vscode-debugger-tgz
```

Or build them (macOS or Linux, with `rsync`, in a shell where [mise](mise.toml) is active):

```bash
tools/upm/stage-local-package.sh 3.0.0-local
(cd .upm-staging/org.moonsharp.moonsharp && npm pack)
(cd .upm-staging/org.moonsharp.debugger.vscode && npm pack)
```

This writes `org.moonsharp.moonsharp-3.0.0-local.tgz` and `org.moonsharp.debugger.vscode-3.0.0-local.tgz` into the two
folders.

### Install in Unity

1. Remove another copy of MoonSharp from the project first, such as the one from the Asset Store: Unity does not accept
   two assemblies with one name.
2. Window > Package Manager > + > Add package from tarball, and choose `org.moonsharp.moonsharp-....tgz`. Unity keeps the
   path of the file, so put it where it stays, for example in a folder of the project next to `Assets`. The same in
   `Packages/manifest.json`, with a path relative to `Packages`:
   `"org.moonsharp.moonsharp": "file:../LocalPackages/org.moonsharp.moonsharp-3.0.0-local.tgz"`
3. The debugger, if you want it, in the same way and after the interpreter. It names the interpreter as a dependency,
   and Unity finds it only in the project.

Then write `Assets/Resources/MoonSharp/Scripts/main.lua`, and put this component on an object of the scene:

```csharp
using MoonSharp.Interpreter;
using UnityEngine;

public class Main : MonoBehaviour
{
	void Start()
	{
		var script = new Script();
		script.DoFile("main.lua");
	}
}
```

Create a `Script` in `Start` or `Awake`, not in a field: the default loader reads `Resources`, which Unity does not allow
there. It reads them once in each play session, the first time a script is loaded. A script you change while the game
plays is read in the next session, also when Domain Reload is turned off or does not exist (Unity 7);
`script.Options.ScriptLoader = new UnityAssetsScriptLoader()` reads at once.

### Managed code stripping

The packages keep the standard library and the debugger at every Managed Stripping Level, and the public members of the
types you name in `UserData.RegisterType<T>()` or `UserData.RegisterType(typeof(T))` (measured with Unity's linker, not in
a player). At Low, Medium and High, a type that scripts get in another way, such as `RegistrationPolicy.Automatic`, needs
`[Preserve]` on its members or your own `link.xml` under `Assets`.

### Lua files as assets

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

**License**

The program and libraries are released under a 3-clause BSD license - see the license section.

Parts of the string library are based on the KopiLua project (https://github.com/NLua/KopiLua).
Debugger icons are from the Eclipse project (https://www.eclipse.org/).


**Usage**

Use of the library is easy as:

```C#
double MoonSharpFactorial()
{
	string script = @"    
		-- defines a factorial function
		function fact (n)
			if (n == 0) then
				return 1
			else
				return n*fact(n - 1)
			end
		end

	return fact(5)";

	DynValue res = Script.RunString(script);
	return res.Number;
}
```

For more in-depth tutorials, samples, etc. please refer to http://www.moonsharp.org/getting_started.html
