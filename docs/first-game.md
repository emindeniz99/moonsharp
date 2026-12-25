# A small game, whole

A tower, waves of goblins and a shop: 54 lines of Lua and 120 of C#. The script says what happens and when; C# keeps the
objects and moves them. It uses what a game needs first: functions of a script that wait
([frames.md](frames.md)), C# objects in a script, C# that calls the script, a script that is loaded again while the game
runs, and errors that say where. This page's code is compiled and played in the tests of the documentation, 40 seconds
of the game on a stand-in for Unity. **Nobody has played it in Unity.**

## The script

`game.lua`. `tower` and `field` are objects of C#; `wait`, `wait_until` and `routines` come from the scheduler
[routines.lua](../src/Unity/Samples/Routines/routines.lua), a file to copy into your game.

```lua
-- A tower, waves of goblins, a shop. tower and field are objects of C#.
local prices = { cannon = 30, wall = 20 }

local function wave(number)
    tower.Message = "Wave " .. number
    for i = 1, 2 + number do
        field:Spawn("goblin", 10 + number * 5, 2)
        wait(0.5)
    end
    wait_until(function() return field.Alive == 0 end)
    tower.Gold = tower.Gold + 10 * number
end

function waves()
    for number = 1, 3 do
        wave(number)
        wait(1)
    end
    tower.Message = "You win"
end

function shoot()
    while true do
        local enemy = field:Nearest()
        if enemy then enemy:Hit(tower.Damage) end
        wait(tower.Reload)
    end
end

-- C# calls these.
function on_enemy_killed(enemy)
    tower.Gold = tower.Gold + enemy.Reward
end

function on_enemy_reached(enemy)
    tower.Health = tower.Health - enemy.Damage
    if tower.Health <= 0 then
        routines.stop_all()
        tower.Message = "Game over"
    end
end

function buy(item)
    local price = prices[item]
    if price == nil then return "no such thing: " .. item end
    if tower.Gold < price then return "not enough gold" end
    tower.Gold = tower.Gold - price
    if item == "cannon" then tower.Damage = tower.Damage * 2 end
    if item == "wall" then tower.Health = tower.Health + 5 end
    return "bought " .. item
end

routines.start(waves)
routines.start(shoot)
```

Lua for somebody who writes C#, in the words of this script and the next ones you meet:

| Lua | In C# |
|---|---|
| `local price`, `function buy(item)` | A variable or function without `local` is global: C# finds `buy` in `script.Globals`, not `wave`. |
| `nil`, `prices[item] == nil` | `null`; a key that a table does not have gives `nil`, no exception. Only `nil` and `false` count as false: `0` and `""` are true. |
| `field:Spawn(...)`, `tower.Gold` | A colon calls a method, a dot reads a field or property. With an object of C# a dot calls a method too; with a table of Lua it is a mistake, because Lua then passes no object. |
| `"Wave " .. number`, `~=`, `and`, `or`, `not` | `+` for strings, `!=`, `&&`, `\|\|`, `!`. |
| `for i = 1, 3 do` | `for (int i = 1; i <= 3; i++)`: the end counts. Lists start at 1, and `#list` is their length. |
| `{ cannon = 30 }`, `{ 10, 20 }` | A table is both a dictionary and a list. |
| `function() return field.Alive == 0 end` | A lambda, `() => field.Alive == 0`. |

`waves` and `shoot` run side by side, each to its next wait. `wave` reads like a list of things to do, though it takes
many seconds. The three functions at the end are plain functions: C# calls them when something happens, and they
return at once.

## The C# side

`Game.cs`, a component for any object of the scene, with `routines.lua` and `game.lua` in its two fields.

