# How a script runs: register code

MoonSharp compiles each function to register code and runs that. There is one engine, and no option chooses another.

Register code names the place of each value. `local c = a + b` is one instruction, "add register 0 and register 1 into register 2", as in the Lua
of the reference. MoonSharp 2 and 3 ran stack code, where the same line is four: push `a`, push `b`, add, store.

**How fast?** Nine game programs take 0.58 of the time that they took as stack code, with Unity's incremental collector on, and 0.52 with it off
(IL2CPP code on Linux x64, 2026-12-25, [measured](../src/DevTools/Research/PageNumbers/results-2026-12-25.md)). On a phone, a Moto G Play (2024) with
Android 14, they took 0.59 of the time as Lua 5.5 and 0.63 as Lua 5.2 (Unity 6000.3, release, High stripping, 2026-12-25). A script's calls into
C# gain too: on the same phone a property takes 0.36 of the time, an instance method 0.72 and a method with a struct 0.83. ARM64 servers and an
Apple M1 gave 0.61 to 0.67 ([measured](../tools/arm64/results/2026-12-25-games.md)). How MoonSharp compares with other Lua engines is in
[choosing.md](choosing.md#facts).

**You come from an older version?** Results, errors and error positions are the same. What a host can notice is in
[MIGRATING.md, "Scripts run as register code"](MIGRATING.md#scripts-run-as-register-code), and what to do with `ScriptOptions.RegisterVm = false`
and with stored bytecode in [MIGRATING.md, "The stack engine is gone"](MIGRATING.md#the-stack-engine-is-gone).

## From text to code

1. **The parser reads the text once** and makes a tree of the whole chunk: its functions, statements and expressions.
2. **The compiler goes through the tree once** and writes the register code of each function. The tree is garbage then.

Nothing stands in between, and nothing is made a second time when a function first runs. `Script.Dump` writes the code of step 2 to a stream,
so bytecode saves both steps. It is checked instead, instruction by instruction, because a damaged file must not do what no script can do
([safe-scripts.md](safe-scripts.md)). What a load takes, and how to have it done before the game ships: [game-start.md](game-start.md).

## Limits

- **A function has 16,000 registers,** one for each local in all its blocks and for each value that waits, such as the
  arguments of a call. More is the syntax error "function or expression needs too many registers". Lua ends at 200 locals and 255 registers.
  A function can have any length.
- **Bytecode** loads only in the version of MoonSharp that wrote it. Compile it again after an update.

A debugger changes none of this: breakpoints, steps and a pause are of register code, which asks the debugger where its statements
start ([debugging.md](debugging.md#limits)).
