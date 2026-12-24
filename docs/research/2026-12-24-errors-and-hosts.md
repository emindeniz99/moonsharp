# Error positions, endless recursion, the JSON hosts and the REPL

Date: 2026-12-24. Branch: `fix/errors-and-debugger`, based on `next` 10ec04e. Marks: [S] ran, [C] read in the code.

Tools: [library-errors](../../src/DevTools/Research/Lua52/library-errors) (every library function in sixteen ways, against
real Lua), [HostFuzz](../../src/DevTools/Research/HostFuzz/README.md) (the worker and the two JSON readers).

## Library errors against Lua 5.2.4

`calls.lua` calls 94 library functions with 331 argument lists each in 16 ways: 497,824 lines [S]. With
`UseLuaErrorLocations`:

| | Before | After |
|---|---|---|
| Position where Lua has none, or another one | 29,358 | 0 |
| Another text | 62,820 | 62,706 |
| Only Lua fails | 3,215 | 3,215 |
| Only MoonSharp fails | 741 | 741 |

What is left, by the first case of each function: the order of argument checks (`math.atan2()` names argument 2 in this
build of Lua, because its C compiler evaluates from right to left), "got no value" added to `coroutine.status` and `rawlen`,
missing arguments that MoonSharp takes for nil (`rawequal()`, `rawget({})`, `setmetatable({})`), `string.char(-1)`, and
`debug.setlocal` and `getlocal`, which MoonSharp does not have.

`assert(false, "m")` has a position in Lua 5.2 (`luaB_assert` calls `luaL_error`). The plain message came with 5.3.

## Recursion that did not end

43 small programs that call themselves through one library function or metamethod, on both [S].

| Way | Lua 5.2.4 | MoonSharp before | After |
|---|---|---|---|
| `pcall`, `xpcall`, also of `pcall`, of a table with `__call`, with `debug.traceback` | 99 to 198 levels | more than 20 s | 100 to 200, 0.2 s |
| `xpcall(f, f)` | 222 calls | more than 20 s | 40,000 calls, 2.4 s |
| `return dofile(itself)` | 194 | out of memory after 17 s | 200 |
| `require` of modules that require each other | 196 | 15,472, then "stack overflow" | 200 |
| `coroutine.wrap`, `resume`, metamethods, `gsub`, `sort` | 98 to 198 | 100 to 200 | the same |
| `tostring`, `pairs`, `ipairs` through their metamethods | 196 | 65,532, 0.5 s | the same |
| `return load("return g()")()` | does not end | out of memory | the same |

What grew: the frames, to the limit of the stack. From there each `pcall` on the way back copied a result one value
longer, or listed all frames for its error. Both are quadratic.


`return load("return g()")()` stays: the script keeps the source of every chunk it loads, which is a matter of its own
(see "Seen, not changed").

## The JSON hosts

Read in full: `ScriptHost`, `LuaJson`, the worker, the browser API, the C shim and the Java clients [C]. Run: 24 broken
requests, 25 scripts that spoil or exhaust a context, arguments of five depths and four locales against the worker (`worker.py`), 6,000 mutated
documents against Python's JSON reader (`json_fuzz.py`), and a Java pool whose workers are killed, whose callers are
interrupted and which is closed in the middle of a call [S].

| Found | Harm |
|---|---|
| `pool.load` after a worker died: an exception, and the other workers kept the old module | wrong result |
| An interrupted `pool.load` kept its workers | later calls wait for ever |
| A call during or after `pool.close()` started a process | leaked process |
| Browser: calls to a terminated worker, or one whose script did not load | wait for ever |
| A string over 20 million characters, or an argument that is not JSON | a healthy worker replaced |
| Text outside ASCII under another locale | wrong value |
| `args` of 63 levels or more | answered without an id |
| Module `a` with function `b\nc` against module `a\nb` with function `c` | wrong function |
| A browser `bigint` argument | arrived as a string |
| `{[1] = 'a', ['1'] = 'b'}` as a result | one value lost |
| `01`, `1.`, `"\u 41 "` as input | accepted |

All are fixed. The last 6,000 documents gave no difference between `LuaJson` and Python. `json.parse` is more lenient: see
below.

## The prompt, `debug.debug` and the command line tool

