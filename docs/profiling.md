# Which Lua function costs my frame?

`ScriptProfiler` looks at a running script again and again and says which functions it found. It is off until
you turn it on, and cheap enough to leave on in a development build.

```csharp
using MoonSharp.Interpreter.Diagnostics;

var script = new Script();
script.DoString(@"
function near() local n = 0 for i = 1, 5000 do n = n + i % 7 end return n end
function update() near() end", null, "game.lua");

var profiler = new ScriptProfiler(script) { Enabled = true };

for (int frame = 0; frame < 300; frame++)
    script.Call(script.Globals["update"]);

Console.WriteLine(profiler.ToString(10));   // the ten most expensive functions
profiler.Reset();                           // and from the beginning
```

```text
144.42 ms in the script, 1132 samples
   self    self ms   total ms  function
 100.0%     144.39     144.39  near (game.lua:2)
   0.0%       0.03     144.42  update (game.lua:3)
```

- **self** is the time in the function itself, **total** the time with everything that it called. A function with a high total
  and a low self only calls the expensive one.
- A function in C# is a line of its own, `[C#]`: `Hero.Move` for a method that a script calls on an object, or the name of the callback.
- The first line is all time in the script. The time between two calls of the host, and while a script [waits for C#](await.md), is not in it.
- As data: `GetFunctions()` gives a list of `ScriptProfileEntry`, sorted by self.

Coroutines count for the code that resumed them. Both engines are covered. Nothing here starts a thread or reads names by reflection
of members, so it is made for IL2CPP players too; it has not run in Unity yet.

## In Unity

Import the sample **What does a function cost?** from Package Manager. It adds one component, which writes the ten most expensive
functions of the last 300 frames to the Console:

```text
gameObject.AddComponent<ScriptCosts>().Watch(script);
```

**On a phone without a cable** set `onScreen` of the component, in the Inspector or in code: it draws the same text over the game. It is off
from the start, since the drawing itself (IMGUI) costs time and garbage in each frame. None of that is in the numbers, which are of the script only.

**Unity's own Profiler** shows a script as one block: the C# method that calls it. It can show more only when each function says when it
begins and ends, with a `ProfilerMarker` or `Profiler.BeginSample`. This would be code in every Lua call, also of the quick functions, and
begin and end must be in the same frame, which a coroutine or an error breaks. The samples of `ScriptProfiler` come after the fact, and
Unity's Profiler takes none later. What works well: a marker of your own around the call of `update` in C#. Unity's Profiler
then shows in which frame the script is slow, and `ScriptProfiler` in which function.

## Where the numbers mislead

- **A function that runs once for 2 microseconds is probably not there**, and when it is, its time is far too high: one look stands for
  the 4,000 instructions around it. Look at `Samples`: below 20 the time is a guess. Let it run for longer.
- **It is an average.** One frame of 30 ms among 300 good ones hardly shows. Call `Reset` before each frame and print only after a slow one.
- **The first frames** have the time of .NET's or Mono's compiler in them. IL2CPP has none.
- **The quick functions of the library** (`math.floor`, `string.sub`, `ipairs`) and the **properties and fields of C# objects** have
  no line. Their time is in the Lua function that uses them.
- **Of a C# function that takes less than 5 microseconds only some calls are timed**, and these stand for the others. When such a function is
  slow once in a while, that time can be in the Lua function that called it.
- **A garbage collection** counts for the function that ran when it came, not for the one that made the garbage. There is no
  garbage per function: .NET Standard 2.0 cannot ask for it cheaply. Use [frame-garbage.md](frame-garbage.md) for that.
- **The text is garbage too**: 8 KB for ten of 41 functions, and 20 to 50 microseconds (.NET 10 and Mono). The profiler does not count that
  time, but the collection may come later, in a function of the script. So make the text once in some hundred frames, as the
  sample does. Looking at the script allocates nothing once each function has been seen.
- **With a debugger attached** a script runs other, slower code, and so the shares are others too.
- **A slow phone is not your PC.** C# and Lua do not get slower by the same factor, so measure where it matters.

## What it costs

| | |
|---|---|
| Off | Nothing per instruction. One look at a field when Lua calls C#: 5 to 10 instructions of the 2,900 of `pcall(math.floor, x)` (Mono, x86-64) |
| On, eight game programs | 0 to 5%, most of them below 2.5% (.NET 10 and Mono) |
| On, one that makes a new `gmatch` for each line of text | 4 to 8% in ten runs, 6% in the middle |
| On, each call from C# into the script | about 0.1 microseconds |

Linux x64 with 4 cores, medians of 121 turns with the profiler on and off in one process, off against off within 1 to 3%. Not measured on IL2CPP or
a phone. The command is in [VmLoops](../src/DevTools/Research/VmLoops/README.md).

## How it works

The engine stops every 10,000 instructions to ask the [interrupt handler](safe-scripts.md). The profiler makes it stop about every 4,000 too,
at random distances, so that a loop of the same length cannot hide. The count goes on over the calls of the host, since those of one frame are short. Between two instructions the
stack is complete: the functions on it, with the coroutines below, get the time of Lua code since the last look. The interrupt handler gets
the same counts as before.

A call of C# is one instruction, however long it takes, so these are timed with the clock, without the Lua code that they call
back.
