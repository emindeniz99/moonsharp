# JavaScript Engine for Unity

Runs `.js` and `.ts` files in Unity 2021.3 to Unity 6, in managed C# only: no native library, on Mono and IL2CPP, with nothing to build or to install beside it.

**This is a first version to try.** It is for scripts of your own team. It is not yet for scripts of strangers, such as mods from players: it has limits for time and memory, but nobody
has attacked it for long enough.

## Ten minutes

**1. Install.** You need the package as a zip: `src/DevTools/Research/JsEngine/Unity/stage.sh OUT js.zip` in the repository makes it, with the .NET SDK and rsync (`OUT` is a new folder that it
writes the package to). Unzip it into the folder `Packages` of your project, so that `Packages/org.moonsharp.jsengine/package.json` is there. Unity finds it by itself.

**2. See it run.** Open *Window > Package Manager*, choose *JavaScript Engine* under *In Project*, and import the sample *Spinner* on the page *Samples*. Make an empty object in a scene, add the component
`SpinnerSample` to it, and press Play. A cube turns, and the Console says `Hello from Cube`.

**3. Change it while it runs.** Open `Assets/Samples/JavaScript Engine/0.1.0/Spinner/Resources/Spinner.js`, make 90 a 360, and save. The cube turns faster, and you need not leave Play mode. (If the game stands still while Unity is in
the background, that is *Run In Background* in the Player settings.)

**4. Write your own.** *Assets > Create > TypeScript File* in the Project window makes this:

```ts
export default class NewScript extends JsBehaviour {
    update(seconds: number): void {
        this.transform.rotate(0, 90 * seconds, 0);
    }
}
```

Add the component *Scripts > JavaScript* to any object and drag the file to its field *Script*. Press Play.

**5. Give it a class of yours.** The attribute is all that a class needs, and one line gives all such classes to the scripts:

```csharp
using JsEngine;
using UnityEngine;

[JsExport]
public partial class Purse : MonoBehaviour
{
    public int Coins = 30;
    public void Pay(int coins) { Coins -= coins; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void AddExports() { JsGame.Add(JsExports.AddTo); }
}
```

Add `Purse` to the same object. In a script it is `const purse = this.getComponent(Purse)!; purse.pay(5);`: members begin with a small letter there, and
the `!` tells TypeScript that the component is there; leave it out in a `.js` file. `[JsName("Wallet")]` at the class gives it another name for
scripts, also for `getComponent`. The sample *Arena* does all this in TypeScript, with an event and a second file.

**6. Let your code editor help.** *Assets > Create > JavaScript Types for Code Editors* writes `Assets/JsEngine.d.ts` and `Assets/tsconfig.json`. VS Code and others then know `Transform`, `Vector3` and your
own classes in every script, and underline what is wrong. The file is written anew whenever Unity has compiled your C#.

## What a script can do

- **`export default class Player extends JsBehaviour`** is the form of a script, as with `MonoBehaviour` in C#. Each component gets one object of the class, and the object is the component: `this.transform`, `this.gameObject`, `this.name`, `this.enabled`,
  `this.getComponent(Purse)`, by the class or by its name as a text. It gives null if the object has no such component, and an error if scripts do not know the class.
  A class that does not extend `JsBehaviour` is an error, which shows the line to write.
- **`start()`, `update(seconds)`, `fixedUpdate(seconds)`, `lateUpdate(seconds)`, `onEnable()`, `onDisable()` and `onDestroy()`** are called if the class has them, after the C# of the same frame.
- **`onApplicationPause(paused)`** is for phones: true when the game goes to the background, false when it is back.
- **Collisions** need one line of C# before the first script runs, `JsGame.Add(JsPhysics.AddTo);`, or `JsPhysics2D`. Then a class can have `onCollisionEnter(collision)`, `onCollisionExit(collision)`,
  `onTriggerEnter(other)` and `onTriggerExit(other)`, in 2D the same with `2D` at the end. As in C#, the object needs a collider, and a component that is switched off still gets collisions. `collision` has
  `gameObject`, `transform`, `collider` and `relativeVelocity`; `other` is the collider. Unity uses one `collision` again and again: keep what you need of it, not the object. A script without such a method
  costs nothing for them, and a game without the line has nothing of Unity's physics in it because of scripts.
