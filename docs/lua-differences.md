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

## Lua 5.5 mode

A script made with `LuaVersion.Lua55` runs the language and the library of Lua 5.5 so far as
[research/2026-12-24-lua-5.5.md](research/2026-12-24-lua-5.5.md) lists them. The rows above hold there too, except
`loadstring` and the text of a float, which are as in Lua 5.5. What differs from Lua 5.5.1 on top of them
(run on 2026-12-24):

| Script | Lua 5.5 | Here |
|---|---|---|
| `utf8.len("é")`, the literal typed into the source | `1`: the source is UTF-8 bytes | `nil 1`: the literal is the one char 233, which is no UTF-8 |
| `utf8.len(s)`, `utf8.codepoint(s, 1, -1)`, `utf8.codes(s)`, `s` a text from C# | the same when the host gives UTF-8 bytes | a char from 256 on is one code point, a surrogate pair is one; a char below 256 is a byte of UTF-8 |
| `utf8.char(8364)`, `string.pack("<i2", 1)` | three bytes, two bytes | three chars, two chars: one byte in each char, so `#` and `string.byte` agree with Lua |
| `"\u{20AC}"` | the three bytes of its UTF-8 | the one char U+20AC; a code above `10FFFF` is a syntax error |
| `string.pack("j", 1)` on a big-endian or 32-bit machine | the machine's order and sizes | always little-endian, with the sizes of a 64-bit C compiler |
| `pairs(nil)`, `ipairs()` | `pairs` returns and `next` fails; "value expected" | "table expected" at the call |
| `global _ENV` | accepted; an error at the next global name | "_ENV is global when accessing variable '_ENV'" at the declaration |
| `__close` that yields | the coroutine yields and closes the rest when it is resumed | "attempt to yield across a CLR-call boundary": `__close` is called as the other metamethods are |
| `coroutine.close()` or `coroutine.close(coroutine.running())` inside a coroutine | closes the coroutine, which ends there | "cannot close a running coroutine" |
| A coroutine dies of an error while a `<close>` variable waits | `__close` runs when `coroutine.close` is called on it, or never | `__close` runs when the error leaves the coroutine; `coroutine.close` still returns `false` and the error |
| The host's interrupt or a C# exception that is no script error passes a `<close>` variable | does not exist | `__close` is not called: no script code runs after the host stopped the script |
| `for v in next, nil do end` | "bad argument #1 to 'for iterator'" | "bad argument #1 to 'next'" |
| `_VERSION` | `Lua 5.5` | `MoonSharp` and its version |
| `load("\27Lua", "b", "t")` | "attempt to load a binary chunk (mode is 't')" | a syntax error: `mode` is not looked at |

## Only here

These work here and fail in real Lua 5.2, so leave them out of a script that has to run in both:

- `|x| x + 1`, a short form of `function(x) return x + 1 end`;
- `\u{48}` in a string (Lua 5.3 and later have it);
- the `json` library and functions such as `string.contains`;
- a comma after the last parameter, as in `function(a, ) end`.
