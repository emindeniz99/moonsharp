# The register engine

MoonSharp compiles each function to register code and runs that. Nine game programs take 0.58 of the time
that they take on the stack engine, the older one, with Unity's incremental collector on, and 0.52 with it off (IL2CPP code on Linux x64, 2026-12-25,
[measured](../src/DevTools/Research/PageNumbers/results-2026-12-25.md)). On a phone, a Moto G Play (2024) with Android 14, they take 0.59
of the time as Lua 5.5 and 0.63 as Lua 5.2 (Unity 6000.3, release, High stripping, 2026-12-25). Results, errors and error positions are the same. A script's calls into
C# gain too: on the same phone a property takes 0.36 of the time, an instance method 0.72 and a method with a struct 0.83.

One option turns it off, if a script behaves differently:

```csharp
var script = new Script();
script.Options.RegisterVm = false; // before the first chunk is loaded

Script.DefaultOptions.RegisterVm = false; // or for every script created from now on
```

Please report a script that needs this.

No stack code is made beside it, so a script loads in half the time that it took with both, and its code holds half the memory
([measured](MIGRATING.md#a-load-makes-register-code-alone-and-a-dump-holds-nothing-else)). What a host can notice is in [MIGRATING.md](MIGRATING.md#scripts-run-as-register-code).

## What still runs as stack code

- **Everything of a script that has the option off,** but bytecode with register code. Bytecode made with the option on holds register code and
  nothing else, which is checked at every load ([research](research/2026-12-24-checked-register-code.md)) and runs as such in every script.
  Bytecode made with it off loads only where it is off.
- **Nothing for a debugger.** Breakpoints, steps, a pause and a debugger that comes in the middle of a run change nothing:
  register code asks the debugger where its statements start ([debugging.md](debugging.md#limits)).
- **A chunk with a function of more than 16,000 registers,** one for each local in all its blocks and for each value that waits, such as the
  arguments of a call. Lua refuses it, because it takes 200 locals and 255 registers. A function can have any length.