- **Other messages of Unity** a game adds itself, with a class that extends `JsMessages`, and `JsGame.AddMessages`: `Physics/JsPhysics.cs` of the package shows how. `onTriggerStay` is one of them.
- **All scripts have** `GameObject`, `Transform`, `Component`, `Time`, `Input`, `Debug`, `Vector2`, `Vector3`, `Quaternion` and `Color` of Unity, with what games call often, and `UnityObject`, which is
  `UnityEngine.Object`: `UnityObject.destroy(this.gameObject)`. More of them: `[assembly: JsExport(typeof(Rigidbody), Only = new[] { "mass", "AddForce" })]` in a file of yours, also
  `Transform` for the rest of its members.
- **A `Vector3` is a copy**, as in C#: change it and give it back, `const p = t.position; p.x += 1; t.position = p;`. `{x: 1, y: 2, z: 3}` does as well.
  Such a `p` is a new object of 104 bytes each time. Without garbage: `t.position.x`, `const { x, y } = t.position`, or `t.getPosition(p)`, which writes into a `p` that you keep. The editor says it once
  when a script makes such objects in every frame.
- **`import { x } from "./other"`** finds `.ts`, `.tsx`, `.js` and `.jsx` files next to each other. Files share one engine, and each runs once: a variable at the top of a file is the same for all.
- **Waiting:** `await this.wait(2)` for two seconds of the game, `this.waitUnscaled(2)` for real ones, `this.waitFrame()` until the next frame, `this.waitUntil(() => door.open)` until it is true. In a loop:
  `while (true) { await this.wait(1); this.blink(); }`. These waits end with the component: when it is destroyed, the function goes no further, but its `finally` runs. They go on while the component is only
  switched off. Code without a component says `JsBehaviour.wait(2)`, which nothing ends. Hundreds that wait make no garbage; an `async update()` makes some in each frame, so begin in `start()`.
- **To stop waiting,** each takes an `AbortSignal` as its last argument: `const c = new AbortController(); this.wait(5, c.signal)`, and `c.abort()` ends it with an error, `AbortError`, that you can catch. `this.destroyed` is the signal
  of the component, for functions of yours.
