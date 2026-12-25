# Debuggers

Drives the two debug servers from another process, so a host that ends or hangs is seen, and compares scripts with
and without a debugger.

Cited by [2026-12-24-debuggers.md](../../../../docs/research/2026-12-24-debuggers.md) and
[2026-12-24-debugger-traps.md](../../../../docs/research/2026-12-24-debugger-traps.md).

| File | What it is |
|---|---|
| `Program.cs`, `DebuggedHost.csproj` | A host that reads commands from its input: attach, run, pause, detach, replace, dispose, culture |
| `dap.py` | That host and a client of the Debug Adapter Protocol, as Python classes. A scenario is a few lines |
| `fuzz.py` | Random requests, broken messages and lost connections against either server, while scripts run whose results are known |
| `cost.py`, `../DebuggerAot` | What an attached debugger costs three workloads: no server, no client, breakpoints that are not reached, a condition, a step. The second is the host as NativeAOT code; the note has the commands |
| `midway/` | A debugger that attaches in the middle of random programs, steps, assigns locals and detaches, on the stack engine and on register code: the same stops, variables and results. `dotnet run -c Release --project midway 5.5 ../Lua55/programs/harness.lua programs.txt 1`. Two differences are known: after a `goto`, the stack engine still shows the locals that ended with it; and register code left at the jump back of a `while` stops at its condition, a stop that the tool does not count for the stack engine |
| `midway/` | A debugger that attaches in the middle of random programs, steps, assigns locals and detaches, on the stack engine and on register code: the same stops, variables and results. `dotnet run -c Release --project midway 5.5 ../Lua55/programs/harness.lua programs.txt 1`. Two differences are known: after a `goto`, the stack engine still shows the locals that ended with it; and register code left at the jump back of a `while` stops at its condition, a stop that the tool does not count for the stack engine |
| `cost.py`, `../DebuggerAot` | What an attached debugger costs three workloads: no server, no client, breakpoints that are not reached, a condition, a step. The second is the host as NativeAOT code; the note has the commands |
| `attached.sh`, `AutoDebugger.cs.txt` | A copy of the repository in which every `Script` has a debugger, to compare the unit tests, the corpus and random programs with a run without one |

```sh
export DBG_OUT=/tmp/debugger; d=src/DevTools/Research/Debugger
mise exec -- dotnet build -c Release -f net8.0 $d -o $DBG_OUT/core
mise exec -- dotnet build -c Release -f net45 $d -o $DBG_OUT/mono
python3 $d/fuzz.py vscode 1 6        # six seeds of 14 seconds; MONO=1 for the host on Mono
python3 $d/fuzz.py remote 1 6

mkdir /tmp/attached && mise exec -- $d/attached.sh /tmp/attached
cd /tmp/attached/src/TestRunners/DotNetCoreTestRunner/bin/Release/net8.0
DBGMODE=mix dotnet DotNetCoreTestRunner.dll /unit   # run, step, over or mix
```

A scenario, run from this folder:

```python
from dap import *
h = Host(); h.server(); h.script()
h.result(h.run("function f(a)\n  local b = a\n  return b\nend\nfunction g() return f(1) end"))
d = Dap(h.port).attach({'/work/main.lua': [3]})
job = h.call('g'); d.stopped()
print(d.frames(), d.show(), d.ev_('a + b'))
d.go(); print(h.result(job)); h.close()
```
