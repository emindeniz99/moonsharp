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
| `memerr.lua` | passes | | Needs `T`; skips itself |
| `tpack.lua` | passes | | |
| `tracegc.lua` | passes | | |
| `vararg.lua` | passes | | |
| `verybig.lua` | passes | | The portable run does the short part |
| `attrib.lua` | stops | 67 | The text of `require`'s "module not found" error lists the fork's search, not `package.path` and `package.cpath` |
| `calls.lua` | stops | 212 | `debug.getinfo(1, 't').extraargs`: the debug library does not have it |
| `closure.lua` | does not end | 48 on | Waits in a loop for the collector to clear a weak table; .NET's collector decides when |
| `coroutine.lua` | stops | 249 | `debug.getinfo` inside `__close` (`what == "C"`) |
| `db.lua` | stops | 16 | `debug.gethook`: no hooks in the debug library |
| `errors.lua` | stops | 65 | Wording of a syntax error: `near '<eof>'` where Lua writes `near <eof>`, and "unexpected symbol" for a missing `}` |
| `events.lua` | stops | 475 | `debug.setmetatable(10, mt)`: numbers have no metatable here |
| `files.lua` | stops | 34 | `io.stdin.close()` without a file is an error in Lua; here a file function knows its file |
| `gc.lua` | stops | 33 | `collectgarbage("param", ...)` does not keep parameters: the collector is .NET's |
| `gengc.lua` | stops | 122 | Checks which objects a minor collection frees |
| `goto.lua` | stops | 30 | The message for a `goto` into the scope of a `global *` |
| `heavy.lua` | ends the process | | Fills the memory until an allocation fails; without `Script.MemoryLimit` that is .NET's `OutOfMemoryException`. Not part of `all.lua` |
| `literals.lua` | stops | 71 | `"\u{1FFFFF}"`: a string is UTF-16 here, so a code above `10FFFF` is a syntax error |
| `locals.lua` | stops | 514 | `debug.getinfo(2).name` inside `__close` |
| `main.lua` | not run | | Tests the stand-alone `lua` program and its options |
| `math.lua` | stops | 312 | "number (field 'huge') has no integer representation": the message does not name the variable |
| `nextvar.lua` | stops | 121 | The iterator of `ipairs` called by hand with `math.maxinteger` wraps to `math.mininteger` in Lua; an array index is an `int` here |
| `pm.lua` | stops | 256 | "invalid capture index %2 in replacement string": the message here is shorter |
| `sort.lua` | stops | 22 | `collectgarbage("count")` has to grow by the size of `table.create(N)`: memory is counted by the limit, not reported there |
| `strings.lua` | stops | 171 | `string.format("%p")`: no pointers |
| `utf8.lua` | stops | 134 | `"\u{110000}"`, as in `literals.lua` |

12 of 32 files pass, 18 stop at a check, one does not end and one ends the process.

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
