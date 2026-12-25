# The register engine

MoonSharp compiles each function to a second form of bytecode, register code, and runs that. Nine game programs take 0.72 of the time
that they take on the stack engine, the older one, with Unity's incremental collector on, and 0.65 with it off (IL2CPP code on Linux x64,
[measured](research/2026-12-24-register-engine-plan.md#the-way-to-the-default)). On a phone, a Moto G Play (2024) with Android 14, they take 0.59
of the time as Lua 5.5 and 0.63 as Lua 5.2 (Unity 6000.3, release, High stripping, 2026-12-25). Results, errors and error positions are the same. A script's calls into
C# gain too: on the same phone a property takes 0.36 of the time, an instance method 0.72 and a method with a struct 0.83.

One option turns it off, if a script behaves differently or its code must take less memory:

```csharp
var script = new Script();
script.Options.RegisterVm = false; // before the first chunk is loaded

Script.DefaultOptions.RegisterVm = false; // or for every script created from now on
```

Please report a script that needs this.

The stack code stays beside it, so a script needs more memory for its code, and the memory limit counts it.
What a host can notice is in [MIGRATING.md](MIGRATING.md#scripts-run-as-register-code).

## What still runs as stack code

- **Chunks from bytecode without register code,** or loaded by a script that has the option off. Bytecode made with the option on holds
  register code, which is checked at every load like the stack code beside it
  ([research](research/2026-12-24-checked-register-code.md)) and then runs.
- **Everything while a debugger steps through instructions,** with the `ByteCodeStep` actions that a debugger of your own
  can answer with; the two debug servers do not. A function that runs then changes over at its next statement and stays stack
  code until it returns. A step through statements, a pause and a debugger that comes in the middle of a run change nothing:
  register code asks the debugger where its statements start.
- **A function with a breakpoint that register code cannot stop at:** one on a line where none of its statements starts, as
  `else`, `repeat`, or the `end` of an `if` or of a `do` block. With any other breakpoint the function stays register code.
- **A function with one of these.** Only that function: the ones inside it and around it keep their register code.

| In the function | Example |
|---|---|
| A call or `...` as the last positional value, with named fields after it that are not constants | `{ f(), x = g() }` |
| A call as an index, in an assignment with several targets | `a, t[f()] = 1, 2` |
| Several indexes at once | `x[1, 2] = 3` |
| More than about 120 arguments in one call | |
| More than 100 variables in one `for ... in` | |
| Blocks or expressions nested about 100 deep | |
| More than 32,767 instructions, such as a file with a very long table | |
| Parameters after `...`, which only the Lua 5.2 of MoonSharp takes | `function(..., a)` |
| An environment of its own, from `Script.LoadFunction` with a table | |

The test `RegisterVm_TheFunctionsThatStayStackCode` holds this list: it fails when a program of the test suite needs another reason.
