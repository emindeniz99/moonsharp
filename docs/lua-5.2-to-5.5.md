# From Lua 5.2 to 5.5

A new `Script` runs Lua 5.5. MoonSharp 2.0 and builds of this fork from before 2026-12-24 ran Lua 5.2, and a script still
can: the version is a choice per script, and both can run in one process.

| You want | Write |
|---|---|
| Every script as before | `Script.DefaultOptions.LanguageVersion = LuaVersion.Lua52;` once, before the first `new Script(...)`. In Unity: [this file](unity-setup.md#a-project-whose-scripts-are-lua-52) |
| One script as before | `new Script(CoreModules.Preset_Default, LuaVersion.Lua52)` |
| The command line | `moonsharp --lua 5.2 file.lua` |

A script keeps its version: setting another one on its options throws. A chunk compiled to bytecode (`Script.Dump`)
loads only in a script of the version that compiled it, so compile again or load it in a Lua 5.2 script.

**The default stays Lua 5.5 for the whole major version of this library.** A newer language can come as a choice in an update, never as the
default, so an update does not change what the scripts of a game do. What says the version of a script today: the host that creates it, a
dump (another version refuses it) and the line `lua 5.5` of an [update's manifest](script-updates.md). A loose `.lua` file cannot say it.

Nothing below applies to a script that runs Lua 5.2. [lua-differences.md](lua-differences.md) lists where this
interpreter differs from the reference Lua of either version, and [MIGRATING.md](MIGRATING.md) has every change
with its reason.

## What an old script sees

### Numbers

A number is a 64-bit integer or a float. `1` is an integer, `1.0` and `1e3` are floats, and they are equal and the
same table key.

| In the script | Lua 5.2 | Lua 5.5 | Write |
|---|---|---|---|
| `print(10 / 2)`, `print(2 ^ 2)` | `5`, `4` | `5.0`, `4.0`: `/` and `^` always give a float | `10 // 2` for an integer, or `math.tointeger(x)`, or `string.format("%d", x)` |
| `print(1e15)`, `print(2 ^ 53)` | `1000000000000000`, `9007199254740992` | `1e+15`, `9007199254740992.0` | `string.format("%.0f", x)` |
| `"3.0" + 1`, `math.abs(-0.0)` | `4`, `0` | `4.0`, `0.0`: a float stays a float | |
| `10 % 0` | `nan` | error "attempt to perform 'n%0'"; `10 // 0` is "attempt to divide by zero" | `10 % 0.0`, `10 // 0.0` give `nan` and `inf` |
| `string.format("%d", 3.5)`, `math.random(1.5)`, `("x"):rep(1.5)`, `select(1.5, ...)` | the fraction is dropped | error "number has no integer representation" | `math.floor(x)` first |
| `math.maxinteger + 1` | | wraps to `math.mininteger` | a float (`+ 1.0`) where the value may pass 2^63 |
| `-0` | `-0` | `0`: an integer has no negative zero | `-0.0` |
| `tonumber(10, 16)` | `16` | error: with a base the first argument is a string | `tonumber("10", 16)` |

### Names that are gone

| Lua 5.2 | Lua 5.5 |
|---|---|
| `unpack(t)` | `table.unpack(t)` |
| `loadstring(s)` | `load(s)` |
| `math.pow(x, y)` | `x ^ y` |
| `math.log10(x)` | `math.log(x, 10)` |
| `math.atan2(y, x)` | `math.atan(y, x)` |
| `math.cosh`, `math.sinh`, `math.tanh` | none; write them with `math.exp` |
| `table.maxn(t)` | none; keep the count, or loop with `pairs` |
| `bit32.band(a, b)`, `bor`, `bxor`, `bnot`, `lshift`, `rshift` | `a & b`, `a \| b`, `a ~ b`, `~a`, `a << n`, `a >> n`, on 64 bits and not 32 |

### Syntax

| In the script | Lua 5.5 | Write |
|---|---|---|
| `\|x\| x + 1`, the lambda of MoonSharp | a syntax error: `\|` is the bitwise or | `function(x) return x + 1 end` |
| `for i = 1, 3 do i = i + 1 end` | a syntax error "attempt to assign to const variable 'i'" | `local j = i` and change `j` |
| a variable named `global` at the start of a statement | read as a declaration when a name follows | another name |
| `::again::` in a block and once more in a block inside it | a syntax error "label 'again' already defined" | another label name |

### Library and errors

| What | Lua 5.2 | Lua 5.5 |
|---|---|---|
| Message of a nil field | `attempt to index field 'x' (a nil value)` | `attempt to index a nil value (field 'x')` |
| `error()` without a value | the error value is `nil` | the same; its text for the host is `<no error object>` |
| `a <= b` with only `__lt` | `not (b < a)` | error: `__le` is not derived from `__lt` |
| `a == b` with different `__eq` | no metamethod is called | the first operand's `__eq`, or the second's |
| `string.gsub("abc", "%w*", "-")` | `--`, 2: an empty match right after a match | `-`, 1 |
| `collectgarbage` | the options of 5.2 | the options of 5.5; an unknown one is an error |
| `__ipairs` in the metatable of a table | `ipairs` calls it | not looked at: `ipairs` reads the table through `__index`. An object from C# with an `__ipairs` keeps it |
| `package.loaders` | the same table as `package.searchers` | `nil`; use `package.searchers` |
| `file:read("*n")` | a numeral of any length | at most 200 characters; a longer one gives `nil` |

Where a Lua 5.5 script here differs from the reference Lua 5.5 is in [lua-differences.md](lua-differences.md#lua-55-mode);
which libraries from LuaRocks run in each version, and what they need, is in [libraries.md](libraries.md).
The one that a design can depend on: a `__close` handler cannot yield ("attempt to yield across a CLR-call
boundary"), so a closer must not wait for a coroutine scheduler.

New in a Lua 5.5 script: integers and `//`, the bitwise operators, `math.type`, `math.tointeger`, `math.ult`, `utf8`,
`string.pack` and `unpack`, `table.move`, `coroutine.close`, `warn`, `local x <const>`, `local f <close>` and `global`
declarations.

## What a C# host sees

- `DynValue.Type` is `DataType.Number` for both subtypes, and `Number` gives a double for both. `IsInteger` tells
  them apart; `Integer` gives the exact 64-bit value, also of a float that has one, and throws for `1.5`.
- `DynValue.ToPrintString()` and `CastToString()` write a float as the default version does (`5.0` for `10 / 2`
  unless `Script.DefaultOptions.LanguageVersion` is Lua 5.2), because a value does not know its script.
  `ToPrintString(script)` and `CastToString(script)` give what that script's `print` shows.
- `_VERSION` is `Lua 5.5` in a Lua 5.5 script, as libraries expect it; `_MOONSHARP.version` has the interpreter's
  version and `_MOONSHARP.luacompat` the script's version of Lua (`5.5` or `5.2`). The field `Script.LUA_VERSION`
  names the default, `5.5`.
- An exception of a C# callback that is no `ScriptRuntimeException`, and an interrupt, stop the script: no Lua
  code runs after them, so a `__close` written in Lua is not called. A `__close` that is a C# function is called,
  once each, the last declared first; put the clean-up that must happen (a file, a lock) there. A call into the
  script from it is refused. The host gets its exception unchanged.
- Code that searches `ScriptRuntimeException.Message` for the texts of Lua 5.2 needs a look (table above).

**The first thing a host meets:** `(double)value.ToObject()` and `(double)script.Globals["hp"]` throw `InvalidCastException` when
the value is an integer, because the object is a `long`. Write `value.Number` or `value.ToObject<double>()`.

| C# gives | The script gets |
|---|---|
| `int`, `long` and every other integral type, `DynValue.NewNumber(5)`, an enum that is not registered | an integer: `5` |
| `ulong` above `long.MaxValue` | the nearest float |
| `float`, `double`, `decimal`, `DynValue.NewNumber(5.0)` | a float: `5.0` |
| JSON `5`; `5.0` or `5e0` | an integer; a float |

| The script gives | C# gets |
|---|---|
| an integer, for `int`, `long`, `byte` and so on, an enum, `decimal`, `string` | exactly that number, or an error that names the parameter: `integer 300 is out of range for Byte` |
| `3.0`, for an integral type | 3 |
| `2.5`, for an integral type | an error: `number 2.5 has no integer representation: use // or math.floor`. In Lua 5.2 it was rounded to 2 |
| an integer, for `object` or `ToObject()` | a `long` |
| the float `1.0`, for JSON | `1`, which is an integer when it is read again |

- Overloads: an integer takes the smallest integral type that holds it, before `double`; a float takes `double`.
- `ScriptOptions.ExactInt64Interop` and the `int64` module are not needed and have no effect.
- One callback serves scripts of both versions: a Lua 5.2 script gets the number it always had.
- **A table shared by scripts of both versions** (`new Table(null)`) holds floats from the moment a Lua 5.2 script gets it, for the
  Lua 5.5 script and for C# too. An id above 2^53 loses digits by it, and also when it only passes through a Lua 5.2 script. Send
  such ids as text, or keep them out of shared tables.

[MIGRATING.md](MIGRATING.md#c-and-the-integers-of-lua-55) has the rest.
