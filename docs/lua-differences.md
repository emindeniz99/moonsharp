# Differences from real Lua

What a script author has to know when a script moves between this interpreter and real Lua (or xLua, which runs
real Lua). A script here runs Lua 5.5, or Lua 5.2 if the host asks for it. The first table holds for both, and
[Lua 5.5 mode](#lua-55-mode) has what is different on top of it.

Each row of the first table was run on Lua 5.2.4 and on this interpreter on 2026-12-23. The full survey is in
[research/lua52-conformance.md](research/lua52-conformance.md) and
[research/2026-12-23-lua52-random-programs.md](research/2026-12-23-lua52-random-programs.md).

## Strings are text in UTF-16, for good

A string is a .NET `string`: text in UTF-16 units, not bytes. **This will not change in any version**, because every length and index that a
script saves depends on it. `#` counts units: `#"é"` is 1 and `#"😀"` is 2, where Lua with a file in UTF-8 gives 2 and 4. `string.sub`,
`string.reverse` and patterns work on units too, so they can cut an emoji in half. `("é"):upper()` is `É` in a Lua 5.2 script and stays `é` in
Lua 5.5, which changes only ASCII letters, as Lua does. `utf8` (Lua 5.5) counts characters: `utf8.len("😀")` is 1, `utf8.codepoint("😀")` is
128512, and its positions are units, the same as those of `string.sub`. `string.byte` gives the unit in a Lua 5.5 script, and
`string.char` takes 0 to 65535, so `string.char(s:byte(1, -1))` is `s` for every text. In a Lua 5.2 script `string.byte` gives 63, the `?`, for a
unit above 255, as MoonSharp always did: games have hashes made with it in their saved data. `string.unicode` gives the unit there.

```lua
print(#"é", #"😀", utf8.len("é"), utf8.len("😀"))            --> 1 2 1 1
print(("é"):upper(), ("hello"):upper())                      --> é HELLO
print(utf8.codepoint("😀"), (utf8.offset("a😀b", 3)))        --> 128512 4
print(("é"):byte(), ("😀"):byte(), ("a😀b"):sub(1, 1))       --> 233 55357 a
```

Bytes from a file or the network are not text until C# decodes them (`Encoding.UTF8.GetString`).

## Same script, another result, no error

| Script | Lua 5.2 | Here |
|---|---|---|
| `{..., n = 3}`, with `a, b, c` as `...`, and the same with a call, `{f(), n = 3}` | `a` only: a named field after `...` cuts it to one value | `a`, `b` and `c` in a Lua 5.2 script, as with MoonSharp 2.0.0; `a` only in a Lua 5.5 script |
| `out[#out + 1] = f()`, where `f` appends to `out` too | the index is computed before the call, so the value of `f` overwrites what `f` appended | the index is computed after the call, so both stay |
| `{o.x, k = u.x}`, where `__index` can tell which is read first | as written | `u.x` first, then `o.x`: named fields come first, but function calls run as written |
| `{[k] = 1, {f()}, ["n" .. k] = 2}`, where `k` is nil | "table index is nil", and `f` does not run: each field is stored before the next is read | `f` runs, and the error is the one of `"n" .. k`: with a call between the values, all are computed before they are stored |
| `tostring(1e15)`, `tostring(2^53)` | `1e+15`, `9.007199254741e+15` (14 digits) | `1000000000000000`, `9007199254740992`: a whole number has all its digits up to 2^53. Other numbers have Lua's 14 digits (`0.1 + 0.2` is `0.3`) |
| `#"é"`, `string.byte("é")` | `2` and `195`: strings are bytes | `1` and `233`: strings are UTF-16 characters. A library that encodes bytes gives another result for text outside ASCII: one test of basexx and the test of base64 |
| `string.char(256)` | error, "value out of range" | the character U+0100, in both versions, so that `string.char` takes what `string.byte` gives; above 65535 a Lua 5.5 script gets the error. One test of vstruct expects the error |
| `("aaa"):gsub("a", "b", -1)` | `bbb`; Lua 5.1, 5.3 and later: `aaa` | `aaa` |
| `pairs(t)` | any order | the order in which the keys were added. The tests of middleclass, ftcsv, xml2lua, dkjson and luaunit print or compare in Lua's order |
| In a `pairs` loop: `t[k] = nil` for the current key, then a value for a key that the loop cleared before | goes on (the manual calls a store into a cleared key undefined) | error "invalid key to 'next'": that store forgets every cleared key, the current one too. Clearing alone, and a new value for a key that still has one, are fine |
| `loadstring == load` | `true` | `false` |
| `select(2, pcall(assert, nil, "a\0b"))` | `a`: the message of `assert` ends at its first zero (Lua 5.3 and later keep it whole) | `a\0b`, the message as it was given |
| `_VERSION` | `Lua 5.2` | `MoonSharp 3.0.0.0` in a Lua 5.2 script; `Lua 5.5` in a Lua 5.5 script. A library that asks `_VERSION < "Lua 5.3"` takes the wrong branch in a Lua 5.2 script: one test of luassert, seven of luaunit 3.4 |
| `for k in pairs(io)`, `rawget(io, "stdout")` | `stdin`, `stdout` and `stderr` are fields | they come through `__index`, so that a host can change the stream: `io.stdout` works, `pairs` does not list it. serpent finds the name of `io.stdin` by searching `io` and cannot write it |
| `io.popen` | starts a program | not there. 18 tests of argparse start the script with it |
| `math.random` after `math.randomseed(1)` | the C library's numbers | Lua 5.4's generator, the same numbers on every platform |
| `debug.traceback()` in a function that was called with `return f()` | the caller has no frame any more: one line `(...tail calls...)` | the caller's line is there, with `(tail call)` behind it: more than Lua can say. The levels of `debug.getinfo`, of `error` and of `debug.traceback(msg, level)` do not count it, as in Lua |
| `setmetatable(t, {__gc = f})` | `f` runs when `t` is collected | `f` never runs |
| `setmetatable(t, {__mode = "v"})` | `t` does not keep its values alive | `t` keeps them until `collectgarbage()` or a call of the host ([weak tables](hosting.md#weak-tables)) |
| A cache in a weak table that never asks for a collection, under a memory limit | the entries go before memory runs out | they count in full: "not enough memory" (Lua 5.5 and 5.2). Call `collectgarbage()` where the cache may shrink |
| `mt["__mo" .. "de"] = "k"` after `setmetatable(t, mt)` | `t` is weak from then on | `t` keeps its entries. The word `__mode` has to be in the code of the script as one text, or in `mt` when `setmetatable` gets it |

The first two rows stay as they are for now, the first one for Lua 5.2 scripts: the results here lose no values, and
scripts written for this interpreter may rely on them. To get the same result everywhere, write the script like this:

```lua
local t = {...}           -- instead of {..., n = select("#", ...)}
t.n = select("#", ...)

local value = f()         -- instead of out[#out + 1] = f()
out[#out + 1] = value
```

## Error messages

A position reads `script:(3,5-9): message`, with columns. With `ScriptOptions.UseLuaErrorLocations` it reads
`script:3: message`, as in Lua.

The name before the position is the chunk name as it was given, in Lua 5.2 and in Lua 5.5 scripts:
`load(code, "=p")` reports `=p:(1,5-10): x` and `load(code, "p")` reports `p:(1,5-10): x`, where Lua writes `p:1: x`
and `[string "p"]:1: x`. With `UseLuaErrorLocations` a name that starts with `=` or `@` is shown without that
character, as Lua shows it.

## Lua 5.5 mode

A script made with `LuaVersion.Lua55` runs the language and the library of Lua 5.5 so far as
[research/2026-12-24-lua-5.5.md](research/2026-12-24-lua-5.5.md) lists them. The rows above hold there too, except
`loadstring` and the text of a float, which are as in Lua 5.5. What differs from Lua 5.5.1 on top of them
(run on 2026-12-24):

| Script | Lua 5.5 | Here |
|---|---|---|
| `utf8.len(s)`, `utf8.codepoint`, `utf8.codes`, `utf8.offset` | work on UTF-8 bytes; positions count bytes | work on text: a code point is one char, or two for a surrogate pair, and positions count chars, as `#` and `string.sub` do. `utf8.len("é")` is 1 in both |
| `utf8.char(233)`, `#utf8.char(8364)` | the bytes of its UTF-8; 3 | the character, equal to `"é"` and `"\u{e9}"`; 1. Above `10FFFF`: "value out of range" |
| a surrogate without its pair | invalid unless `lax` | the same; the second char of a pair is what a continuation byte is in Lua |
| `utf8.charpattern` | `[\0-\x7F\xC2-\xFD][\x80-\xBF]*` | `[^\uDC00-\uDFFF][\uDC00-\uDFFF]*`: one char, or a pair |
| UTF-8 bytes that the script holds, one in each char (`"\xC3\xA9"`, a file read through `io`, `string.char(195, 169)`) | `utf8` decodes them | not decoded: two chars. The host hands over text: `script.Globals["name"] = Encoding.UTF8.GetString(bytes)` |
| `string.unpack("B", "€")`, and a file of mode `"wb"` that gets `"€"` | the bytes of its UTF-8 | an error, "contains a character above 255": text is no bytes |
| `string.pack("<i2", 1)` | two bytes | two chars: one byte in each char, so `#` and `string.byte` agree with Lua |
| `"\u{20AC}"` | the three bytes of its UTF-8 | the one char U+20AC; a code above `10FFFF` is a syntax error |
| `string.pack("j", 1)` on a big-endian or 32-bit machine | the machine's order and sizes | always little-endian, with the sizes of a 64-bit C compiler |
| `string.pack("!i16", 1)`, `"!"` without a number | the alignment of the platform's C compiler, 8 or 16 | 16 on every platform, as on Linux x64, macOS and Android ARM64 |
| `("é"):upper()`, `%a`, `%l`, `%u`, `%s`, `%p`, `%c` with a char above 127 | what the C locale says, nothing in the "C" locale | only the letters and classes of ASCII, as in the "C" locale |
| `for i = 0/0, 5 do`, `for i = 1.0, 0/0 do`, `for i = 1, 0/0, -1 do`: a NaN as the start or the limit | 5.5.1 as released: the body runs once; the last one counts down without end | the body does not run, as in Lua's repository after the release |
| `tostring(0/0)`, `tostring(-(0/0))` | `-nan` or `nan`, as the processor made it | `nan` for both on .NET, the sign as the runtime gives it elsewhere; `string.format("%f", x)` shows the sign |
| `#t` of a table with holes | one border, by the layout of the table in C | another border, by the layout here; both are allowed. binser (a template with a nil value) and serpent (a list with holes) count on Lua's |
| `getmetatable("").__add` and the other arithmetic metamethods of strings | functions that convert the string; a script can replace them | not there: `"10" + 1` converts in the operator, and nothing can replace that |
| `coroutine.status(co)` inside a `__close` that `coroutine.close(co)` runs | `running` | `normal`; `coroutine.resume(co)` is refused in both |
| `coroutine.close(co)` inside that `__close` | closes the rest and ends the handler there | answers true and the handler goes on; the first call closes the rest |
| `local x: T<const> = v` with Luau's type annotations | no such syntax | `<const>` and `<close>` after a type are the attribute of the local |
| `local m, extra = require("m")` | the module, and what the searcher gave besides the loader (`:preload:`, or the file) | the module alone, as in Lua 5.2, so that a host reads `return require("m")` as one value; the loader gets the extra value, and `package.searchpath` gives the file |
| `pairs(nil)` | `pairs` returns and `next` fails | "table expected" at the call |
| `table.concat("x")`, `table.unpack(1)`, `table.move` and the others of `table` on a value that is no table | a string has an `__index` and is read; a number fails later | "table expected" at the call |
| `os.time`, `os.date` with a year before 1 or after 9999 | works | an error, "time result cannot be represented in this installation" (`os.date`: "date result ..."): the limit of .NET's `DateTime` |
| `string.format("%p", "text")` | the address of the string | a number made from its characters, the same for equal strings and in every run |
| `tostring({})`, `%p` of a table, a function, a coroutine or a C# object | an address | a number that the script counts: 1 for the first object that it shows. Two equal runs print the same |
| `math.log(3, 2)`, the last digit | as the C library's `log2` gives it | can differ by one in the last place; powers of two are exact |
| `global _ENV = 1`, `global a, _ENV = 1, 2` | compiles; the second is "global '_ENV' already defined" when it runs | a syntax error: "_ENV is global when accessing variable '_ENV'". `global _ENV` without a value is as in Lua |
| `debug.getlocal(level, n)`, `debug.setlocal` | also lists what has no name in the source: `(for state)`, `(temporary)`, `(vararg table)`; a negative `n` is a vararg | the named locals in scope, in the order of their declarations; nil for a negative `n`. A loop over `n` until nil that skips names with `(` sees the same in both |
| `debug.getinfo(f, "L").activelines`, `debug.getinfo(1, "t").extraargs` | the lines with code; the count of `__call` values before the arguments | nil |
| `debug.traceback()`: the words of a line | `in upvalue 'check'`, `in local 'f'`, `in field 'run'`, `in method 'update'`, `in global 'error'`, `in metamethod 'index'`: Lua 5.4 and later say what kind of name it is | `in function 'check'` for all of them, as Lua 5.2 says it, and `__index`. luaunit and busted print the lines as they are; a tool that looks for `in function '` finds every named level here |
| `debug.getinfo(f, "S").source` of a file without `UseLuaErrorLocations` | `@` and the name | the name alone, as the host gave it: there `load(code, "x")` names its chunk `x` too, and nothing tells the two apart. With the option, which a host of Lua libraries sets, it is `@` and the name |
| A chain of more than 15 `__call` | "'__call' chain too long" | followed up to 100; then "attempt to call a table value" |
| `__close` that yields | the coroutine yields and closes the rest when it is resumed | "attempt to yield across a CLR-call boundary": `__close` is called as the other metamethods are. The one gap of `<close>`: a closer that has to wait (a coroutine-driven scheduler) cannot |
| `coroutine.close()` or `coroutine.close(coroutine.running())` inside a coroutine | closes the coroutine, which ends there | "cannot close a running coroutine" |
| A coroutine dies of an error while a `<close>` variable waits | `__close` runs when `coroutine.close` is called on it, or never | `__close` runs when the error leaves the coroutine, so a script that forgets `coroutine.close` still gives its things back; `coroutine.close` still returns `false` and the error |
| `x - 0` where `x` is `-0.0`; `-0.0 - 0` | 5.5.1 as released: `0.0`, because it adds the integer `-0` | `-0.0`, as IEEE 754 subtracts, and as in Lua's repository after the release |
| The host's interrupt or a C# exception that is no script error passes a `<close>` variable | does not exist | The host has stopped the script, and no Lua code runs any more: a `__close` that is a Lua function is not called. One that is a C# function is called once with the exception's message; what it throws is dropped, a call into the script from it is refused, and the host gets its own exception |
| Many `<close>` variables in nested calls whose handlers all raise an error | linear in the depth | each handler's error is unwound through the frames above it, so the time grows with the square of the depth; the instruction limit and the interrupt handler count all of it |
| `for v in next, nil do end` | "bad argument #1 to 'for iterator'" | "bad argument #1 to 'next'" |
| `load("\27Lua", "b", "t")` | "attempt to load a binary chunk (mode is 't')" | a syntax error: a binary chunk is a dump of this interpreter, which `mode` lets in or not; any other text is text, whatever its first byte |
| `string.dump(f)` where `f` has upvalues, and loading a dump of real Lua | the dump has no upvalues: the loaded function gets new ones, nil | "function arg has upvalues other than _ENV", so that no function comes back with other variables than it had; and the format is this interpreter's, so `load` refuses Lua's dump and Lua ours |
| `debug.sethook`, `debug.gethook` | call a function at each line, call, return or count | not there: the instruction loop asks for no hook. A host counts with `InstructionLimit` and stops with the debugger or `Script.Interrupt` |
| `getmetatable(io.stdout)`, `io.stdout.close()` without a file | a table with `__name = "FILE*"`, `__index`, `__gc` and `__close`, shared by all files; "FILE* expected, got no value" | nil: a file is a C# object that knows its methods, so a method works without its file too, and no script can change what every file does |
| A file that the script left open | written out and closed when the collector takes it, so after `collectgarbage()` | when .NET finalizes it, or when the program ends: `collectgarbage()` does not wait for finalizers |
| `f:setvbuf("line")` | writes out at each line end | writes out at each write |
| `f:close()` after `f:flush()` failed on a full device | true | nil and the error of the device again: .NET's stream still holds what it could not write. The file is closed in both |
| `debug.upvalueid(f, n)` | a light userdata | a number: there is no light userdata. Two ids are equal when the upvalue is the same, which is what the function is for |
| `require` of a module that is not there | the message lists `package.preload`, each file of `package.path` and each of `package.cpath` | `package.preload` and the names that the script loader tried: there are no C libraries, and `package.searchers` has two entries |
| An error inside the message handler of `xpcall` | the handler is called again with the new error, up to the limit of the C stack | "error in error handling" at once, as Lua 5.2 does |
| A chunk name of more than 60 characters, in a message | cut, with `...` | whole |
| `debug.getinfo(2)` inside a `__close` handler that an error runs | `pcall`, or whatever catches the error: the function that failed is gone | the function that failed: handlers run before its frame is taken off |
| `calling 'sub' on bad self` for `obj:sub()` where `obj` is no string | that text | "bad argument #1 to 'sub' (string expected, got table)" |
| `for k in v` where `v` is no function | "attempt to call a nil value (for iterator 'for iterator')" | "attempt to call a nil value", at the same line |
| More than 250 formats for `io.lines` or `f:read`, more than 254 results of a function, 200 locals, 255 upvalues | "too many arguments", "too many returns", "too many local variables", "too many upvalues": the limits of C Lua's stack and of its instructions | no such limits; `Script.MemoryLimit` and the depth of the stack end what grows too far |
| `collectgarbage("param", "pause", 100)`, `collectgarbage("count")` after `table.create(n)`, `table.create(0, 2^31 - 1)` | the parameter is kept; the count grows by the table; "table overflow" | the default again, because the collector is .NET's; the count is what .NET reports, in its steps; the size is a hint, and a table is made |

## Only here

These work here and fail in real Lua, so leave them out of a script that has to run in both:

- `|x| x + 1`, a short form of `function(x) return x + 1 end`. Only a Lua 5.2 script has it; in Lua 5.5 it is a syntax error here too;
- `\u{48}` in a string of a Lua 5.2 script (Lua 5.3 and later have it);
- the `json` library and functions such as `string.contains`;
- `for v in t do` with a table, which goes over its values;
- `\[`, `\]` and `\/` in a string;
- in a Lua 5.2 script, a `__call` that is not a function but a table with a `__call` of its own (Lua 5.4 and later have it);
- in a Lua 5.2 script, a name or keyword right after a number, as in `return 1and 2`: "malformed number" in Lua, which takes `x = 4y = 1`
  and `1or 2`. In a Lua 5.5 script it is that error here too;
- letters outside ASCII in names, as in `größe = 1`. Lua takes them only when it is built with `LUA_UCID`.

## Luau's syntax as an option

[Luau](https://luau.org) is Roblox's language, made from Lua 5.1. A host can turn on the parts of its syntax that Lua 5.2 does
not have, all of them or some:

```csharp
var script = new Script();
script.Options.LuauFeatures = LuauFeatures.All; // before it loads code; None is the default
script.Options.LuauFeatures = LuauFeatures.CompoundAssignment | LuauFeatures.ContinueStatement;
```

```lua
type Item = { name: string, count: number? }

local function describe(items: { Item }): string
    local text = ""
    for _, item in ipairs(items) do
        if not item.count then continue end
        text ..= `{item.name}: {if item.count > 1 then item.count // 2 else "one"}, `
    end
    return text
end
```

The command line takes `moonsharp --luau script.lua`. In the [hosts](hosting.md) it is `luau` when a context is created:
`createContext({ luau: true })` in TypeScript, `ContextOptions.DEFAULT.withLuau(true)` in Java, `"luau": true` for the worker,
and `--luau` for `moonsharp-host validate`, `compile` and `run`. Code of Lua 5.2 means the same with the option and compiles to
the same instructions, but for one instruction of each generic `for`. A script that uses the syntax does not run in real Lua or xLua.

| `LuauFeatures` | Syntax | Rules |
|---|---|---|
| `CompoundAssignment` | `+= -= *= /= %= ^= ..=`, and `//=` with `FloorDivision` | A statement with one target and one value. In `t[f()] += 1`, `f` runs once. No metamethods of their own: `__add`, `__index` and `__newindex` run as for `a = a + 1` |
| `ContinueStatement` | `continue` | The last statement of its block. It must not jump over a local that the condition after `until` reads, also in a function there. `continue` stays a name elsewhere: `continue = 1`, `continue()` |
| `StringInterpolation` | `` `{name} has {count + 1}` `` | Values as `tostring` gives them, with `__tostring`. `` \` ``, `\{` and `\}` stand for the character; `{{` is an error. As an argument it needs parentheses: `` f(`x`) `` |
| `IfExpression` | `if a then b elseif c then d else e` | `else` is required. One value, also of a call. The last part takes the rest of the expression: `if a then 1 else 2 + 3` is 1 or 5 |
| `FloorDivision` | `a // b` | `math.floor(a / b)`: `-7 // 2` is -4, `1 // 0` is `inf`, `0 // 0` is `nan`. Metamethod `__idiv`. For a Lua 5.2 script: a Lua 5.5 script has its own `//`, where a whole number by 0 is an error |
| `NumberLiterals` | `0b1010`, `1_000_000`, `0xFF_FF` | `_` can stand anywhere after the first digit. In source only: `tonumber("0b1")` is nil |
| `TypeAnnotations` | see below | Read and ignored: no check, no conversion, nothing at run time |
| `GeneralizedIteration` | `for key, value in t do` | Over a table without `pairs`: first 1, 2 and so on up to the first key without a value, then the other keys in the order of `pairs`, as fast as `pairs`. Setting the current key to nil is fine; what else the loop adds or removes may or may not come up. The metamethod `__iter` gives the three values of the loop, else `__call` is the iterator; `__pairs` is not asked. **Without the flag such a loop gives the values of the table only**, an old extension of this interpreter |

Types can stand where Luau has them: `local x: number`, parameters, `...: any`, results (`function f(): (number, string)`),
loop variables, `function f<T, U...>(x: T)`, `type A<T = string> = {T}`, `export type`, and `value :: type`.

| Type | Example |
|---|---|
| Names, with a module and arguments | `number`, `shapes.Point`, `Map<string, number>` |
| Optional, union, intersection | `string?`, `"a" \| "b" \| nil`, `A & B`. `\|` or `?` with `&` needs parentheses |
| Tables | `{number}`, `{x: number, [string]: any}`, `{read x: number}` |
| Functions | `(number, name: string, ...any) -> (boolean, string)`, `<T>(T) -> T` |
| Before `=` | `local x: Array<number> = t`. As in Luau, `>` and `=` need a space between them: `>=` is an operator |
| Of an expression | `typeof(x)`; the expression does not run |

Not supported:

| Luau | Here |
|---|---|
| Type checking, `--!strict` | Never. The comment is a comment |
| `type function`, `declare`, `f<<number>>()`, attributes (`@native`), `const` | A syntax error |
| `'\q'`, an escape that does not exist | A syntax error, as in Lua 5.2. Luau reads a `q` |
| A binary literal of more than 64 digits | A syntax error. Luau rounds it |
| `goto` as a name | A keyword of Lua 5.2. `x ::name::` is a label, so `x :: T` before another `::` needs parentheses |
| Luau's library (`table.create`, `string.split`, `buffer`, `vector`, `task`) | the library of the script's Lua version, where 5.5 has `table.create` |

`|x| x + 1`, which only this interpreter has, works with the option too in a Lua 5.2 script; its parameters cannot have types.

`a + f()` with a local `a` that `f` changes gives another result in Luau, with or without the option: this interpreter reads
from left to right and Luau reads locals last. `x += f()` follows Luau.

A dump of a script (`Script.Dump`, `string.dump`) that uses `//`, `{}` in a string or, with `GeneralizedIteration`, any
`for ... in` loop says so in a flag of its header, and loads only in a script that has the option set, as its source does. LuaCATS
annotations are comments and can stand beside types, but lua-language-server, which checks them, does not read this syntax; for the editor see [debugging.md](debugging.md#scripts-with-luaus-syntax).

9,000 random programs with this syntax print the same here and in `luau`, from source, from a dump and with a debugger.
