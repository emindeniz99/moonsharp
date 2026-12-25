# Bytecode files

A script or a module as a file that the engine reads without the parser and the compiler. This page is the design; what is built and measured comes under it.

## For whom

- **A game that starts faster:** its build, or a server, compiles the scripts, and the phone reads them.
- **A game without the compiler:** it ships or downloads bytecode only, and the parser and the compiler are not in the app. It has no `eval`, `new Function`, scripts as text, `Reload` or TypeScript then.

## The interface

```text
Engine.Compile(code, name)              as today; the result can be saved
Engine.CompileModule(code, name)        the same for a module, without its imports: only to be saved
CompiledScript.Save(stream, parts)      JsBytecode.Code: no places; Places (default): file, line and column; Source: the text too
Engine.Load(bytes)                      a CompiledScript, ready to run
Engine.CanLoad(bytes)                   static: whether this version of the engine reads them. Looks at the first bytes only
new JsSource(name, bytes)               for ModuleLoader: a module as bytecode. A game can mix both kinds
```

| What stays | `Code` | `Places` | `Source` |
|---|---|---|---|
| Line and column of an error, in the text too | no | yes | yes |
| `a.b(...).c is not a function`; else only the last name, `(intermediate value).c`, as V8 says it where it knows no more | no | no | yes |
| `f.toString()`; else `function f() { [native code] }`, which the language allows | no | no | yes |
| Debugger and `Reload`: the engine compiles the text in the file for them | no | no | yes |
| `eval(..)` called by its name reads the variables around it, so it needs the parser's scopes. Such a script keeps its text and is compiled when it is loaded; without the text `Save` refuses it and names the line | refused | refused | yes |

**Another version.** The first bytes have a number that is raised with each change of the instructions. `Load` of another number is a `JsException`: "enemy.js is bytecode of version 4 and this engine reads version 5: compile it
again, or give the engine the text". There is no attempt to read old versions. The game falls back like this: `Engine.CanLoad(bytes) ? new JsSource(name, bytes) : new JsSource(name, text)`. `JsScripts` keeps text, bytecode or both for a
file, under one hash and one signature, and does that by itself. A test compares the instructions with the number, so nobody can change them and forget it.

## The format

Little endian; `n` is a number in 7 bits a byte, `s` one with a sign.

```text
"JSBC", version (2 bytes), kind: script or module (1), parts (1), length (4), hash of all that follows (8)
texts        count, the length of each, then the characters: as UTF-8, but each half of a surrogate pair for itself, so that a text can have one alone
functions    for each: the length of its record, how many functions it has. They stand in the order of a breadth-first walk, so the functions of one stand together and nothing has to say where
file         its name; for a script what it declares and the cells that it wants, by name; for a module its imports, exports, stars and cells
records      a head: name, kind, flags, registers, parameters, what it captures, where it stands in the source. And a body: constants, names, literals, patterns, classes, handlers, instructions, places
lines        where each line begins, without the source; or the source
```

- An instruction is a byte and only the operands that it has: 3 to 4 bytes in place of 8. One table says which kind each operand is (register, constant, name, jump ..); the writer, the reader and the checks all use it.
- A name is a text of the table; the text becomes the engine's `Name` once for a file. Private names have a table of their own, since each is an object and not a text.
- A regular expression is its text and flags and is compiled when its function is read. The engine needs that compiler for `new RegExp` anyway.
- Constants that belong to an engine (the global object, the helper of decorators, the object of a template) are kinds of their own.
- The same script gives the same bytes, on any machine: also a NaN, whose sign is that of the processor before.

**Functions are read at their first call.** `Load` reads the tables and the function of the file; when that makes a closure, the head of the inner function is read, and its body in `Prepare`, where a call that is not plain goes anyway. So
the loop has nothing new, and a large library costs only what is used of it. The bytes stay in memory for that; the host must not change them.

## Safety

The engine is safe C#: a wrong index or a wrong type is an exception of .NET and never foreign memory. What is to be shown is that a file does no more than give a `JsException`. Three layers:

