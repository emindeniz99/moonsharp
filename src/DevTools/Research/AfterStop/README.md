# A script after it was stopped

A game goes on with a script that it had to stop. This program stops one in the middle of random work, 3,000 times and
more, and checks each time that it still behaves like a new script. The work (`work.lua`) nests everything through which
Lua calls Lua, C# or itself: `pcall` and `xpcall` with its handler, coroutines that are resumed, left or resume
themselves, `table.sort`, `gsub`, metamethods, `require`, `load`, C# functions that call back.

It is stopped by the interrupt handler, by an exception of the interrupt handler, of a C# function or of `print`, by the
memory limit, by a Lua error, or by leaving a coroutine half way, with and without `AutoYieldCounter`.

After each stop:

- no coroutine is "running" or "normal", and a coroutine that C# resumed is dead;
- a probe gives the same text: how deep plain calls, `pcall`, `gsub` and C# calls nest before their limit, the call stack,
  error positions, a fresh coroutine;
- with `memory`: the script holds as many bytes as before but for 8 KB, and as many tables fit under a memory limit but for 100;
- otherwise: one of the random programs of [../Lua52/programs](../Lua52/programs) gives the same output as on a new script.

```sh
d=src/DevTools/Research
mise exec -- dotnet build -c Release $d/AfterStop -o /tmp/after-stop
python3 $d/Lua52/programs/programs.py 73 300 > /tmp/programs.txt
dotnet /tmp/after-stop/AfterStop.dll 1 3000 memory
dotnet /tmp/after-stop/AfterStop.dll 2 4000 $d/Lua52/programs/harness.lua /tmp/programs.txt
```

The numbers are the seed and the rounds. It exits with 1 when something differed. The first run is in
[the note of 2026-12-24](../../../../docs/research/2026-12-24-errors-and-hosts.md).
