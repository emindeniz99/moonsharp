MoonSharp       [![CI](../../actions/workflows/ci.yml/badge.svg)](../../actions/workflows/ci.yml)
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
* Easy to use error handling (script errors are exceptions); `DecoratedMessage` starts with `script:(3,5-9):`, or with Lua's `script:3:` when `script.Options.UseLuaErrorLocations` is true
* Support for coroutines, including invocation of coroutines as C# iterators 
* REPL interpreter, plus facilities to easily implement your own REPL in few lines of code
* Complete XML help, and walkthroughs on http://www.moonsharp.org

To choose between MoonSharp and xLua-NG, which runs Lua in C, see [docs/choosing.md](docs/choosing.md).

For the differences between this fork and standard Lua, see [docs/lua-differences.md](docs/lua-differences.md). A host can
also turn on [Luau's syntax](docs/lua-differences.md#luaus-syntax-as-an-option): `+=`, `continue`, `` `{x}` ``, `//` and types.

Please see http://www.moonsharp.org for downloads, infos, tutorials, etc.

For Unity, go to [Unity Package](#unity-package-upm).

## First steps in a .NET project

This fork is not on NuGet: `dotnet add package MoonSharp` installs the original project, without the changes of this one.
Reference the source instead (tried with .NET SDK 10):

```bash
git clone https://github.com/emindeniz99/moonsharp
dotnet new console -o MyApp
dotnet add MyApp reference moonsharp/src/MoonSharp.Interpreter/MoonSharp.Interpreter.csproj
```

`MyApp/Program.cs`:

```csharp
using System;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Loaders;

UserData.RegisterType<Player>();                    // the types that scripts may use, once at the start

var script = new Script();
script.Options.ScriptLoader = new FileSystemScriptLoader { ModulePaths = new[] { "scripts/?.lua" } };   // for require
script.Globals["player"] = new Player { Name = "Ann" };
script.Globals["roll"] = (Func<int, int>)(sides => 4);

try
{
    script.DoString(@"
        player:Hit(roll(6))
        print(player.Name, player.Health)

        function on_tick(dt) return dt * 2 end");

    Console.WriteLine(script.Call(script.Globals["on_tick"], 0.5).Number);
}
catch (InterpreterException e)                      // syntax errors too
{
    Console.WriteLine(e.DecoratedMessage);          // the message with the position: chunk_1:(2,8-11): ...
}

public class Player
{
    public string Name { get; set; }
    public int Health { get; private set; } = 10;
    public void Hit(int damage) { Health -= damage; }
}
```

`dotnet run --project MyApp` prints `Ann 6` and `1`. What often goes wrong next:

- **Types.** A script reaches the public members of the types you register, and nothing else
  ([docs/registration.md](docs/registration.md)). `UserData.Create(x)` returns null for a type that is not registered.
- **`require`** searches the `ModulePaths` of the loader, which are empty until you set them.
- **Lists and dictionaries** become tables, as copies: a change in the script does not reach C#, unless you register the
  type of the list. Then it has the members of C#: `list[0]`, `list.Count`.
- **Async.** A script cannot wait for a C# function that returns a `Task`. Return the result.
- **Threads.** One thread at a time in a `Script`. Give each thread its own.
- **Coroutines.** `script.Call` cannot run a function that yields. Make a coroutine of it with
  `script.CreateCoroutine(function).Coroutine` and call `Resume()` until its `State` is `CoroutineState.Dead`.
- **Scripts of somebody else** need limits: [docs/safe-scripts.md](docs/safe-scripts.md).

As a package from a local folder, for projects that cannot reference the source:

```bash
dotnet pack -c Release moonsharp/src/MoonSharp.Interpreter -o packages -p:MinVerVersionOverride=3.0.0-local
cd MyApp
dotnet new nugetconfig
dotnet nuget add source ../packages -n local
dotnet add package MoonSharp --version 3.0.0-local
```

Give the version another number each time you pack: NuGet keeps the first package of a version. The package does not
have the [source generator](docs/source-generator.md), which needs the source.

## Command line

```bash
dotnet build -c Release src/MoonSharp
dotnet src/MoonSharp/bin/Release/net8.0/MoonSharp.dll script.lua one two    # runs a script; without one, a prompt
dotnet build -c Release src/Hosting/MoonSharp.Hosting.Cli
dotnet src/Hosting/MoonSharp.Hosting.Cli/bin/Release/net8.0/moonsharp-host.dll run script.lua \
  --memory-limit 67108864 --time-limit 1000
```

`moonsharp` has files and processes, for your own scripts, and gives them their arguments in `...` and `arg`, as `lua`
does. `moonsharp-host` has neither and answers in JSON ([docs/hosting.md](docs/hosting.md)). Both take `--luau` and the
three limits; for `moonsharp` they stand before the script.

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
[upstream](docs/upstream.md) do not have the changes of this fork. Copy the package into your project instead, in four
steps.

### 1. Get the package

Either from CI, without building anything. In bash (on Windows, Git Bash), with the
[GitHub CLI](https://cli.github.com/) after `gh auth login`; `MyGame` is the folder of your Unity project, the one that has
`Assets`. This takes the package of the last green run for `next` (GitHub keeps them for 90 days):

```bash
run=$(gh run list -R emindeniz99/moonsharp -w CI -b next -s success -L 1 --json databaseId -q '.[0].databaseId')
rm -rf moonsharp-package MyGame/Packages/org.moonsharp.moonsharp
gh run download "$run" -R emindeniz99/moonsharp -n unity-package-tgz -D moonsharp-package
mkdir -p MyGame/Packages/org.moonsharp.moonsharp
tar -xzf moonsharp-package/*.tgz -C MyGame/Packages/org.moonsharp.moonsharp --strip-components 1
```

Or build it, on macOS or Linux with `rsync` and the .NET SDK 10. Of the tools in [mise.toml](mise.toml) this needs no
other:

```bash
git clone https://github.com/emindeniz99/moonsharp
moonsharp/tools/upm/stage-local-package.sh 3.0.0-local
rm -rf MyGame/Packages/org.moonsharp.moonsharp
cp -R moonsharp/.upm-staging/org.moonsharp.moonsharp MyGame/Packages/
```

Remove another copy of MoonSharp from the project first, such as the one from the Asset Store: Unity does not accept two
assemblies with one name.

Unity finds a package in `Packages` by itself, without a line in `manifest.json`
([embedded packages](https://docs.unity3d.com/2021.3/Documentation/Manual/upm-embed.html)). Commit the folder with your
game. To update, run the same lines again. The package is in Window > Package Manager, under In Project, with three
samples to import: a first script, game rules in Lua that change while the game plays, and scripts from players with
limits ([source](src/Unity/Samples)).

**Do not install it as a tarball in Unity 6.7 or later:** the package has no signature, and by default Unity blocks such
tarballs ([package security settings](https://docs.unity.com/en-us/engine/6000.7/manual/packages-list/upm-signature-lp/upm-pkg-sec-settings));
6.3 to 6.6 warn.

### 2. Write a script and a type for it

`Assets/Resources/MoonSharp/Scripts/main.lua`, in exactly this folder, where MoonSharp looks for scripts:

```lua
player.Gold = player.Gold + 5
print("gold: " .. player.Gold)
```

`Assets/Main.cs`, on any object of the scene:

```csharp
using MoonSharp.Interpreter;
using UnityEngine;

public class Main : MonoBehaviour
{
	void Start()
	{
		// Once, before the first script: the generated bindings of the types with [MoonSharpUserData].
		MoonSharp.Generated.GeneratedUserData.RegisterAll();

		var script = new Script();
		script.Globals["player"] = new Player();

		try { script.DoFile("main.lua"); }
		catch (InterpreterException e) { Debug.LogError(e.DecoratedMessage, this); }
	}
}

[MoonSharpUserData]
public class Player
{
	public int Gold { get; set; }
}
```

Press Play. The Console shows `gold: 5`.

- **"The name 'Generated' does not exist in the namespace 'MoonSharp'"**: no type has `[MoonSharpUserData]` yet, or the
  type is in another assembly definition than this code.
- **Types of Unity** go into a list, in any file of yours: `[assembly: MoonSharpUserDataTypes(typeof(GameObject),
  typeof(Transform), typeof(Vector3))]`. A script then reaches all their public members. Warning MSUD003 names the few that
  stay slower; the script can use them.
- `print` writes to the Console. Without the `try`, Unity logs the error too, with the lines of the script in the
  stack trace.
- Code in an assembly definition of its own must list `MoonSharp.Interpreter` under Assembly Definition References, and
  `MoonSharp.VsCodeDebugger` for the debugger. Without one, scripts under `Assets` see both.
- With `using UnityEngine` and `using MoonSharp.Interpreter` in one file, write `UnityEngine.Coroutine` in full: both have
  that name.

Create a `Script` in `Start` or `Awake`, not in a field: the default loader reads `Resources`, which Unity does not allow
there. It reads them once in each play session, the first time a script is loaded. A script you change while the game
plays is read in the next session, also when Domain Reload is turned off or does not exist (Unity 7);
`script.Options.ScriptLoader = new UnityAssetsScriptLoader()` reads at once.

### 3. Build for a phone

1. Unity Hub, Installs, your version, Add modules: Android Build Support with its SDK, NDK and OpenJDK, or iOS Build
   Support (and Xcode, on a Mac).
2. File > Build Settings (Build Profiles in Unity 6): Android or iOS, then Switch Platform.
3. Android only: Project Settings > Player > Other Settings, Scripting Backend IL2CPP and Target Architectures ARM64. With
   Mono an Android app is 32-bit only. iOS always uses IL2CPP.
4. MoonSharp needs no setting: it has no native library, works at every Managed Stripping Level, and the generated bindings
   are ordinary C#.
5. Turn on Development Build for the first build, and Build And Run.

On Android, `adb logcat -s Unity` shows `gold: 5`; on iOS, the console of Xcode. The same two files ran as IL2CPP code,
built with the tools of Unity 6000.0 at stripping level High, on Linux and without the engine. A test of the whole
interpreter on your own phones is one command per platform: [PHONE.md](src/Unity/PhoneTest/PHONE.md).

### 4. If you want the debugger

`org.moonsharp.debugger.vscode` goes into `Packages` in the same way: the artifact `unity-package-vscode-debugger-tgz`, or
the second folder in `.upm-staging`. It needs the interpreter package. Then [docs/debugging.md](docs/debugging.md).

### Why generated bindings

In an IL2CPP player (every iOS game, every 64-bit Android game) a type registered with `UserData.RegisterType<T>()` instead
of `[MoonSharpUserData]` is reached through reflection. Generated bindings are about three times faster, up to six. As
IL2CPP code on Linux x64, not on a phone, in nanoseconds
([measured](docs/research/2026-12-24-clr-calls.md#as-il2cpp-code)):

| Lua | Generated | Reflection |
|---|---:|---:|
| a static method | 166 | 840 |
| a method with two `int`s | 282 | 1,616 |
| set an `int` property | 203 | 899 |

In a development build, and in play mode when the project builds with IL2CPP, the Console names the first type that goes
through reflection. The scripting define `MOONSHARP_NO_REFLECTION_WARNING` turns that off. The rest is in
[docs/source-generator.md](docs/source-generator.md).

### Ship bytecode

Loading the source of its scripts is the largest part of a game's start. As bytecode, 200 KB of Lua load in 15 ms instead of
52 and take half the memory (IL2CPP code on Linux x64, not on a phone). [docs/game-start.md](docs/game-start.md) has the build
step that compiles the scripts, what to know before a game downloads bytecode, and how to load without a pause.

### Little garbage in each frame

A script written as usual can make 50 KB of garbage in a frame, and the same game 1.3 KB (IL2CPP code on Linux x64, not on a phone).
[docs/frame-garbage.md](docs/frame-garbage.md) has the rules, by what they save.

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
