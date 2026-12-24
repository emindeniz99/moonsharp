# Scripts in TypeScript

[TypeScriptToLua](https://typescripttolua.github.io/) turns TypeScript into Lua on your machine, before the game is built. MoonSharp
runs that Lua as any other, on every platform, with no change to the interpreter. `moonsharp-luacats --typescript` writes the
declarations of your C# types, so that the editor completes them and the compiler checks each call.

**For you if** the people who write your game rules know TypeScript and want its types.
**Not for you if** you want to run existing JavaScript or npm packages: the values are Lua's, so `0` and `""` are true, and there is no
event loop. Nor for code that runs in every frame at its limit: it takes **about twice the time of hand-written Lua**
([measured](research/2026-12-24-typescript-to-lua.md#4-cost)).

**Two traps that no compiler warns about:**

1. **Functions made in a `for (let i = 0; ...)` loop share one `i`.** In JavaScript each has its own. Copy it first, or use `for...of`:

   ```ts
   for (let i = 0; i < 3; i++) {
       const mine = i;                      // without this line each button prints 3
       buttons[i].Clicked.add(() => print(mine));
   }
   ```

2. **An array of type `any` is read one off.** The compiler moves an index by one only where it knows that it is an array, so
   `list[1]` of an `any` is the first element. It is what a C# member of type `object` or `DynValue` gives, and `json.parse`:

   ```ts
   const list = json.parse("[10, 20]") as number[];   // say what it is; then list[1] is 20
   ```

[The rest of the differences](research/2026-12-24-typescript-to-lua.md#1-the-language): most give a warning or a compiler error.

## Start

You need [Node](https://nodejs.org). Beside `Assets`, make a folder for the TypeScript, here `Scripts`:

```bash
npm install typescript-to-lua@1.37.6 typescript@6.0.2 @typescript-to-lua/language-extensions@1.19.0 lua-types@2.15.0
```

It has three files. They are in
[src/Tools/MoonSharp.LuaCats.Tests/typescript/sample](../src/Tools/MoonSharp.LuaCats.Tests/typescript/sample), and a test compiles and runs them.

**`tsconfig.json`.** `noImplicitSelf` is needed: without it your functions get a hidden first argument, and C# calls them wrongly.

```json
{
	"compilerOptions": {
		"target": "ESNext", "lib": ["ESNext"], "module": "ESNext", "moduleResolution": "bundler", "moduleDetection": "force",
		"strict": true, "types": ["lua-types/5.2", "@typescript-to-lua/language-extensions"],
		"rootDir": "src", "outDir": "../Assets/Resources/MoonSharp/Scripts"
	},
	"include": ["src"],
	"tstl": { "luaTarget": "5.2", "noImplicitSelf": true, "luaLibImport": "require-minimal", "luaBundle": "game.lua", "luaBundleEntry": "src/main.ts" }
}
```

**`src/game.d.ts`,** written from your C#. The program calls the method that makes your script and reads what it registered:

```csharp
public enum Mood { Calm, Happy }

public class Player
{
    public string Name = "Ann";
    public int Gold { get; private set; }
    public Mood Mood { get; set; }
    public event Action<Player> Paid;

    public void Pay(int amount) { Gold += amount; Paid?.Invoke(this); }
    public void Say(string text) { Console.WriteLine(text); }
}

public static class ScriptApi
{
    public static Script CreateScript()
    {
        UserData.RegisterType<Player>();
        UserData.RegisterType<Mood>();

        var script = new Script(CoreModules.Preset_SoftSandbox);
        script.Globals["Mood"] = typeof(Mood);
        script.Globals["player"] = new Player();
        return script;
    }
}
```

```sh
dotnet build -c Release src/Tools/MoonSharp.LuaCats.Cli
dotnet src/Tools/MoonSharp.LuaCats.Cli/bin/Release/net10.0/moonsharp-luacats.dll \
  path/to/Host.dll Game.ScriptApi.CreateScript --typescript Scripts/src/game.d.ts
```

Run it again when the C# changes; with `--check` it writes nothing and exits with 1 when the file is old, for CI. From C# it is
`TypeScriptGenerator.Generate(script).Text`. The program runs
outside Unity, so if your types use `UnityEngine`, call that from an editor script (not tried in an editor yet).

**`src/main.ts`:**

```ts
let time = 0;

player.Paid.add(who => who.Say(`${who.Name} has ${who.Gold} gold`));

export function update(dt: number) {
	time += dt;
	if (time < 1) return;
	time -= 1;
	player.Pay(player.Mood == Mood.Happy ? 10 : 5);
}
```

`npx tstl --watch` writes one `game.lua` each time you save. In C# it is a Lua file like any other:

```csharp
Script script = ScriptApi.CreateScript();
var update = script.DoFile("game.lua").Table.Get("update").Function.ToDelegate<Action<float>>();
update(0.5f); // in Unity: in Update, with Time.deltaTime
```

**If your code uses `new Error("...")`,** run this Lua before it: the library of TypeScriptToLua asks the `debug` module, which a sandboxed
script does not have. The line gives a script nothing else. `throw "text"` does not need it.

```lua
debug = debug or { getinfo = function(level) return level == 3 and {} or nil end, traceback = function(m) return m or "" end }
```

An error names the line in `game.lua`, which is close to your TypeScript, and the VS Code debugger shows that file. Source maps are on
the [roadmap](ROADMAP.md).

## How C# looks in TypeScript

| C# | TypeScript |
|---|---|
| property, field | the same; `readonly` without a public setter |
| method, extension method, overloads | the same: `player.Pay(5)`. The compiler makes the colon call of Lua |
| static members | on the type, where a script finds it: `Player.Create("a")` when `Globals["Player"] = typeof(Player)` |
| constructor | `new Player("a")`, for a type that a script finds as a global, in a global table, or inside such a type |
| `T?`, optional parameter | `T \| undefined`, `name?: T` |
| `out`, `ref` | further results: `const [found, item] = player.TryGetItem("key")` |
| `params T[]` | `...args: T[]` |
| `List<T>`, `T[]`, `IEnumerable<T>` as a parameter | `T[]`, from 0. What C# gives is a copy |
| `Dictionary<K, V>` | `LuaTable<K, V>`: `stats.get("hp")`. As a parameter with `string` keys also `{ hp: 5 }`. Not a `Map` |
| other `IEnumerable<T>` from C# | for `for (const x of ...)` |
| delegate | a function, both ways |
| event | `player.Died.add(f)`, `player.Died.remove(f)`; keep `f` in a `const` to remove it. An event whose handler gets a number, an enum or a struct is not there for scripts; the program warns |
| registered enum that is a global | an `enum`, also in `switch`. Combine flags with `Abilities.flagsOr(a, b)`: `a \| b` is an error at run time |
| other registered enum | its values, `Player.State.Idle`; an enum that is not registered is `number` |
| indexer with a number | `list[0]`, with the index of C# |
| other indexer | `settings.get_Item("name")` and `set_Item`: `settings["name"]` would ask for a member called `name` |
| operator | a method that becomes the operator: `a.__add(b)` is `a + b`; also `__sub`, `__mul`, `__div`, `__mod`, `__unm`. The type must be on the left |
| closed generic type, `Pool<Item>` | `Pool_Item`, or the name of its global. A script cannot make another one |
| type that is not registered, as a parameter | the registered types that fit, else `never` |
| `long`, `ulong` with exact integers | `int64`, `uint64` ([int64.md](int64.md)) |
| `object`, `DynValue` | `any`: the second trap |

- The file has the names without namespaces, or the name of the global. Two types with one name, or a type called `Map` or `Object` as one of
  TypeScript's own, get the longer name: `Game_Map`.
- `x instanceof Player` is an error at run time for a type of C#.
- C# types that have the same members are one type for TypeScript, as always there. A base class is accepted by its members too.
- A reference that C# may return as `null` is not marked, since the registry does not know it.
- The standard library comes from the package `lua-types`, all of it: the compiler does not know that a sandboxed script has no `io`.
  `json` and `int64` are in the file when the script has them.
- What a script can not use as C# promises is `any`, with a [warning](luacats.md#warnings).

**Write `this: void` by hand** if you declare a function in a table or a property yourself: `log: (this: void, text: string) => void`. Without
it the call has a hidden first argument, also under `@noSelfInFile`. The generated file has it everywhere.
