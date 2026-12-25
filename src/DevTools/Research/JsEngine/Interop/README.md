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

var script = new JsScript { TimeLimitMs = 100, MemoryLimit = 64 << 20 };
JsExports.AddTo(script);                          // everything that this assembly exports
script.Set("boss", boss);
script.Run(source);
var damage = script.Function<Damage>("damage");   // once; then damage(boss, 3) like any delegate
```

## What the script sees

```js
const e = Enemy.spawn('orc');            // a class with its statics; new Enemy(), instanceof and class X extends Enemy work
e.hp -= 5;                               // members begin with a small letter: Hp is hp, HPMax is hpMax
e.position = {x: 1, y: 2, z: 3};         // or new Vector3(1, 2, 3)
const off = e.onDied(d => { .. });       // Died is onDied; what it returns takes the function away again
globalThis.damage = (target, power) => target.hit(power * 2);
```

- One C# object is one object of the script, so `===` works. A script cannot add members to it.
- Overloads: the one with the most parameters that the call has arguments for and whose kinds fit; a whole number goes to `int` before `double`,
  an object to the nearest class. The generator writes the choice.
- A wrong argument is a `TypeError` that names the member, the place, what it wants and what it got. Nothing is converted: `'1'` is no number, 1.5 no `int`.
- An exception of C# is an `Error` with its message and without its stack trace. What a script throws through C# comes out as it was, and no `catch`
  stops the time limit on its way through C#.
- `long` and `ulong` are numbers up to 2^53; a larger result is a `RangeError`, not a wrong value.
- Only public members of exported types are there. An object of a class that is not exported shows its nearest exported base class; without one, `Set` and
  a result are an error. Methods of Unity that call others by name (`SendMessage`, `Invoke`) are left out, from MoonSharp's own list.

## A struct is a copy

The script has a `Vector3` as an object whose fields are the script's own numbers: `v.x` reads as fast as any field, and nothing is boxed. As in C#,
`e.position.x = 1` changes a copy. A struct as a result is a new object. Where that is too much garbage, one more argument takes the result:
`e.move(by, out)` writes into `out` and returns it. Only structs whose fields are public numbers can be exported.

## What MoonSharp taught

- **Kept:** `AddTo` is called by the game and no module initializer does it; types of others are named at the assembly; the first Roslyn (3.8) that
  a supported Unity asks for; readers of arguments that are typed, so a number is never boxed; types that only generated code uses stay out of the completion list.
- **No table for the whole process.** `UserData`'s registry is static and stands in the way of two scripts with different types. Here each `JsScript` has its own.
- **No second path.** MoonSharp falls back to reflection where it has no generated code, which is slower and fails on IL2CPP in its own ways. Here
  a member without generated code is a warning at build time (`JSX001`) and is not there.
- **Overloads at build time** instead of a search at run time with a cache.

## Measured

`Bench/Bench.cs` holds both engines in one program with the same class, as IL2CPP code (Unity 6000.0.85f1, x64). Best of six processes with 25 rounds of
20,000, in ns with the loop, 2026-12-25, on a shared machine. The quotients of the six processes differ by up to 0.21. The last three columns are with the incremental collector, which
Unity has on by default. Bytes are the same in both.

| | MoonSharp | here | times | bytes, MoonSharp | bytes, here | MoonSharp, incremental | here | times |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| `call_method`, `u.add(i, 2)` | 100.7 | 36.2 | 0.36 | 0 | 0 | 113.4 | 43.4 | 0.38 |
| `read_property` | 33.7 | 27.9 | 0.83 | 0 | 0 | 36.8 | 31.0 | 0.84 |
| `write_property` | 29.7 | 31.6 | 1.06 | 0 | 0 | 50.6 | 34.5 | 0.68 |
| `call_string` | 94.8 | 30.6 | 0.32 | 0 | 0 | 122.0 | 54.0 | 0.44 |
| `call_struct`, a new object for the result | 266.9 | 158.5 | 0.59 | 96 | 128 | 373.3 | 250.2 | 0.67 |
| `call_struct_into`, against the row above | 227.4 | 64.5 | 0.28 | 96 | 0 | 378.7 | 96.3 | 0.25 |
| `read_struct_field` | 35.0 | 10.2 | 0.29 | 0 | 0 | 39.0 | 10.2 | 0.26 |
| `csharp_calls_numbers` | 156.4 | 45.0 | 0.29 | 0 | 0 | 207.3 | 56.5 | 0.27 |
| `csharp_calls_object` | 224.8 | 55.8 | 0.25 | 64 | 0 | 349.6 | 69.5 | 0.20 |
| the same, class not partial | 224.0 | 134.0 | 0.60 | 64 | 0 | 356.8 | 165.3 | 0.46 |
| `csharp_calls_string` | 130.9 | 41.8 | 0.32 | 0 | 0 | 212.4 | 70.8 | 0.33 |
| an empty loop | 4.4 | 5.6 | 1.27 | 0 | 0 | 3.9 | 5.7 | 1.46 |

- `call_struct_into` stands beside MoonSharp's `call_struct`: MoonSharp has no such form.
- A property needed the engine to remember where a getter was found (`IsRemembered`); before that a write took 1.72 times MoonSharp's.
- IL2CPP has a write barrier for each reference that goes into a struct, also on the stack. With one reference in `JsCall` in place of three, `read_property` fell
  from 46.7 to 30.9 with the incremental collector.
- Not measured: the size of the generated code, ARM64, a phone, the editor's Mono.

```sh
tools/upm/stage-local-package.sh   # in the root of the repository
DEFINES=UNITY_6000_0_OR_NEWER ARCH=x64 Bench/bench.sh UNITY_DATA_DIR OUT   # INCREMENTAL=3 and another OUT for the other collector
```

## Open

- A `function` at the top of a program is not global, so C# finds only what a script assigns to `globalThis`.
- `Object.defineProperty(o, 'p', {set: undefined})` leaves the setter: a gap of the engine, not of the border.

- `Runtime.Call` does not raise `m_Used` for a library function, so `CallFunction` leaves the last object that a getter saw in a register. `Close` clears 16
  registers more; the exact place is `Call`: `m_Used = Math.Max(m_Used, at + 1 + count)`.

## Left out

`ref`, `out`, `params`, generic methods and types, indexers, lists and arrays, `Nullable`, `char`, `decimal`, `Task`, delegates as results, structs with other fields than
numbers, a check that generator and engine have the same version. Each is a warning for a member of the game and one line of information for a type of another assembly.

## Test

```sh
Tests/check.sh
```
