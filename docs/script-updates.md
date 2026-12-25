# New scripts for an app that is in the store

A game whose rules are in Lua can get new rules without a new version of the app: at the start it asks your server, and runs what it
got. The sample **Script updates** (Window > Package Manager > MoonSharp > Samples) does that:
[ScriptUpdates.cs](../src/Unity/Samples/ScriptUpdates/ScriptUpdates.cs), one file to copy and change, and
[publish.sh](../src/Unity/Samples/ScriptUpdates/publish.sh) for your side. Nothing of it is in the library, and without a URL it asks nobody.

- **The app always starts.** It has scripts of its own, and it waits for the server for 3 seconds at most. What comes later is for the next start.
- **Never a part of a version.** A new version counts when all its files are there and checked.
- **A bad version does no harm.** If one of its scripts does not load, the app runs the last version that did, or its own scripts, and does not
  try that version again. The same when the app ended while it tried it. Only a version that was too slow gets a second try, at the next start.
- **Nobody else's scripts.** The app takes only what is signed with your key: [what this protects against, and what not](#what-this-protects-against-and-what-not).

## Set it up

1. Make two keys, once: one to use, and one that replaces it if it is lost or stolen. Each command asks for a password for the file. Keep the second file
   in another place than the first, and neither on the server or in the repository. **Whoever has a key file is you.**

   ```bash
   openssl genrsa -aes256 -out scripts-key.pem 3072
   openssl genrsa -aes256 -out second-key.pem 3072
   openssl rsa -in scripts-key.pem -noout -modulus | cut -d= -f2     # the public keys: into the list publicKeys
   openssl rsa -in second-key.pem -noout -modulus | cut -d= -f2
   ```

2. Publish a version: the name of the app (the field `appName`), the number of the API (below), the version, the key, the folder with the `.lua` files, the
   folder for the result. Do it on your own machine, or in a build step that only you start, never on the web server.

   ```bash
   bash publish.sh tower-game 1 2 scripts-key.pem Assets/Scripts/Lua public
   ```

   It takes the scripts of subfolders too, prints which other files it leaves out, and refuses a version that is not higher than the last one in `public`.
   Write `LUA=5.2 bash publish.sh ...` when your app runs its scripts as Lua 5.2. In a build step nobody types the password: keep it among the secrets of
   your build service, and let that give it to the step as the environment variable `KEY_PASSWORD`, never as text in the script.
3. Upload `public` to any web server or CDN: **the scripts first, `manifest.txt` last.** Tell the server not to let `manifest.txt` be cached
   (`Cache-Control: no-cache`); the other files never change, since their hash is their name. Upload the files as they are: a tool that changes the ends of
   lines breaks the signature, and the apps then stay with what they have, without a word to you.
4. Put the address of that folder into the field `url`, with `https`. Phones refuse `http` by
   default, and Unity from 2022 on.
5. **Try the second key before you ship:** sign one version for the test app with it, and see the test app take it. A typo in that key shows only on the day
   when you need it. The app checks at the start that each key looks like one, and says which does not, but it cannot see a wrong digit.

`manifest.txt` is text. The second line is the signature of all the others.

```
format 1
kS0bq3...
app tower-game
lua 5.5
api 1
version 2
035dd63d87be... main.lua
9f2c1a40e7d1... text.lua
```

An app refuses a manifest with another `app`, `lua` or `api` than its own, and with a line that it does not know. This reader stays on phones for years, so
there is a place for later: it ignores lines that begin with `x-`. For what
an old app must refuse, there is the first line. A rule for every later format: the first line stays among the signed bytes, and before the signature is
checked, a reader takes from it only how to check. Otherwise somebody could change that line and have a manifest read by the rules of another format.

**A version was bad?** Publish the old scripts again with a higher number. The number may only go up, or somebody could send players an old
version with its right signature. When you put newer scripts into the app itself, raise `ownVersion`: a download that is not newer is not used.

**Try each version yourself first,** with a second folder on the server and a test app that has its address and another `appName`: then neither app takes
the versions of the other. Loading is checked on the phone, but a wrong price is not a script that fails.

## Scripts for old apps

Players keep old apps for months, and a script that calls a C# function which an old app does not have fails there. So the app has a number, `Api`, for what
its C# offers to scripts, and asks only for that folder: `https://.../1/manifest.txt`. The manifest says the number too, so files in the wrong
folder are not used.

- C# changed so that scripts must change with it: raise `Api` in the new app, and publish for the new number too.
- A correction for everybody: publish it for each number that players still have.
- You want to stop with an old number: do nothing. Those apps stay with their last version.

## What this protects against, and what not

Somebody who has your server, but not your key:

- cannot make the app run a script that you did not sign, cannot mix the files of two versions, and cannot give an app an older version than the newest it stored;
- can hold back versions, and can give a new installation any version that you signed for this app and `Api` above its `ownVersion`. If that matters, raise
  `ownVersion` with each app.

