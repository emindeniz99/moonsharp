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

## Left out

`ref`, `out`, `params`, generic methods and types, indexers, lists and arrays, `Nullable`, `char`, `decimal`, `Task`, delegates as results, structs with other fields than
numbers, a check that generator and engine have the same version. Each is a warning for a member of the game and one line of information for a type of another assembly.

## Test

```sh
Tests/check.sh
```
