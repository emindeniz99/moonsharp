# Who keeps this alive?

A game that gets slower and larger from round to round holds on to something: enemies that are long gone, through a listener, a closure, a `Map`, or an event of C#. [Profiler.md](Profiler.md) says where the
time goes; this page is about what stays. The calls are in [API.md](API.md#who-keeps-this-alive).

## How to find a leak

1. `engine.RecordHeap()` right after the engine is made and before the first script, in the editor or a development build.
2. Play until the game is in a state that comes again, such as the menu after a round, and call `CountHeap()`.
3. Play ten rounds, back to the same state, and write `CountHeap().Since(before)` to the log. What grew by 10 or by a multiple of it is the leak:

```text
+2,592 bytes
     bytes    count  kind
    +1,360      +10  function (anonymous) made at round (enemy.js:3)
    +1,040      +10  Enemy made at round (enemy.js:3)
      +192        0  Array made at enemy.js:2
```

   A line with the count 0 has as many objects as before, and they grew.

4. `WhoKeepsAll("Enemy made at round (enemy.js:3)")` says who holds them. Ways that differ only in an index or a key are one line:

```text
11 x Enemy
     11  listeners[*] -> function (anonymous) (enemy.js:3) -> enemy
         such as listeners[0] -> function (anonymous) (enemy.js:3) -> enemy = Enemy, made at round (enemy.js:3)
```

## How to read a way

| Text | Meaning |
|---|---|
| `globalThis.game`, `game` | A property of the global object; a `let`, `const` or `class` at the top of a script |
| `hud.ts: listeners` | A variable at the top of a module |
| `node_modules/p/p.js: list`, `node_modules/p/p.js.exports.list` | What a package of CommonJS exports, by a name that a module imports or as the object |
| `.enemies[3]`, `.get("boss")`, `.values()`, `.keys()` | A property and an element, a value of a `Map`, a member of a `Set`, a key of a `Map` |
| `-> function onHit (hud.ts:20) -> enemy` | The function that stands there, and a variable outside it that it uses |
| `-> its value in a WeakMap` | The key holds the value, not the map |
| `a timer`, `what waits for Engine.Tick` | `setInterval` and `setTimeout`; a promise that has its result |
| `-> a variable of the waiting function fight (boss.ts:8)` | An `async` function at an `await`, or a generator |
| `C# (a listener of an event)`, `C# (a delegate)` | No script reaches it: C# holds this function. Usually nobody called what `onDied(..)` returned |
| `C# (the object itself)` | An object of C# that lives has a script's class, by `Attach` |
| `C#` | A `JsValue`, a `JsPromise` or a `CompiledScript` in a field of C# |

`WhoKeeps(o)` for an object of C# says which script holds it. Null: none does, and the leak is in C#. Kinds with ` (C#)` behind them are such objects.

## What the numbers are

- **Bytes** are those of the memory limit (`MemoryMeter.cs`, the only place with sizes): about what .NET and IL2CPP give an object of the engine. An object of C# counts with what the scripts have of it, not with its own size.
- They are an object's own: an array of 1,000 enemies is 16 KB, and the enemies are another line. The entries of a `Map` belong to the `Map`. What an object keeps alive altogether, Chrome's tool shows (below).
- Kinds in brackets are no objects of a script: `(shape)` is what objects with the same names share, `(variable of a closure)` one that several functions use and somebody assigns to, `(engine)` tables of the engine.
- A new engine has about 200 KB of its own library. A difference does not show it.

## What it does not see

- **Without `RecordHeap`** there are no places, a variable of a closure is `a variable`, and what only a `JsValue` holds is missing. Functions that were compiled before the call stay without places too.
- **After a bundler** a place and a function have the names that a person wrote, with the module [SourceMaps](Modules/SourceMaps/README.md), as in an error. The name of a class stays the one that the bundler gave it.
- **A place** is the instruction in a script that made the object, or that called the function of the library or of C# that gave it: `JSON.parse(..)` has the place of its call, but the objects inside the result have none.
- **An object of C#** can hold a delegate that holds a script's function that holds the object of C#: a ring over the border. The engine cannot look into C#, so the way starts at the delegate.
- **`WhoKeeps` gives one way**, the shortest. When that is cut, there can be another. `.heapsnapshot` has all.
- **The collector of Unity** (Boehm) takes a number that looks like an address for one, so an object can stay for no reason. One object more is no leak, ten after ten rounds are.
- **Inside a call** of a script, its variables hold what is in them (`a function that runs`), and a `WeakRef` what it gave. Ask from `Update`, between the calls.

## Chrome's developer tools

```csharp
using (var file = System.IO.File.CreateText("game.heapsnapshot"))
	engine.WriteHeapSnapshot(file);
```

*Memory > Load profile* opens it. New there are the *Retained size*, which is what would go together with an object, and all ways to it under *Retainers*. The bytes are those of [the section above](#what-the-numbers-are).
Two files of the same engine can be compared by their counts (*Comparison*, `# Delta`), but the numbers of the objects (`@2493`) are new in each file, so *New* and *Deleted* there
mean nothing. The places are not in the file.

Is it worth its code? The format is a table of nodes, a table of edges and a list of texts, with a description of its own fields at the begin, and 110 lines write it. It is not a standard: Chrome's newest version writes fields
that the one of 2021 did not have, but it reads files without them. In return there are a table that can be opened, all retainers and the retained sizes, which would be more code here than the file is. So yes. It was loaded
into the developer tools of Chromium 159.

## Design

1. **One walk.** The memory limit walks over everything that the engine holds anyway, and knows the size of each thing. `MemoryMeter` now can tell somebody else what an object holds, in place of following it itself: the
   abstract class `HeapWalk`, one field and one `if`. `Heap.cs` is the only one that asks.
2. **In rings.** The walk goes from the globals outwards, so the first way to an object is a shortest one. Prototypes, shapes and the constants of functions come last, since nobody means them.
3. **An edge has no name.** A node knows only which one it was found from. The name of the step is looked for when somebody reads the way, so the walk over a million objects stays short.
4. **Weak is not held.** The walk never sees the target of a `WeakRef`, the key of a `WeakMap` or what a `FinalizationRegistry` waits for. What `deref()` gave stays until C# calls the next time; the count lets go of it first.
5. **C#.** The engine has a weak list of the delegates and the attached objects that it gave to C#, for `Dispose`. What is on it, lives after a collection and is not reached by a script, C# holds. With `RecordHeap` that goes for every
   object with a place. Of those that hold each other the way starts at the outermost.
6. **Places.** `RecordHeap` moves each instruction that makes an object behind the end of its function, into an island of three: the instruction, `Op.Made`, a jump back. The debugger does it so with breakpoints. All other
   instructions keep their numbers, and the loop has no new case and no new question. A weak table has the place of each object.
7. **Nothing for others.** Objects are not larger. Without `RecordHeap` no function has an `Op.Made`. The rest costs one `if` where a function is compiled and one where the memory limit walks.
8. **Out of finished games.** `Heap.cs` and `JsHeap.cs` are compiled in the editor and in development builds, and with the tick *Heap* in *Project Settings > JavaScript Engine* (`JSENGINE_HEAP`).

## What it costs

2026-12-25, .NET 10 on x64 unless it says something else.

| | without | with |
|---|---|---|
| Machine code of a finished game (IL2CPP, ARM64, `-Os`, stripping High) | 8,819,760 bytes | 8,820,032 |
| Its download | 5,396,633 bytes | 5,398,733 |
| The loop of the engine as il2cpp writes it (`Runtime_Run`) | | the same text |
| `JsEngine.dll` in the editor | 1,035,776 bytes | 1,060,352 |
| 3.3 million `new Enemy` with an object in each, with `RecordHeap` | 0.78 s | 3.4 s |
| `CountHeap` of 1.5 million objects, 140 MB | | about 1.5 s |
| Their `.heapsnapshot` | | 54 MB, about 3 s |

"Without" in the first rows is the engine before this part. What a finished game has of it is in eight methods: the questions of points 1 and 7, and `Op.Made` among the rare instructions.

## Tests

`Tests/Api/Heaps.cs` and `Interop/Tests/Heaps.cs` plant a leak of each kind and compare the whole way. `JS_HEAP=1 Tests/check.sh dotnet out/app.dll` runs all tests of the engine with `Op.Made` in every function.
`Tests/faults/check.py heap-` breaks the walk and the recording in 23 places.
