# The register engine

MoonSharp compiles each function to register code and runs that. Nine game programs take 0.58 of the time
that they took on the stack engine, the one before it, with Unity's incremental collector on, and 0.52 with it off (IL2CPP code on Linux x64, 2026-12-25,
[measured](../src/DevTools/Research/PageNumbers/results-2026-12-25.md)). On a phone, a Moto G Play (2024) with Android 14, they took 0.59
of the time as Lua 5.5 and 0.63 as Lua 5.2 (Unity 6000.3, release, High stripping, 2026-12-25). Results, errors and error positions are the same. A script's calls into
C# gain too: on the same phone a property takes 0.36 of the time, an instance method 0.72 and a method with a struct 0.83.

The stack engine is gone, and no option brings it back. `ScriptOptions.RegisterVm = false` is an error that says so: take the line out.
What its users have to do is in [MIGRATING.md](MIGRATING.md#the-stack-engine-is-gone), and what a host notices in
[MIGRATING.md, "Scripts run as register code"](MIGRATING.md#scripts-run-as-register-code).

## Limits

- **A function has 16,000 registers,** one for each local in all its blocks and for each value that waits, such as the
  arguments of a call. More is the syntax error "function or expression needs too many registers". Lua ends at 200 locals and 255 registers.
  A function can have any length.
- **Bytecode** holds register code and nothing else, which is checked at every load ([research](research/2026-12-24-checked-register-code.md)).

A debugger changes none of this: breakpoints, steps and a pause are of register code, which asks the debugger where its statements
start ([debugging.md](debugging.md#limits)).