```csharp
using System;
using System.Collections.Generic;
using MoonSharp.Interpreter;
using UnityEngine;

[assembly: MoonSharpUserDataTypes(typeof(Action<float>))]   // the delegate of Update, for an IL2CPP player

public class Game : MonoBehaviour
{
    public TextAsset scheduler, game;   // routines.lua and game.lua

    Script script;
    Action<float> update;
    public Tower tower = new Tower();
    public Field field = new Field();

    void Start()
    {
        MoonSharp.Generated.GeneratedUserData.RegisterAll();

        script = new Script();
        script.DoString(scheduler.text, null, "routines.lua");

        Table routines = script.Globals.Get("routines").Table;
        routines["on_error"] = (Action<string>)(message => Debug.LogError(message, this));
        update = routines.Get("update").Function.ToDelegate<Action<float>>();

        script.Globals["tower"] = tower;
        script.Globals["field"] = field;
        field.Killed = enemy => Call("on_enemy_killed", enemy);
        field.Reached = enemy => Call("on_enemy_reached", enemy);

        Load(game.text);
    }

    public void Load(string text)
    {
        script.Call(script.Globals.Get("routines").Table.Get("stop_all"));
        try { script.DoString(text, null, "game.lua"); }
        catch (InterpreterException e) { Debug.LogError(e.DecoratedMessage, this); }
    }

    void Update()
    {
        field.Move(Time.deltaTime);
        update(Time.deltaTime);
    }

    DynValue Call(string function, params object[] args)
    {
        DynValue f = script.Globals.Get(function);
        if (f.IsNil()) return DynValue.Nil;   // the script did not load, or has no such function

        try { return script.Call(f, args); }
        catch (InterpreterException e) { Debug.LogError(e.DecoratedMessage, this); return DynValue.Nil; }
    }

    public string Buy(string item) { return Call("buy", item).String; }   // for a button of the shop
}

[MoonSharpUserData]
public class Tower
{
    public int Health { get; set; } = 20;
    public int Gold { get; set; } = 25;
    public int Damage { get; set; } = 5;
    public float Reload { get; set; } = 0.25f;
    public string Message { get; set; }
}

[MoonSharpUserData]
public class Enemy
{
    public string Kind;
    public int Health, Reward = 3, Damage = 4;
    public float Distance = 10, Speed;
    internal Field field;

    public void Hit(int damage)
    {
        Health -= damage;
        if (Health <= 0) field.Remove(this, true);
    }
}

[MoonSharpUserData]
public class Field
{
    readonly List<Enemy> enemies = new List<Enemy>();
    internal Action<Enemy> Killed, Reached;

    public int Alive { get { return enemies.Count; } }

    public Enemy Spawn(string kind, int health, float speed)
    {
        var enemy = new Enemy { Kind = kind, Health = health, Speed = speed, field = this };
        enemies.Add(enemy);
        return enemy;
    }

    public Enemy Nearest()
    {
        Enemy nearest = null;
        foreach (Enemy e in enemies) if (nearest == null || e.Distance < nearest.Distance) nearest = e;
        return nearest;
    }

    internal void Remove(Enemy enemy, bool killed)
    {
        enemies.Remove(enemy);
        if (killed) Killed(enemy); else Reached(enemy);
    }

    internal void Move(float dt)
    {
        foreach (Enemy e in enemies.ToArray())
        {
            e.Distance -= e.Speed * dt;
            if (e.Distance <= 0) Remove(e, false);
        }
    }
}
```

- **The script calls C#** through the types with `[MoonSharpUserData]`: `field:Spawn(...)` returns an `Enemy`, and the
  script calls `enemy:Hit(...)` on it. `RegisterAll` registers their generated bindings. Constructors, enums, events and lists:
  [csharp-types.md](csharp-types.md).
- **C# calls the script** in `Call`: when an enemy dies, when one reaches the tower, when the player presses a button of
  the shop. `Buy` returns what the script answered.
- **One call in a frame** runs every function that waits: `update(Time.deltaTime)`.
- **`Load` again with a new text** changes the game while it runs: the prices, the waves. It ends the functions that
  wait first, or the old `waves` and `shoot` would go on beside the new ones. What the game has reached is in `tower`
  and `field`, which stay. [script-updates.md](script-updates.md) has how a game gets new scripts.

## When the script is wrong

Each of these is one message in the Console, with the file and the line; the game goes on.

| In the script | The message |
|---|---|
| `field:Spawn("goblin")` | game.lua:(7,14-29): bad argument #2 'health' to 'Spawn' (int expected, got no value) |
| `field:Spwan("goblin", 15, 2)` | game.lua:(7,14-49): cannot access field Spwan of userdata\<Field>: it has no public member of that name |
| `tower.Gold = tower.Gold * 1.5` | game.lua:(11,4-33): bad value for 'Gold' (number 49.5 has no integer representation: use // or math.floor) |
| `wait_until(field.Alive == 0)` | game.lua:(10,14-32): wait_until needs a function, as in wait_until(function() return door.Open end), and got a boolean |
| `wait(1)` in `buy`, which C# calls | game.lua:(44,8-11): wait outside of a function that routines.start runs |
| `enemy:Hit(tower.Damage)` when there is no enemy | game.lua:(25,14-31): attempt to index a nil value (local 'enemy') |
| a missing `end` in `waves` | game.lua:(54,0): 'end' expected (to close 'function' at line 14) near \<eof> |

A function that fails has ended: after an error in `wave` no more goblins come, and `shoot` goes on. An error in a
function that C# calls ends that call only. After a syntax error nothing of the script is there, so `Call` looks first
whether the function exists.
