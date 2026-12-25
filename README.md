MoonSharp       [![CI](../../actions/workflows/ci.yml/badge.svg)](../../actions/workflows/ci.yml)
=========

Lua for Unity games on Android and iOS, and for .NET: an interpreter in pure C#, without a native library to build.

This is a fork of [MoonSharp](https://github.com/moonsharp-devs/moonsharp) by Marco Mastropaolo and its contributors, with
no release of its own yet: you build it, or take the package of the last CI run. [docs/upstream.md](docs/upstream.md) says
what is different, and http://www.moonsharp.org has the documentation of the original.

**Start here**

- **Unity game:** [put the package into your project](#1-get-the-package), then
  [one script and one type](#2-write-a-script-and-a-type-for-it) and [the build for a phone](#3-build-for-a-phone).
  [A small game, whole](docs/first-game.md): a tower, waves and a shop in 54 lines of Lua.
- **.NET application:** [first steps](#first-steps-in-a-net-project).
- **Not sure that it is the right library?** [MoonSharp or xLua-NG](docs/choosing.md), which runs Lua in C, side by side with
  measured numbers.
- **Know what you look for?** [What to read next](#5-what-to-read-next), by what you want to do.

**Coming from MoonSharp 2.0 or from an earlier build of this fork?** A new `Script` runs Lua 5.5, not 5.2.
[From Lua 5.2 to 5.5](docs/lua-5.2-to-5.5.md) has the one line that keeps your scripts as they are, and what changes
if you move them. [Upgrading from MoonSharp 2.0.0](docs/upgrading.md) is one page of what such a game meets, each with its
symptom and its remedy, most frequent first.

What it has not done yet: nobody has opened this fork's package in a Unity editor or run it on an iPhone. An older state ran on an
[Android phone](docs/comparison-xlua-ng.md) in October 2026, and nothing since. The tests run as IL2CPP code of Unity 2021.3, 2022.3 and
6000.0 on Linux, without the engine. On 2022.3 all 2,739 that can run there pass, on x64 and on emulated ARM64; on the others a few of an older state failed, for reasons outside the library
([numbers](docs/research/2026-12-24-incremental-collector.md#result), [reasons](docs/research/2026-12-24-il2cpp-older-unity.md#result)).

<a id="unity-package"></a>

## Unity Package (UPM)

Two packages, for Unity 2021.3 and later: `org.moonsharp.moonsharp` (the interpreter, the source generator and the
`.lua` importer) and the optional `org.moonsharp.debugger.vscode` ([docs/debugging.md](docs/debugging.md)).

The steps below were checked with the compiler, the assemblies and the linker of Unity 2021.3 and 6000.0, not in an editor
([what an editor has to show](src/Unity/PhoneTest/PHONE.md#in-the-editor)). For Unity 7 see [docs/unity7.md](docs/unity7.md).

Unity cannot install this fork from a git URL yet, and [upstream's](docs/upstream.md) packages do not have its changes. Copy the
package into your project instead.

### 1. Get the package

Either from CI, without building anything. In bash (on Windows, Git Bash), with the
[GitHub CLI](https://cli.github.com/) after `gh auth login`; `MyGame` is the folder of your Unity project, the one that has
`Assets`. This takes the package of `master`, the state that this page describes (GitHub keeps it for 90 days):

```bash
run=$(gh run list -R emindeniz99/moonsharp -w CI -b master -e push -s success -L 1 --json databaseId -q '.[0].databaseId')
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

Remove another copy of MoonSharp from the project first: the folder `Assets/Plugins/MoonSharp` of the Asset Store's package, or a
`MoonSharp.Interpreter.dll`. With two copies every use of it is an error, `CS0433: The type 'Script' exists in both ...`
([upgrading](docs/upgrading.md#5-in-unity)).

Unity finds a package in `Packages` by itself, without a line in `manifest.json`
([embedded packages](https://docs.unity3d.com/2021.3/Documentation/Manual/upm-embed.html)). Commit the folder with your
game. To update, run the same lines again. The package is in Window > Package Manager, under In Project, with seven
samples ([source](src/Unity/Samples)): a first script, game rules that change while the game plays, scripts from players with limits,
new scripts for an app that is in the store, a script that waits for C#, script functions that run over many frames
([docs/frames.md](docs/frames.md)), and which function costs the time ([docs/profiling.md](docs/profiling.md)). Import copies one to `Assets/Samples`. Add the component
with the name of its `.cs` file to an object, such as a cube, and press Play.

**Do not install it as a tarball in Unity 6.7 or later:** the package has no signature, and by default Unity blocks such
tarballs ([package security settings](https://docs.unity.com/en-us/engine/6000.7/manual/packages-list/upm-signature-lp/upm-pkg-sec-settings));
6.3 to 6.6 warn.

### 2. Write a script and a type for it

`Assets/Resources/MoonSharp/Scripts/main.lua`, in exactly this folder, where MoonSharp looks for scripts. Make the file in your code
editor, since Unity's Create menu has no Lua script:

```lua
player.Gold = player.Gold + 5
print("gold: " .. player.Gold)
```

`Assets/Main.cs`, which you then add to any object of the scene (Add Component > Main):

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
- **"number 2.5 has no integer representation"**: `player.Gold` is an `int`, and `/` gives a fraction for every odd number. Write
  `player.Gold // 2`.
- **Types of Unity** go into a list, in any file of yours: `[assembly: MoonSharpUserDataTypes(typeof(GameObject),
  typeof(Transform), typeof(Vector3))]`. A script then reaches all their public members. Warning MSUD003 names the few that
  stay slower; the script can use them.
- **A `.lua` file that you save while the game plays** goes on in the running game: functions and numbers change, variables stay
  ([docs/script-reload.md](docs/script-reload.md)). Nobody has tried this in an editor yet.
- `print` writes to the Console. Without the `try`, Unity logs the error too, with the lines of the script in the
  stack trace.
- **C# calls a function of the script** with `script.Call(script.Globals["on_hit"], enemy, 5)`, inside the same `try`. A name
  that the script does not define is nil there, and calling it is an `ArgumentException`, not an `InterpreterException`:
  that happens to every function of a script that did not load. For a call in each frame see [docs/frames.md](docs/frames.md).
- Code in an assembly definition of its own must list `MoonSharp.Interpreter` under Assembly Definition References, and
  `MoonSharp.VsCodeDebugger` for the debugger. Without one, scripts under `Assets` see both.
- With `using UnityEngine` and `using MoonSharp.Interpreter` in one file, write `UnityEngine.Coroutine` in full: both have
  that name.

Create a `Script` in `Start` or `Awake`, not in a field: the default loader reads `Resources`, which Unity does not allow
there. When it reads a changed script again, and more about `.lua` files: [docs/unity-setup.md](docs/unity-setup.md).

### 3. Build for a phone

1. Unity Hub, Installs, your version, Add modules: Android Build Support with its SDK, NDK and OpenJDK, or iOS Build
   Support (and Xcode, on a Mac).
2. File > Build Settings (Build Profiles in Unity 6): Android or iOS, then Switch Platform.
3. Android only: Project Settings > Player > Other Settings, Scripting Backend IL2CPP and Target Architectures ARM64. With
   Mono an Android app is 32-bit only. iOS always uses IL2CPP.
4. MoonSharp needs no setting: it has no native library, works at every Managed Stripping Level, and the generated bindings
   are ordinary C#.
5. Turn on Development Build for the first build, and Build And Run.

On Android, `adb logcat -s Unity` shows `gold: 5`; on iOS, the console of Xcode. A test of the whole interpreter on your own
phones is one command per platform: [PHONE.md](src/Unity/PhoneTest/PHONE.md).

### 4. If you want the debugger

`org.moonsharp.debugger.vscode` goes into `Packages` in the same way: the artifact `unity-package-vscode-debugger-tgz`, or
the second folder in `.upm-staging`. It needs the interpreter package. Then [docs/debugging.md](docs/debugging.md).

### 5. What to read next

In the order in which a game needs it. Each page stands on its own.

| You want to | Read |
|---|---|
| see a whole game | [first-game.md](docs/first-game.md): a tower, waves and a shop, with the messages of the usual mistakes |
| use your C# types in a script | [csharp-types.md](docs/csharp-types.md): methods, constructors, enums, events, lists. `[MoonSharpUserData]` makes generated bindings, about three times faster in an IL2CPP player than `UserData.RegisterType<T>()`, which uses reflection ([source-generator.md](docs/source-generator.md)) |
| let scripts reach these types and nothing else | [registration.md](docs/registration.md) |
| wait in a script: two seconds, or until a door is open | [frames.md](docs/frames.md), without garbage and with one call from C# in a frame |
| wait for a download or another task of C# | [await.md](docs/await.md) |
| run scripts from players, such as mods | [safe-scripts.md](docs/safe-scripts.md): limits on time, memory and what a script reaches, all off until you set them |
| send new scripts to an app that is in the store | [script-updates.md](docs/script-updates.md) |
| find a mistake | [debugging.md](docs/debugging.md) |
| have completion and checks in your code editor | [luacats.md](docs/luacats.md#in-unity): **MoonSharp > Generate LuaCATS Definitions** |
| have no hitches | [frame-garbage.md](docs/frame-garbage.md): the same game with 37 KB of garbage in a frame and with 1.2 |
| change a script while the game runs | [script-reload.md](docs/script-reload.md): what stays and what changes |
| know which Lua function costs the time | [profiling.md](docs/profiling.md): a profiler for a development build, and where its numbers mislead |
| start faster | [game-start.md](docs/game-start.md): when to ship bytecode, and how to load without a pause |
| know how Unity finds `.lua` files, or what code stripping and the incremental collector do | [unity-setup.md](docs/unity-setup.md) |
| know where a script behaves otherwise than in real Lua | [lua-differences.md](docs/lua-differences.md) |
| use a Lua library that you know | [libraries.md](docs/libraries.md): 28 that were tried, and what each needs |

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
    public string Name { get; set; } = "";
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
- **Async.** A script waits for a C# method that returns a `Task`, when you run it with `DoStringAsync` or `CallAsync`
  ([docs/await.md](docs/await.md)). In a plain `DoString` or `Call` such a call is an error.
- **Threads.** One thread at a time in a `Script`. Give each thread its own. Call `Script.WarmUp()` once before you
  start them, in Unity on its main thread.
- **Coroutines.** `script.Call` cannot run a function that yields. Make a coroutine of it with
  `script.CreateCoroutine(function).Coroutine` and call `Resume()` until its `State` is `CoroutineState.Dead`.
- **Scripts of somebody else** need limits: [docs/safe-scripts.md](docs/safe-scripts.md).
- **New scripts for an app that is in the store:** a sample and what to know about it: [docs/script-updates.md](docs/script-updates.md).

As a package from a local folder, for projects that cannot reference the source:

```bash
dotnet pack -c Release moonsharp/src/MoonSharp.Interpreter -o packages -p:MinVerVersionOverride=3.0.0-local
cd MyApp
dotnet new nugetconfig
dotnet nuget add source ../packages -n local
dotnet add package MoonSharp --version 3.0.0-local
```

Give the version another number each time you pack: NuGet keeps the first package of a version. The package brings the
[source generator](docs/source-generator.md#in-the-nuget-package): mark a type with `[MoonSharpUserData]` and call
`MoonSharp.Generated.GeneratedUserData.RegisterAll()`.

## What you get

- **Lua 5.5** with 64-bit integers, or **Lua 5.2** per script, coroutines and most of the standard library included.
  Scripts written for MoonSharp's Lua 5.2 need [one line or a few changes](docs/lua-5.2-to-5.5.md). [What differs](docs/lua-differences.md) is written down,
  [30 libraries from LuaRocks](docs/libraries.md) were run against real Lua, and [Luau's syntax](docs/lua-differences.md#luaus-syntax-as-an-option)
  is an option.
- **C# from Lua and Lua from C#** ([docs/csharp-types.md](docs/csharp-types.md)). Scripts reach the types that you name and
  nothing else ([docs/registration.md](docs/registration.md)).
- **Register code**, the form of bytecode that the scripts run as: about 0.6 of the time of the engine before it, as IL2CPP
  code on Linux x64 ([docs/register-code.md](docs/register-code.md)).
- **Generated bindings**, about three times faster than reflection in an IL2CPP player
  ([docs/source-generator.md](docs/source-generator.md)).
- **A sandbox in one line** for scripts you do not trust, a mod or a level from a player: `Script.CreateSandboxed()` has no files, no
  bytecode, read-only libraries, 100 ms for each call and 16 MB ([docs/safe-scripts.md](docs/safe-scripts.md)).
- **Bytecode**, which loads in about two thirds of the time of source, as IL2CPP code on Linux x64 ([docs/game-start.md](docs/game-start.md)).
- **A debugger** for Visual Studio Code ([docs/debugging.md](docs/debugging.md)).

How fast is it? As IL2CPP code on Linux x64, nine small games take 2.2 times as long as with xLua-NG, which runs Lua in C, and 2.4 times on an
Android phone. Lua-CSharp, also written in C#, takes 4.2 and 3.4 times as long as MoonSharp ([all numbers](docs/choosing.md#facts)).

The whole list is in [docs/features.md](docs/features.md).

## Command line

```bash
dotnet build -c Release src/MoonSharp
dotnet src/MoonSharp/bin/Release/net10.0/MoonSharp.dll script.lua one two    # runs a script; without one, a prompt
dotnet build -c Release src/Hosting/MoonSharp.Hosting.Cli
dotnet src/Hosting/MoonSharp.Hosting.Cli/bin/Release/net10.0/moonsharp-host.dll run script.lua \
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
cd src/TestRunners/DotNetCoreTestRunner/bin/Release/net10.0
dotnet DotNetCoreTestRunner.dll /unit
```

[`mise.toml`](mise.toml) lists the versions and why each tool is needed. Run the
commands in a shell where mise is activated, or prefix them with `mise exec --`.
clang and zlib for the NativeAOT build, and Mono for the net45 test runner, come
from the distribution. [docs/hosting.md](docs/hosting.md) covers the browser and
Java hosts. [docs/luacats.md](docs/luacats.md) generates LuaCATS definitions of a
host's C# API for lua-language-server, and [docs/registration.md](docs/registration.md)
shows how a host exposes only the types it lists.

## Questions and bugs

What changed against the original is in [CHANGELOG.md](CHANGELOG.md), in full in [docs/MIGRATING.md](docs/MIGRATING.md). A bug of
this fork belongs into [its issues](https://github.com/emindeniz99/moonsharp/issues), with a script that shows it, not to the
original project. A security problem: [SECURITY.md](SECURITY.md).

## For contributors and agents

[CONTRIBUTING.md](CONTRIBUTING.md) covers setup, tests, commits and pull requests;
[AGENTS.md](AGENTS.md) adds the rules and exact test commands for coding agents.
Plans and decisions are in [docs/ROADMAP.md](docs/ROADMAP.md), behaviour changes in
[docs/MIGRATING.md](docs/MIGRATING.md) and [CHANGELOG.md](CHANGELOG.md), and
security reports go through [SECURITY.md](SECURITY.md).

**License**

The program and libraries are released under a 3-clause BSD license - see the license section.

Parts of the string library are based on the KopiLua project (https://github.com/NLua/KopiLua).
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) has the others.
