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

On 2026-12-25, on the branch `fix/lua55-official-suite`, each of the 14 files that stop was run to its end: the line that
stops it was commented out and the file run again, until nothing stopped it, once with the suite's `assert` and once with an
`assert` that prints the line and the lines that called it. So the list has every check that fails and not only the first.
Each was then run alone on `lua` 5.5.1 and here, with both engines. Hooks were given two empty functions for this, so that
a file gets past `debug.sethook`. Lines are those of the suite's files.

15 of 29 files pass, before and after: no file stops for one reason alone, except `attrib.lua`, and what is left in each is
either on purpose or has a price that the owner decides.

### Repaired on that branch, each with a unit test

| File, lines | What a script saw | Now |
|---|---|---|
| `files.lua` 552 to 561 | A file whose first line starts with `#` and not with `#!` was "unexpected symbol near '#'" for `loadfile`, `dofile` and `require` | The line is skipped, as `lua` does |
| `errors.lua` 427 to 431 | An error of a call over several lines had the first line of the expression (Lua 5.2's line) | A Lua 5.5 script gets the line where the arguments start |
| `coroutine.lua` 532, `locals.lua` 1050 | `error(111)` through `coroutine.wrap` arrived as the string `c:1: 111` (Lua 5.2's result) | A Lua 5.5 script gets the number |
| `db.lua` 260 | `debug.setlocal(-1, 1, v)` and `debug.getlocal(-1, 1)` answered nil | "level out of range" |
| `literals.lua` 88, 91, 104 to 107 | `"\x5"`, `'abc\u'` and `'\u{11'` were "unfinished string" | "hexadecimal digit expected", "'{' expected", "'}' missing" |

### On purpose, each with a row in [lua-differences](../../../../docs/lua-differences.md#lua-55-mode)

| File | Lines | Why |
|---|---|---|
| `attrib.lua` | 67 | `require`'s message lists no `package.cpath`: there are no C libraries. The one file that three lines would let pass; they would list a search that nothing does |
| `calls.lua` | 510 to 566, 582 | The format of real Lua's dump: its header, a dump cut short, strings that a dump holds once |
| | 599 | "too many returns" for 255 values in one `return`: a limit of Lua's instructions |
| `errors.lua` | 264 | `debug.upvalueid` gives a number, not a light userdata |
| | 309, 316 | A dump without debug information still has its lines and names here: `?:?:` in Lua |
| | 331 | `t:bbb()` in a function with more than 255 constants: "method 'bbb'" here, "field 'bbb'" in Lua, which cannot use its method instruction there |
| | 412 to 418 | A chunk name of more than 60 characters is cut in Lua's messages |
| | 432 | A `for ... in` whose value is no function: the line of `for` and "near 'for..in'" |
| | 724 to 743, 768, 778 | 500 locals, 500 values in an assignment, 255 upvalues, 260 arguments: Lua's limits of 200, 255 and 255. Nesting has a limit here too ("chunk has too many syntax levels") |
| `files.lua` | 24 with 80 | `load(s, name, "B")` is "invalid mode" in Lua 5.5; here a mode is asked for `t` and `b` |
| | 101, and 257 to 330 after it | A file left open is written out when .NET finalizes it, not at `collectgarbage()`, so the next reads see less |
| | 295 | More than 250 formats for `io.lines` |
| | 447 to 461 | The check looks for the local `(for state)` with `debug.getlocal` |
| | 479 | `close` after a `flush` that failed on `/dev/full` |
| | 552, 565 to 567 | Only in this run: `MS_BYTES` reads a byte order mark as three chars. From a file as a host loads it, the mark is skipped |
| | 598, 632 | `#` line and then a dump of real Lua; `"\27 return"` in mode `t` is "a binary chunk" in Lua and text here |
| | 710, 712 | `setvbuf("line")` |
| `coroutine.lua` | 478 | A weak table is cleared when .NET's collector has run |
| `locals.lua` | 544 | "in metamethod 'close'" in a traceback: the words of Lua 5.2 stay (decided) |
| `gc.lua` | 33, 34, then it does not end | `collectgarbage("param")`; from line 90 on the file waits for a `__gc`, which never runs |
| `gengc.lua` | 122 | What a minor collection frees |
| `sort.lua` | 22, 35, 41 | `collectgarbage("count")` after `table.create`; "table overflow" for a size of 2^31 - 1, which is a hint here |
| | 83 | `debug.setmetatable(0, mt)`: numbers take no metatable |
| `literals.lua` | 65 to 78 | A string is UTF-16: `"\u{7FF}"` is one char and no two bytes, and a code above `10FFFF` is a syntax error |
| | 85 to 122, the others | The text after "near" of a lexical error: Lua gives the token as far as it was read, `'"abc\x'`; here the escape, `'\x'`. An unfinished string says near what it started, not `near <eof>` |
| | 127, 128 | Letters outside ASCII are letters of a name |
| | 233 | `%p` of a string: no address |
| `strings.lua` | 102, 200 | `string.char(256)`; `%p` of two equal strings |
| `pm.lua` | 102, 160, 171, 448 | `utf8.charpattern` on UTF-16; `%p` |
| `utf8.lua` | 134, 192, 251 to 259 | Code points above `10FFFF` |
| `db.lua` | 286 to 295, 359 to 424 | `debug.getlocal` lists the named locals: no `(vararg)` at negative numbers, no `(temporary)`, `(C temporary)`, so the numbers of the others differ |
| | 587, 589, 724 to 740 | Every Lua function has `_ENV` as its last upvalue here, also one that reads no global: `debug.getupvalue(f, n + 1)` gives it and `nups` counts it. `debug.getinfo(f, "u")` of a C# function has no `nups` of its closure |
| | 434, 597 | `debug.setuservalue(io.stdin, 10)` is an error, not nil; a C# function has no upvalue `""` |
| | 77 | `short_src` of a long chunk name, as `errors.lua` 412 |
| | 750, 753 | `debug.traceback(co, nil, 1)`: level 0 of a waiting coroutine is its function here and `yield` in Lua, so level 1 is empty |
| | 892 to 904 | The name of a metamethod's frame in `debug.getinfo` (decided: nil) |

### For the owner: what it would cost

| File, lines | What | Price, and who would notice |
|---|---|---|
| `db.lua` 16 to 57, 219 to 222, 308 to 328, 365 to 381, 491 to 530, 603 to 701, 784 to 808; `coroutine.lua` 413; `locals.lua` 625, 627, 842 on | **Hooks:** `debug.sethook` and `gethook` (line, call, return, count), and `activelines` with them | The largest. Call, return and count can sit where the debugger and the instruction limit already look, at no cost while no hook is set; a line hook needs the line of each instruction as Lua counts lines, which the compiler does not record (`else`, `end`, expressions over lines). A coverage tool and a profiler written in Lua need it; a host has the debugger and the limits. Days, and a sandbox question: a hook sees every call of the script |
| `files.lua` 34, 43; `errors.lua` 368; `calls.lua` none | **A metatable for files:** `getmetatable(io.stdout)` with `__name`, `__index`, `__close`, `__gc`, `__tostring`; then `io.stdin.close()` without a file is an error | A day. One table for all files of a script, as in Lua, so a script can add a method to every file or take one away, also for the files of other scripts' code in the same `Script`: a host that hands out files decides whether it wants that. A library that adds methods to files, or asks `getmetatable(f) == getmetatable(io.stdout)`, needs it |
| `calls.lua` 425 to 492 | **`string.dump` of a function with upvalues:** Lua dumps it and the loaded function has fresh upvalues; here it is refused | Half a day in the dump and the loader, nothing in the loop. Serializers that send functions meet it. The refusal was chosen so that no function silently loses its variables |
| `locals.lua` 858 to 1028 | **A `__close` handler that yields** | In the roadmap already: the handler is called as a metamethod, across a C# frame. Needs the close of a block to become resumable; days, in both engines |
| `coroutine.lua` 249; `locals.lua` 480 to 514 | **Unwinding before `__close`:** inside a handler that an error runs, `debug.getinfo(2)` is `pcall` in Lua and the failed function here | Changes when frames are taken off in both engines. Nobody but a debugger written in Lua sees it. Not worth it |
| `errors.lua` 636, 640 | **An error in a message handler calls the handler again**, until "C stack overflow" | A loop in `xpcall`'s error path with a depth limit; an hour. A handler that fails once and works the second time would now work; one that always fails is called until Lua's limit of nested calls instead of once |
| `calls.lua` 229 to 237 | **A chain of more than 15 `__call`** is "'__call' chain too long" | Five lines where a call that is no function is resolved, outside the loop. A chain of 16 to 100 that works today would fail |
| `calls.lua` 212, 217 | **`extraargs`** in `debug.getinfo(1, "t")` | A count in every frame, written at each call through `__call`: the one item that costs the call path. Not worth it |
| `calls.lua` 344 | **`debug.getinfo(f).source` of a chunk of `load`:** the name as given (`modname`), or the code itself; here `=[string "modname"]` | A few lines in `debug.getinfo`. A tool that tells files by a leading `@` sees no change; one that prints `source` prints the code of a chunk without a name |
| `errors.lua` 380, 384 | **"calling 'sub' on bad self"**, and the name of a function that the caller holds in a local (`'table.sort'` in Lua, the local's name here) | The first: seven places that write "bad argument", an hour, and tests of hosts that compare the text. The second needs a search of the loaded modules for the function, as Lua does, on the error path only |
| `locals.lua` (found beside it) | **A coroutine that dies of an error keeps its `<close>` variables open** until `coroutine.close` in Lua; here they close at the error | On purpose so far (a row in lua-differences): what Lua does loses the close when a script forgets `coroutine.close` |

What to do first: the metatable for files, then `string.dump` with upvalues. Both are things a library can ask for, and neither
touches the instruction loop. Hooks are the
largest gap and the only one that tools in Lua are built on, but they are days and a decision about the sandbox, so they
come third and with a plan of their own.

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