Nothing here protects against the player, who can change the app itself, or keeps the scripts secret: anyone can read them. HTTPS is still right, since nobody
on the way then sees or holds back anything, but alone it would let whoever can write to your server send scripts to all players. The files are checked
again at each start, not only after the download.

## Replace a key

Either key may sign, and an app knows only the keys that were in it when you built it.

- **Planned, or the first key is lost:** sign with the second key from now on; all apps take it. Make a third key, and put the second and the third into the next app.
- **Stolen:** the same, at once, and take back your server: the thief needs both. The next app no longer knows the stolen key, so it refuses what the thief signed,
  also what is on the phone already.
- **What cannot be repaired:** apps that players do not update take what the thief signed for as long as they can reach them, and after a version with
  a very high number they take none of yours. And when both keys are lost, only a new app gets updates again.

## Limits

They are your scripts, but a mistake reaches every phone at once. So the sample gives them what
[Running scripts you do not trust](safe-scripts.md) recommends: no files and no programs (`Preset_SoftSandbox`, and `require` for the version's own scripts), 16 MB, and one second for loading. In your
game, set the time again before each call. The second is time on the clock, so a busy phone or a pause can use it up:
such a version is tried once more at the next start, and then given up.

An error later, while the game runs, does not bring the old version back: catch it where you call Lua, as the sample **Game rules** does.

**Send source, not bytecode.** Bytecode belongs to one version of MoonSharp, so an app with another version refuses it, and its names
and line numbers are whatever the file says, where source gives an error with its real line. With `BinaryChunks.Refused`, as in the sample, no
download loads it. The scripts in the app itself may be bytecode ([game-start.md](game-start.md#compile-the-scripts-when-you-build)).

**If you send bytecode all the same,** to old apps of one known version, the order is: the signature of the manifest, then the hash
of the file against its line in the manifest, then the load. Every load checks the code of a dump before it runs
([safe-scripts.md](safe-scripts.md), "Dumps are checked"), so `script.DoStream(stream)` after the two steps is safe and is what to use. Only
when the load of your scripts is too slow, and only after both steps, `script.LoadVerifiedDump(stream)` loads the same bytes without that
check: 6.6 ms instead of 12.5 for 500 KB of bytecode on a desktop (.NET 10, x64; no phone was measured), where the hash of 836 KB
takes 0.8 ms. It trusts every byte. Bytes from a download are verified only after the check of the signature: a hash that came
with them, in a manifest whose signature was not checked, proves nothing. One wrong byte in such a file can end the process, not only
the script, or read what no script may. Never call it for a file of a player, a mod, or anything that the hash step did not cover.

```csharp
// Before this: the manifest's signature (the sample: ScriptUpdates). Then the file's hash from the signed manifest, then the load.
static DynValue LoadVerified(Script script, string path, string hashFromTheSignedManifest)
{
	byte[] bytes = System.IO.File.ReadAllBytes(path);

	using (var sha = System.Security.Cryptography.SHA256.Create())
	{
		if (BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant() != hashFromTheSignedManifest)
			throw new System.IO.InvalidDataException(path);
	}

	return script.LoadVerifiedDump(new System.IO.MemoryStream(bytes), null, path);
}
```

## Compile a script once on each device

A script that comes as text is compiled at every start. `ScriptCache` keeps the bytecode that comes out, so later starts load that. Off until you
give it a folder, before the first script is loaded:

```csharp
Script.DefaultOptions.ScriptCache = new ScriptCache(
	Path.Combine(Application.temporaryCachePath, "lua"), Application.buildGUID);
```

That is all: `DoString`, `LoadString`, `DoFile` and `require` then look there first. Elsewhere than in Unity, take a folder of your own and something that
changes with each build of your program; or give two functions, `new ScriptCache(read, write, version)`, for a place that is not a folder.

**Is it worth it?** From about 20 KB of scripts in all, and clearly from 100 KB. Below that, leave it out. The time to load all scripts, in ms, as IL2CPP code on a desktop
([how it was measured](research/2026-12-25-script-cache.md)); **no phone was measured**, and there everything takes longer:

| Scripts | Without | First start | Later starts |
|---|---:|---:|---:|
| 5 KB | 2.4 | 3.5 | 2.4 |
| 20 KB | 4.7 | 5.4 | 3.3 |
| 200 KB | 27 | 30 | 17 |
| 640 KB, one file | 83 | 87 | 40 |
| 640 KB, 32 files | 78 | 84 | 46 |

At the first start the cache also writes: 7 ms of another thread for 200 KB, three seconds after the load.

**When it does not help.** Each script is a file of its own in the cache, so what counts is the size of each script too:

- **Scripts below 4 KB get nothing from it,** however many there are. Put small ones together into one text if their load is what players wait for.
- **Many scripts of about 5 KB on slow storage can start later than without it.** One of them saves 0.2 ms. If opening its file takes longer than that, right after the
  phone was switched on for example, the cache costs time. Scripts of 10 KB and more save at least twice that. Measure on your slowest phone.
- **The first start, and the first one after an update,** takes about a tenth longer for the scripts that changed. The others still come from the cache.

**What it writes:** nothing at a start where no script changed. After an update, about as many bytes as the changed scripts have. Old versions stay until all
entries together have 16 MB; set `MaxBytes` lower if that is much for your game.

- **A changed script is another entry.** An entry is found by the SHA-256 of the text, of the version of the bytecode, of the Lua version and options, and of the version
  that you give. Give one that changes with each build: another MoonSharp can compile the same text to other code.
- **Anything wrong means compile the text,** without a word: no entry, a damaged or cut file, a full disk. `Hits` and `Misses` of the cache count what happened.
- **A crash leaves no half entry.** A file gets its name when it is whole, and has a checksum.
- **It does not grow without end:** above `MaxBytes`, 16 MB, the oldest entries go. It touches no other files in the folder.
- **Errors, tracebacks and line numbers stay the same,** also when you attach a debugger later. While one is attached, nothing comes from the cache.
- **Not cached:** texts below 4,096 characters, what a script gives to `load`, and files that can be reloaded while the game runs (`Options.HotReload`).
- **`temporaryCachePath`** is the place that phones do not back up. The system may empty it; then the scripts are compiled once more. `persistentDataPath` works too.
- **Web:** there are no threads to write later, so call `cache.Save()` yourself, and the browser may not keep the folder. Not tried.

**What it does to your safety.** The bytecode is checked like every other, so a changed file cannot leave the sandbox. But nobody signs it: whoever can write to that folder
can have another script run in place of yours, with all that yours may do. On the player's own device that is the player, who can change the app as well. If your scripts are signed, as in
the sample above, the signature does not cover the cache. So the cache keeps out of the way where bytecode is refused:
with `BinaryChunks.Refused`, which the sample and `Script.CreateSandboxed()` set, it does nothing. To use it for downloaded scripts, set `FromScriptLoader` there, and know that you give up that
protection against somebody who can write to the app's folders.

Never load a file of the cache with `LoadVerifiedDump`: a folder that others can write to proves nothing.

## Platforms

| | |
|---|---|
| Android | Nothing to do. |
| iOS | Nothing to do. The sample tells iOS not to put the downloads into the player's backup (`SetNoBackupFlag`): they can be loaded again. |
| Web | No updates in the sample: a page loads its build from your server at each visit, so publish the build. For scripts without a new build, load them as text at each start (`UnityWebRequest`) and give them to the script without the folder on disk, since a browser stores files later than you write them. |
| Windows, macOS, Linux | As on phones. |

## What the stores write

Read on 2026-12-24. They change these texts, and how they apply to your game is between you and them.

**Apple,** [Developer Program License Agreement](https://developer.apple.com/support/terms/apple-developer-program-license-agreement/), 3.3.1 B
(Schedule 1 last updated October 29, 2026):

> Interpreted code may be downloaded to an Application but only so long as such code: (a) does not change the primary purpose of the Application by
> providing features or functionality that are inconsistent with the intended and advertised purpose of the Application (b) does not bypass signing,
> sandbox, or other security features of the OS; and (c) for Applications distributed on the App Store, does not create a store or storefront for other
> Applications.

**Apple,** [App Review Guidelines](https://developer.apple.com/app-store/review/guidelines/), 2.5.2 (last updated October 16, 2026):

> Apps should be self-contained in their bundles, and may not read or write data outside the designated container area, nor may they download, install,
> or execute code which introduces or changes features or functionality of the app, including other apps.

The two texts are not the same. Apple answers questions about them, also before you submit.

**Google,** [Device and Network Abuse](https://support.google.com/googleplay/android-developer/answer/16559646):

> an app may not download executable code (such as dex, JAR, .so files) from a source other than Google Play. This restriction does not apply to code
> that runs in a virtual machine or an interpreter where either provides indirect access to Android APIs (such as JavaScript in a webview or browser).
> Apps or third-party code, like SDKs, with interpreted languages (JavaScript, Python, Lua, etc.) loaded at run time (for example, not packaged with the
> app) must not allow potential violations of Google Play policies.

## What was tested

`src/TestRunners/UnitySamplesCheck` runs the sample against a server on the same machine, on a stub of Unity: a changed file, a wrong hash, a wrong
signature, each line of the manifest, both keys, a cut and a stalled download, no network, scripts with mistakes, a disk that takes nothing, an old manifest and
an old app; also versions made by `publish.sh`, in Lua 5.5 and 5.2. The same checks without `publish.sh` ran as IL2CPP code of Unity 6.0 on Linux. **No phone and no Unity editor ran it yet,** and
`UnityWebRequest` itself was a stand-in: try it on your devices before you rely on it.
