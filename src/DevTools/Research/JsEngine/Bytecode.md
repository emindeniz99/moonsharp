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
- The same script gives the same bytes, on any machine.

**Functions are read at their first call.** `Load` reads the tables and the function of the file; when that makes a closure, the head of the inner function is read, and its body in `Prepare`, where a call that is not plain goes anyway. So
the loop has nothing new, and a large library costs only what is used of it. The bytes stay in memory for that; the host must not change them.

## Safety

The engine is safe C#: a wrong index or a wrong type is an exception of .NET and never foreign memory. What is to be shown is that a file does no more than give a `JsException`. Three layers:

1. **At `Load`**, over the whole file: version, length and hash (damage is found here, so the game can still take the text), the ends of all texts and records, and that the functions are a tree of at most 256 levels.
2. **When a function is read**, with each operand, by one comparison with the limits of its kind: registers in the frame; constants, names, functions, literals, patterns, classes, variables of the closure in their tables; jumps in the function. What only the debugger or `eval` uses is refused. And what the limits rest on:
   - **Time:** a way back exists only through the jump instructions, which count for the time limit. Handlers, patterns and the short ways of `Math` may only lead forward, and the last instruction does not fall through.
   - **Memory:** what a function takes is asked of the limit before it is read, and no count in the file is believed beyond the bytes that are left. The arrays that instructions make without a check are, in one function, no larger than the function.
3. **While it runs**, for what depends on values: a file can say "call register 3" when 3 has no function, or the hidden cell of a variable. No check of single operands sees that; it would take a walk over all ways through a function, as MoonSharp does it for
   Lua, where it is half of the time of a load. Here the exception of .NET (`InvalidCastException`, `NullReferenceException`, `IndexOutOfRangeException` ..) is caught where C# called the engine and becomes a `JsException`, "the bytecode is damaged". No `try` of a script sees it, and
   the engine goes on afterwards. An engine that never loaded bytecode has no such place. Exceptions of the host's own functions stay what they are.

**C# members:** a file names no type and no member. It reaches what the game put into `Global`, and nothing else.

**What a hostile file can do and a text cannot:** read a register that it never wrote, with what an earlier call left there, of another script of the same engine too. Its own engine for code that is not trusted is the answer, as for a text, which can change `Array.prototype` for all.
So bytecode is for the game's own scripts: signed, or from its own server.

**What it should cost** (to be measured): the hash 0.1 ms for 640 KB; the checks one comparison for each operand that is read.

## Tests

Every file of `Tests/`, the nine games, the modules and test262 run from bytecode with the same output; save, load, save gives the same bytes; 100,000 damaged files with their hash made right again, with the results counted, under limits of time and memory; faults planted in the
reader (`Tests/faults`).
