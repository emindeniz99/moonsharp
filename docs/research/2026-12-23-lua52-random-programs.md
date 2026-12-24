# Random Lua programs against Lua 5.2.4

Measured on 2026-12-23 on branch `fix/random-programs`, from `393e2a7` [C]. Generated programs ran on Lua 5.2.4
(built from source) and on MoonSharp with `UseLuaErrorLocations`, from source and from the bytecode of
`string.dump`. Every value a program prints was compared. The generators, the harness and the commands are in
[src/DevTools/Research/Lua52/programs](../../src/DevTools/Research/Lua52/programs).

| Programs | Count | What they contain |
|---|---:|---|
| `programs.py` | 20,330 | Nested functions, closures over loop variables, goto, varargs, metamethods, coroutines, errors through several levels |
| `kinds.py` meta | 7,500 | One metamethod or raw operation per line, on tables that share metatables |
| `kinds.py` order | 2,750 | Calls that log themselves in every position of a statement |
| `kinds.py` va, scope, loadp | 8,250 | Varargs and result counts; shadowed locals and captures; `load` with modes and environments |
| `kinds.py` constfold, forloop, lexprog | 4,500 | Operator chains on constants and on variables; loop ranges; numerals, strings and comments |
| Programs with one or two changed tokens | 40,000 | Only whether `load` accepts them, and the line of the message |

Bytecode and source gave the same output, except for one thing: a dump does not keep the name of its chunk, so
`load(string.dump(f))` reports errors at `(load):1:`, where Lua keeps the name `f` was loaded with.

## Fixed

Each has a test in `Lua52ProgramTests`; [MIGRATING.md](../MIGRATING.md) says who can notice.

| Script | Lua 5.2 | Before |
|---|---|---|
| `for i = 1, 3 do function t.f() end end` | 3 rounds | 1 round, or "stack overflow" |
| `::top:: local z = n  fs[n] = function() return z end  goto top` | each closure its own `z` | all share the last `z` |
| `setmetatable(a, { __call = a }) a()` | error | the process ended (stack overflow in C#) |
| `string.format("%s", v)`, `v`'s `__tostring` not callable | error | `NullReferenceException` |
| `{ f(), x = g() }` | `f`, then `g` | `g`, then `f` |
| `for i = f(), g(), h()` | `f`, `g`, `h` | `g`, `h`, `f` |
| `n(f(), f())`, `f` returns nothing | 1 argument | 0 arguments |
| `return g(), f()`, `f` returns nothing | first value of `g` | all values of `g` |
| `#{ nil, 2, f() }`, `f` returns nothing | 2 | 0 |
| `{ [f()] = 1 }`, `f` returns `"k", 2` | the key is `"k"` | the key is the pair |
| `error("", 2)` in a function that C# called | `""` | `"t:1: "`, with `UseLuaErrorLocations` |

## Owner questions

Both stay as they are for now (2026-12-23, the lead session's proposal to the owner, who had not decided) and are
explained to script authors in [lua-differences.md](../lua-differences.md).

Both change what an existing script does without an error, so they are not changed here.

1. **`{ ..., n = 3 }` keeps every value of `...`.** Lua cuts a call or `...` to one value unless it is the last
   field; MoonSharp checks only whether it is the last positional one. A script that builds
   `{ ..., n = select("#", ...) }` works on MoonSharp and loses values on Lua. The fix is one condition in
   `TableConstructor` (the last positional value must also come after the last named field).
2. **A single assignment evaluates its value first.** In `out[#out + 1] = walk(child)`, where `walk` appends to
   `out` too, Lua computes the index before the call, so the store overwrites what `walk` appended. MoonSharp
   computes it after the call. The same holds for `t[f()] = g()` and for `cur.x = f()` where `f` changes `cur`.
   [2026-12-23-single-assignment.patch](2026-12-23-single-assignment.patch) follows Lua where a call is
   involved. `t[n] = f()` with an upvalue `t` and a global `n` then takes 175 ns instead of 122, and
   `a.b.c = f()` 130 instead of 114.

## Left as they are

- `function(a, ) end`, `function(..., a) end` and `function(a) ) end` load; Lua rejects them. So do `3x` and
  `1..2` ("malformed number" in Lua). Rejecting them would stop scripts that run today.
- The text of syntax errors: "unexpected symbol near" where Lua says "'do' expected near", and no "(to close ...
  at line n)" in some messages. A `break` outside a loop is reported at its own line, in Lua at the end of the block.
- A numeric `for` adds the step to the counter. Lua 5.2 first subtracts one step from the start, so with huge,
  tiny, infinite or NaN values the number of rounds differs, and `for i = -0, 1` starts at `-0`, not `0`.
- `i + f()`, where `f` changes the local `i`: Lua reads the register of `i` after the call. MoonSharp reads it
  before, and Lua's manual leaves the order open.
- `__call` can be a table that has `__call` itself; Lua wants a function there.
- `{ t.a, b = t.b }` with an `__index` function that has side effects runs `t.b` first. Only a call written in
  the constructor makes the compiler keep the order.
- Known before: number text, the line of a failing comparison, `pairs` order, tail calls that keep their frame.
