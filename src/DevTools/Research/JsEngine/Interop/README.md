# The border to C#

How a Unity game gives its classes to scripts of this engine. A source generator writes all code of the border: nothing here uses reflection to
call a member.

## A class for scripts, in ten lines

```csharp
using JsEngine;

[JsExport] public partial class Enemy { public int Hp { get; set; } public int Hit(int damage) { return Hp -= damage; } }
[JsExport] public delegate int Damage(Enemy target, int power);

var engine = new Engine();
JsExports.AddTo(engine);                                    // everything with [JsExport] in this assembly
engine.Global.Set("enemy", engine.Export(new Enemy()));     // a script: enemy.hit(5), enemy.hp
engine.Run("const damage = (target, power) => target.hit(power * 2)", "game.ts");
Damage damage = engine.Run("damage").To<Damage>();          // once; then damage(enemy, 3) like any delegate
Enemy back = engine.Run("enemy").To<Enemy>();
```

The package brings the generator; there is nothing to set up. In an assembly definition of your own, refer to `JsEngine`.

- `[assembly: JsExport(typeof(UnityEngine.Vector3))]` exports a type of somebody else.
- `[assembly: JsExport(typeof(Transform), Only = new[] { nameof(Transform.position) })]` takes only these members of it, `Name = ".."` gives it another name.
- `JsValue` as a parameter or a result is any value.
- `[JsHidden]` keeps a public member from scripts, `[JsName("shout")]` gives it another name.
- `partial` is optional: it saves a look into a table when C# hands the object over.

## What the script sees

```js
const e = Enemy.spawn('orc');            // a class with its statics; new Enemy(), instanceof and class X extends Enemy work
e.hp -= 5;                               // members begin with a small letter: Hp is hp, HPMax is hpMax
e.position = {x: 1, y: 2, z: 3};         // or new Vector3(1, 2, 3)
const off = e.onDied(d => { .. });       // Died is onDied; what it returns takes the function away again
```

- One C# object is one object of the script, so `===` works. A script cannot add members to it.
- What no script caught is a `JsException` with the place in the script; one of C# is its `InnerException`.
- Overloads: the one with the most parameters that the call has arguments for and whose kinds fit; a whole number goes to `int` before `double`,
  an object to the nearest class. The generator writes the choice.
- A wrong argument is a `TypeError` that names the member, the place, what it wants and what it got. Nothing is converted: `'1'` is no number, 1.5 no `int`.
- An exception of C# is an `Error` with its message and the place of the call in the script, and without the stack trace of C#. What a script throws through C# comes out as it was, and no `catch`
  stops the time limit on its way through C#.
- `long` and `ulong` are numbers up to 2^53; a larger result is a `RangeError`, not a wrong value.
- Only public members of exported types are there. An object of a class that is not exported shows its nearest exported base class; without one, `Export` and
  a result are an error. Methods of Unity that call others by name (`SendMessage`, `Invoke`) are left out, from MoonSharp's own list.

## A struct is a copy

The script has a `Vector3` as an object whose fields are the script's own numbers: `v.x` reads as fast as any field, and nothing is boxed. As in C#,
`e.position.x = 1` changes a copy. A struct as a result is a new object. Where that is too much garbage, one more argument takes the result:
`e.move(by, out)` writes into `out` and returns it, and beside each property with a struct there is a method for it: `e.getPosition(out)`. Only structs whose fields are public numbers can be exported.

## A list is a copy too

`T[]`, `List<T>` and the interfaces that both have (`IList<T>`, `IEnumerable<T>` ..) are arrays of the script, with elements of any kind that is exported, lists too. C# gets a
new list for an array of a script; one wrong element is a `TypeError` that names its place.

- What a method gives belongs to the script. What a property gives is frozen: `bag.items.push(x)` would change a copy, so it is a `TypeError` and not a change that gets
  lost. `bag.items = [...bag.items, x]` works if the property has a setter; else give the class a method for it.
- Each read of the property copies: before a loop put it into a variable.

`null` is `null` for `int?`, `Vector3?` and the others, for a list, a text and an object. `undefined` counts as an argument that is missing.

## What to know about the border

- The limits count what scripts do. What C# makes for them is not counted: the memory of a `new Enemy()` or of a list that a method builds, and the time in a method. When C# catches the error of a
  limit, the script ends all the same with its next step.
