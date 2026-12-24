# The debuggers under odd use

Date: 2026-12-24. Branch: `fix/debugger-hunt`, based on `fix/binary-chunks` b84962a. Tools:
[src/DevTools/Research/Debugger](../../src/DevTools/Research/Debugger/README.md).

Marks: [S] ran, [C] read in the code, [U] an estimate or an assumption.

The question: what goes wrong in `MoonSharp.VsCodeDebugger`, `MoonSharp.RemoteDebugger` and the debugger hooks of the
VM when a user or a client does something unusual. A client in Python drove the servers over TCP, on .NET 8 and Mono,
with the host in a process of its own. [debugging.md](../debugging.md) says what a user can expect.

## What was wrong

Fixed on this branch. Each fix has a test in `src/TestRunners/DotNetCoreTestRunner/Dap` that fails without it [S].

| What a user did | Before |
|---|---|
| A breakpoint in a file with a lambda (`\|x\| x + 1`) | Refused. Set before the file was loaded: the host's call that loads it raised a `NullReferenceException` |
| A breakpoint in a chunk from a dump | "No code at or after this line" |
| A breakpoint in a chunk named `@/path/file.lua` | Never bound |
| The condition `a = 5`; the new value `a b c` | Taken for `a`: stopped every time, or set nil |
| A pause in a loop, then a new value for its counter | Lost when the pause fell in the middle of `n = n + 1` |
| A local string of 20 MB, a table of 200,000 fields | 20 MB sent at every stop; 2.2 s to open the table |
| A client that sends 20 MB, or no header at all | 21 s; 19 MB without a header kept the only connection for more than 40 s |
| `stackTrace` with the largest int as `levels` | No frames, when `startFrame` is not 0 |
| `RemoteDebuggerService` with its default options | `NullReferenceException`: the web pages were not in the DLL |
| Text that is not XML, sent to the port of the remote debugger | The application ends |
| `Dispose` of the remote debugger while a script is stopped | The script waits forever |
| A second script for the remote debugger | `SocketException` |
| `"\0"` in a script that the remote debugger shows | An error in the host's call |

## What held

- **Stepping** [S]: over, into and out of tail calls, `pcall`, `xpcall` and its handler, metamethods, coroutines,
  C# callbacks, `table.sort`, `gsub`, `for` of every kind and recursion. 25 walks, the same lines on .NET and Mono.
- **Errors** [S]: 13 kinds with each of the three filters. A stop comes once per error, where it is raised.
- **Pause** [S]: 12 kinds of endless loop, also inside `table.sort`, a C# callback and an endless tail call.
- **Broken messages** [S]: 25 kinds, before and after a client has attached. The host and the server go on, and the next
  client can debug.
- **Life cycle** [S]: detach, replace and dispose while a script is stopped, runs or steps; a port used again at once;
  40 clients one after another; two scripts; six cultures.
- **With and without a debugger** [S]: every `Script` got a debugger that never stops, steps into, steps over, or does
  so at random and stops at errors. The unit suite differs only in the tests that count instructions or
  allocations. The corpus differs in the two cases that count on a limit of 1,000,000 instructions, since fused
  instructions run one by one under a debugger. 1,650 random programs (17,423 lines) print the same.
- **Random requests** [S]: `fuzz.py vscode`, 18 runs of 14 s, 6 of them on Mono, 254,000 requests from about 1,600
  clients. 2,300 script calls ran meanwhile, all with the right result.

## Left as it is

- An exception of a C# function that is not a `ScriptRuntimeException` ends the script, and no debugger is told [S].
- Parameters are shown last to first, since that is the order of their stack slots [S].
- A client that is stopped at a breakpoint and does nothing keeps the script stopped, as intended. So does a page of
  the remote debugger that is closed: another client can go on there [C].
- The page of the remote debugger is a Flash file. No current browser runs it, so nobody has a client for that
  debugger today [C].

## Not run

Unity, IL2CPP, Windows, macOS, and VS Code itself. The extension compiles and packs, and its configuration provider
gave the expected settings against a stub of the editor's API [S].
