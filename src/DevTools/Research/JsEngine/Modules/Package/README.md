# Packages: libraries in JavaScript as a part of the engine

C# cannot come later in an app of IL2CPP: what is not in the build is never there. A text can. So a part of the library that is written in JavaScript, such as `temporal-polyfill` of npm, can be in the game as an asset, or come over the
network when a player needs it. This [module](../README.md) makes such a text a part of the engine.

```cs
var options = new EngineOptions
{
	Libraries =
	{
		JsLibrary.BigIntegers, // temporal-polyfill uses them
		JsPackage.Global("Temporal", () => temporal.text), // a TextAsset. Packages come after the other libraries
	}
};
// Temporal.PlainDate.from("2024-01-31").add({ months: 1 })
```

| | |
|---|---|
| `JsPackage.Global(name, text)` | A global whose text runs when a script reads it the first time. `text` gives a script that makes the global, as npm packages have one for browsers, or a module that exports the name or has a default. Until then a game pays for the asset only |
| `JsPackage.Global("A B C", text)` | Several globals of one text, with spaces between the names: the first that a script reads makes them all. One that a script has given a value before stays as it is |
| `JsPackage.Module(name, text)` | `import { Temporal } from "temporal"`. The names of packages come before the `ModuleLoader` of the game |
| `JsPackage.Download(name, start)` | `await import("temporal")` calls `start`, once, and goes on when it has the text. After a failure the next `import` asks again. An `import .. from` cannot wait: it is an error until the text is there |

```cs
JsPackage.Download("temporal", download => StartCoroutine(Get(url, bytes =>
{
	if (bytes == null)
		download.Fail("no network"); // an Error in the script
	else
		download.Done(JsScripts.Read(bytes, IsSigned).Files["temporal.js"]);
})))
```

**To keep what was downloaded, with versions, checks and a way back, take [parts](parts.md):** `JsParts` is an installer over a list on your server. `Download` above is the hook below it, for a game that does all that itself.

**Hash and signature** are those of `JsScripts`: `new JsScripts("1", files).ToBytes(sign)` on your machine, `JsScripts.Read(bytes, IsSigned)` in the game, before the engine sees anything. There is no second mechanism
here.

## What a package gets

- **The originals.** A script that puts something else in place of `Array.prototype.map`, `Math.max` or `Map`, deletes it, or has a `let Math` of its own does not break a package, whether it does so before the package loads or after. The
  script still sees what it did.
- **What the engine itself asks is not covered**, because the standard says that it asks: `new Map(list)` calls `Map.prototype.set` and `new Set(list)` calls `add`, `text.replace(/a/, ..)` calls `exec`, `for (x of list)` and `[...list]` the
  iterator of the array, `promise.catch` calls `then`, `String(list)` calls `join`, and `JSON.stringify` the `toJSON` of a date. A script that breaks one of these breaks the packages that rely on it, as in a browser.
- **The time and the memory of the caller.** Loading counts too: with `TimeLimitMs = 5` the first touch of a large package can fail. Then the next touch tries again. Touch it once while the game loads: `engine.Run("Temporal")`.
- **Its own name in the stack:** `at from (Temporal:3389:30)`.

## How it is made

After the compiler, `Originals.PutInto` goes over the code of the package. A global becomes a constant. The name in `x.map` becomes a twin of it, and the slow path of a property read, which sees names, sends twins to `Originals.Read`. That one
looks in copies of the library's objects, made when the engine starts, and remembers the copy as the holder, so the main loop finds it there the next time by what it does for every method. The loop has no line more. The three hooks in the
engine are in `#if JSENGINE_PACKAGE`: a game without the tick has nothing of them.

## How the installer is made

- **A list, signed as a whole**, names each part by its hash (`JsPartList.cs`). So a part needs no signature of its own, two lists cannot be mixed, and a file on the server never changes. The list is an envelope of `JsScripts`, which has hash and signature.
- **What counts on the device is one small file, written in two places in turn** (`PartsState.cs`): the signed list, which parts of it are there, the same for the list before, and the names of all files that can be on the disk. One that is
  cut off while it is written leaves the other. A new list counts with that one write, after all its parts are there and were read back.