- An exported object takes no new properties: `enemy.tag = 1` is a TypeError in a module, and in a script without `'use strict'` nothing happens, as in every such object of JavaScript. A `WeakMap` with the
  object as its key, or a class that extends it, keeps what belongs to it, as long as C# or a script has the object.
- An enum takes each whole number that fits its type, as a cast does in C#: check it before it is a place in an array.
- One thread at a time: raise events and call functions of scripts on the thread of the scripts. A `Task` may end anywhere. In the editor and in development builds (`UNITY_EDITOR`, `DEVELOPMENT_BUILD`, or
  `JS_THREADS` outside of Unity) a second thread that meets the first gets an `InvalidOperationException` that names both, before it changes anything. A release build only looks, and has no lock: most
  calls that meet are refused there, but not all, and then the results are wrong.

## Before players' scripts are allowed

The engine is for scripts of the game's own team. Before a game runs scripts of players it needs an attack test from outside, and an answer to each of these. The last column is what a game can do today.

| What | Why | Today |
|---|---|---|
| Memory that C# takes | `new Texture2D(8192, 8192)` or `Instantiate` in a loop fills the phone under any `MemoryLimit`: it counts what the engine makes | do not export what makes something large. Export a method of your own that counts, and throws an exception when it is too much |
| Time in C# | the time limit is asked between two steps of a script, so a method of C# that takes a second takes it | the same: no method whose time a script chooses, such as one that takes a length or a count |
| `GameObject.find`, `UnityObject.destroy` | `JsGame` gives them to every script, which reaches each object of the scene with them, also the one that runs all scripts | an `Engine` of its own for players, without `UnityTypes.AddTo`. `JsExports.AddTo` gives the exports of one assembly: put what players may use into an assembly of its own |
| The thread check | a release build has no lock (above) | call the engine of the players on the main thread only, also from callbacks of the network and of ads |
| 200 calls through C# | a function that calls itself through `forEach`, `sort`, a getter or `eval` ends after 200 levels with a RangeError. It protects the stack of a phone, 272 KB of it on x64; a method of the game that needs much stack in each call comes on top | give scripts no method that calls back into scripts with large local data. For deep searches a list and a loop |
| Values | an enum takes every number of its type, and a text can be as long as the memory limit | check arguments in C# as for a message from the network |
| Messages of exceptions | a script reads the `message` of an exception of C# | no paths, keys or names of servers in them |

## ref, out and Task

```js
const [found, hit] = map.tryGet('gold');   // bool TryGet(string name, out int value)
const half = map.half(5);                  // void Half(int n, out float half): one value is not in an array
const level = await map.load('one');       // Task<string> Load(string name, CancellationToken token = default)
```

- What a method gives, and then each `ref` and `out` in order, is an array. An `out` is no argument, a `ref` is one.
- A `Task` is a promise, and so is all that `await` of C# takes: `ValueTask`, and Unity's `Awaitable` by its shape (not tried). It can end on any thread; the script hears of it in `engine.Tick()` and at no
  other time. A task that fails rejects with an `Error`, whose exception is the `InnerException` if nobody catches it.
- A parameter at the end with a type that scripts cannot have and a default is left out: scripts call `load('one')`.

## Events

`event Action<int> Died` is `e.onDied(f)`, and so is a field or property with a `UnityEvent`: `button.onClick(f)`. Both give the function that takes `f` away again.

A function is let go in three ways: the script calls what `onDied` gave; the object with the event goes; or the engine is disposed. After `Dispose` the event goes on without the script, without an
exception, and keeps nothing of it; the same is true for a delegate that C# has from a script, and for an exported object that lives on. An error in a listener goes to `EngineOptions.UnhandledError`, so the other listeners still get the event; without `UnhandledError` who raises the event gets it.

## Unity

The [package](../Unity/README.md) has a component, `JsBehaviour`, that runs the class in a file. When the class extends it, it is the component for the script. One object, `JsRunner`, calls them all once per
frame, and `engine.Tick` after them.

