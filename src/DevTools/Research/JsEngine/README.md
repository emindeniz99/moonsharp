# A JavaScript engine in C#: the core

The start of the engine that the trial in [JavaScriptOnRegisters](../JavaScriptOnRegisters/README.md) was for, by the design of
`docs/research/2026-12-25-javascript-engine-design.md` (branch `research/javascript-design`). It stands here until it moves to a place of its own.

`Engine/` is the library (C# 9, `netstandard2.1`, no `unsafe`), `Host/` the program for tests and benchmarks, `Tests/` what judges it. The parser is that of
`../JavaScriptOnRegisters/Parsing`, compiled in; the head of its `Ast.cs` says what the compiler may rely on. A file that ends in `.ts` is read as TypeScript.

```sh
dotnet build Host -c Release -o out && Tests/check.sh dotnet out/app.dll     # against Node: the games, semantics.js, errors.js, random programs and expressions
dotnet publish Host -c Release -r linux-x64 -p:NativeAot=true                # NativeAOT; -p:Variant=JS_VALUE24 for the other layout of a value, JS_NO_INLINE for objects without values inside
Tests/bench.sh 30 a=PROGRAM b=PROGRAM again=PROGRAM                          # the best of 30 short processes, in a new order each round
```

## What is there

- **Errors.** An error is a state and a jump: a method that finds one puts it in `Runtime.Error` and returns false, and the loop looks for the innermost `try` in a table of ranges.
  `finally` is compiled once; a register says how it was entered. A .NET exception is thrown only to C# code outside.
- **Where an error was made.** `error.stack` has the form of V8, `at f (file.js:12:5)`, with the names of library functions and the places of a `.ts` file as it was written (`Errors.cs`). An error keeps
  the functions that were running, at most `Error.stackTraceLimit` (10, up to 100) and 32 bytes each, and the text is made when somebody reads it. C# gets a `JsError` with `Text`, `Name`, `File`, `Line`,
  `Column` and `ScriptStack`; `Evaluate` takes the name of the file. The places of the instructions are packed: 1.3 to 1.4 bytes for an instruction, where an `int` for each was 4. A function that
  C# code calls from the loop has no frame, so its name comes from the instruction that called it; one that another library function calls is not in the stack.
- **Messages** are those of V8: `o.nested.b is not a function`, `Cannot destructure property 'a' of 'u' as it is undefined.` The names are read from the source when the error happens. `mistakes.js` has 151
  mistakes: 126 give the same message, line and column as Node, and `mistakes.txt` shows both sides of the other 25, 21 of which differ only in the column.
- **console.** `Runtime.Console` is one delegate, `(level, text)`; without it nothing is formatted. `log`, `info`, `warn`, `error`, `debug`, `trace`, `assert`, `count`, `time`, `group`, `dir` and `table` print objects as Node
  does (`console.js`, 201 lines the same) and call no getter. `ConsoleDepth` is 2, `ConsoleLength` cuts a call at 100,000 characters. Map and Set have no form of their own yet.
- **Library functions** are `bool Native(Runtime, int at, int count, int to)`: `this` and the arguments are registers from `at` on, the result goes to `Stack[to]`, false is an error, and
  `NewTarget` is the function after `new`.
- **Limits.** `TimeLimitMs` and `MemoryLimit`. Each jump back, each call, each loop of the library and each step of a regular expression counts down to one check. Each allocation is
  charged; when the limit is used up, a walk over everything that can be reached says what is really held, so garbage does not count. No `try` catches a limit. Calls of scripts among
  themselves use no C# stack; library functions that call scripts go 200 deep.
- **Values** have 16 bytes, the tag in the bits of a NaN. Numbers are doubles only.
- **Objects.** `PlainObject`, `JsArray` and `JsFunction` are sealed classes with one base, so a function is an object like any other, and the loop casts to an exact class. Names are `Name`
  objects, compared by reference; the shape has the flags of each name. An object with more than 64 names gets a shape of its own, for maps.
- **Prototypes.** Caches ask one counter, `Runtime.Epoch`. It rises when an object that is a prototype gets or loses a name or a name's flags change there, and when an object becomes a
  prototype. All places that do this are in `Properties.cs` and end in `Changed`. `errors.js` has a case for each.
- **Texts** of 256 characters and more that `+` makes are joined when somebody reads them.

- **Regular expressions.** The engine of [../JavaScriptRegExp](../JavaScriptRegExp/README.md), compiled in: all of ECMAScript 2025. A literal is compiled once. The matcher counts 1,024 steps and
  then asks the countdown, each step as much as four instructions, and its stack is asked of the memory limit. `test`, `replace`, `search`, `split` and `match` with `g` make no text for a group that
  nobody gets. They have a short way for an object that nothing was changed of (`IsUntouched`) and the way of the standard for others. `split` and `matchAll` do not call the constructor of a class that
  extends `RegExp`.
- **Texts.** All of `String` but `new String`. Upper and lower case come from tables of Unicode 17 (`CaseMappings.cs`), so they are the same on every runtime. `normalize` asks .NET, which knows only ASCII in a
  program with invariant globalization, as `Host` is; `localeCompare` has the order of ICU for ASCII and code units for the rest.

- **The language.** Functions with defaults, rest and patterns; arrow functions, which take `this`, `super` and `arguments` with them; classes with `extends`, `super`, fields, static blocks,
  accessors, computed and private names; destructuring; spread; `switch`, `for-in`, `for-of`, labels, `?.`, `??`, templates and all assignment operators. `language.js` has 106 lines that agree
  with Node.

- **Waiting.** A generator or an async function that waits is a copy of its registers and a place in its code (`Generators.cs`). Promises are in `Library/Promise.cs`; the host runs what they
  have waiting with `RunJobs()` and hears of rejections that nobody handles through `UnhandledRejection`. `iterators.js` compares the order of all of it with Node.
- **TypeScript.** Types are dropped; `enum`, `namespace` and parameter fields have code (`types.ts`).

- **Modules.** The host sets `ModuleLoader`, which gives a name and a text for a specifier, and calls `ImportModule(specifier)` and then `RunJobs()`. A variable that a module exports is a cell
  that the importing functions hold like a captured variable, so an import costs what a closure costs. `import()`, `import.meta.url`, cycles and `await` at the top work (`Tests/modules/`).

Not there: `yield*` in an async generator, `with` and direct `eval`, big integers, `super()` and `new.target` in an arrow function, and most of the library.
`NotSupportedException` says so while it compiles.

Known gaps: `arguments` is an array and not tied to the parameters; a private name is one for each class in the source, not for each time the class is made; a changed `Symbol.iterator` of arrays is not asked when a rest parameter is only passed on; a namespace's exported variable is copied when it is declared; modules with `await` at the top run one after the other and not side by side; `ns.name` through a namespace object is a getter and slower than an import by name; a function of a module in a
cycle is there only when that module starts; generators inside generators go 200 deep; a function declared in a block is not
visible around it in code that is not strict; the table of names never shrinks; `delete` takes time for all names of the object; an array cannot have holes of more than a million places.

## Writing a library function

One file of `Engine/Library/` for each group, one `Setup..` method in it that the constructor of `Runtime` calls. `Array.cs`, `Error.cs` and `Symbol.cs` are examples.

1. A function is `(r, at, n, to) => bool`. `this` is `r.Stack[at]`, the `n` arguments are `r.Stack[at + 1]` ..; `r.Argument(at, n, k)` is a copy, undefined if it is missing. Never read past `n`.
2. The result goes to `r.Stack[to]` last, because `to` can be the place of `this`: `return r.Return(to, Value.Of(..))`, or `SetNumber`, `SetBoolean`, `SetObject`, which copy less.
3. An error is `return r.FailType("..")` or `return r.Fail("RangeError", "..")`; both are false. Whatever returns false has set the error: pass it on at once. Never throw.
4. Arguments: `NumberArgument`, `PlaceArgument` (a place in a text or array), `FunctionArgument`, `ObjectArgument`, `ThisArray`, `ThisText`, `ThisData<T>` (the C# object behind a Map or a Date).
   `ToNumber`, `ToText`, `ToPrimitive`, `Get`, `Put` can call a script, for a getter or `valueOf`.
   Anything iterable: `ToList(register)` makes an array of it, to be read only, since a plain array is one itself. One by one it takes two registers: `OpenIterator(at)`, `StepIterator(at, to)`
   (1 a value, 0 the end, -1 an error), and `CloseIterator(at, failed)` when you stop before the end. An iterator of the library is a sealed class from `LibraryIterator`: `Library/Iterator.cs`.
5. After anything that can call a script `r.Stack` can be another array, and arrays and objects can have changed: hold no `ref` into the stack or into `Items`, and read `Length` again.
6. To call back: `int c; if (!r.Reserve(4, out c)) return false;`, then `this` in `Stack[c]`, arguments after it, `if (!r.Call(f, c, 3, c)) return false;`, the result is in `Stack[c]`. `Construct(f, c, 3, c)` is `new f(..)`. What only C#
   holds across a call is not counted for the memory limit; put it in a reserved register.
7. Memory: `if (!r.Room(bytes)) return false;` before an allocation whose size the script chooses (`RoomForText(length)` for a text), `r.Charge(bytes)` for a small one. Sizes: `PlainObject.Bytes`,
   `JsArray.Bytes + 16 * items`, texts `24 + 2 * length`. A C# object in `Data` that holds more implements `IHeld`.
8. Time: a loop whose length the script chooses says `if (!r.Work(units)) return false;`, a unit being about an instruction of a script; once after a short loop is enough.
9. Defining: `Method(o, "name", length, f)`, `Getter(o, "name", get, set)`, `Constructor("Name", length, proto, f)` (`r.NewTarget` is null when it is called without `new`; a class that extends it
   works by itself), and `Define(o, NameOf("PI", true), Flags.None, value)` for a value with flags. A symbol such as `SymbolIterator` is a `Name` and goes wherever a name goes.
10. An object is `new PlainObject(ObjectShape)`, an array `MakeArray(items, count)`; own classes keep one `Shape`, as `RegExpShape`. New prototypes come from `NewProto()`. Change names, flags or
   prototypes only through `Define`, `Put`, `AddProperty`, `Rebuild` and `SetPrototype`: they tell the caches.
11. Names: `NameOf(text, true)` for a name that is kept, `KeyOf(ref value, add, out at, out name)` for a key of a script, which is a place (`at >= 0`) or a name. No state in static fields.
12. Tests are lines in a `.js` file in `Tests/`, whose last value is a text; `check.sh` compares each with Node. A loop over a library function belongs in `limits.sh`.

## Measured

NativeAOT, x64, one core, the best of 30 short processes in a new order each round; geometric mean of the times over the nine games and over the fourteen loops of `more.js`.
The program `v16`, twice, gives 1.000 and 0.997.

| | games | more.js |
|---|---|---|
| `v16`: the trial with values of 16 bytes and joined texts | 1.00 | 1.00 |
| the trial (24 bytes) | 1.10 | 1.22 |
| this engine without the four values inside an object | 1.04 | 1.02 |
| this engine | 1.06 | 1.00 |
| QuickJS-ng | 1.39 | 1.45 |

So everything that the first list adds costs about 4% together. `game_events` (1.11 to 1.13), `game_parse` and `game_inventory` pay the most. `text_keys` is 1.22 to 1.27, because a text made at run
time has to be looked up in the table of names first.

With the own parser in place of Acornima (both at the commit that brought it in) the NativeAOT program has 4.9 MB instead of 9.7, `games.js` is parsed and compiled in 0.29 ms instead of 0.46, and the
nine games take 1.04 (the program before, twice: 0.993) and `more.js` 0.98 (0.976). By instruction counts `game_events` and `game_vectors` need 2% more, in calls: `arguments` and `new.target`.

As IL2CPP code (Unity 6000.0, x64, six rounds of four link orders), times our Lua engine over the nine games:

| | |
|---|---|
| 74f6bf3d, before errors and limits, four values inside every object, arrays too | 0.91 |
| 08f10a07, with errors and limits, four values inside plain objects only | 0.91 |
| 08f10a07 without the four values | 0.96 |
| QuickJS-ng | 0.97 |

The mean hides that errors, limits and the classes for names and objects cost something: against 74f6bf3d `game_parse` takes 1.16, `game_path` 1.10, `text_build` 1.20, `text_chars` 1.18, `closures`
1.10, `text_keys` 1.06; `game_vectors`, `game_results` and `game_entities` take 0.94 to 0.95. In an earlier round values of 16 bytes gave 0.94 and those of 24 bytes 0.97. In `text_build` the collector
marks more: a text that is not joined yet has a reference to its runtime.

JsEngine.dll with the parser has 390 KB (`netstandard2.1`, Release), of which regular expressions and texts are 156 and their tables of Unicode about 65.
