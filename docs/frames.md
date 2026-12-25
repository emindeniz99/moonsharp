# A script over many frames

Most of what a game script does over time needs no C# task: wait two seconds, wait until the door is open, do three
things side by side, stop when the object is gone. Lua coroutines do this, and a scheduler of 170 lines of Lua makes it
read like this:

```lua
local function open_door(door)
    door.Locked = false
    wait(2)                                        -- two seconds
    wait_until(function() return door.Open end)    -- asked once in each frame
    door.Light = "green"
    wait()                                         -- the next frame
    door.Sound = "click"
end

routines.start(open_door, door)                    -- runs to its first wait, then the next line
```

The scheduler is [routines.lua](../src/Unity/Samples/Routines/routines.lua) of the sample "Scripts over many frames"
(Window > Package Manager > MoonSharp > Samples). Copy it into your game: it is a file of the sample and not a part of the
library, so that you can change what it does. This page says how to use it and what it costs. A script that waits for
C# work, a download or a file, is another thing: [await.md](await.md). A whole small game that uses it:
[first-game.md](first-game.md).

## The functions

| | |
|---|---|
| `routines.start(f, owner)` | Starts `f(owner)` and runs it to its first wait. The owner may be nil. |
| `wait(seconds)` | Ends this function's part of the frame. It goes on when the seconds have passed; without a number in the next frame. |
| `wait_until(condition)` | The same, until `condition(owner)` returns true. The condition is asked once in each frame. |
| `routines.stop(owner)` | Ends the functions of that owner where they wait. They never run again. Those without an owner end only with `routines.stop_all()`. |
| `routines.update(dt)` | The game calls it once in each frame with the seconds since the last one. |

