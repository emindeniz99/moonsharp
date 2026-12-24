# Random library calls against Lua 5.2.4

Measured on 2026-12-24 on branch `fuzz/strings`, from `a14a943` [C]. Generated calls of `string`, `table`, `math`,
`bit32`, `os.date`, `os.time` and the base library, and number and string literals, ran on Lua 5.2.4 (built from
source, x86-64) and on MoonSharp with `UseLuaErrorLocations`. The generator and the commands are in
[src/DevTools/Research/Lua52](../../src/DevTools/Research/Lua52/README.md#random-library-calls).

After the fixes, 1,500,000 calls (15 seeds) on .NET 8 and 300,000 (6 seeds) on Mono 6.8 showed only the
differences below. About one call in nine ends in an error, whose message is compared too.

## Fixed

Each has a test in `Lua52LibraryTests`; [MIGRATING.md](../MIGRATING.md) says who can notice.

| Script | Lua 5.2 | Before |
|---|---|---|
| `pcall(error, "m", 5e-324)` | `false m` | the process ended (`IndexOutOfRangeException`) |
| `tonumber("1" .. ("0"):rep(2000) .. "e-2000")` | 1 | 0 |
| `0x.C6AcbfEe77C0CAfEeb9Ap-1022` | the nearest double | the one next to it |
| `tonumber("7\160", 10)` | nil | 7 |
| `"\z\n  b"` | keeps the spaces | lost them |
| `load("return [[a\0b]]")` | a string of 3 characters | "unfinished long string" |
| `math.ldexp(1, 2.9)`, `math.ldexp(0, 1731)` | 4, 0 | 8, nan |
| `table.concat({}, ",", 1e16)` | `""` | error at index -2147483648 |
| `table.insert(t, v)`, `__len` gives -3 | stores at -2 | "position out of bounds" |
| `("aaa"):gsub("a", "b", math.huge)` | `bbb` | `aaa` |
| `rawequal(1)`, `rawget(t)`, `rawset(t, k)`, `getmetatable()`, `setmetatable(t)` | error | nil for the missing argument |

## Left as they are

Owner questions, because a change could break a script that works today without an error:

1. **`os.time(table)` reads the table as UTC**, Lua as local time, and `os.date("*t")` gives local time. So
   `os.time(os.date("*t", t))` is off by the time zone: 1593547200 for `t = 1593561600` in New York.
2. **`os.time` gives nil before 1970**, Lua on Linux a negative number.
3. `string.char(-3)` gives a character that depends on the processor; Lua raises "value out of range". Together with
   `string.char(256)`, entry 27 of [lua52-conformance.md](lua52-conformance.md).
4. `assert(false, {})` raises the text of the table, Lua 5.2 "bad argument #2 to 'assert' (string expected, got
   table)", Lua 5.3 the table itself.

Choices that the documentation has or that no script should see:

- Number text, characters above 127 in classes, `upper` and `lower`, and the function names that `pcall` gives.
- A negative count of `gsub` replaces nothing; in Lua 5.2 everything.
- `os.difftime(10, 2.5)` is 7.5, and 8 in Lua, whose times are integers.
- `math.random(1.5)` gives 1; Lua can give 2.
- `bit32` with numbers from 2^51 on is exact modulo 2^32; Lua's conversion loses low bits.
- `select`, `tonumber` and `string.rep` do not wrap numbers beyond 32 bits: `tonumber("10", 2^32 + 10)` is an error.
- Two wrong arguments: which one is reported first (`tonumber({}, "x")`, `math.fmod("a")`, `for i = {}, {}`).
- `rawlen(1)` also names the type it got; `("a"):char()` has no "calling 'char' on bad self".
- `f(table.unpack(t, 1, 300000))` is a "stack overflow"; Lua takes up to a million arguments.
- `os.date("%Z")` gives `+0000`, and times in the last day of the year 9999 give nil.
- Source: a no-break space is a space, and a lone `\r` is not a line end (entry 6).
- On Mono only: some numerals of more than 17 digits, or below 1e-307, are read as the double next to the nearest one.
  100,000 random doubles written with `%.17g` or `tostring` read back exactly.

## Not covered

`string.dump`, `load` and `require`, `io`, coroutines and `debug`; strings with characters above 255; time zones and
daylight saving time beyond one check; NativeAOT, IL2CPP, WebAssembly and .NET 9 or later.
