# The border to C#

How a Unity game gives its classes to scripts of this engine. A source generator writes all code of the border: nothing here uses reflection to
call a member.

## What a game writes

```csharp
[assembly: JsExport(typeof(UnityEngine.Vector3))] // a type of somebody else

[JsExport] public delegate int Damage(Enemy target, int power);

[JsExport]
public partial class Enemy                        // partial is optional: it saves a look into a table when C# hands the object over
{
	public int Hp { get; set; }
	public Vector3 Position { get; set; }
	public event Action<int> Died;
	public static Enemy Spawn(string name) { .. }
	public int Hit(int damage) { .. }
	[JsName("shout")] public void Say(string text, bool loud = false) { .. }
	[JsHidden] public void Save() { .. }
}

var engine = new Engine(new EngineOptions { TimeLimitMs = 100, MemoryLimit = 64 << 20 }); // the public face: ../API.md
JsExports.AddTo(engine);                          // everything that this assembly exports
engine.Global.Set("boss", engine.Export(boss));
engine.Run(source);
var damage = engine.Run("damage").To<Damage>();   // once; then damage(boss, 3) like any delegate
engine.Tick();                                    // in Update: goes on after await
```

## What the script sees

```js
const e = Enemy.spawn('orc');            // a class with its statics; new Enemy(), instanceof and class X extends Enemy work
e.hp -= 5;                               // members begin with a small letter: Hp is hp, HPMax is hpMax
e.position = {x: 1, y: 2, z: 3};         // or new Vector3(1, 2, 3)
const off = e.onDied(d => { .. });       // Died is onDied; what it returns takes the function away again
const damage = (target, power) => target.hit(power * 2); // what C# asks for by its name
```

- One C# object is one object of the script, so `===` works. A script cannot add members to it.
- What no script caught is a `JsException` with `File`, `Line`, `Column` and `ScriptStack`. `script.Run(source, "boss.ts")`: the name is for errors, and `.ts` is TypeScript.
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
`e.move(by, out)` writes into `out` and returns it. Only structs whose fields are public numbers can be exported.

## What MoonSharp taught

- **Kept:** `AddTo` is called by the game and no module initializer does it; types of others are named at the assembly; the first Roslyn (3.8) that
  a supported Unity asks for; readers of arguments that are typed, so a number is never boxed; types that only generated code uses stay out of the completion list.
- **No table for the whole process.** `UserData`'s registry is static and stands in the way of two scripts with different types. Here each `Engine` has its own.
- **No second path.** MoonSharp falls back to reflection where it has no generated code, which is slower and fails on IL2CPP in its own ways. Here
  a member without generated code is a warning at build time (`JSX001`) and is not there.
- **Overloads at build time** instead of a search at run time with a cache.

## Measured

`Bench/Bench.cs` holds both engines in one program with the same class, as IL2CPP code (Unity 6000.0.85f1, x64). Best of six processes with 25 rounds of
20,000, in ns with the loop, 2026-12-25, core 18e66ff3, on a shared machine. The quotients of the six processes differ by up to 0.22. The last three columns are with the incremental collector, which
Unity has on by default. Bytes are the same in both.

| | MoonSharp | here | times | bytes, MoonSharp | bytes, here | MoonSharp, incremental | here | times |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| `call_method`, `u.add(i, 2)` | 98.3 | 35.7 | 0.36 | 0 | 0 | 130.6 | 46.2 | 0.35 |
| `read_property` | 32.6 | 27.9 | 0.86 | 0 | 0 | 38.1 | 39.3 | 1.03 |
| `write_property` | 29.3 | 32.3 | 1.10 | 0 | 0 | 52.2 | 42.1 | 0.81 |
| `call_string` | 87.8 | 33.8 | 0.38 | 0 | 0 | 125.0 | 55.7 | 0.45 |
| `call_struct`, a new object for the result | 246.7 | 146.0 | 0.59 | 96 | 128 | 328.7 | 215.3 | 0.66 |
| `call_struct_into`, against the row above | 226.2 | 68.8 | 0.30 | 96 | 0 | 330.1 | 98.3 | 0.30 |
| `read_struct_field` | 33.7 | 10.3 | 0.31 | 0 | 0 | 39.1 | 10.5 | 0.27 |
| `csharp_calls_numbers` | 191.0 | 46.3 | 0.24 | 0 | 0 | 237.3 | 54.6 | 0.23 |
| `csharp_calls_object` | 247.9 | 61.0 | 0.25 | 64 | 0 | 361.0 | 73.3 | 0.20 |
| the same, class not partial | 244.7 | 130.9 | 0.53 | 64 | 0 | 356.1 | 161.4 | 0.45 |
| `csharp_calls_string` | 164.5 | 40.2 | 0.24 | 0 | 0 | 233.1 | 65.7 | 0.28 |
| an empty loop | 4.0 | 5.3 | 1.32 | 0 | 0 | 4.2 | 5.8 | 1.38 |

- `call_struct_into` stands beside MoonSharp's `call_struct`: MoonSharp has no such form.
- A property needed the engine to remember where a getter was found (`IsRemembered`); before that a write took 1.72 times MoonSharp's.
- IL2CPP has a write barrier for each reference that goes into a struct, also on the stack. With one reference in `JsCall` in place of three, `read_property` fell
  from 46.7 to 30.9 with the incremental collector, on the core of f86a4d2f.
- Not measured: the size of the generated code, ARM64, a phone, the editor's Mono.

```sh
tools/upm/stage-local-package.sh   # in the root of the repository
DEFINES=UNITY_6000_0_OR_NEWER ARCH=x64 Bench/bench.sh UNITY_DATA_DIR OUT   # INCREMENTAL=3 and another OUT for the other collector
```

## Left out

`ref`, `out`, `params`, generic methods and types, indexers, lists and arrays, `Nullable`, `char`, `decimal`, `Task`, delegates as results, structs with other fields than
numbers, a check that generator and engine have the same version. Each is a warning for a member of the game and one line of information for a type of another assembly.

## Test

```sh
Tests/check.sh
```