```ts
class Player extends JsBehaviour {
	private readonly t = this.transform;          // each `this.transform` looks into a table: keep it
	private readonly p = new Vector3();
	update(deltaTime: number) {                   // also start, fixedUpdate, lateUpdate, onEnable, onDisable, onDestroy
		const p = this.t.getPosition(this.p);     // this.t.position would make a new object
		p.x += Input.getAxis("Horizontal") * deltaTime;
		this.t.position = p;
	}
}
```

- Only what games call often is there, chosen by hand in `Unity/Components/UnityTypes.cs`. The rest comes with a line of the game:
  `[assembly: JsExport(typeof(Rigidbody), Only = new[] { nameof(Rigidbody.AddForce), nameof(Rigidbody.mass) })]`. `Only` keeps the code small; `Name` gives a type another name.
- `UnityEngine.Object` is `UnityObject`, since `Object` is JavaScript's. A script does not see that Unity destroyed an object: `Debug.isAlive(o)` says it, and using one is an `Error`.
- A script's error in `update` is in the Console in each frame, as one of C# is, and the other scripts go on.
- `engine.Attach(o, type)` is what is behind it: an object of a script's class for an object that C# has already. `value.To<T>("update")` gives a method with its `this`.
- C# that calls a `virtual` method of an exported class does not reach a script's `override`: ask for it with `To<T>("name")`.
- `JsBehaviour.Create(o, type)` adds the component with a class that is there already. `UnityTypes.AddTo(engine)` gives the types to an engine of your own.

1,000 objects with the class above, `fixedUpdate` with a `rotate`, and an event that all listen to: **0 bytes** for a frame, on .NET and as IL2CPP code, and 1.28 ms as IL2CPP code (x64, incremental collector, on a stand-in
for Unity, whose own part is not in it). `../Unity/Check/UnityTests.cs` counts the bytes.

## What makes garbage

Bytes for one, on .NET. `Tests/Program.cs` fails when they grow.

| Without garbage | |
|---|---|
| a method, a property, with numbers, texts of C#, truth values, objects | 0 |
| a struct as an argument, or set as a property: `t.position = p` | 0 |
| numbers out of a struct at once: `t.position.x`, `const { x, y } = t.position` | 0 |
| a struct as a result, into an object: `t.getPosition(p)`, `Vector3.add(a, b, p)` | 0 |
| C# calls a script with numbers and objects; a method through `To<T>("name")` | 0 |
| an event with a listener; the same function of a script again as a delegate | 0 |
| `JsValue` | 0 |

| With garbage | bytes |
|---|---:|
| a struct as a new object: `const p = t.position`, `Vector3.up`, a struct that C# gives to a script | 112 |
| a list of three numbers: a property, frozen; a result | 144; 216 |
| more than one result: `tryGet` | 128 |
| a text that a script put together and gives to C# | the text |
| a text from C# to a script and back | 32 |
| a new function as a delegate, such as `n => ..` in a loop | 412 |
| `onDied(f)` and taking it away again | 424 |
| a `Task` that has ended already | 304 |
| an exception of C# that a script catches | 696 |

## What MoonSharp taught

- **Kept:** `AddTo` is called by the game and no module initializer does it; types of others are named at the assembly; the first Roslyn (3.8) that
  a supported Unity asks for; readers of arguments that are typed, so a number is never boxed; types that only generated code uses stand in a namespace of their own, `JsEngine.Generated`.
- **No table for the whole process.** `UserData`'s registry is static and stands in the way of two scripts with different types. Here each `Engine` has its own.
- **No second path.** MoonSharp falls back to reflection where it has no generated code, which is slower and fails on IL2CPP in its own ways. Here
  a member without generated code is a warning at build time (`JSX001`) and is not there.
- **Overloads at build time** instead of a search at run time with a cache.

## Measured

`Bench/Bench.cs` holds both engines in one program with the same class, as IL2CPP code (Unity 6000.0.85f1, x64). Best of six processes with 25 rounds of
20,000, in ns with the loop, 2026-12-25, core 67423b68, on a shared machine. The quotients of the six processes differ by up to 0.10. The last three columns are with the incremental collector, which
Unity has on by default. Bytes are the same in both.