- **Files that nobody needs are deleted only at a start,** when no engine can still read them. The state names a file before it is written, so none is forgotten.
- **An engine keeps the versions that it began with** (`PartsOfEngine.cs`). A part that needs another version of one that runs here is an error that says so, and never a mix.
- **Compiled scripts are not kept yet.** When the engine has a cache of them, its place is `PartsOfEngine.Load`, and the key is `JsPart.File`, which is the hash of the text, with the version of the bytecode.

`Tests/Parts.cs` cuts, changes and lengthens each file at every byte on its way, breaks the disk at every byte that is written, with and without an exception, and does anything at any time against a model: after each step what is
installed is whole and of one list, the next try succeeds, and no file is left over.

## Which one: C# or JavaScript?

Temporal both ways: our [C# module](../Temporal/README.md) and `temporal-polyfill` 1.0.9 (MIT) as a package. Times are those of an IL2CPP program (Unity 6000.0.85f1, x64, `-O3`); a phone takes longer, not measured.

| | C# module | package |
|---|---:|---:|
| in the app | 105 to 116 KB more to download | 34 KB, or 59 at Minimal, where the installer is in it, and the text: 57 KB, 20 with gzip |
| can come later, or be repaired without the store | no | yes |
| first use | 0.03 ms, 1.1 in a program that has run nothing yet | 8 ms, 18 in a program that has run nothing yet |
| test262, 9,242 runs | 9,242 | 9,180 |
| time zones | `zones.txt`, 9 KB from 2000 on, or those of the system on a server: [what works where](../Zones/README.md) | what `Intl.DateTimeFormat` knows; without one a stand-in with UTC, `Tests/before-temporal.js` |
| `Temporal.PlainDate.from('2024-02-29')` | 0.21 µs | 7.3 µs |
| `date.add({ days: 40 })` | 0.63 µs | 8.3 µs |
| `date.until(other).days` | 0.38 µs | 9.0 µs |
| `date.toString()` | 0.14 µs | 1.8 µs |
| `dt.until(dt2, { largestUnit: 'year', smallestUnit: 'day' })` | 1.14 µs | 26 µs |
| `zoned.add({ hours: 25 })` | 0.88 µs | 6.9 µs |
| `Temporal.PlainDate.compare(date, other)` | 0.07 µs | 1.5 µs |

Of the 62 runs that the package does not pass 16 ask for `Date.prototype.toTemporalInstant`, which is there only after the first touch of `Temporal`, and some 20 write long numbers with an option of `Intl`.

**FormatJS**, `Intl.NumberFormat` 11.0.0 with what it needs (`getCanonicalLocales`, `Locale`, `PluralRules`) and English and Turkish, MIT: 691 KB of text, 229 with gzip. The first use takes 80 ms, `format` 20 µs, `new Intl.NumberFormat`
33 µs. Our own [Intl](../Intl/Script/README.md) as a
package, with all its classes and the same languages, is 51 KB with gzip and takes 4 µs, and the C# module 0.5.

**Take the C# module** when scripts use it each day, in many calls, or in a frame. **Take a package** when few players need it, when it has to come or change without a new build, or when nobody has written it in C#.

A game that ships a library has to show its licence: both here want their notice kept.

## Tests

```sh
Tests/npm.sh OUT                                # downloads the libraries by version and hash and makes one text of each: OUT/temporal.js, OUT/intl.js. None is in this repository
Tests/check.sh OUT                              # the side of the host, parts, and both libraries before and after a script has replaced the functions of the library: 15 seconds
../Temporal/Tests/faults.py Package             # 30 planted faults, all noticed: two and a half minutes
TEXT=OUT/temporal.js ../Temporal/Tests/test262.sh RUNNER
dotnet Tests/bin/Release/net10.0/package-tests.dll bench OUT/temporal.js    # the times above
```
