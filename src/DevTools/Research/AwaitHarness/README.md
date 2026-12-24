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