1. **At `Load`**, over the whole file: version, length and hash (damage is found here, so the game can still take the text), the ends of all texts and records, and that the functions are a tree of at most 256 levels.
2. **When a function is read**, with each operand, by one comparison with the limits of its kind: registers in the frame; constants, names, functions, literals, patterns, classes, variables of the closure in their tables; jumps in the function. What only the debugger or `eval` uses is refused. And what the limits rest on:
   - **Time:** a way back exists only through the jump instructions, which count for the time limit. Handlers, patterns and the short ways of `Math` may only lead forward, and the last instruction does not fall through.
   - **Memory:** what a function takes is asked of the limit before it is read, and no count in the file is believed beyond the bytes that are left. The arrays that instructions make without a check are, in one function, no larger than the function. Afterwards the limit counts the code
     as it counts the objects of the scripts, for a text too: a million patterns take 2 bytes each in a file and 280 in memory.
3. **While it runs**, for what depends on values: a file can say "call register 3" when 3 has no function, or the hidden cell of a variable. No check of single operands sees that; it would take a walk over all ways through a function, as MoonSharp does it for
   Lua, where it is half of the time of a load. Here the exception of .NET (`InvalidCastException`, `NullReferenceException`, `IndexOutOfRangeException` ..) is caught where C# called the engine and becomes a `JsException`, "the bytecode is damaged". No `try` of a script sees it, and
   the engine goes on afterwards. Without bytecode in the engine an exception goes on as it is, and those of the host's own functions always do. The places of an error, a profile and `Save` read the file too, some of them outside of a call: places that
   are wrong count as none, and `Save` gives a `JsException`.

**C# members:** a file names no type and no member. It reaches what the game put into `Global`, and nothing else.

**What a hostile file can do and a text cannot:** read a register that it never wrote, with what an earlier call left there, of another script of the same engine too. Its own engine for code that is not trusted is the answer, as for a text, which can change `Array.prototype` for all.
So bytecode is for the game's own scripts: signed, or from its own server.

## Tests

`Tests/bytecode.sh` ([README](Tests/README.md)): every file of `Tests/`, the nine games, the library, the modules, TypeScript and random programs print the same from a text and from a file, and what was loaded is saved once more and gives the same bytes. Without the text in the file 15 files
print other messages, which are in `Tests/bytecode-places.txt`: the name of what is not a function, and the text of a function. 61 files made by hand, one for each rule, end as they should. 36 planted faults are all noticed.

**100,000 damaged files** of 14 scripts, their hash made right again, under 100 ms and 16 MB, then saved, and with a profile (.NET, 2026-12-25): 32% are found when they are loaded, 37% while they run and 1% by `Save`, 17% give a value and 9% an error of the script, 4% meet the limit
for memory and 0.2% that for time. None ends in another way or takes longer than 161 ms. 20,000 on IL2CPP gave the same. Earlier runs found five faults, among them one endless recursion of the library, which would have ended the game.

**test262**, 82,908 runs: with the text in the file one test more fails than from a text, a module that imports itself as text, and without the text two runs more, of a test that has the text of a function as a key.

## Measured

2026-12-25. `games.js` and `village.ts` are the size of a small game's scripts. Of the libraries `ink.js` and `mathjs.js` are minified.

**The start.** In a new engine until the top of the file has run, the first time in a process, as a player does it: ms as IL2CPP code for x64 (`-O3`, Xeon at 2.3 GHz, the median of 15), and millions of instructions as IL2CPP code for ARM64 (`-Os`, as for Android, under qemu).

