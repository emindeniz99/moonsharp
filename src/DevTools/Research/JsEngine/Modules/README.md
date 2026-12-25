# Modules: parts of the language that only the games that want them contain

A module is a part of JavaScript that most games do not need, such as `Temporal`. It is an assembly of its own, and a game adds it with one line:

```cs
var engine = new Engine(new EngineOptions { Libraries = { JsTemporal.Library } });
```

| Module | Line | Symbol in Unity | |
|---|---|---|---|
| [Temporal](Temporal/README.md) | `JsTemporal.Library` | `JSENGINE_TEMPORAL` | dates and times: [how a game uses it](Temporal/guide.md) |
| [Intl](Intl/README.md) | `JsIntl.For("tr-TR", files)` | `JSENGINE_INTL` | numbers, prices, dates and plurals in each language |
| [Package](Package/README.md) | `JsPackage.Global(name, () => text)` | `JSENGINE_PACKAGE` | libraries in JavaScript, such as those of npm, as a part of the engine: in the game or downloaded, and [parts](Package/parts.md) that a game installs after it was opened |

**In Unity** a module is off. *Project Settings > JavaScript Engine* has a tick for each: it sets the module's scripting define symbol for all platforms, and Unity compiles the assembly only with it. The tick is all
that a game needs: `JsGame` gives the module to its engine. Without it a script that says `Temporal` gets an error, and the Console says which tick is missing. The line above is for an engine of one's own,
and code that has to compile without the tick stands in `#if JSENGINE_TEMPORAL`.

## What it costs

ARM64 code of IL2CPP (Unity 6000.0.85f1, `-Os`), bytes. `size.sh DATA OUT Temporal-Minimal ..` measures it; High is `Experimental` there. `Temporal` is of the core at 0ba9b52c, and `Package` of that at af2250a8.

**Without a module** a finished game is the same as before the modules came, against the core at dcbe9987a: at High 3,838,228 bytes of machine code and 7,407,912 of the stripped file, to the byte. The metadata has 24 bytes more, since it says of
some methods that they are internal and not private. At Minimal it has 14,760 bytes of code more, 10 KB of download: `JsScripts`, which was in the Unity package before and is in the engine now.

**With it**, against the same game without it:

| | machine code, High | download | machine code, Minimal | download |
|---|---:|---:|---:|---:|
| `Temporal`, all of it, with the big integers and five calendars | 160,284 | 116,054 | 148,176 | 105,317 |
| its reader of `zones.txt` ([Zones](Zones/README.md)) more; the file from 2000 on is 9 KB with deflate | 6,816 | 3,588 | in it | in it |
| `Intl` in C#, all of it but collation and segments, with English; each other language is a file of 6 to 13 KB | 222,456 | 166,443 | 228,020 | 192,109 |
| `Package`, without the text of a library, with the big integers | 59,196 | 33,624 | 95,624 | 59,196 |
| the installer in it, `JsParts` ([parts](Package/parts.md)), more | 87,368 | 57,856 | in it | in it |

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
   of `Components/JsEngine.Unity.asmdef`, which Unity skips while the tick is off. `Unity/check.sh` fails without the first and the last.
6. What the module calls in the engine has to be `internal`. Make a **method** internal that was private: it costs nothing. A **field** can cost: one `internal readonly Name` was a type record more, 88 bytes in
   every game. `NameOf("prototype", true)` gives the same name.
7. The state of a module is one object that its functions hold, as `TemporalLibrary` is, and never a static field. If a script can make it
   grow, it is an `IHeld` that counts itself: the memory limit finds it as the target of a function that uses nothing but `this`. It may add others: `JsTemporal` installs the big integers when the host did not.
8. Measure `none-Minimal` and `none-Experimental` before and after: machine code, file and metadata have to be the same to the byte.

The rest is as for any library function: [Writing a library function](../README.md#writing-a-library-function).
