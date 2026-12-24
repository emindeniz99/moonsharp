# The register engine

`ScriptOptions.RegisterVm` compiles each function to a second form of bytecode, register code. It runs game programs in about 0.7 of the
instructions of the stack engine, with the same results, errors and error positions. It is off by default.

```csharp
var script = new Script();
script.Options.RegisterVm = true; // before the first chunk is loaded
```

The stack code stays beside it, so a script needs more memory for its code, and the memory limit counts it.
What a host can notice is in [MIGRATING.md](MIGRATING.md#register-code-off-unless-a-host-asks-for-it).

## What still runs as stack code

- **Chunks from bytecode without register code,** or loaded by a script that has the option off. Bytecode made with the option on holds
  register code, which is checked at every load like the stack code beside it
  ([research](research/2026-12-24-checked-register-code.md)) and then runs.
- **Everything while a debugger is attached.** A function that runs when the debugger comes changes over at its next statement and stays
  stack code until it returns.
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