| | text, ms | file, ms | | text, instructions | file | |
|---|---:|---:|---:|---:|---:|---:|
| games.js | 3.4 | 0.4 | 12% | 4.7 | 0.5 | 11% |
| village.ts | 4.5 | 1.2 | 27% | 6.4 | 1.6 | 24% |
| moment.js | 11.9 | 3.2 | 27% | 19.8 | 4.7 | 24% |
| lodash.js | 15.1 | 4.8 | 32% | 27.1 | 7.7 | 28% |
| matter.js | 12.9 | 0.8 | 6% | 21.9 | 1.9 | 9% |
| immutable.js | 11.0 | 1.4 | 13% | 17.4 | 2.0 | 11% |
| rxjs.js | 14.2 | 1.5 | 11% | 22.5 | 2.1 | 9% |
| ink.js | 22.7 | 1.9 | 8% | 35.5 | 2.7 | 8% |
| mathjs.js | 84.2 | 11.9 | 14% | 135.2 | 21.9 | 16% |

- `Load` alone takes 0.2 to 0.5 ms the first time and 0.004 to 0.33 later: it looks at each byte once for the hash and reads the tables. The rest is the functions that run.
- To read all functions, as if each was called, takes 6 ms for the largest file, where the compiler takes 50 (`app loads`, the best of 40).
- **What the checks cost:** the hash is most of `Load`, 4.4 instructions for a byte, about 0.25 ms for the largest file. The comparisons of the operands are 5% of the instructions that reading a function takes. The net for exceptions is one `try` for each call from C#, and the main loop has nothing new.

**The files,** bytes, and with `gzip -9`:

| | text | gzip | `Code` | gzip | `Places` | gzip |
|---|---:|---:|---:|---:|---:|---:|
| games.js | 7,783 | 2,803 | 4,660 | 2,861 | 5,949 | 4,133 |
| village.ts | 9,976 | 3,921 | 8,169 | 5,036 | 10,022 | 6,845 |
| moment.js | 176,435 | 36,753 | 72,519 | 35,197 | 97,363 | 54,128 |
| lodash.js | 544,098 | 96,397 | 105,191 | 51,196 | 152,442 | 87,050 |
| matter.js | 374,389 | 73,739 | 98,151 | 44,368 | 139,181 | 74,040 |
| immutable.js | 172,888 | 34,387 | 80,009 | 34,619 | 109,866 | 58,735 |
| rxjs.js | 284,313 | 44,362 | 114,089 | 49,489 | 156,125 | 82,711 |
| ink.js, minified | 247,701 | 60,429 | 233,717 | 105,791 | 283,550 | 147,255 |
| mathjs.js, minified | 676,949 | 185,645 | 760,396 | 337,666 | 926,770 | 467,781 |

**A download gets larger, not smaller,** unless the text has long comments and nobody minifies it: against a minified text a file takes 1.8 times as much with `Code` and 2.4 to 2.5 times with `Places`. The instructions are most of it, 4 bytes each, and a text says the same with fewer. With the
operations of a function first and their operands behind, together or each kind for itself, `gzip` gives 1% less to 6% more, so they stay together.

**The game.** What a game grows by, ARM64 code of IL2CPP (`-Os`), KB of 1,024 bytes: `Unity/Size/size.sh`, against the same program without the engine. "Files only" is an estimate: the methods of the parser, the compiler and `Reload` are empty (`WITHOUT=compiler`, [PartSize](../PartSize/README.md)).

| | code | download (zip) |
|---|---:|---:|
| the engine, texts only, stripping High | 1,493 | 962 |
| with `Load` besides | 1,514 | 974 |
| **files only** | **1,151** | **749** |
| the package with components, as it is: texts and files | 1,764 | 1,137 |
| without files | 1,750 | 1,127 |
| **files only** | **1,406** | **913** |
| the engine, texts only, stripping Minimal | 1,750 | 1,148 |
| files only | 1,424 | 966 |

So a game without the parser and the compiler would be **225 KB smaller to download and 364 KB of code**, a quarter of the engine. From that comes off what its scripts grow by as files. A megabyte of minified scripts takes all of it with `Code`,
and half a megabyte with `Places`. The option is not built. **What such a game loses:** `eval`, `new Function`, scripts as text, so also the way out for a file of another version, hot reload and the debugger, which compile, TypeScript at run time, and `Array.fromAsync`, a script inside the library that
would have to become a file itself.
