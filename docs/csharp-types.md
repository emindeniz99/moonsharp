# C# types in a script

How a script uses your objects, once their types are registered. Which types to register, and how to keep the list short:
[registration.md](registration.md).

```csharp
using System;
using System.Collections.Generic;
using MoonSharp.Interpreter;

UserData.RegisterType<Player>();                   // in Unity: GeneratedUserData.RegisterAll(), see below
UserData.RegisterType<Team>();

var script = new Script();
script.Globals["player"] = new Player("Ann");      // an object
script.Globals["Player"] = typeof(Player);         // a type: its constructors and static members
script.Globals["Team"] = typeof(Team);

script.DoString(@"
    player:Hit(3)                                  -- a method: a colon
    player.Name = 'Bob'                            -- a property or a field: a dot
    assert(player.Health == 7)

    local eve = Player.__new('Eve')                -- a constructor
    assert(Player.Stronger(player, eve) == eve)    -- a static method: a dot
    eve.Team = Team.Red                            -- an enum

    local found, item = eve:TryTake('key')         -- an out parameter is one more result
    assert(found == true and item == 'a key')

    for i, name in ipairs(eve:Items()) do          -- a list arrives as a table, a copy
        print(i, name)
    end

    eve.Died.add(function(name) last = name end)   -- an event: add and remove
    eve:Hit(99)
    assert(last == 'Eve')

    eve:Later(function(x) return x * 2 end)        -- a function where C# takes a delegate
    assert(eve.Friend == nil)                      -- null is nil
");

public enum Team { Blue, Red }

public class Player
{
    public string Name { get; set; }
    public int Health { get; private set; } = 10;
    public Team Team;
    public Player Friend;
    public event Action<string> Died;

    public Player(string name) { Name = name; }

    public static Player Stronger(Player a, Player b) { return a.Health > b.Health ? a : b; }

    public void Hit(int damage)
    {
        Health -= damage;
        if (Health <= 0) Died?.Invoke(Name);
    }

    public bool TryTake(string what, out string item) { item = "a " + what; return true; }
    public List<string> Items() { return new List<string> { "key", "map" }; }
    public void Later(Func<int, int> f) { Health = f(5); }
}
```

**In Unity** write `[MoonSharpUserData]` on your types, name those of others in `[assembly: MoonSharpUserDataTypes(typeof(Vector3))]`, and call
`MoonSharp.Generated.GeneratedUserData.RegisterAll()` once at the start in place of the `RegisterType` lines
([README](../README.md#2-write-a-script-and-a-type-for-it)). The script is the same.

## What often goes wrong

| In the script | What happens |
|---|---|
| `player.Hit(3)`, a dot for a method | Works, because the method knows its object. Write the colon all the same: tables of Lua need it, and so does the check in your editor |
| `Player:Hit(3)`, the type and not an object | "attempt to access instance member Hit from a static userdata" |
| `player.Health = 5` | "userdata member Health cannot be assigned to": the setter is private. A script sees public members only, and `[MoonSharpHidden]` hides one of those |
| `player:Hit(2.5)` | "number 2.5 has no integer representation": `Hit` takes an `int`. `//` and `math.floor` give whole numbers |
| `names = eve:Items() names[1] = "sword"` | Changes the script's table and not the list of C#. Register `List<string>` too, and the script gets the list itself, with `list[0]` and `list.Count` |
| `obj.Position.x = 1`, where `Position` is a struct | Changes a copy and says nothing. Write `local p = obj.Position p.x = 1 obj.Position = p`, or give the class a method that takes numbers |
| A member that gives a type which is not registered | "cannot convert clr type ...: it is not registered": register it |
| `goblin == other` | Calls `Equals` of the C# class |

## More

- Which overload a call takes, and what each C# type is in a script: [the table of LuaCATS](luacats.md#how-c-types-map), which also gives your editor
  completion.
- Whole numbers and fractions between C# and Lua 5.5: [lua-5.2-to-5.5.md](lua-5.2-to-5.5.md#what-a-c-host-sees).
- A method that returns a `Task` makes the script wait: [await.md](await.md).
- What each call costs, and which of them make garbage: [frame-garbage.md](frame-garbage.md).
- Faster calls in a player: [source-generator.md](source-generator.md).
