# A debugger for the JavaScript engine

`Engine/Debugger.cs` stops a script and looks at it; this folder has the server for an editor: the Debug Adapter Protocol over a socket on this machine only.

```csharp
var engine = new Engine();
engine.StartDebugger(4711);      // before the scripts are read, and only in a development build: who can connect can run any code in the game
engine.WaitForDebugger(10000);   // if the first lines matter
engine.Run(text, "game/main.ts"); // the editor finds its file by the end of the path
```

Breakpoints with conditions and columns, steps over, into and out, pause, stops at uncaught or all errors, call stack, variables of the function, of the functions around it, of the scripts and the
global object, expressions in a frame, new values for variables and properties. `Dispose` closes the port.

## The way of the Lua engine, and what it costs

- **A breakpoint is a trap in the code**: the instruction where a statement starts gets another opcode. Nothing is asked per instruction. Before that, an
  attached debugger made a Lua script 6 to 12 times slower ([measured](../../../../../docs/research/2026-12-24-debugger-traps.md)). Lua's loop reads a copy of the code. Here the trap is written
  into the code itself: a function that is already running then sees a new breakpoint, and the loop needs no second array. The instruction that was there has a copy in an island behind the code of
  the function, with a jump back. The trap is one of the rare instructions that the loop hands to `Outside`, so the loop knows nothing of it. (With a `case` for it the loop needed 0.8 to 2% more.)
- **Only the script's thread writes traps.** The server leaves a wish. The script reads it where it looks after its limits anyway (every 16,384 jumps back and calls) and where the host calls it.
- **The server's thread never touches the script.** A stopped script waits in the debugger and answers the questions itself. One lock; the client gets the answer to "continue" before the next stop.
- **Lessons that are taken over:** a pause waits for the next statement, not the next instruction, or a new value for a variable is lost; long texts and lists are cut, or a stop sends 20 MB;
  the thread of the server gets no memory from IL2CPP while a script allocates without a pause, so the script waits for a request that is being read (`GivesWay`);
  a client that vanishes, sends nonsense or does not read must not hold the script; the first header must be `Content-Length`, since a web page can send a request to the port; a condition that
  fails stops, so that somebody looks at it; the time of a stop does not count for the time limit.

## What JavaScript adds

- **`let` in blocks.** A register has many variables one after the other. The compiler writes down which name has it from where to where, if there is a debugger; else nothing.
- **Closures** hold only what they use, some of it as a value (`Values`), the rest as cells. So a frame shows the variables of the functions around it that this function uses, and no others.
  A variable that the closure holds as a value has a copy in each closure: a new value set in one place is not seen in the others.
- **Generators and async functions** leave their frame and come back in another one, at another depth. A step over `await` has to find the same call again: it knows the call by its `Generator`
  and not by its depth.
- **Uncaught** is a guess at the time of the throw: a `finally` and the end of a `for-of` catch nothing, and an async function turns the error into a rejected promise, which somebody can
  wait for already or not.
- **.ts files** need no source map. The compiler reads TypeScript itself, so places are those of the file that the author wrote.
- **Several statements on a line** are usual. Steps go by statement, a breakpoint for a line is the first statement on it, or the one at a column.
- **`debugger;`** is a stop that is always set, and nothing without a debugger.

A game starts it with `engine.StartDebugger(port)`. The debugger has to be there before the scripts are compiled, because the names of variables and the starts of statements are only written down then. An editor can
connect at any time after that.

## What it costs

Instructions (callgrind, NativeAOT x64, `games FILE 1 0.5`), 2026-12-25, against the commit before the debugger:

| | the loop (`Run`) in `games.js` | in `more.js` | the whole program |
|---|---:|---:|---:|
| before | 104,297,222 | 205,008,817 | 171,144,657 and 253,455,916 |
| no debugger | 104,297,222 | 205,008,817 | 171,077,654 and 253,446,529 |
| a debugger that never stops | 104,585,222 | | 176,245,660 |

Without one, these ask whether there is one, two instructions each: a call from C#, the look after the limits every 16,384 jumps, a new error, a job of a promise, `yield` and `await`, and the
compiler at each statement. The debugger and its server are not in a program that makes none: the core has 2.4 KB more NativeAOT code, and as an IL2CPP program nothing of the two is left (x64, Unity 6000.0, stripping
High). With them, and the sockets and threads that they bring, it is 377 KB more as NativeAOT code, and 540 KB of code and 65 KB of metadata more with IL2CPP.

A step into or a pause puts a trap on every statement of all files until the next stop, a step over or out only on the functions that are running. A condition is compiled each time that it is asked.

## Known gaps

- The extension for VS Code is a description without code: it does not ask for the port, which stands in `launch.json`.
- One runtime for a server. No code from `new Function` or `eval`: it runs without stops.
- A frame shows only those variables of the functions around it that its function uses, and one that a closure holds as a value has a copy in each closure.
- A step out of an async function that has waited goes to the function that awaits it, if that one waits already; else the script runs on.
- "Uncaught" is a guess for an async function that throws before its first `await`: only a `try` around the call counts, not a `.catch` that comes later.
- The texts of all files stay in memory for the life of the runtime, and a stop inside a function that C# called is a stop of the whole game.

## A line while the game runs

`evaluate` without a `frameId`, from the debug console, and `completions` are answered also while no script is stopped: `Engine.Tick` runs what has come, between two scripts. [ScriptConsole.cs](ScriptConsole.cs) does it,
also for the console in the game ([Unity/Console](../Unity/Console/JsConsole.cs)). A result has no children to open then. A host that has a `Runtime` and no `Engine`, as the one of the tests, answers as before that the script
is not stopped. Completion reads properties and asks getters of C#, but none of a script.

## Tests

- `Tests/vscode.sh VSCODE VSIX PROGRAM...`: VS Code itself, without a screen, with the extension that `Unity/vsix.sh OUT.vsix` builds: a configuration in `launch.json`, breakpoints in a `.js` and a `.ts`
  file, the buttons for steps, a watch, a new value, the Debug Console. 15 checks, on Linux with 1.151.1 and with 1.60.0, the oldest that the extension names. About 10 seconds.
- `Tests/debugger.py PROGRAM...`: 118 checks over the socket, on .NET, NativeAOT and IL2CPP (Unity 6000.0, stripping High).
- `Tests/debugger-forms.py OUT PROGRAM...`: 1,310 stops, by steps, breakpoints, conditions and errors, in lines that use the instructions that do much at once: `[a, b] = ..`, pairs in `for`, `push`, `charCodeAt`, `Math`, `x & 255`.
  A line for each stop, with the stack and the variables, as the engine wrote it before it had these instructions: `Tests/debugger-forms.txt`. **After a new instruction** that jumps, skips others or reads the next one,
  add a line that begins with it: at a stop the instruction runs as a copy in another place, and a jump over the ones behind it goes wrong there.
- `Tests/debugger-fuzz.py SECONDS SEED PROGRAM...`: random requests from clients that come and go, while a script runs that knows its right results.
- `JS_DEBUG=step Tests/check.sh PROGRAM...`, also `over`, `out`, `look` and `on`: all files against Node with a debugger that stops at each statement.
