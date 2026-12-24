# Differences from Lua 5.2

What a script author has to know when a script moves between this interpreter and real Lua (or xLua, which runs
real Lua). Each row was run on Lua 5.2.4 and on this interpreter on 2026-12-23. The full survey is in
[research/lua52-conformance.md](research/lua52-conformance.md) and
[research/2026-12-23-lua52-random-programs.md](research/2026-12-23-lua52-random-programs.md).

## Same script, another result, no error

| Script | Lua 5.2 | Here |
|---|---|---|
| `{..., n = 3}`, with `a, b, c` as `...` | `a` only: a named field after `...` cuts it to one value | `a`, `b` and `c` |
| `out[#out + 1] = f()`, where `f` appends to `out` too | the index is computed before the call, so the value of `f` overwrites what `f` appended | the index is computed after the call, so both stay |
| `tostring(0.1 + 0.2)`, `tostring(1e15)` | `0.3`, `1e+15` (14 digits) | `0.30000000000000004`, `1000000000000000` (enough digits to read the number back) |
| `#"é"`, `string.byte("é")` | `2` and `195`: strings are bytes | `1` and `233`: strings are UTF-16 characters |
| `string.char(256)` | error, "value out of range" | the character U+0100 |
| `("aaa"):gsub("a", "b", -1)` | `bbb`; Lua 5.1, 5.3 and later: `aaa` | `aaa` |
| `os.time{year = 2020, month = 7, day = 1}` | noon in the local time zone | noon UTC, so `os.time(os.date("*t"))` is off by the time zone |
| `os.time{year = 1960, month = 1, day = 1}` | a negative number (on Linux) | `nil`, as for every time before 1970 |
| `pairs(t)` | any order | the order in which the keys were added |
| `loadstring == load` | `true` | `false` |
| `math.random` after `math.randomseed(1)` | the C library's numbers | Lua 5.4's generator, the same numbers on every platform |
| `setmetatable(t, {__gc = f})` | `f` runs when `t` is collected | `f` never runs |
| `setmetatable(t, {__mode = "v"})` | `t` does not keep its values alive | no weak tables: `t` keeps everything |

The first two rows stay as they are for now: the results here lose no values, and scripts written for this
interpreter may rely on them. To get the same result everywhere, write the script like this:

```lua
local t = {...}           -- instead of {..., n = select("#", ...)}
t.n = select("#", ...)

local value = f()         -- instead of out[#out + 1] = f()
out[#out + 1] = value
```

## Error messages

A position reads `script:(3,5-9): message`, with columns. With `ScriptOptions.UseLuaErrorLocations` it reads
`script:3: message`, as in Lua.

## Only here

These work here and fail in real Lua 5.2, so leave them out of a script that has to run in both:

- `|x| x + 1`, a short form of `function(x) return x + 1 end`;
- `\u{48}` in a string (Lua 5.3 and later have it);
- the `json` library and functions such as `string.contains`;
- a comma after the last parameter, as in `function(a, ) end`;
- `for v in t do` with a table, which goes over its values;
- `\[`, `\]` and `\/` in a string;
- a `__call` that is not a function but a table with a `__call` of its own.
