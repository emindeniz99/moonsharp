# Modules: parts of the language that only the games that want them contain

A module is a part of JavaScript that most games do not need, such as `Temporal`. It is an assembly of its own, and a game adds it with one line:

```cs
var engine = new Engine(new EngineOptions { Libraries = { JsTemporal.Library } });
```

| Module | Line | Symbol in Unity | |
|---|---|---|---|
| [Temporal](Temporal/README.md) | `JsTemporal.Library` | `JSENGINE_TEMPORAL` | dates and times |
| [Atomics](Atomics/README.md) | `JsAtomics.Library` | `JSENGINE_ATOMICS` | `SharedArrayBuffer` and `Atomics`, for libraries that name them; an engine is one thread |
| [DeterministicMath](DeterministicMath/README.md) | `JsDeterministicMath.Library` | `JSENGINE_DETERMINISTICMATH` | `Math.sin`, `**` and the like with the same last digit on every device |

**In Unity** a module is off. *Project Settings > JavaScript Engine* has a tick for each: it sets the module's scripting define symbol for all platforms, and Unity compiles the assembly only with it. The line above
is still needed, and code that has to compile without the tick stands in `#if JSENGINE_TEMPORAL`.

## What it costs

ARM64 code of IL2CPP (Unity 6000.0.85f1, `-Os`), bytes. `size.sh DATA OUT Temporal-Minimal ..` measures it; High is `Experimental` there.

**Without a module** a finished game is the same as before the modules came, against the core at b63eeb93: 5,169,812 bytes of machine code, 9,737,736 of the stripped file and 1,692,300 of metadata at Minimal,
3,921,312, 7,578,656 and 1,157,340 at High. The download is 17 bytes larger (3,786,180 and 2,928,726 with zip), since the metadata says of some methods that they are internal and not private.

**With it:**

| | machine code, High | download | machine code, Minimal | download |
|---|---:|---:|---:|---:|
| `Temporal`, `PlainTime` alone, with the big integers | 50,988 | 36,359 | 26,364 | 19,773 |
| `Atomics` | 13,752 | 7,265 | 13,752 | 10,075 |
| `DeterministicMath` | 15,516 | 11,192 | 15,400 | 12,892 |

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
5. `Unity/Editor/JsModules.cs`: a line in `All`, with what the module adds in KB. `Unity/check.sh` fails without it.
6. What the module calls in the engine has to be `internal`. Make a **method** internal that was private: it costs nothing. A **field** can cost: one `internal readonly Name` was a type record more, 88 bytes in
   every game. `NameOf("prototype", true)` gives the same name.
7. The state of a module is one object that its functions hold, as `TemporalLibrary` is, and never a static field. It may add others: `JsTemporal` installs the big integers when the host did not.
8. Measure `none-Minimal` and `none-Experimental` before and after: machine code, file and metadata have to be the same to the byte.

The rest is as for any library function: [Writing a library function](../README.md#writing-a-library-function).
