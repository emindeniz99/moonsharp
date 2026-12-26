# A small game that gets more after it is opened

The app in the store has what a player needs for the first minutes. The next level, a library or a new version of your scripts comes from your server when it is needed, is checked, and stays on the device. `JsParts` does that. It is in the
module `Package` (in Unity: *Project Settings > JavaScript Engine*, the tick *Package*).

```csharp
var parts = new JsParts("tower-game 1", IsSigned, Fetch, Read, Write);
parts.Update();
using var engine = new Engine(new EngineOptions { Libraries = { parts.Library } });
engine.Run("import('level-2').then(level => level.start())");
```

- **The first `import('level-2')` downloads the part** and what it needs. Each one after that takes it from the device, without a network too.
- **`Update` gets newer versions** of the parts that are there. They count together when the last one has come, for engines that you make after that. The one that runs keeps what it began with.
- **What breaks does no harm.** A download that is cut off or damaged, a full disk, a phone that goes off in the middle: the parts that were there work on, and the next try goes on with what has already come.
- **`parts.Back()` goes back** to the versions before the last `Update`. The bad ones do not come again, only newer ones.

`Fetch`, `Read` and `Write` are the network and the disk. The engine has neither, so they are yours to write. On .NET:

```csharp
static void Fetch(string file, Action<byte[]> done)
{
	byte[] bytes = null;
	try { bytes = s_Http.GetByteArrayAsync(file).Result; }
	catch (AggregateException) { } // no network
	done(bytes);
}

static byte[] Read(string file) { string path = Path.Combine(s_Folder, file); return File.Exists(path) ? File.ReadAllBytes(path) : null; }

static void Write(string file, byte[] bytes)
{
	string path = Path.Combine(s_Folder, file);
	if (bytes != null) File.WriteAllBytes(path, bytes); else File.Delete(path);
}
```

`done` can be called at once, as here, or later, once, and on the thread of the engine. A `Fetch` that waits counts for the `TimeLimitMs` of the script that imports. One that never answers holds up all later downloads, so give it a time limit of its own.

**In Unity** they are in the sample *Parts* (*Window > Package Manager > JavaScript Engine > Samples*), with `UnityWebRequest` and `Application.persistentDataPath`, together with a server in memory, so that you can press Play and see it.

## Publish

On your machine, never on the server, since whoever has the key is you:

```csharp
var list = new JsPartList("tower-game 1", 7);                       // the app, and a number that goes up each time
list.Add("math", new JsScripts("1.0", mathFiles));                  // files: the path in the part, and the text
list.Add("level-2", new JsScripts("1.3", levelFiles), needs: new[] { "math" });

foreach (KeyValuePair<string, byte[]> file in list.ToFiles(Sign))
	File.WriteAllBytes(Path.Combine(folder, file.Key), file.Value);
```

Upload the files, **`parts.list` last**, and leave the older ones there: their name is their hash, so they never change, and players with an older list still ask for them. Tell the server not to let `parts.list` be cached
(`Cache-Control: no-cache`). A part that has not changed has the same name as before, and nobody downloads it again.

- **The number only goes up.** A game takes no lower one, or somebody could send players an old version with its right signature. A version was bad? Publish the old files with a higher number.
- **`"tower-game 1"`** says which app the list is for, and which version of what your C# offers to scripts. When a new app needs other scripts, make it `"tower-game 2"` and give it another folder on the server; players with the old app stay with the old
  list. An app refuses a list with another text here.
- **`Sign` and `IsSigned`:** RSA, as in the README of the Unity package. The private key stays with you. An app checks the signature at each start again.
- **`engine: "0.2"`** in `Add` is the oldest version of the engine that can run a part. Put a part into the list twice, for the old and for the new engine, and each app takes the one that it can run.

## Kinds of parts