11,057 prefixes and pieces of Lua code, "more input needed" against "error" [S]: 15 differ. `x = [=` waits for more where Lua
reports an error, and `a, f'x'` at the end of a line is an error where Lua waits. Not changed.

`debug.debug` did not end when there is no input, which is every call in Unity. The `moonsharp` tool ended with .NET stack
traces, or with exit code 0 after a failure. Both are fixed.

## Objects to JSON

`JsonTableConverter.ObjectToJson` ended the process for an object that holds itself and for a type like Unity's `Vector3`,
whose `normalized` is a `Vector3` [S, with a struct of the same shape; not run in Unity]. It is an error now.

## A script after it was stopped

[AfterStop](../../src/DevTools/Research/AfterStop/README.md) stops random work in the middle and then compares the script with
a new one: how deep calls nest, the call stack, coroutine states, the bytes that it holds, how many tables fit under a memory
limit, and the output of random programs. Nothing differed [S]: 3,000 rounds that compare the memory, and about 31,000 of
earlier versions of the check, 19,000 of them with a random program after each stop. Of the 3,000, 1,030 ended by an
interrupt, 568 by an exception of C# code, 211 at the memory limit and 140 with a Lua error.

The check sees such faults: a copy of the library that rarely forgot to lower the nesting count, that left a coroutine
"running", or that kept the unfinished tables of `json.parse` was reported within 130 rounds each [S].

## Dates against Lua 5.2.4

1,500 times from 1902 to 2164 through 37 conversions of `os.date` and `*t`, and 4,000 tables through `os.time`, in five time
zones [S]. `os.date` is the same but for `%Z` (`+0300` against `EEST`) and the seconds of zones before their first standard
time, around 1910. `os.time` differs:

- **It reads the table as UTC.** Lua reads it as local time. With `TZ=Europe/Istanbul`, `os.time(os.date("*t", t))` is
  `t + 10800`. In a UTC process nothing shows.
- It gives nil before 1970, where Lua on Linux gives a negative number. The upstream test wants that nil.
- `isdst = true` is not read.

## Files against Lua 5.2.4

9,000 random files of up to nine pieces (text, line ends of three kinds, bytes that look like byte order marks), opened in
nine modes and used through up to eight random calls [S]. Of the first 3,000 cases 966 differed. Now 91 to 101 of
3,000 do: `"*n"` on a file that is open for writing only, where Lua gives nil and MoonSharp nil, "Bad file descriptor", 9, and
the text of a number, `1E+31` against `1e+31`, which is a known difference.

| Found | Harm |
|---|---|
| Append mode: a write after a seek, or from a second handle, went over the text there | data lost |
| `"r+"`: a write after a read went to the end of the file, a read after a write gave the old text | data lost |
| `"rb"` files that begin with FF FE, FE FF or EF BB BF read as text | wrong bytes |
| `"\r"` ended a line and was lost; `"*L"` added a line end to the last line | wrong bytes |
| `os.rename` over a file that exists failed | the new save file is not used |
| A file that a script did not close stayed empty | data lost |
| `f:flush`, `f:seek` and `f:read` on a full disk or a failing device | ended the host |
| `io.tmpfile` could not be read, `lines` of a file open for writing only was empty | |

Without a seek between a read and a write, where C promises nothing, 46 and 49 of 3,000 cases differ in another way: glibc
drops text that was written there, MoonSharp keeps it.

`f:lines()` over 300,000 lines takes 0.32 to 0.40 s before and after [S, one run each on a busy machine].

## Seen, not changed

- `io.open(name, "a+")` starts at the end of the file. On Linux C starts reading at the beginning; the standard leaves it open.
- `os.time{...}` in UTC, as above. A program that wants midnight in UTC may have come to rely on it.
- An array from the arguments that gets another key loses it in the result: `function(t) t.total = 3 return t end` with
  `[1,2]` gives `[1,2]`. The same table made in Lua gives `{"1":1,"2":2,"total":3}`.
- `json.parse` reads `[1]00`, `{}{}`, `[1 2]` and `[1,]`: text after the value, missing commas and trailing commas (99 of
  6,000 mutated documents). A program may rely on the trailing comma.
- `ObjectToJson` writes a `Dictionary` as an array of `{"Key":…,"Value":…}`, a `Guid` as `{}`, and throws
  `NotSupportedException` for a `DateTime`.
- A script keeps the source of every chunk that `load` compiled, for error messages, until the script itself goes.
