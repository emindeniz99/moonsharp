# Modules: parts of the language that only the games that want them contain

A module is a part of JavaScript that most games do not need, such as `Temporal`. It is an assembly of its own, and a game adds it with one line:

```cs
var engine = new Engine(new EngineOptions { Libraries = { JsTemporal.Library } });
```

| Module | Line | Symbol in Unity | |
|---|---|---|---|
| [Temporal](Temporal/README.md) | `JsTemporal.Library` | `JSENGINE_TEMPORAL` | dates and times: [how a game uses it](Temporal/guide.md) |
| [Intl](Intl/README.md) | `JsIntl.For("tr-TR", files)` | `JSENGINE_INTL` | numbers, prices, dates and plurals in each language |
| [SourceMaps](SourceMaps/README.md) | `JsSourceMaps.Library` | `JSENGINE_SOURCEMAPS` | errors, profiles, the debugger and the count of objects name the files before the bundler |
| [Atomics](Atomics/README.md) | `JsAtomics.Library` | `JSENGINE_ATOMICS` | `SharedArrayBuffer` and `Atomics`, for libraries that name them; an engine is one thread |
| [DeterministicMath](DeterministicMath/README.md) | `JsDeterministicMath.Library` | `JSENGINE_DETERMINISTICMATH` | `Math.sin`, `**` and the like with the same last digit on every device |
| [Package](Package/README.md) | `JsPackage.Global(name, () => text)` | `JSENGINE_PACKAGE` | a library that is one file, in the game or downloaded, as a part of the engine: it loads when a script needs it, and no script breaks it. Also [parts](Package/parts.md) that a game installs after it was opened. The tick is *Bundled libraries* |
| [Web](Web/README.md) | `JsWeb.Url(() => text)` and nine more | `JSENGINE_WEB` with `JSENGINE_PACKAGE` | `URL`, `fetch`, `WebSocket`, `TextEncoder` and more that packages of npm ask for, themselves in JavaScript |
| [Jsx](Jsx/README.md) | `JsJsx.Library` | `JSENGINE_JSX` | elements such as `<Button />` in `.jsx` and `.tsx` files |
| [Packages](Packages/README.md) | `new JsPackages(exists, read).Library` | `JSENGINE_PACKAGES` | packages of npm as `npm install` leaves them in `node_modules`, with `require` |

**In Unity** a module is off. *Project Settings > JavaScript Engine* has a tick for each: it sets the module's scripting define symbol for all platforms, and Unity compiles the assembly only with it. The tick is all
that a game needs: `JsGame` gives the module to its engine. Only Package (*Bundled libraries*) and Web want a line in C# for each library, since they need its text: `JsGame.Options.Libraries.Add(..)` before the first script starts, as the sample
*Web* does it. Without the tick a script that says `Temporal` gets an error, and the Console says which tick is missing. The line above is for an engine of one's own, and code that has to compile without the tick stands in
`#if JSENGINE_TEMPORAL`.

## What it costs

ARM64 code of IL2CPP (Unity 6000.0.85f1, `-Os`), bytes. `size.sh DATA OUT Temporal-Minimal ..` measures it; High is `Experimental` there. `Temporal` is of the core at 0ba9b52c, `Package` of that at af2250a8, and `Intl` of that at ac3de26b9.

**Without a module** a finished game is the same as before the modules came, against the core at ac3de26b9: at High 3,888,752 bytes of machine code and 7,490,936 of the stripped file, to the byte. The metadata has 24 bytes more, since it says of
some methods that they are internal and not private. At Minimal it has 14,744 bytes of code more, 9 KB of download: `JsScripts`, which was in the Unity package before and is in the engine now.

What a game without a tick pays for the places in the core that the web, the waits and the console in Unity, and the count of objects have, in a game without `UnityEngine`:

| | machine code, High | download | machine code, Minimal | download |
|---|---:|---:|---:|---:|
| the core at a459da5a | 3,889,500 | 2,913,900 | 5,069,832 | 3,720,597 |
| with `Package`, `Web`, `Atomics`, `DeterministicMath` | +1,072 | +314 | +1,460 | +1,715 |
| and the waits and the console | +1,668 | +2,172 | +2,160 | +2,723 |
| and the count of objects | +476 | +566 | +568 | +788 |
| all of it, against the core at b2b17b3c with JSX, packages, compiled files and Intl | +2,048 | +2,343 | +2,688 | +4,032 |

**With it**, against the same game without it:

