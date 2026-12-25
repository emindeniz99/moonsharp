# What a sandbox costs

What the defaults of `Script.CreateSandboxed` (100 ms, 16 MB) cost, how late they stop a script and how much memory the process takes
until then. Cited by [docs/safe-scripts.md](../../../../docs/safe-scripts.md). A phone was not measured: these are numbers of a server.

```sh
dotnet build -c Release src/DevTools/Research/Sandbox
s="dotnet src/DevTools/Research/Sandbox/bin/Release/net10.0/Sandbox.dll"
$s cost 0.5                              # seconds for each cell; 25 s
$s stop 100 16777216                     # how long the host waits for each attack
$s text 16777216                         # what DoString compiles before the time limit begins
$s peak 8388608 16777216 67108864        # memory of a process for each attack and limit
```

2026-12-24, 3085969d with `Script.CreateSandboxed`, .NET 10, 4 cores of a shared Xeon at 2.1 GHz.

**Cost.** "The same again" is a second run without a limit: the noise, up to 25%. Soft sandbox.

| | no limit | the same again | time | memory | both |
|---|---:|---:|---:|---:|---:|
| a call from C# | 61 ns | 60 ns | 98 ns | 65 ns | 87 ns |
| 10,000 additions | 98 µs | 111 µs | 114 µs | 113 µs | 110 µs |
| 1,000 tables | 126 µs | 130 µs | 133 µs | 137 µs | 138 µs |
| 1,000 strings | 61 µs | 60 µs | 60 µs | 58 µs | 59 µs |
| 1,000 tables, with 50,000 tables held | 120 µs | 127 µs | 137 µs | 452 µs | 405 µs |

To create the script takes 19 µs in place of 17, and 52,000 bytes in place of 48,824. The 30 ns of the time limit are one look at the
clock when the call begins. In the last row the script's memory is measured again and again, because it holds more than half of its 16 MB.

**When it stops** (100 ms, 16 MB). An empty loop, a pattern that backtracks, `string.rep` and `table.sort` in a loop: 101 ms each. "not
enough memory" for small tables after 54 ms, for a doubled string 5 ms, for `table.concat` 9 ms.

**Text of `DoString`** (16 MB, measured before the time limit covered loads of the host). 100,000 characters compile, in 18 to 60 ms by the kind of code. A million characters end with "not enough memory"
after 22 to 54 ms, ten million at once. A million characters in one string constant compile, in 2 ms.

**Memory of the process**, MB. .NET collects late when a machine has much memory; a phone's numbers are others.

| | 8 MB | 16 MB | 64 MB |
|---|---:|---:|---:|
| nothing | 37 | 37 | 37 |
| `table.sort` of 200,000 numbers | 49 | 59 | 60 |
| small tables | 54 | 65 | 135 |
| doubled string | 46 | 54 | 102 |
| many strings | 77 | 84 | 195 |
| `table.concat` | 51 | 60 | 108 |
| small tables, error caught | 55 | 66 | 147 |
