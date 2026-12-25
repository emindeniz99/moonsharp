# A debugger for the JavaScript engine

`Engine/Debugger.cs` stops a script and looks at it; this folder has the server for an editor: the Debug Adapter Protocol over a socket on this machine only.

## The way of the Lua engine, and what it costs

- **A breakpoint is a trap in the code**: the instruction where a statement starts gets another opcode, and the loop has one more `case`. Nothing is asked per instruction. Before that, an
  attached debugger made a Lua script 6 to 12 times slower ([measured](../../../../../docs/research/2026-12-24-debugger-traps.md)). Lua's loop reads a copy of the code. Here the trap is written
  into the code itself and the opcode kept beside it: a function that is already running then sees a new breakpoint, and the loop needs no second array.
- **Only the script's thread writes traps.** The server leaves a wish. The script reads it where it looks after its limits anyway (every 16,384 jumps back and calls) and where the host calls it.
- **The server's thread never touches the script.** A stopped script waits in the debugger and answers the questions itself. One lock; the client gets the answer to "continue" before the next stop.
- **Lessons that are taken over:** a pause waits for the next statement, not the next instruction, or a new value for a variable is lost; long texts and lists are cut, or a stop sends 20 MB;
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
