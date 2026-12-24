# Algorithms: doubling tests

Runs one operation at n, 2n, 4n and 8n and fits the exponent of its time, for about 240 operations of the
language, the tables, the string library, the compiler, the dump reader, coroutines and the conversions from
and to C#. The same file runs in Lua 5.2 (`lua5.2 cases.lua`), which gives the exponent to compare with. In
the harness each case also reports the longest time without a call of the interrupt handler ("gap"): a case
whose gap grows with n is one that a time limit cannot stop in time.

Cited by [2026-12-24-algorithms.md](../../../../docs/research/2026-12-24-algorithms.md).

| File | What it holds |
|---|---|
| `cases.lua` | The cases and the driver. `case(name, n, make, options)`: `make(n)` builds the input and returns the function that is timed. Options: `fixed` (no search for a first n that takes 2 ms), `max` (the largest n), `moon` (only this engine) |
| `Program.cs` | The host: thread CPU time, `host.gap()`, and the cases that need C# (`Table` from the host, conversions, callbacks, many chunks, many coroutines) |
| `build.sh <name>` | Builds the interpreter of this checkout and the harness for .NET 8 and Mono into `$WORK/<name>` |
| `table.py` | Lua's and the engines' results side by side, the largest difference of exponents first |
| `results/` | The runs that the note quotes: `lua.tsv`, and `core`/`mono` before (b6a9fc7) and after |

```sh
export WORK=/tmp/algorithms; a=src/DevTools/Research/Algorithms
mise exec -- $a/build.sh new
cd $a
lua5.2 cases.lua > $WORK/lua.tsv                                  # [filter,filter] [repetitions]
mise exec -- dotnet $WORK/new/core/doubling.dll cases.lua > $WORK/core.tsv
mono $WORK/new/mono/doubling.exe cases.lua > $WORK/mono.tsv
python3 table.py $WORK/lua.tsv $WORK/core.tsv $WORK/mono.tsv
```

A run of everything takes about 15 minutes per engine and up to 6 GB (`DOTNET_GCHeapHardLimit` keeps .NET
below the machine's memory; `ulimit -v` stops CoreCLR from starting). Times are thread CPU time, the best of
three; on a busy machine an exponent moves by 0.2, so a finding needs 1.5 or more, or a second run. The
time of a case says nothing below 1%: for that, count instructions with
[VmLoops](../VmLoops/README.md) (`count.sh`).
