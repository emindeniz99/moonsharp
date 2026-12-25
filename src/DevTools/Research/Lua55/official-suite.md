# The official test suite of Lua 5.5.1, file by file

`lua-5.5.1-tests.tar.gz` from <https://www.lua.org/tests/>, SHA-256
`da07b543872dc0bb2ff12aabd0c248578d78df3eb6b67efdc537a46d455c7f31` as published there. Run on 2026-12-24 with
`Lua52/msrun` on .NET 8, Linux x64, each file alone with a 60 second limit, from the suite's directory:

```sh
{ printf '_port = true _soft = true _nomsg = true '; cat math.lua; } > /tmp/math.lua
MS_BYTES=1 MS_STACK=1 LUA_LOCATIONS=1 LUA_VERSION=5.5 dotnet msrun.dll /tmp/math.lua
```

The three flags are those of the suite's portable run (`all.lua`); they go in front of the first line so that
line numbers stay. `MS_BYTES` reads the source one byte into each char, as the stock `lua` holds it (the files
have literals that are no UTF-8); `LUA_LOCATIONS` gives `chunk:line:` positions, which many checks read;
`MS_STACK` prints the calls that led to a failed `assert`. The stock `lua` 5.5.1 passes every file this way.

A file stops at its first failed check, so "stops at" names the first thing that differs, not the only one.
The suite's files are not changed and nothing in them is skipped.

| File | Result | Stops at | Reason |
|---|---|---|---|
| `api.lua` | passes | | Tests the C API through the test library `T`; without it the file skips itself |
| `big.lua` | passes | | |
| `bitwise.lua` | passes | | With `bwcoercion.lua` |
| `bwcoercion.lua` | passes | | |
| `code.lua` | passes | | Tests the bytecode through `T`; skips itself |
| `constructs.lua` | passes | | |
| `cstack.lua` | passes | | |
| `events.lua` | passes | | |
| `memerr.lua` | passes | | Needs `T`; skips itself |
| `tpack.lua` | passes | | |
| `tracegc.lua` | passes | | |
| `vararg.lua` | stops | 249 | By chance: `collectgarbage("count")` must not move over a call with a vararg table `...v`. The table is built here (594 bytes a call) and .NET reports allocation in steps of 8 KB, so the check passes or fails by where the step falls |
| `verybig.lua` | passes | | The portable run does the short part |
| `attrib.lua` | stops | 67 | The text of `require`'s "module not found" error lists the fork's search, not `package.path` and `package.cpath` |
| `calls.lua` | stops | 212 | `debug.getinfo(1, 't').extraargs`: the debug library does not have it |
| `closure.lua` | does not end | 48 on | Waits in a loop for the collector to clear a weak table; .NET's collector decides when |
| `coroutine.lua` | stops | 184 | `coroutine.close(co)` inside the `__close` handler that the same `coroutine.close(co)` runs: "cannot close a normal coroutine", where Lua closes it |
| `db.lua` | stops | 16 | `debug.gethook`: no hooks in the debug library |
| `errors.lua` | stops | 175 | "attempt to call a number value" for a `__add` that is no function: Lua adds `(metamethod 'add')` |
| `files.lua` | stops | 34 | `io.stdin.close()` without a file is an error in Lua; here a file function knows its file |
| `gc.lua` | stops | 33 | `collectgarbage("param", ...)` does not keep parameters: the collector is .NET's |
| `gengc.lua` | stops | 122 | Checks which objects a minor collection frees |
| `goto.lua` | stops | 321 | `global _ENV, a; a = 10`: the message names `_ENV`, Lua's names the variable `a` |
| `heavy.lua` | ends the process | | Fills the memory until an allocation fails; without `Script.MemoryLimit` that is .NET's `OutOfMemoryException`. Not part of `all.lua` |
| `literals.lua` | stops | 71 | `"\u{1FFFFF}"`: a string is UTF-16 here, so a code above `10FFFF` is a syntax error |
| `locals.lua` | stops | 514 | `debug.getinfo(2).name` inside `__close` |
| `main.lua` | not run | | Tests the stand-alone `lua` program and its options |
| `math.lua` | stops | 312 | "number (field 'huge') has no integer representation": the message does not name the variable |
| `nextvar.lua` | stops | 121 | The iterator of `ipairs` called by hand with `math.maxinteger` wraps to `math.mininteger` in Lua; an array index is an `int` here |
| `pm.lua` | stops | 102 | The suite rewrites a pattern with `utf8.charpattern` for UTF-8 bytes; here that pattern matches one character of a UTF-16 string |
| `sort.lua` | stops | 22 | `collectgarbage("count")` has to grow by the size of `table.create(N)`: memory is counted by the limit, not reported there |
| `strings.lua` | stops | 200 | `string.format("%p")` of two equal long strings must differ: a string has no address here |
| `utf8.lua` | stops | 134 | `"\u{110000}"`, as in `literals.lua` |

12 of 32 files pass, 18 stop at a check, one does not end and one ends the process. The table is that of the second run,
on 2026-12-25 (below); the first, on 2026-12-24, had `vararg.lua` passing and `events.lua` stopping at 475.

## With the register engine on and off

The same run on 2026-12-25 with the two engines, `REGISTER_VM=1` and `REGISTER_VM=0`, on the branch
`test/libraries-register`: the register engine (`b0048b0e`) merged with the batch that has the library repairs
(`e1421ca4`), and beside it that batch alone, which has no register engine.

| | Files that pass | Stops | Lines with a check before the stop |
|---|---|---|---|
| register code | 12 of 31 | the same 18 lines; `closure.lua` does not end | 1,318 of 3,673 |
| stack engine, same build | 12 of 31 | the same | 1,318 of 3,673 |
| the batch without the engine | 13 of 31 | the same, but `vararg.lua` passes (chance, see its row) | 1,320 of 3,673 |

`heavy.lua` and `main.lua` were not run. A "line with a check" is a line of the file with `assert` or a `check...(` call,
counted to the stop: a measure of how far a file gets, not a count of assertions that ran.

The whole output of each file is the same with the two engines, byte for byte, but for two lines:

- `cstack.lua`, "testing stack overflow in message handling" (`xpcall(loop, loop)` with a `loop` that calls itself):
  the count of calls before "error in error handling" is 131,135 with register code and 26,257 on the stack engine;
  Lua 5.5.1 prints 250,043. Each is the depth that the engine's stack allows, twice over; the check passes in all three.
- `constructs.lua` prints a random 0 or 1.

So the suite finds no difference in behaviour between the engines. What it found on the way, in both:
`assert(x)` allocates 64 bytes a call, and a function with `...v` builds the table at every call.

What the run found and the fork now does as Lua 5.5 does, each with a case in `library-cases.txt` or
`syntax-cases.txt`:

- `string.gsub` and `string.gmatch` do not match the empty string where the last match ended
  (`("a b cd"):gsub(" *", "-")` is `-a-b-c-d-`);
- `string.sub(s, math.mininteger, math.maxinteger)` is the whole string, and `("x"):byte(math.mininteger)`
  gives nothing;
- `error(23)` keeps the number;
- `return;;` is a syntax error: one `;` may follow a `return`;
- the message of a `goto` into the scope of a local has no "local";
- `coroutine.isyieldable(co)` takes its argument.

And one in both modes, with a unit test: a `coroutine.resume` that is refused ("cannot resume non-suspended
coroutine") left the coroutine marked dead, so after `coroutine.resume(coroutine.running())` the main
coroutine was no longer the main one.