| `kind` | What it is |
|---|---|
| `"module"` (default) | Scripts of yours, `.js` or `.ts`, that others import: `import('level-2')` is its only file, or `main` or `index`, and `import('level-2/enemies/boss')` is one of its files. Inside of a part `./boss` works as always |
| `"library"` | The same for a library of npm in one or more files: it works on when a script changes `Array.prototype` ([why](README.md#what-a-package-gets)) |
| `"global"` | A library that is there without an import, by the name of the part, such as `Temporal`. An engine that lives already gets it with `parts.AddTo(engine)` |
| `"scripts"` | The scripts of components in Unity: `JsGame.Start(parts.Scripts("game"), error => { if (error != null) parts.Back(); })` |
| a name of yours | `parts.Kinds["levels"] = (name, read) => ..` gives what makes the bytes a part of an engine. Or read them yourself: `parts.Read("level-2-map")` |

A static `import .. from "level-2"` cannot wait for a download. It is an error that says so until the part is there, so load it with `await import(..)`, or with `parts.Install("level-2", error => ..)` from C#.

**Before a large download** `parts.Available` has the name and the size of each part, and `parts.Find("level-2")` is null until it is there. How far a download is, `Fetch` knows: `UnityWebRequest.downloadProgress`.

## What it protects against, and what not

Somebody who has your server, but not your key, can hold back versions, and give a new player an older list that you once signed. He cannot change a part, mix two lists, or give a player an older list than he had. When parts are in the app itself,
give `JsParts` the number of their list as `newerThan`, and raise it with each app: then an older list from the server is not taken either.

**If a key was stolen,** ship an app with another one. It no longer takes what the thief has signed, also what is on the phone already.

**It does not try a version for you.** Syntax errors and mistakes show when a script runs. When your game sees that a new version fails, it calls `Back`. If a script could stop the game at each start, keep a mark on the disk before you start it, take it
away when all is well, and call `Back` when it is still there at the next start.

**Limits.** These are your scripts, but a mistake reaches every phone at once: set `TimeLimitMs` and `MemoryLimit`.

**What it costs:** 91 KB more to download at the stripping level High and 59 at Minimal ([measured](../README.md#what-it-costs)), and nothing without the tick.

## What the stores write

Read on 2026-12-25. They change these texts, and how they apply to your game is between you and them.

**Apple,** [Developer Program License Agreement](https://developer.apple.com/support/terms/apple-developer-program-license-agreement/), 3.3.1 B (Schedule 1 last updated October 29, 2026):

> Interpreted code may be downloaded to an Application but only so long as such code: (a) does not change the primary purpose of the Application by providing features or functionality that are inconsistent with the intended and advertised purpose
> of the Application (b) does not bypass signing, sandbox, or other security features of the OS; and (c) for Applications distributed on the App Store, does not create a store or storefront for other Applications.

**Apple,** [App Review Guidelines](https://developer.apple.com/app-store/review/guidelines/), 2.5.2 (last updated October 16, 2026):

> Apps should be self-contained in their bundles, and may not read or write data outside the designated container area, nor may they download, install, or execute code which introduces or changes features or functionality of the app, including other
> apps.

The two are not the same. A game whose parts are mini games of others falls under 4.7 of the same page, which allows "HTML5 and JavaScript mini apps and mini games" with rules of its own (4.7.1 to 4.7.5). Apple answers questions, also before you submit.

**Google,** [Device and Network Abuse](https://support.google.com/googleplay/android-developer/answer/16559646):

> An app distributed via Google Play may not modify, replace, or update itself using any method other than Google Play's update mechanism. Likewise, an app may not download executable code (such as dex, JAR, .so files) from a source other than Google
> Play. This restriction does not apply to code that runs in a virtual machine or an interpreter where either provides indirect access to Android APIs (such as JavaScript in a webview or browser). Apps or third-party code, like SDKs, with interpreted
> languages (JavaScript, Python, Lua, etc.) loaded at run time (for example, not packaged with the app) must not allow potential violations of Google Play policies.

What follows from both, in our words: levels, balance, texts and repairs of the game that you have shown to the store are the usual case. Another game than the one in the store is not. Never native code: a part of a kind of your own must not hold any.

**A part has texts.** `JsScripts` can also have bytecode ([Bytecode.md](../../Bytecode.md)), which `JsGame.Start` runs and a part does not yet: with bytecode alone it says that it has no file. `EngineOptions.Cache` compiles the text of a part once and keeps that.
