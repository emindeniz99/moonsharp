# Hostile scripts

Runs scripts that try to end, hang or break their host, each in a new `Script` with a time limit and on a thread
with a chosen stack, and says what the host saw: `OK`, `ERROR` (a Lua error), `SYNTAX`, `INTERRUPTED` (the time
limit), `CLR:<type>` (another exception), `LATE+` (more than a second over the limit), `BROKEN+`, `WRONG+` and
`NESTING+` (the `Script`, new ones or the count of nested calls are damaged afterwards), `CRASH` and `HANG` (the
process ended or had to be killed).

Cited by [2026-12-23-hostile-scripts.md](../../../../docs/research/2026-12-23-hostile-scripts.md).

| File | What it holds |
|---|---|
| `cases/syntax.txt` | Every grammar rule nested or chained 190, 1,000 and 100,000 times, closed and cut off |
| `cases/recursion.txt` | Recursion through each function that calls back, metamethods that lead back to themselves, cyclic and shared tables, errors in error handlers |
| `cases/stack.txt` | How deep each kind of recursion gets on a given stack |
| `cases/limits.txt` | One operation in an endless loop per case, on long strings and tables; the time limit counts from `arm()` |
| `cases/misc.txt` | Odd arguments, dynamic expressions, damaged dumps, prime tables |
| `cases/library.txt` | Every library function with numbers, strings and tables at the edges of what it takes; recursion in every metamethod of the basic types |
| `cases/host.txt` | Members, overloads, arrays, enums, events and conversions of host objects with odd arguments. An exception of a host member, such as `List<T>` for a wrong index, is `CLR:` by design |
| `cases/environment.txt` | Changed `_ENV`, globals, library tables and basic metatables, metamethods that are C# functions or yield, handlers of every kind |
| `cases/product.txt` | Every library function as every metamethod, callback and operand, in and out of a coroutine |
| `monkey.lua` | Random calls of every library function and operator, on a pool of odd values and earlier results; one seed is one script |
| `dump1.lua`, `dump2.lua` | Sources whose dumps the `dump` mode damages |

```sh
o=/tmp/hostile; h=src/DevTools/Research/Hostile
mise exec -- dotnet build -c Release -f net8.0 $h -o $o/core
mise exec -- dotnet build -c Release -f net45 $h -o $o/mono

# <runner> <mode> <stack in KB> <time limit in ms> <first> <count> <files>
python3 $h/run.py "dotnet $o/core/Hostile.dll" cases 1536 3000 1 9999 $h/cases/recursion.txt
python3 $h/run.py "mono $o/mono/Hostile.exe" cases 512 3000 1 9999 $h/cases/stack.txt
python3 $h/run.py "dotnet $o/core/Hostile.dll" monkey 1536 2000 1 500 $h/monkey.lua
python3 $h/run.py "dotnet $o/core/Hostile.dll" dump 1536 1000 1 5000 $h/dump1.lua $h/dump2.lua
python3 $h/run.py "dotnet $o/core/Hostile.dll" source 1536 2000 1 5000 src/MoonSharp.Interpreter.Tests/Lua52Differential/cases/*.lua
TRACE=1 dotnet $o/core/Hostile.dll monkey 1536 2000 42 1 $h/monkey.lua   # every call of seed 42
```

`run.py` prints every case of a case file. In the random modes it prints only what a host should not see. The
cases also run on `lua5.2` when `Host`, `arm`, `json` and `dynamic` are not used.