- **`await`, `setTimeout`, `setInterval`, `AbortController`, classes, generators, maps, regular expressions, JSON, Date** are there. `Intl`, `Temporal`, `fetch`, `URL` and the like come with a [tick](#parts-that-are-off).
- **JSX and packages of npm** have a tick each: [below](#jsx-and-packages-of-npm).
- **`Uint8Array`, `DataView` and the like** are there too, for packets: `JsGame.Engine.NewBytes(bytes)` and `value.AsBytes()` in C#. Big integers such as `10n` too.
- **Types are left out, not checked,** when a script runs. Your code editor checks them (step 6), and Unity itself if you [switch that on](#type-errors-in-the-console). `enum` and `constructor(private x)` work.

## When something is wrong

- An error is in the Console with the file and the line, and with links to them. A mistake in the syntax is there as soon as the file is saved, and goes when it is repaired.
- An error that comes in every frame is shown once, and then counted: a line for 10 times, 100 times and so on. After 100 errors in a row `update` of that object is not called any more, until a script
  changes.
- **When you save a file in Play mode**, its new code goes into the running game: objects keep their variables, and `start()` does not run again. The Console says so in one line. A line at the top of a file
  runs again only if you changed it.
- **Some changes only a new object can have**: a field that is new or has another value, a changed `constructor()` or `start()`, another parent of a class. Then all scripts start again, with `onDisable()`,
  `onDestroy()`, a new object, `onEnable()` and `start()`, and the Console says why. What was in their variables is gone then; what is in C# stays.
- With a mistake in a file the old code goes on until it is repaired.
- When Unity compiles C# in Play mode, scripts start again too.
- A warning `JSX001` in the Console says that a public member of your class is not there for scripts, and why. `[JsHidden]` in front of it says that this is meant.
- An endless loop ends after two seconds with an error. `JsGame.Options` has the limits; set it before the first script starts.
- `.js` files are taken only below `Assets`, and not in folders named `Plugins` or `WebGLTemplates`: those are for a browser.
- Another package that imports `.ts` files, such as PuerTS: Unity then takes neither. The scripting define symbol `JSENGINE_NO_IMPORTER` makes this package step back.

## Type errors in the Console

For `.ts` files, in the editor only. No Node is needed: TypeScript's own compiler runs in this engine, in the background.

1. Set the tick *Type errors of .ts files in the Console* at *Edit > Project Settings > JavaScript Engine*. It is off at first, and counts for everybody who has the project.
2. The compiler is not in this package. Put `typescript-6.0.3.tgz` of npm beside the folder `Assets`, or click the button on the same page: it says the address and the size (4.5 MB). A project that has
   `node_modules/typescript` needs neither. Versions 5.9 and 6.0 work; from 7 on TypeScript is another kind of program.

- **The first errors** come some 10 seconds after the first change of a script, those of later changes in a fifth of a second. The link in the message opens the file at its line. An error stays in the Console, also after *Clear*, until it is repaired; then it goes by itself.
- **Your C# classes** with `[JsExport]` are known, and known anew when Unity has compiled your C#. You need not write `Assets/JsEngine.d.ts` for this (step 6): that file is for your code editor.
- **Not in Play mode.** What you change there is checked when you leave it.
- It takes about 120 MB of the editor's memory until Unity compiles C# or you press Play. A script with type errors runs all the same.
- The settings are those of `Assets/tsconfig.json`, if it is there, but for `include`, `paths` and `references`: all `.ts` files below `Assets` count.
- With the symbol `JSENGINE_NO_IMPORTER` only files count for which you have chosen our importer.

## Stop a script at a breakpoint

1. Copy the folder `VSCode~` of the package to `.vscode/extensions/jsengine-debug` in your home folder and start VS Code again. It is a description without code. Or build a file with
   `src/DevTools/Research/JsEngine/Unity/vsix.sh jsengine-debug.vsix` in the repository and choose *Extensions: Install from VSIX* in VS Code.
2. Switch *Debugger* on at one *JavaScript* component. It counts in the editor and in development builds, for all scripts of the game. A finished game does not
   contain the debugger, and says so in its log; *Project Settings > JavaScript Engine* has a tick for it, to look for a fault there. Take it out again: who can connect can run any code in the game.
3. Press Play. The Console says the port, mostly 4711. In VS Code, with the folder of the project open, choose *Run > Add Configuration > JavaScript in Unity*, and start it.

Breakpoints, steps, variables and errors work in `.js` and `.ts` files, and the connection stays when a file changes. Unity stands still while a script is stopped. For a phone on a cable:
`adb forward tcp:4711 tcp:4711`, with nothing else on port 4711 of your computer.

## Type a line while the game runs

A line of JavaScript or TypeScript runs in the engine of the living game, between two frames: `GameObject.find("Enemy 1").getComponent(JsBehaviour).hp = 1`. What it gives is shown. `await` works, `let` and `const`
stay for the next line, `$_` is the last result, and `$e` the last error of the game. `const m = await import("./Assets/Scripts/enemy")` gives what a file exports.

- **In VS Code**, for the editor and for a phone on a cable: connect as for breakpoints, and type into the *Debug Console*. It offers the names that go on after `enemy.`, and has a history. This needs the switch
  *Debugger* and no tick.
- **In the game itself**, also on a phone: set the tick *Console in the running game* at *Edit > Project Settings > JavaScript Engine*. A button `JS` in the corner opens it, or the key left of 1; Escape closes it.
  It shows what Unity logs, has names to tap, the lines of last time (`<` and `>`, or the arrows), and *Last error* with its place. `JsConsole.ShowsButton = false` in C# takes the button away, and
  `JsConsole.IsOpen = true` opens the window in your own way.

The console is in the editor and in development builds only; in a finished game `JsConsole` does nothing, also with the tick. It needs Unity's old input: with *Active Input Handling* set to *Input System Package (New)*
alone, Unity gives windows of this kind no input, so use VS Code there. Who can type can do anything in the game: do not give a development build to strangers.

## New scripts after the game is in the store

A script is text, so a game can get new ones without a new build. The package takes them, checks them and starts them; how they come to the player is up to the game.

```csharp
// in the editor, or in a build script: all .js and .ts files below Assets, also as Assets > Write Scripts for Players
byte[] bytes = ScriptExport.All("1.0.1").ToBytes(Sign);

// in the game, with the bytes from your server
JsGame.Start(JsScripts.Read(bytes, IsSigned), error =>
{
    if (error == null)
        File.WriteAllBytes(kept, bytes); // they work
});

// and at each later start of the game, before the first script of any scene; Awake can be too late
[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
static void StartKept() { .. JsGame.Start(JsScripts.Read(File.ReadAllBytes(kept), IsSigned)); }
```

- **`JsScripts.Read`** finds a damaged download by its hash, and with a function of yours a wrong signature: an `InvalidDataException`.
- **`JsGame.Start`** reads all files first. A mistake in the syntax of one is a `JsException`, and nothing has changed. Else all scripts start again with the next frame, with nothing kept:
  what was in their variables is gone, what is in C# stays.
- **If a script fails at its start**, in the constructor, `start()`, or its first `update()`, `lateUpdate()` or `fixedUpdate()`, an endless loop included, the scripts of the build start again. `error` and the Console say which
  script and why. A script that failed with the scripts before too does not count. What the new scripts have done to C# stays done. An error that comes later is one like any other: `JsGame.Start(null)` goes back by hand.
- **A file replaces the one with the same path** in the project. The set need not have all files, and can have new ones that others import. A new component, scene or C# class needs a new build.
- **Keep the version of the build in the name of the file**, as the sample *Update* does. Else old scripts from your server hide newer ones of the next build.
- **Compile them only once.** A text is compiled at each start of the game, which takes a few milliseconds for each 100 KB on a PC and more on a phone. One line in the same method, before the first script, keeps the result on the phone, for the scripts of
  the build too: `JsGame.Options.Cache = JsCache.InFolder(Path.Combine(Application.persistentDataPath, "compiled"), Application.buildGUID);`. The first start with new scripts compiles them, later ones read. The signature of a set does not cover
  that folder: [what helps](../Bytecode.md#a-text-that-is-compiled-once).
- **Compiled files** start faster at the first start too: `ScriptExport.Compiled("1.0.1")` in place of `All` has each file as bytecode, and the text besides, which a game with another version of this package takes. Packages of npm and `.json` files stay texts. `withText: false` leaves the other texts out: then
  such a game refuses the set. With gzip a set of bytecode is larger than one of texts, [here are numbers](../Bytecode.md#measured).
- **Sign them.** HTTPS protects the way, not the server. The private key stays with you, never in the game:

```csharp
static bool IsSigned(byte[] data, byte[] signature)
{
    using (RSA rsa = RSA.Create())
    {
        rsa.ImportParameters(new RSAParameters { Modulus = Convert.FromBase64String("..your public key.."), Exponent = new byte[] { 1, 0, 1 } });
        return rsa.VerifyData(data, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    }
}
```

  An old set stays signed: compare `Version` if nobody shall be able to bring one back.
- The stores have rules for code that comes later. Read them for your game.

## Which script takes the time?

- **Unity's Profiler** shows each script's `update` by the name of its class, in the editor and in development builds.
- **Which function, and which line:** a profile over some seconds, from C#, in the editor and in development builds (a finished game needs the same tick as the debugger):

```csharp
JsProfile profile = JsGame.Engine.StartProfiling();
// some hundred frames later
profile.Stop();
Debug.Log(profile.ToString(10));
File.WriteAllText("game.cpuprofile", profile.ToCpuProfile(Directory.GetCurrentDirectory())); // open it in VS Code: a click on a function opens its file
```

When a script file changes, the scripts get a new engine, and the profile ends.

## Which script holds on to memory?

In the editor and in development builds the engine counts its objects, by their class and the line that made them, and says who holds them. Before the first scene:

```csharp
JsGame.Add(engine => engine.RecordHeap()); // each new engine notes where its scripts make objects
```

In the menu after a round, and again ten rounds later:

```csharp
JsHeap before = JsGame.Engine.CountHeap();
// ten rounds later
Debug.Log(JsGame.Engine.CountHeap().Since(before));   // +10  Enemy made at spawn (enemy.ts:14)
Debug.Log(JsGame.Engine.WhoKeepsAll("Enemy"));        // globalThis.listeners[*] -> function onHit (hud.ts:20) -> enemy
```

Code that calls these belongs in `#if UNITY_EDITOR || DEVELOPMENT_BUILD`: a finished game does not contain them, but for a tick in *Project Settings > JavaScript Engine*. `JsGame.Engine.WriteHeapSnapshot(file)` writes a file for
the page *Memory* of Chrome's developer tools.

## From C#

```csharp
JsValue enemy = GetComponent<JsBehaviour>().Instance;   // the object of the script's class
enemy.Invoke("hit", 5);

JsGame.Engine.Run("1 + 1").AsNumber();                  // the engine that all share
var mine = new Engine(new EngineOptions { TimeLimitMs = 50 }); // or one of your own, without components
```

`Documentation~/API.md` has everything that is public, with what it costs.

## Parts that are off

*Project Settings > JavaScript Engine* says how much of JavaScript the game contains:

- **Full**: all of it. A new project begins with this.
- **Small**: without what most games never use: typed arrays, objects in `console.log`, `WeakRef` and `using`, `Proxy`, big integers, decorators, `eval` and `with`. The page says how much smaller the download is.
- **Custom**: a tick for each of these, and for regular expressions, `\p{..}` in them and TypeScript, with what each adds to the download, what it is for, and the error that a script gets without it.

Nothing of a part without its tick is compiled. A script that uses it gets an error that names the tick, in the editor too: `Proxy is not defined: it is not in this game: Project Settings > JavaScript Engine,
tick "Proxy"`. For syntax, such as `10n`, a decorator or a pattern, the error comes when the file is imported. `console.log` shows objects in the editor and in development builds whatever the tick says.

Below that is what a new project does not have: in release builds the debugger and [the count of objects](#which-script-holds-on-to-memory), and

- **Temporal**: dates and times that know time zones;
- **Intl**: numbers, prices, dates, plurals and names in the player's language;
- [**JSX** and **packages of npm**](#jsx-and-packages-of-npm);
- **Bundled libraries** and **Web**: a library of npm that is one file, in the game or downloaded, parts of the game that come after it was opened, and what packages of npm ask for: `URL`, `fetch`, `WebSocket`, `TextEncoder`, `AbortController` and more. The sample *Web* has a field for each part, so a game contains those that it needs;
- **Atomics** and **DeterministicMath**: `SharedArrayBuffer` for libraries that name it, and `Math` with the same last digit on every device.

**Apply** writes all changes at once, as scripting define symbols for all platforms, and Unity compiles once. A
build script can set them too: `JSENGINE_NO_PROXY`, `JSENGINE_TEMPORAL` and so on. What has no tick stays: nearly every script needs it, or it is a few KB that nobody should have to think about. An engine of your
own gets such a part with `Libraries = { JsTemporal.Library }`.

## JSX and packages of npm

Two of the ticks below *More for the game*: *JSX* and *Packages of npm*.

**Packages.** Run `npm install immer` in the folder of the project, beside `Assets`, never in it: Unity would take its files for scripts of the game. Then `import { produce } from "immer"` works in every script.

- In the editor a script gets the files from the folder `node_modules`. A name that is not there is an error in the Console when you save.
- **Each build** writes the files that your scripts reach, and only those, into the asset `Assets/Resources/JsPackages.asset`. *Assets > Write Packages of Scripts* does it at once.
- **For a team:** commit `package.json`, `package-lock.json` and the asset, and leave `node_modules` out. Who has not run `npm install`, a build machine for example, plays and builds with the asset.
- After `npm install` of another version press Play again; it is not taken while the game runs.
- *Assets > Write Scripts for Players* puts the packages in too, so new scripts can come with new ones.
- What is made for a browser or for Node.js needs what only these have, and fails with an error that says so. Look into the licence of each package: most want their text to be in your credits.

**JSX** is for files whose name ends in `.tsx` or `.jsx`. Elements call `jsx` of `"react/jsx-runtime"`. For another library the file begins with a comment, which VS Code reads too:

```tsx
/** @jsxImportSource preact */
import { render } from "preact";
```

Neither React nor Preact knows how to draw in Unity: they need a renderer, which makes your UI from the elements. Two small ones are in the repository, `Modules/Packages/Tests/Screen/app`, of 33 and 50 lines.

`Modules/Jsx` and `Modules/Packages` in the repository have a page each with the details. For your own files beside a script, `import levels from "./levels.json"` works with the tick *Packages of npm*.

```csharp
JsGame.Options.Libraries.Add(JsIntl.For("tr-TR", turkish.text)); // 1.234.567,89, prices and plurals in the player's language
```

`Intl` knows English by itself, and that is all the tick gives. The other languages are files in `Modules/Intl/Languages`: `turkish` above is `tr.txt` in a field of the type `TextAsset`. Unity puts only files into the game that
something refers to.

`Documentation~/dates.md` is about dates and times in a game: a daily reward, a season, a cooldown, and time zones with names. `Documentation~/parts.md` is about a small game that downloads levels, libraries and new scripts
after it was opened, with the sample *Parts*.

## On a phone

**Android:** a new project builds with Mono for 32 bits. Choose in *Project Settings > Player > Android > Other Settings* the *Scripting Backend* **IL2CPP**, and under *Target Architectures* **ARM64**. Nothing else
is needed: no `link.xml`, no plugin, no permission.

**iOS:** a new project of Unity 2022.3 is for iOS 12, which today's Xcode refuses. Set *Project Settings > Player > iOS > Other Settings > Target minimum iOS Version* to **15.0**.

## The garbage collector

*Project Settings > Player > Other Settings > Use incremental GC* is on in a new project. **Leave it on, above all for a phone:** short pauses matter more there than speed. It is a choice if scripts take much of your frame:

| | On | Off |
|---|---:|---:|
| Time of 72 well-known JavaScript programs | 1 | 0.84 |
| Longest pause with 6 MB of living objects | 3 ms | 2 ms |
| with 21 MB | 6 ms | 12 ms |
| with 61 MB | 6 ms | 58 ms |

IL2CPP code on a PC, in a program that calls the collector as Unity's player does; a phone will take longer and was not measured. What helps with both: make fewer objects in `update`, keep many numbers in a `Float64Array` and not in an
ordinary array (not with *Small*, which has none), and call `System.GC.Collect()` behind a loading screen.

## What it adds to a game

C# of an Android game (ARM64, IL2CPP, `-Os`) in KB, against the same game without scripts. Download is with zip. The numbers were made with the C# of Unity's Linux player; `Unity/Size` in the repository measures it.

| | code, stripping High | download | code, Minimal | download |
|---|---:|---:|---:|---:|
| the engine | 1,322 | 869 | 1,430 | 959 |
| this package around it: components, Unity's types, big integers | 231 | 155 | 217 | 136 |
| `JsPhysics` and `JsPhysics2D` | 12 | 8 | 11 | 9 |
| with **Small** instead of Full | | −130 | | −135 |

Unity also keeps its native code for physics when C# of the game names a collision. That is why these two are assemblies of their own. How much that is was not measured.

## What was tried

In the editor of Unity 2022.3.62 and on an Android phone, the samples Spinner and Arena of an earlier state: not yet a saved file that keeps the variables, the collisions, the sample Update and the debugger. With 2021.3 and 6000.0 the package is compiled with Unity's own compilers and assemblies, and its samples and tests run
as code of the il2cpp of 2022.3 and 6000.0. Not tried: iOS, WebGL, HDRP (the samples' cubes are for the built-in pipeline and URP).
