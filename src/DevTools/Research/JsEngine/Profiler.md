# Which script function takes the time?

## Design

1. **The clock samples.** A thread wakes each millisecond and sets `m_Countdown`, which the loop counts down anyway, to 0. The script then looks after its limits at its next jump back or call, and the
   profiler looks at the stack there. A count of jumps would be no clock: a call into C# of 5 ms is one count. Without threads (WebGL) the count has to do.
2. **Where between two checks?** The loop checks only at jumps back and calls, so all samples would be on the last line of a loop, and a small function without a loop would never be seen. The profiler
   walks from the check back to the one before it, through the functions that were called and have returned (their frames are still in the array), and takes one of those instructions at random.
3. **C#** is an entry of its own. The loop checks after each function of C#, so a sample that came late at such a place is the time of that function.
4. **Time** is that of the script only: from the entry of a call from C# to its end. Each sample gets what has passed since the last one, so the sum is right however rare the samples are.
5. **Garbage** is free too: the engine counts bytes down for its memory limit, and passes the same check when they are used up. The profiler gives it 128 KB at a time, so there is a sample for each 128 KB.
6. **Off**, there is nothing: one field that the debugger has already is asked at the check, every 16,384 jumps, and at the begin and the end of a call from C#.
7. **Out** come a text with functions, lines and garbage, and a `.cpuprofile` for Chrome and VS Code.
8. From moonsharp's `ScriptProfiler`: time accounts that go on over the calls of the frames, no line for the unseen, and to say where the numbers mislead. New are the clock, lines and garbage.
9. **Unity's Profiler** gets a marker with the class name around each `update`, in the editor and in development builds.
10. The code is in a class that the linker takes out of a game that does not call `StartProfiling`, as for the debugger.

## Use

```csharp
JsProfile profile = engine.StartProfiling();
// some hundred frames
profile.Stop();
Debug.Log(profile.ToString(10));
File.WriteAllText("game.cpuprofile", profile.ToCpuProfile(folderOfTheScripts));
```

VS Code opens the file as a table, and a click on a function opens its script with the times above each function. That needs the folder: without it the file has the names that the scripts were given.
In Chrome: the page *Performance* of the developer tools, *Load profile*. Both were tried on 2026-12-25, VS Code with its built-in viewer 1.0.11, Chrome with the Chromium of Playwright.

The text, shortened:

```text
983.7 ms in scripts, 888 samples, 262711 KB of garbage
  self   self ms  total ms  garbage KB  function
 25.7%     252.7     252.7           0  Math.max (C#)
 15.4%     151.3     151.3           0  heavy (game.js:4)
 15.4%     151.3                          line 4
 12.8%     125.5     199.9           0  callsLeaf (game.js:5)
 10.1%      98.9      98.9      222927  garbage (game.js:6)
```

*self* is without the functions that it calls, *total* with them.

## What it costs

| | |
|---|---|
| Off, instructions of the loop (`Run`, callgrind, NativeAOT) | `games.js` 102,034,081 before, 101,897,150 with it; `more.js` 233,753,123 and 233,163,304. The whole programs 0.1% fewer |
| On, NativeAOT, `Tests/bench.sh 10`, 25 small programs and 6 of games | 0.7% slower in both; without a thread 0.4% and 0.6%. The same program against itself: 0.1% |
| Size, NativeAOT, code | 0.5 KB if nobody calls `StartProfiling`, 32 KB with the test host that does |
| Size, IL2CPP, code | 34 KB. The host of the tests is one assembly, of which UnityLinker keeps everything, so that it goes from a game that does not use it is not shown there |

Without a thread one program of calls and loops was up to 35% slower in some runs, and why is not known.

## Where the numbers mislead

- **About 10% off**, measured against the scripts' own clock, for functions with some 100 ms. One with 30 ms has 30 samples: look at the big ones.
- **IL2CPP and garbage:** `Thread.Sleep(1)` starts anew, with the whole millisecond, after each collection of the garbage (seen with `strace`, Unity 6000.0 on Linux). So samples come at a fixed distance
  from the collections, and a function that runs right after one that makes much garbage can lose a part of its time to that one or get some of its. When collections come more than once in a millisecond, as
  in a small program, the thread sleeps on: then the script takes a sample itself, at its next check after two milliseconds, and single functions are off by up to half. `profiler.py` has collections that often
  and fails there; a game with a large heap has few.
- **`(garbage collector or JIT compiler)`** is a pause of more than a millisecond at a place that no C# function explains. A shorter pause counts for the function in which it came.
- **Lines** within one stretch between two jumps or calls weigh by their number of instructions, as if each took the same time.
- **C#:** `new` of a C# class and getters and setters of C# have no check behind them, so their time goes mostly to the line that has them.
- **WebGL** has no thread, so the count of jumps and calls samples there. Then a long call into C# is one count, and its time goes to whatever is sampled next. This mode ran on NativeAOT, not in a browser.
- **More than 200 levels** keep the 100 outermost and the 100 innermost. After 20,000 or so different stacks new ones are put together.
- **Garbage** is what the engine counts for its memory limit, a sample for each 128 KB, not what the collector of .NET sees.

## Tests

`python3 Tests/profiler.py APP`: 40 checks, with the times that a script takes itself. `JS_PROFILE=/dev/null` before `Tests/check.sh`, `limits.sh` or `debugger.py` runs those with the profiler, and
`JS_PROFILE_COUNT=1` without its thread. With `JS_PROFILE=game.cpuprofile` the host writes the file and prints the table.