| | MoonSharp | here | times | bytes, MoonSharp | bytes, here | MoonSharp, incremental | here | times |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| `call_method`, `u.add(i, 2)` | 103.8 | 39.1 | 0.38 | 0 | 0 | 117.4 | 41.0 | 0.35 |
| `read_property` | 34.9 | 29.3 | 0.84 | 0 | 0 | 39.0 | 39.3 | 1.01 |
| `write_property` | 29.5 | 34.0 | 1.15 | 0 | 0 | 52.0 | 42.8 | 0.82 |
| `call_string` | 87.2 | 34.6 | 0.40 | 0 | 0 | 121.0 | 47.3 | 0.39 |
| `call_struct`, a new object for the result | 303.4 | 197.9 | 0.65 | 96 | 128 | 329.9 | 228.5 | 0.69 |
| `call_struct_into`, against the row above | 236.1 | 76.1 | 0.32 | 96 | 0 | 355.1 | 98.6 | 0.28 |
| `read_list`, a property with 10 numbers | 2000.8 | 162.8 | 0.08 | 1670 | 296 | 3102.2 | 378.0 | 0.12 |
| `pass_list`, 10 numbers to an `int[]` | 5712.4 | 156.2 | 0.03 | 1479 | 80 | 7421.3 | 257.4 | 0.03 |
| `read_struct_field` | 33.8 | 10.2 | 0.30 | 0 | 0 | 39.5 | 10.2 | 0.26 |
| `csharp_calls_numbers` | 193.5 | 81.1 | 0.42 | 0 | 0 | 236.9 | 84.3 | 0.36 |
| `csharp_calls_object` | 246.2 | 86.8 | 0.35 | 64 | 0 | 376.2 | 101.5 | 0.27 |
| the same, class not partial | 249.0 | 157.6 | 0.63 | 64 | 0 | 382.2 | 190.5 | 0.50 |
| `csharp_calls_string` | 164.1 | 72.0 | 0.44 | 0 | 0 | 238.6 | 102.4 | 0.43 |
| an empty loop | 4.0 | 5.3 | 1.32 | 0 | 0 | 4.2 | 5.6 | 1.33 |

- `call_struct_into` stands beside MoonSharp's `call_struct`: MoonSharp has no such form.
- A property needed the engine to remember where a getter was found (`IsRemembered`); before that a write took 1.72 times MoonSharp's.
- IL2CPP has a write barrier for each reference that goes into a struct, also on the stack. With one reference in `JsCall` in place of three, `read_property` fell
  from 46.7 to 30.9 with the incremental collector, on the core of f86a4d2f.
- A call from C# takes about 27 ns more than before it kept the rules of `Engine`: one thread at a time, and an engine that works on after an exception of the host's console.
- Not measured: the speed on ARM64, a phone, the editor's Mono. What the Unity package adds to a game is in [its README](../Unity/README.md).

```sh
tools/upm/stage-local-package.sh   # in the root of the repository
DEFINES=UNITY_6000_0_OR_NEWER ARCH=x64 Bench/bench.sh UNITY_DATA_DIR OUT   # INCREMENTAL=3 and another OUT for the other collector
```

## Size

ARM64 code of IL2CPP, `-Os`, stripping level High, bytes that a class adds when it is exported (`Size/classes.py`, `UnityLocal/size.sh`, 2026-12-25). The class has eight members: `int`, `float`, `string`,
a struct and another class as properties, and three methods.

| | machine code | download |
|---|---:|---:|
| here, the border and the first class | 18,712 | 15,387 |
| here, each class after it | 2,281 | 887 |
| MoonSharp, what registered types need and the first class | 21,716 | 10,821 |
| MoonSharp, each class after it | 3,390 | 1,018 |

A class after the first took 4,005 and 1,279 before three changes: `this` is checked once for all members and not in each, the names of the members are one text and not a call for
each, and a getter of one line stands in the `switch` and has no method of its own.

The class itself is not in the numbers: each is the difference of two programs that both have it. Each class after the first is a twentieth of twenty.

## Left out

`params`, generic methods and types, indexers, `Dictionary`, arrays with two dimensions, lists of functions, `char`, `decimal`, a `Task` as an argument or a property or from a function of a
script, delegates as results, delegate types with `ref`, structs with other fields than numbers, a check that generator and engine have the same version. Each is a warning for a member of the game and one line of information for a type of another assembly.

## Test

```sh
Tests/check.sh
Tests/il2cpp.sh UNITY_DATA_DIR OUT   # the same tests as IL2CPP code, set up as Bench/bench.sh
```
