# Await harness

Checks that a script which waits for C# ([docs/await.md](../../../../docs/await.md)) gets what the same script gets
when C# answers at once.

```sh
dotnet run -c Release --project src/DevTools/Research/AwaitHarness -- src/DevTools/Research/AwaitHarness/corpus.lua
dotnet run -c Release --project src/DevTools/Research/AwaitHarness -- src/DevTools/Research/AwaitHarness/close.lua
dotnet run -c Release --project src/DevTools/Research/AwaitHarness -- src/DevTools/Research/AwaitHarness/boundary.lua boundary
dotnet run -c Release --project src/DevTools/Research/AwaitHarness -p:Targeted=true
```

**The corpus** (`Program.cs`, `corpus.lua`, 54 programs separated by `----`): each program runs once with every
callback (`get`, `add`, `fail`, and the methods of the userdata `o`) synchronous. That result is the expectation
for the same program with every callback waiting, driven by: tasks that are done already; a host loop over
`Coroutine.Awaited`; that loop with a `Resume` before the work is complete; `CallAsync`; `CallAsync` with work whose
`OnCompleted` runs the action inline; `CallAsync` completed from a pool thread; `AutoYieldCounter` 1, 2, 3 and 7.
Then an exception is planted in the first, second, ... fortieth C# call, in each mode. A run also fails when the
stacks of the script are not empty afterwards, when `GetResult` is called before completion or twice, or
`OnCompleted` twice.

Known differences, 27 of 1,974 runs: an `xpcall` message handler cannot wait (program 18, 13 runs); program 40 prints
the class name, which differs between the two sample classes (14 runs).

**`close.lua`** (10 programs, 302 runs, no difference) is the same check for Lua 5.5's variables to be closed: a scope
that ends after a wait, a return, a `break` and a `goto` past one, an error of the task with variables waiting, a
`__close` that raises, `coroutine.close` and a closing value of a generic `for` around `coroutine.wrap`.

Every command runs the scripts as Lua 5.5; with `LUA=5.2` in the environment as Lua 5.2. The corpus gives the same 27
in both, and the targeted cases the same lines but for the measured sizes.

**`boundary.lua`** prints, without a verdict, what a wait gives where C# is between the script and the callback
(`table.sort`, `string.gsub`, `script.Call` inside a callback).

**`Targeted.cs`** prints single cases: a callback's tail call whose continuation or error handler waits, a memory
limit met by the result of a wait, abandon, cancel, a pooled `ValueTask` source, two interleaved `CallAsync`, 5,000
frames, 100,000 waits. Read its output; it has no expectations of its own.

Both read private fields of `Script` by reflection to see the stacks, so they follow the interpreter's field names.

## A wait in every position

**`Positions.cs`** runs the 76 programs of **`positions.lua`**, each with a wait where another kind of result goes (a local, an upvalue, a global, a table field and key,
an argument, a condition, an operand, a return, several targets, the three values of a `for`, an iterator, each
metamethod, `pcall`, a coroutine, a variable to be closed).

```sh
dotnet run -c Release -p:Positions=true -- $PWD    # a second argument names the kinds of wait: direct,inner,tail,meta
```

Each program runs with answers at once, with every wait pending, with the k-th wait failing (also under
`xpcall` with `debug.traceback`), with the call cancelled at the k-th wait, and with a debugger that comes at the
k-th wait or leaves there. While a wait is pending, other code of the same script runs: 150 levels of calls and
coroutines of its own. The wait is a call of C# in the program (direct), in a Lua function (inner), the tail call of
one (tail), or in `__index` and `__call` (meta). The stacks of the main processor are part of the result.

**`positions.txt`** has a hash of all that a program gives with one kind of wait. The stack engine wrote it before it was
deleted, and register code gave the same 6,344 results (2026-12-25). A line `DIFF` names a program that gives something else now;
`SHOW=1` prints every result, to compare with an older commit. `RECORD=1` writes the file anew, after a change that is meant.
After that: six endless programs under an instruction budget, the scheduler of `docs/frames.md` with 1,000 routines over
1,500 frames, and the bytes of each call. `LINES=1` adds the lines a debugger steps through; the file has none.

On a copy changed by `../StackStress/stress.py` the value stack moves at every push; the results must be the same
there (about 15 minutes).