`wait_for(begin)` waits for work that says when it is done, [below](#work-of-c). `routines.stop_all()` ends all of them, `routines.count()` says how many there are, and `routines.on_error` is called
with the message when a function or a condition fails. That function has ended then, and the others go on.

The waits have a meaning only inside a function that `routines.start` runs. Anywhere else they are an error in the
line that calls them, "wait outside of a function that routines.start runs": in the script's top level, in a function
that C# calls, such as the handler of a button, and in `routines.start(waves())`, which calls `waves` itself in place of
handing it over.

## C#: one call in a frame

```csharp
using System;
using MoonSharp.Interpreter;
using UnityEngine;

public class Routines : MonoBehaviour
{
    public TextAsset scheduler, game;   // routines.lua and your script

    Script script;
    Action<float> update;
    DynValue start, stop;

    void Start()
    {
        DontDestroyOnLoad(gameObject);  // the functions that wait stay through a change of the scene

        script = new Script();
        script.DoString(scheduler.text, null, "routines.lua");

        Table routines = script.Globals.Get("routines").Table;
        routines["on_error"] = (Action<string>)(message => Debug.LogError(message, this));
        start = routines.Get("start");
        stop = routines.Get("stop");
        update = routines.Get("update").Function.ToDelegate<Action<float>>();

        script.DoString(game.text, null, game.name + ".lua");
    }

    void Update()
    {
        update(Time.deltaTime);         // as a delegate: no garbage
    }

    public void Run(string function, DynValue owner) { script.Call(start, script.Globals.Get(function), owner); }
    public void Stop(DynValue owner) { script.Call(stop, owner); }
}
```

In an IL2CPP player the delegate type needs its generated binding: `[assembly: MoonSharpUserDataTypes(typeof(Action<float>))]`
([source-generator.md](source-generator.md)). `Time.deltaTime` stands still while the game is paused with
`Time.timeScale = 0`, and the functions with it; give `update` `Time.unscaledDeltaTime` for a menu that goes on.

With both files in `Assets/Resources/MoonSharp/Scripts`, as in the [README](../README.md#2-write-a-script-and-a-type-for-it),
`script.DoFile("routines.lua")` and `script.DoFile("game.lua")` load them without the two fields. Put the `try` of the
README around the loading: an error in the top level of the script comes out of `DoString` as an `InterpreterException`,
and one in a function that waits goes to `routines.on_error`.

## A new version of the script

Loading the script again, as a game does that [updates its scripts](script-updates.md), gives its global functions new
code. The functions that wait are not replaced: they go on in the old code, and a `routines.start(waves)` in the top
level of the new script starts a second one beside it. Stop the old ones first, and let the new script look in your C# objects
where the game is:

```csharp
script.Call(script.Globals.Get("routines").Table.Get("stop_all"));
script.DoString(newText, null, "game.lua");
```

## An object that is destroyed

A function that waits holds on to its object. When Unity destroys the object, the function must not run again, or its
next line talks to an object that is gone. Give each object one value for the script, start its functions with that
value as the owner, and stop them in `OnDestroy`:

```csharp
using MoonSharp.Interpreter;
using UnityEngine;

public class LampObject : MonoBehaviour
{
    public Routines routines;
    public readonly Lamp Lamp = new Lamp();

    DynValue self;

    void Start()
    {
        self = UserData.Create(Lamp);       // once: it is the owner that Stop names again
        routines.Run("blink", self);
    }

    void OnDestroy()
    {
        routines.Stop(self);
    }
}
```

`OnDestroy` also comes when the scene is unloaded, so the functions of a scene's objects end with the scene, and those
that were started without an owner, or for an object that stays, go on in the next one. `routines.stop` runs no more
code of the function. In Lua 5.5 it closes the function's `local x <close>` variables; in Lua 5.2 there is nothing to
close. A function that stops its own owner runs on to its next wait and ends there.

## Work of C#

A function of the scheduler cannot wait for a C# task ([why](#what-it-is-not)). It can wait for work that calls back:
give the C# method a function to call when it is done, and `wait_for` waits until it was called and returns what it got.

```lua
local text = wait_for(function(done) loader:Load("level2", done) end)
show(text)
```

```csharp
using System;
using MoonSharp.Interpreter;

[MoonSharpUserData]
public class Loader
{
    // done: a function of the script. Call it once, on the main thread, in whatever frame the work ends.
    public void Load(string name, Action<string> done)
    {
        done("the text of " + name);
    }
}
```

The others go on meanwhile. Each `wait_for` makes two small functions, about 300 bytes, once for the wait and not in
each frame. A function that is stopped while the work runs never sees the result; the work itself is not stopped.

## Cost

Measured with the game of [frame-garbage.md](frame-garbage.md): ten functions that wait half a second again and again,
and one started in each second that waits a second and ends.

| Scheduler | Garbage in a frame |
|---|---:|
| Each coroutine resumed in each frame, `coroutine.create` for each start (`normal.lua`) | 61.3 bytes |
| A coroutine says how long it waits, `coroutine.create` for each start (`careful.lua`) | 58.1 bytes |
| `routines.lua` | 0 |
| `routines.lua`, ten more functions in `wait_until` and then `wait()`, the condition met twice a second | 0 |

.NET 10 on linux-x64, 1,200 frames after 300 to warm up; `dotnet framegarbage.dll $d routines bytes`, as the
[README](../src/DevTools/Research/FrameGarbage/README.md) of the tool has it. **Not measured as IL2CPP code or on a
phone, and not timed.**

- **A function that waits costs one comparison of two numbers in a frame**, and a condition one call of a Lua function.
  Nothing is resumed before its time.
- **A start makes no coroutine** when a function has ended before: the coroutine of a function that returned runs the
  next one. A start makes one only when all are busy: 2.9 KB here, 3.5 KB as IL2CPP code ([frame-garbage.md](frame-garbage.md)). A function that was stopped or
  failed does not leave its coroutine.
- **A condition is a function, so write it once**: `wait_until(function() return door.Open end)` inside a loop makes a
  new function each time round, 160 bytes. A function that is defined outside the loop and gets the owner,
  `local function open(door) return door.Open end`, makes none.
- With many hundreds of functions that wait, the scheduler looks at each one in each frame. That is the place for a
  list sorted by time, if a profile shows it.

## What it is not

- **No C# work.** `wait` and `wait_until` do not leave the script. For a download, a file or an animation that C#
  reports as a task, a method that returns the task is a wait by itself ([await.md](await.md)). Not inside these
  functions: `routines.update` is a plain call, in which a script cannot wait for a task. Such a method is an error
  in the function that calls it, "attempt to wait for a task in a coroutine that was resumed in a call that cannot
  wait"; it goes to `routines.on_error`, and the other functions go on. Give the work a function to call when it is
  done and wait with `wait_for` ([above](#work-of-c)), or run that part of the script with `CallAsync`.
- **No frame of its own.** A function runs inside `routines.update`, so inside your `Update`. A function that never
  waits holds the frame; [safe-scripts.md](safe-scripts.md) has the limits for scripts that you did not write.
- **No Unity coroutine.** `StartCoroutine` is not involved, and `WaitForSeconds` has no meaning here.
