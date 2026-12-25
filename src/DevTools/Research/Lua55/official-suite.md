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
| `calls.lua` | stops | 217 | `debug.getinfo(1, 't').extraargs`: the debug library does not have it |
| `closure.lua` | does not end | 48 on | Waits in a loop for the collector to clear a weak table; .NET's collector decides when |
| `coroutine.lua` | stops | 249 | `debug.getinfo(2).what` inside a `__close` handler that an error runs: "C" in Lua, where `pcall` is the caller by then; here the function that failed |
| `db.lua` | stops | 16 | `debug.gethook`: no hooks in the debug library |
| `errors.lua` | stops | 264 | `debug.upvalueid` gives a number here, and Lua a light userdata, which `debug.setuservalue` refuses by that name |
| `files.lua` | stops | 34 | `io.stdin.close()` without a file is an error in Lua; here a file function knows its file |
| `gc.lua` | stops | 33 | `collectgarbage("param", ...)` does not keep parameters: the collector is .NET's |
| `gengc.lua` | stops | 122 | Checks which objects a minor collection frees |
| `goto.lua` | passes | | |
| `heavy.lua` | ends the process | | Fills the memory until an allocation fails; without `Script.MemoryLimit` that is .NET's `OutOfMemoryException`. Not part of `all.lua` |
| `literals.lua` | stops | 71 | `"\u{1FFFFF}"`: a string is UTF-16 here, so a code above `10FFFF` is a syntax error |
| `locals.lua` | stops | 514 | `debug.getinfo(2).name` inside `__close` |
| `main.lua` | not run | | Tests the stand-alone `lua` program and its options |
| `math.lua` | passes | | |
| `nextvar.lua` | passes | | |
| `pm.lua` | stops | 102 | The suite rewrites a pattern with `utf8.charpattern` for UTF-8 bytes; here that pattern matches one character of a UTF-16 string |
| `sort.lua` | stops | 22 | `collectgarbage("count")` has to grow by the size of `table.create(N)`: memory is counted by the limit, not reported there |
| `strings.lua` | stops | 102 | `string.char(256)` is an error in Lua; here it is a character, because a string holds UTF-16 units ([lua-differences](../../../../docs/lua-differences.md#lua-55-mode)) |
| `utf8.lua` | stops | 134 | `"\u{110000}"`, as in `literals.lua` |

15 of 32 files pass, 15 stop at a check (`vararg.lua` by chance: it passed in the last two runs), one does not end and one
ends the process. `official-suite.py` runs the files and compares with `official-suite.txt`, which has "passes" or the line of
the stop for each: a file that passed must pass, and a stop must stay where it is until `--update` writes the list anew
(`tools/quick-check.sh` runs it; 15 seconds). It leaves out `vararg.lua`, `closure.lua`, `heavy.lua`, `main.lua` and `all.lua`,
and lets `load` take a dump (`MS_DUMPS=1`), which a script may not by default.

The table is that of the fourth run, on 2026-12-25 on the branch `fix/lua55-small-2`, with register code and
without; the third, on `fix/lua55-small`, had `goto.lua` stopping at 321, `math.lua` at 312, `calls.lua` at 212 and
`errors.lua` at 254; the first, on 2026-12-24, had `events.lua` stopping at 475, and the second had `nextvar.lua` stopping at 121,
`coroutine.lua` at 184, `errors.lua` at 175 and `strings.lua` at 200.

## What is behind each stop, and what a repair would cost

For this list `assert` was replaced by a function that prints the line of a failed check and goes on, so a file runs
until an error ends it. "Checks" are the failed ones on that way; a file with a few may hide more behind the error
that ends it. `goto.lua` and `math.lua` were two of the three that one repair would let pass, and pass now; the third is
`attrib.lua`.

| File | Checks | What is behind them | Price |
|---|---|---|---|
| `attrib.lua` | 1 | `require`'s message lists `package.path` and not `package.cpath` | 3 lines, but it would list a search for C libraries that nothing does, and the check compares the whole text, so no sentence can say so. Left as it is |
| `strings.lua` | 2 | `string.char(256)`; `%p` of two equal long strings | On purpose; and a string has no address |
| `pm.lua` | 4 | Three match UTF-8 bytes with `utf8.charpattern`; one is `%p` | On purpose: a string is UTF-16 |
| `literals.lua`, `utf8.lua` | | A code point above `10FFFF` ends the compilation | On purpose |
| `gengc.lua`, `closure.lua` | 1 | What a collection frees, and when | .NET's collector decides |
| `gc.lua` | 2, then an error at 249 | `collectgarbage("param", name)` does not give back what was set; then a table with weak keys | 10 lines for the first; the second is the collector's |
| `sort.lua` | 3, then an error at 83 | `collectgarbage("count")` after `table.create` (2), the text "table overflow", then `table.unpack(0)` with a metatable for numbers | Memory is counted by the limit, not reported; numbers take no metatable |
| `vararg.lua` | 0 or 1 | 594 bytes a call for `...v` | Not building the table when only `v[i]` and `#v` read it: a change to the compiler |
| `coroutine.lua` | 1, then `debug.sethook` at 410 | `debug.getinfo(2).what` inside `__close` after an error | Needs hooks to get further |
| `locals.lua` | 5, then `debug.sethook` at 842 | What `__close` handlers see after an error (4), `debug.getinfo(2).name == "pcall"` among it: here the function that failed is still the caller; "in metamethod 'close'" in a traceback (1) | The first is how an error unwinds here; then hooks |
| `db.lua` | from line 16 | Hooks, then `debug.getlocal` and `setlocal` | A feature each |
| `files.lua` | 1, then an error at 43 | `io.stdin.close()` without a file; then `getmetatable(io.stdin).__name` | A file would need a metatable that scripts see |
| `calls.lua` | 5, then an error at 425 | `debug.getinfo(1, "t").extraargs`; a chain of more than 15 `__call` is "'__call' chain too long" (here 100 are followed, by a call and by `pcall`, and a longer one is "attempt to call a table value"); `debug.getinfo(f).source` of `load(s, "modname")`; `string.dump` of a function with upvalues | A few lines each but the last, which is refused on purpose |
| `errors.lua` | 14 less the two of `FILE*` in a wrong argument, which are repaired and not counted again; then an error at 663 | A light userdata (1); the metatable of a file (1); `?:?:` for a function without debug information (2); the name in `t:bbb()` after many constants, "bad self" and "'table.sort'" in three messages; the length of a chunk name in a message (2); the line of an error inside a statement of several lines (3) | One by one, and the file passes only with all of them |

## With the register engine on and off

On `fix/lua55-small` 14 files end without an error with each engine (the 13 and `vararg.lua`), and the output of each file
is the same but for the depth in `cstack.lua` and random numbers that `constructs.lua` and `nextvar.lua` print. The first
comparison, the same run on 2026-12-25 with the two engines, `REGISTER_VM=1` and `REGISTER_VM=0`, on the branch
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
- `coroutine.isyieldable(co)` takes its argument, and is false inside a function that `string.gsub` or `table.sort` calls;
- a metamethod that is no function is named: "attempt to call a number value (metamethod 'add')";
- `tostring` refuses a `__tostring` that returns no string; `%s` and `print` use `__name` as `tostring` does;
- `string.format` takes repeated flags and says "invalid format (too long)" from 21 characters on;
- `coroutine.close(co)` inside the `__close` handler that the same close runs answers true (Lua ends the handler there);
- the iterator of `ipairs`, called by hand, counts beyond 32 bits;
- `pcall` and `xpcall` follow a `__call` that is a table with a `__call`, as a call does;
- `global _ENV` is no error, and the first global that is used after it is, by its name;
- "number (field 'huge') has no integer representation" names the variable;
- the string `__name` of a table's metatable is its type in the messages of operators, comparisons, `for` and wrong
  arguments, and a file is a `FILE*` there;
- `debug.getlocal` and `debug.setlocal` exist, for the named locals (`db.lua` still stops before it gets to them, at `debug.gethook`).

And one in both modes, with a unit test: a `coroutine.resume` that is refused ("cannot resume non-suspended
coroutine") left the coroutine marked dead, so after `coroutine.resume(coroutine.running())` the main
coroutine was no longer the main one.
