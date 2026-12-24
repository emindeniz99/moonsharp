# Random programs in every way the VM can run them

Measured on 2026-12-24 on branch `fix/fuzz-2026-12-24`, from `a14a943` [C]. The rewritten instruction loop
([2026-12-24-vm-instructions.md](2026-12-24-vm-instructions.md)) was compared with Lua 5.2.4, built from source, and with
itself: fused instructions with the original ones, and interrupted runs with uninterrupted ones. The generators, the tools and
a check of a minute are in [src/DevTools/Research/Lua52](../../src/DevTools/Research/Lua52/README.md).

**No wrong result was found in the fused instructions, in results without a tuple or in errors without an exception.** The
bugs found were next to them.

| What ran | Count |
|---|---:|
| Programs on .NET 8, each in up to ten ways | 71,400 |
| Programs on Mono 6.8, the same | 9,000 |
| Programs with changed tokens and characters, loaded and run | about 285,000 |
| Programs of Lua 5.2 with `LuauFeatures.All`, and the same rewritten in Luau's syntax | about 6,000 each |
| Statements in Luau's syntax next to their long form | 10,403 |

The ways: from source, from bytecode, without fused instructions, with fusion switched at random between instructions, in a
coroutine that `AutoYieldCounter` interrupts every 1 to 50 instructions, stopped by the interrupt handler at a random
instruction, with both stacks reallocated before every instruction, with wrong values in the free slots of the value
stack, and with C# functions between the program and what it calls. Results, error texts and positions with columns are
compared.

## Fixed

Each has a test; [MIGRATING.md](../MIGRATING.md) says who can notice. The library has its own note,
[2026-12-24-lua52-library-calls.md](2026-12-24-lua52-library-calls.md).

| Script | Lua 5.2 | Before |
|---|---|---|
| `a = setmetatable({}, {__call = 5}) a()` | "attempt to call global 'a' (a table value)" | "attempt to call a number value", without a position with `UseLuaErrorLocations` |
| `--=[ section ]=--` | a comment | "unfinished long comment" |
| `load` of a dump with one wrong byte | nil and a message | `NullReferenceException`, which no `pcall` catches |
| `{⏎ a = 1,⏎ [nil] = 2 }` with `UseLuaErrorLocations` | the line of the field | the line where the statement starts |
| `a .. "x" ..⏎ "y"`, `a` a table, with `UseLuaErrorLocations` | the line of the last `..` | that of the first |

## Can the tools find a bug?

Six bugs were planted in a copy of the VM: a reference kept over a push, a free slot read, NaN on the wrong side of a fused
`<=`, a metatable ignored by a fused read, upvalues left open by `return a, b`, and an error position off by one
instruction. The first four showed at once. The fifth needed programs that return several values from functions with
captured locals (`closures`), the last one statements over several lines (`BROKEN=1`). All six show now.

## Differences left as they are

- A field read at the end of a line has its own line, not that of the next token.
- `for i = a, b` reports the limit before the initial value when both are wrong, and evaluates the limit first unless a call
  is written in the range. An `__index` function with side effects can tell.
- `for v in t do`, `"\["`, a `__call` that is a callable table: they work only here
  ([lua-differences.md](../lua-differences.md#only-here)).
- Lua names the variable whose register an operand is in: after `x and v` or a `__concat` that returned a boolean it names one
  that is not the operand's. Here the message has no name.

Lua 5.2.4 is wrong itself when an `__le` yields and the left operand has none, or is a constant: it negates the result, or
crashes. The generators leave this out.

## Not covered

Unity and IL2CPP, a debugger that stops, hooks, coroutines that yield by themselves inside others, scripts on several
threads, and running a damaged dump, which can still end the process.