| | machine code, High | download | machine code, Minimal | download |
|---|---:|---:|---:|---:|
| `Temporal`, all of it, with the big integers and five calendars | 160,284 | 116,054 | 148,176 | 105,317 |
| its reader of `zones.txt` ([Zones](Zones/README.md)) more; the file from 2000 on is 9 KB with deflate | 6,816 | 3,588 | in it | in it |
| `Intl` in C# with English; each other language is a file of 6 to 13 KB | 262,968 | 194,823 | 268,320 | 217,951 |
| `SourceMaps` | 29,476 | 18,020 | 21,440 | 14,380 |
| `Atomics` | 13,752 | 7,265 | 13,752 | 10,075 |
| `DeterministicMath` | 15,700 | 14,119 | 15,636 | 14,042 |
| `Package`, without the text of a library, with the big integers | 59,196 | 33,624 | 95,624 | 59,196 |
| the installer in it, `JsParts` ([parts](Package/parts.md)), more | 87,368 | 57,856 | in it | in it |
| `Web`, all ten parts, on top of `Package`; their texts are 30.7 KB with gzip | 24,136 | 17,340 | 21,464 | 18,069 |
| `Jsx` (measured with Unity 2022.3.62f3) | 20,008 | 14,389 | 20,728 | 19,229 |
| `Packages` (the same) | 41,512 | 27,181 | 39,868 | 27,226 |

At High the big integers are in the number (20 KB of code, 16 KB of download): without the module that game has none. At Minimal the engine's assembly has them in any case.

**Why not a flag in the engine's own assembly:** at the stripping level High nobody pays for what no code names, and the typed arrays and big integers rely on that. Minimal, Unity's default, keeps every method
of a package's assembly. Only code that is not compiled costs nothing there.

## How to write one

The module `NAME`, whose folder, assembly and symbol follow from it: `size.sh`, `Unity/stage.sh`, `Unity/unity-csc.sh` and `Unity/check.sh` find each folder here by themselves.

1. `Modules/NAME/*.cs`, C# 9, all in the namespace `JsEngine`. Tests and other programs go into folders below, which are not in the package.
2. `JsEngine.NAME.asmdef` with the `defineConstraints` `JSENGINE_NAME`, and `JsEngine.NAME.csproj` for .NET and the tests. Copy those of `Temporal`.
3. `public static class JsNAME { public static JsLibrary Library { get { return new JsLibrary(Install); } } }`, where `Install` gets the `Runtime`. It is a property that makes a new object each time: a static
   field would keep the module in every program.
4. `Engine/Friends.cs`: `InternalsVisibleTo("JsEngine.NAME")` in `#if JSENGINE_NAME`, and in `Engine.csproj` without a condition.
5. In `Unity/`: a line in `All` of `Editor/JsModules.cs`, with the names that scripts know it by; `PARTS=NAME Unity/Size/ticks.sh` measures what it adds in KB; a line in `Options` of `Components/JsGame.cs`; and its assembly in the references
   of `Components/JsEngine.Unity.asmdef`, which Unity skips while the tick is off. `Unity/check.sh` fails without the first and the last. `Needs` in the first line names other symbols: of a module, which the tick then ticks too (Web needs Package, and
   has both in its `defineConstraints`), and of a part that the game could leave out, such as `JSENGINE_NO_TYPED_ARRAYS`. The files of that part ask for the module too: `#if !JSENGINE_NO_TYPED_ARRAYS || JSENGINE_WEB`.
   Types for TypeScript in `Modules/NAME/name.d.ts` come into the project with the tick.
6. What the module calls in the engine has to be `internal`. Make a **method** internal that was private: it costs nothing. A **field** can cost: one `internal readonly Name` was a type record more, 88 bytes in
   every game. `NameOf("prototype", true)` gives the same name.
7. The state of a module is one object that its functions hold, as `TemporalLibrary` is, and never a static field. If a script can make it
   grow, it is an `IHeld` that counts itself: the memory limit finds it as the target of a function that uses nothing but `this`. It may add others: `JsTemporal` installs the big integers when the host did not.
8. Measure `none-Minimal` and `none-Experimental` before and after: machine code, file and metadata have to be the same to the byte.
9. A module that has to join the parser or the loading of modules cannot do without places in the core. They are in files of their own, `Engine/Jsx.cs`, `Engine/ModuleBody.cs`, `Parsing/JsxReader.cs` and
   `Parsing/Parser.Whole.cs`: with `#if JSENGINE_NAME || !UNITY_5_3_OR_NEWER` around the code, and `#else` the few members that the core calls, empty. So the core has no `#if` for it.
   JSX and packages together: a game without them has 1,728 bytes of machine code and 2,967 of download more at Minimal than the core at af2250a8, and 1,844 and 2,206 at High. About 500 of the code are a repair
   that every game gets: a module that an exception of the host stopped can run again.

The rest is as for any library function: [Writing a library function](../README.md#writing-a-library-function).
