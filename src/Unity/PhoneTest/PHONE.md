# The phone and editor test

What only a phone and a Unity editor can show; everything else is checked without them. You need a Mac, Unity 6 (or 2021.3 and
newer) and an iPhone or an Android phone with its cable. In this repository, four steps:

1. **Look what is missing**, as often as you like. For one platform only, add
   `--only ios` or `--only android`.

   ```sh
   python3 src/Unity/PhoneTest/phone.py doctor
   ```

   It takes a few seconds, builds nothing and prints a line for each thing.
   `FIX` says what to do, with the command where there is one; `LOOK` is
   something it cannot tell for certain. Go from the top and run it again until
   it ends with `DOCTOR: nothing to fix`. It asks for:

   - Unity from Unity Hub (best 6000.3), signed in, with the module of your
     phone (Android: with SDK, NDK and OpenJDK);
   - the .NET SDK (`mise install dotnet`) and `rsync`;
   - for an iPhone, Xcode 15 or newer, opened once, with your Apple ID
     (Settings, Accounts; a free one works) and its signing certificate (Manage
     Certificates). On a new Mac install it first: `git` and `python3` come with it;
   - the phone, connected and unlocked. iPhone with iOS 17 or newer: tap Trust,
     and turn on Settings, Privacy & Security, Developer Mode (the switch appears
     when Xcode is open and has seen the phone). Android 8 or newer: turn on USB
     debugging in Developer options and tap Allow. No Low Power Mode and no
     battery saver: they make the numbers useless.

2. **Run it** for the phone that is connected:

   ```sh
   python3 src/Unity/PhoneTest/phone.py ios
   python3 src/Unity/PhoneTest/phone.py android
   ```

   First the computer works alone: it makes the Unity project and builds two apps
   (nobody has measured how long that takes on a Mac; the first build is the
   longest). The Mac may ask for a password for `codesign`: type the one of your
   Mac account and choose Always Allow, or the build waits.

   Then it says `BOTH APPS ARE BUILT`. From here on leave the phone unlocked and
   connected, without its cover and out of the sun: heat makes it slower. The apps
   start one after the other and end with a large PASS or FAIL. Together they
   should need less than four minutes. `ACTION NEEDED:` says when you have to tap
   something, such as trusting your own app on an iPhone, for which it needs the
   internet; the command goes on by itself.

3. **Try the editor** by hand, in a new project: [eight things to do](#in-the-editor). Write down
   where you see something else.

4. **Send the file** that the last line of the command names, also when something failed, and your notes:

   ```text
   SEND THIS FILE: .../moonsharp-phone/results/moonsharp-phone-ios-<time>.txt
   ```

   It holds everything: phone, system, Unity, both results, the speed of both
   apps next to each other, every check and, after a failure, the end of the
   build's log. Your home folder, the phone's name and id, the signing team and
   mail addresses are taken out of the log. If the command could not fetch a
   result, send a photo of the app's last screen too.

Every command that cannot go on ends with `PROBLEM:` and what to do. Run the same
command again afterwards.

With a free Apple ID a phone holds 3 apps that you signed yourself, and
xLua-NG's phone test has two more: delete the apps of one test before you
run the other.

To clean up, delete the two apps and `~/moonsharp-phone`.

## In the editor

| | Do | You should see |
|---|---|---|
| 1 | Copy the folder `.upm-staging/org.moonsharp.moonsharp`, which step 2 made in this repository, into `Packages` of the new project and open it | No red line in the Console. Window > Package Manager > In Project: MoonSharp with seven samples |
| 2 | [The script and the type](../../../README.md#2-write-a-script-and-a-type-for-it) of the README, Play | `gold: 5` |
| 3 | Write `player.Gld` in line 1 of `main.lua`, Play | A red line that starts with `main.lua:(1,` and names `Gld` |
| 4 | Import each sample, add its component to a cube, Play | The Lua file is in the component's field by itself. The cube turns; the others show buttons or text, and "Go!" at the end of the one that waits. "What does a function cost?" writes to the Console every 300 frames, `nearest` first |
| 5 | In Game rules, change `damage = 8` and save while it plays | The next click on Hit takes the new number |
| 6 | Turn Domain Reload off (Project Settings > Editor). Play, stop, change a script, Play | The new text runs |
| 7 | [The class with `[LuaCatsScript]`](../../../docs/luacats.md#in-unity), then MoonSharp > Generate LuaCATS Definitions | A folder `LuaTypes` beside `Assets`; Visual Studio Code with the Lua extension offers `Gold` after `player.` |
| 8 | MoonSharp > Compile Scripts at Build. Write `x =` in a script, then build | A check mark in the menu. The build stops and names the file and `(1,`. After it, Play still runs the source |

## What the command runs

| App | Incremental collector | Stripping |
|---|---|---|
| `MoonSharp GC on` | on, Unity's default | High |
| `MoonSharp GC off` | off | Medium |

These are two builds because Unity decides at build time whether the C++ code has
write barriers; an app cannot turn them off. Each app checks that it has the
collector that its name says. The stripping level removes code and does not change what
is left, so the two builds also test both levels. To leave no doubt about the speed,
`--stripping High` builds both with that level, and `--gc on` makes one build only.

- **Checks.** Each is a line, PASS or FAIL. A check that ends the app counts as
  FAIL: the app starts again, leaves that check out and runs the others.
- **"Scripts from Resources"** answers a question that needs a real Unity: both apps are built with **MoonSharp > Compile Scripts at Build**
  turned on, and the line must end with "they are bytecode". With "FAIL" the menu item does not work, and the message says so.
- **BENCH.** The time of one call from Lua to C#, of one call from C# to Lua, or of
  one round of a game program: the median, then the lowest and highest of 5 runs.
  The three `C# stores` lines run no Lua. A stored object has a write barrier
  behind it when the collector is incremental, a number has none: this is
  [barrier-cost.c](../../DevTools/Research/VmLoops/barrier-cost.c) for a phone.
- **FRAMES.** A small game with 60 objects takes one step in each frame of the app, for ten
  seconds written [as usual](../../DevTools/Research/FrameGarbage/normal.lua) and
  for five [with care](../../DevTools/Research/FrameGarbage/careful.lua). The
  line says how much garbage a frame makes, how long the Lua step takes, how long the frames are
  and how often the collector ran. It needs the engine's frames, so only a phone gives these numbers.
- **Threads.** They look for a memory barrier that MoonSharp forgot, which only
  IL2CPP code on a phone can show. "Threads: plain stores" always passes. Its
  number of half-built objects says whether this phone would show the fault: with
  0 the other two prove less.

The game programs, BENCH and FRAMES run four times: Lua 5.5 and Lua 5.2, each on the
[register engine](../../../docs/register-code.md) and on the stack engine, and are compared. `phone.py` finds
these two options (`LuaVersion`, `ScriptOptions.RegisterVm`) in the source. A new option needs a line in `SWITCHES` (`phone.py`) and one in
[PhoneEngines.cs](Assets/Phone/PhoneEngines.cs).

## For developers

`--dry-run` prints the commands and runs none. `phone.py prepare` only makes the
projects; `ios` and `android` do it by themselves when the commit has changed.
[check.py](../../TestRunners/PhoneCheck/check.py) runs the app and the tests of `phone.py` without a phone. To run the app as IL2CPP
code on Linux, give [unity-il2cpp.sh](../../DevTools/Research/UnityLocal/unity-il2cpp.sh)
a file with the paths of its sources as `@FILE`, and `UnityStub.cs` of PhoneCheck in place of
`EngineStub.cs`.
