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

**For a game: [API.md](API.md)**, the public types with samples. They are a thin layer in `Engine/Api`; everything else is internal. `cd Tests/Api && dotnet run -c Release` tests them, runs the samples and
compares the page with the DLL. `Unity/` is the package for Unity; `Unity/check.sh` stages it and checks it without Unity. It fails for a member of .NET that nobody looked for in the class libraries of Unity ([how](Unity/Members/README.md)).

## What is there

- **Errors.** An error is a state and a jump: a method that finds one puts it in `Runtime.Error` and returns false, and the loop looks for the innermost `try` in a table of ranges.
  `finally` is compiled once; a register says how it was entered. A .NET exception is thrown only to C# code outside.
- **Where an error was made.** `error.stack` has the form of V8, `at f (file.js:12:5)`, with the names of library functions and the places of a `.ts` file as it was written (`Errors.cs`). An error keeps
  the functions that were running, at most `Error.stackTraceLimit` (10, up to 100) and 32 bytes each, and the text is made when somebody reads it. C# gets a `JsError` with `Text`, `Name`, `File`, `Line`,
  `Column` and `ScriptStack`; `Evaluate` takes the name of the file. The places of the instructions are packed: 1.3 to 1.4 bytes for an instruction, where an `int` for each was 4. A function that
  C# code calls from the loop has no frame, so its name comes from the instruction that called it; one that another library function calls is not in the stack.
  After an `await` the functions that wait follow, `at async f (file.js:4:9)`, through `Promise.all` and its like too (`async-stack.js`). They are found when the error is made, since they wait no
  longer when somebody reads it: up to ten steps from promise to promise. A program without errors pays 16 instructions of 3,051 for each `await`.
- **Messages** are those of V8: `o.nested.b is not a function`, `Cannot destructure property 'a' of 'u' as it is undefined.` The names are read from the source when the error happens. `mistakes.js` has 151
  mistakes: 126 give the same message, line and column as Node, and `mistakes.txt` shows both sides of the other 25, 21 of which differ only in the column.
- **console.** `Runtime.Console` is one delegate, `(level, text)`; without it nothing is formatted. `log`, `info`, `warn`, `error`, `debug`, `trace`, `assert`, `count`, `time`, `group`, `dir` and `table` print objects as Node
  does (`console.js`, 345 lines the same) and call no getter. `ConsoleDepth` is 2; `ConsoleLength` cuts a call at 100,000 characters and `ConsoleObjectLength` an object at about 10,000. `app log Tests/big.js`
  prints a million numbers, a circle of objects, 100,000 names and such: 0.001 to 0.5 ms on NativeAOT, up to 0.9 on Mono, and the first call up to 2 (7 to 12 for a text of 5 MB that is not joined yet).
  With `Console` null 12,000 calls make no garbage.
- **In Unity** `Debug.LogException(e)` shows the text of a `JsError` and its `StackTrace`, which begins with lines such as `Enemy.aim () (at Assets/enemy.ts:8)`. The Console makes links of them that open the
  file at the line, if `Evaluate` and `ModuleSource.Name` get the path in the project. The link has no column. In a message of its own nothing is a link, so give the texts of `console.error` through
  `JsError.WithLinks(text)`, in the editor only. This follows Unity's published source (2021.3 and 6000.0); nobody has clicked it in an editor yet.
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
  nobody gets. They have a short way for an object that nothing was changed of (`IsUntouched`) and the way of the standard for others.
- **Texts.** All of `String` but `new String`. Upper and lower case come from tables of Unicode 17 (`CaseMappings.cs`), so they are the same on every runtime. `normalize` asks .NET, which knows only ASCII in a
  program with invariant globalization, as `Host` is; `localeCompare` has the order of ICU for ASCII and code units for the rest. Unity's own (IL2CPP) agrees with V8 for all accented Latin, Greek and Cyrillic letters and Hangul, and differs for some 600 rare characters: compatibility forms of Chinese ones, Balinese, most above 0xFFFF.
- **The language.** Functions with defaults, rest and patterns; arrow functions, which take `this`, `super` and `arguments` with them; classes with `extends`, `super`, fields, static blocks,
  accessors, computed and private names; destructuring; spread; `switch`, `for-in`, `for-of`, labels, `?.`, `??`, templates and all assignment operators. `language.js` has 106 lines that agree
  with Node.

- **`Object`, `Function`, `Reflect`, `Boolean`**, in full. `objects.js` has 149 lines that agree with Node. `new Function` compiles a text at run

- **Typed arrays**, if the host calls `Library.Buffers.Install(runtime)`: `ArrayBuffer` with `resize` and `transfer`, the ten kinds from `Int8Array` to `Float64Array` with `Float16Array`, and `DataView`
  (`Library/Buffers.cs`, `buffers.js`). [Below](#typed-arrays) is what they cost.

  time: a host that does not want that deletes `Function` and its `constructor`. A bound function takes one of the 200 levels of C# calls.
- **`arguments`** is an object with its elements in an array. In code that is not strict it is tied to the parameters, as `arguments[0] = 1` and `a = 1` can show it: only a function that assigns to a parameter or
  hands `arguments` out, other than with `apply`, `call` or `...`, pays for it with parameters in cells. `arguments.js` has 20 lines.
- **Private methods** stay in the prototype; an object gets one hidden property, the brand, whose value is that prototype. A class with private names that is made a second time gets a copy of its code with new
  names, so the first one, which is all that most programs have, pays nothing (`private.js`).
- **Arrays with holes that nobody has room for** (`SparseItems.cs`, `sparse.js`). A write more than 2^20 places behind the last one, or a length more than 2^22 larger, makes an array sparse: `Items` keeps the
  places at the start, the rest is by place in `FarItems`, and a place from 1e9 on is a name that also counts for the length. The loop does not know it: such an array has `Odd`, so a write goes to `SetElement`, a read
  outside of `Items` to `ReadElement`, and `for-of` to `StepIterator`. `forEach`, `slice`, `concat`, `splice`, `sort`, `reverse`, `indexOf` and the like go from item to item (`NextPlace`). When `Items` reaches the
  length, it is a plain array again. What needs a dense copy (`with`, `toSorted`, `toReversed`, `toSpliced`, a list for C#) says `Invalid array length` from 2^26 holes on.
- **`RegExp.$1` and the other old names** (`Library/RegExpStatics.cs`) keep which expression matched last and where the search began, and do that match again when somebody reads one: a match costs three writes more. So the last text that matched stays in memory until another one does.
- **A function is compiled at its first call** (`Compiler.Late.cs`, the parser's half in `Parser.Late.cs`; `late.js`). The load reads all of a text, so an early error comes then, but of a function inside only a note
  stays. Not with a debugger or `HotReload`, not in an engine's first 12,000 characters, and not around a direct `eval`. `app late run FILE` has all functions late, `app open FILE` says what a load takes.
- **Direct `eval` and `with`** (`Compiler.Eval.cs`, `eval.js`). A call of `eval` by its name keeps the parser's scopes; the text is parsed with them around it and compiled like an arrow function there, so names,
  `this`, `super` and `#x` are what they are at the call. Variables that such a text can see are in cells. A name that a `with` or a `var` of such a text can take first asks a hidden object. Code without the
  two has no instruction more. An `eval` costs a parse each time and one of the 200 levels of C# calls.
- **Old code** (`old.js`): a function declared in a block is a `var` outside it too, `this` is an object, `delete x`.
- **Big integers**, if the host calls `Library.BigInts.Install(runtime)`: literals in all bases, all operators, comparisons with numbers and texts, `BigInt()`, `asIntN`, `asUintN`, `toString` in every base
  (`Library/BigInt*.cs`, `bigint.js`). [Below](#big-integers) is what they cost. Without the call `BigInt` is not defined and a literal is a syntax error.

- **Attributes of elements.** `Object.freeze([1, 2])` or a getter at `a[0]` gives the array an `OddItems` (`Descriptors.cs`). The values stay in `Items`, so reading is as fast as before; the loop leaves
  writing to an array that has one to `SetElement`.

- **Proxies** (`Library/Proxy.cs`), with all traps and the checks of what they say. A proxy has an empty shape of its own, so the caches never know it and the loop has nothing about it. `for-in` asks for the
  descriptors of all keys before its first step.

- **Waiting.** A generator or an async function that waits is a copy of its registers and a place in its code (`Generators.cs`). Promises are in `Library/Promise.cs`; the host runs what they
  have waiting with `RunJobs()` and hears of rejections that nobody handles through `UnhandledRejection`. `iterators.js` compares the order of all of it with Node.
- **TypeScript** ([in short](../../../../docs/TypeScript.md))**.** Types are dropped; `enum`, `namespace`, `import a = N.b` and parameter fields have code (`Compiler.TypeScript.cs`), with the output of `tsc` for ES2022 as the judge
  (`typescript.sh`). Types are read by the grammar of TypeScript 5.9's parser, so a wrong one is refused with its line and column; what only its checker finds is not looked for. In 64,000 random texts
  no valid one was refused, and TypeScript's own test cases are read to 99.4% and run as in Node to 98.9% ([cases.md](Tests/typescript-cases/cases.md)); of those with one token changed about 1 in 75 is judged differently, mostly `?T` and `!T`, which TypeScript refuses only in its checker. A `const enum` is an object as with `isolatedModules`, and its uses are constants. An exported variable of a namespace is a property of its object, inside too. An import that
  no code uses is not loaded. Decorators are those of the standard (TypeScript 5 without a flag); the older kind, `experimentalDecorators`, is not there, and a parameter with a decorator is refused. [TypeScript.md](TypeScript.md) is for who writes scripts: the `tsconfig.json`, the types of what the engine has, and games of several files. Field initializers see parameter fields, as with the older targets. `export =` and `import x = require()` are errors that say what to write instead.
  JSX in `.tsx` and `.jsx`, and packages of npm with CommonJS, are [modules](Modules/README.md) that a game adds.
  The compiler of TypeScript itself runs here too, and says of all its 12,046 test cases what it says in Node: [TypeCheck](TypeCheck/README.md) shows the type errors in Unity's Console, as an option of the package.

- **A profiler**, by function and by line, which costs the loop nothing: [Profiler.md](Profiler.md).
- **What lives, and who holds it**, for leaks: counts by class and line, their difference, and the shortest way from the globals to an object, over the border to C# too: [Heap.md](Heap.md).
- **A debugger** for editors, over a socket, which costs the loop nothing: [Debugger/README.md](Debugger/README.md). Code that looks at an instruction of a function can meet `Op.Trap` there, but not at
  the one that runs now or that called something.

- **`using` and `await using`**, with `DisposableStack`, `AsyncDisposableStack` and `SuppressedError` (`Library/Disposable.cs`). A block with one is a `try` with a `finally` whose end is an instruction. Node 22
  does not have them, so `using.txt` was checked by hand, and test262 has 700 runs.

- **Modules.** `import x from "./x.json" with { type: "json" }` reads JSON. The host sets `ModuleLoader`, which gives a name and a text for a specifier, and calls `ImportModule(specifier)` and then `RunJobs()`. A variable that a module exports is a cell
  that the importing functions hold like a captured variable, so an import costs what a closure costs. `import()`, `import.meta.url`, cycles and `await` at the top work (`Tests/modules/`): the functions of all modules are made before the first one runs.

- **A module can get another text while its objects live** (`Reload.cs`, for the host `Engine.Reload`): [what it keeps](API.md#new-code-while-the-game-runs). The new text is compiled twice, once to see what
  it has. A function that lives gets the code of its successor and the cells it wants, by the names of the variables; so each function is on a weak list and each variable at the top in a cell, which is only so
  with `Runtime.HotReload`. Which function is which: those with the same text first, between them by place and name.
- **Compiled scripts as files** (`Bytecode*.cs`, [Bytecode.md](Bytecode.md)): `CompiledScript.Save` and `Engine.Load`. A script starts in 10 to 32% of the time that its text takes; the parser and the compiler are 220 KB of a download, which a game with
  nothing else could leave out. `JsCache` compiles a text once on the
  phone and keeps that for later starts, which take 20 to 45% of the time then. A change of the instructions needs a line in `Bytecode.Table` and a new `Bytecode.Version`: `Tests/bytecode.sh` says so.
- **Threads:** [who may call what](API.md#threads).
- **Numbers and dates.** No runtime reads or writes a number for the engine: Mono misreads some and throws for `1e999`. `Numerals.cs`, beside the parser, finds the shortest digits, exact ones for
  `toFixed` and its like, and the nearest number of a text ([Numbers](#numbers)). Local time is one fixed zone that the host sets, `TimeZoneMinutes` and `TimeZoneName`, UTC if it does not; `RandomSeed` makes
  `Math.random` repeat itself. `toLocaleString` of numbers and dates writes American English whatever is asked for, and knows `minimumFractionDigits` and `maximumFractionDigits` only.
- **Long literals** (`Data.cs`). A list or an object of 32 and more numbers, texts and other such literals is one constant that one instruction copies: 100,000 items are no problem, and mixed lists are cut
  into pieces. Everything else in a function is limited to 32,767 constants, registers, names and functions, and a jump to the first 65,535 instructions, since a field of an instruction has 16 bits; beyond that is a SyntaxError.
- **JSON** reads and writes without calling itself, so a text of 100,000 levels works. The language says that a setter of `Date` reads the time before it asks for its arguments; V8 does it after.

Not there: daylight saving time of `Date`, and `Intl`. `Temporal` and `Intl` are [modules](Modules/README.md). `NotSupportedException` says so while it compiles where it is syntax.

`Tests/engine-tests` runs the tests that V8, JavaScriptCore and SpiderMonkey have for themselves; its [README](Tests/engine-tests/README.md) says how they are judged and what fails.

Of the draft of December 2026 all functions are there that work without a second thread: `Iterator.concat`, `zip`, `zipKeyed`, `chunks`, `windows`, `includes` and `join`, `getOrInsert`, base64 and hex of `Uint8Array`,
`Math.sumPrecise`, `JSON.rawJSON` and the source text for a reviver (`Tests/library-2027.js`). Left out: immutable buffers, `Promise.allKeyed` and what else is still a proposal.

test262, with the runner of `research/javascript-conformance`: its own.md (`own.md` on the branch `research/javascript-conformance`) has the numbers. None ends in an exception of C#. As IL2CPP code (x64) 47,955 files, all but the modules, end as on .NET, but for three of `normalize`, which only Unity gets right.

Left out on purpose: `f.caller` and `f.arguments` say what the standard lets every engine say, a TypeError, also for a function that is not strict, where browsers give the caller or null. `caller` would let any
script walk up to the functions of the game that called it, and both need a look at the frames while they run: a frame has neither the arguments that were passed nor a way to it from the function. `arguments` and
`arguments.callee` are there.

`o.apply(x, arguments)` with an `apply` that is not that of functions gives an `arguments` whose items are not the parameters themselves: else each function that only passes its arguments on would keep them in cells.

A write into a hole does not call a setter that a script put at that place of `Array.prototype` or `Object.prototype`, since the loop would have to look at the hole before each write; a write behind the end does.

Known gaps: a place above 999,999,999 is a name and comes after the smaller ones; a getter in the argument of `Math.floor(o.x)` that puts another function into `Math.floor` does it for this call too; modules with `await` at the top run one after the other and not side by side; `ns.name` through a namespace object is a getter and slower than an import by name; a function of a module in a
cycle is there only when that module starts; generators inside generators go 200 deep; 

- **Arrays, `Map`, `Set`, `WeakMap`, `WeakSet`**: all of ES2025, `Set` with `union` and the other six, and `Map.groupBy`. The methods with a function read `this` item by item. The others work on the
  items of a plain array (`IsPlainArray`); an array with fixed elements or getters, one whose prototype has elements and what is only like an array go step by step as the standard says
  (`ArrayLike.cs`). The sort merges places in a list, so it is stable and loses nothing when the function lies. The entry of a weak collection is a private property of its key, an object or a symbol:
  the values of a `WeakMap` that is gone stay as long as their keys. `arrays-fuzz.py` makes random calls.
  Not as in Node: `Array.prototype` is no array itself, an array of more than 67 million items is refused, `next` of one kind of library iterator works on another, and what `join`, `flat` and the
  methods that copy ask of an object that is only like an array can come in another order.
- **`Iterator`** with `map`, `filter`, `take`, `drop`, `flatMap`, `reduce`, `toArray`, `forEach`, `some`, `every`, `find` and `Iterator.from`. An argument that is wrong closes the iterator, as the standard
  says since 2025 and Node 22 does not. Helpers of helpers go 200 deep.
- **`WeakRef` and `FinalizationRegistry`** see what the collector of .NET does. An object that a job has seen stays until the next job or the next call from C#. A cleanup function runs in `RunJobs()`, when
  the collector has run since the last look, so a host that never calls it never hears of anything. Unity's collector looks at the stack without knowing what is a pointer there and may keep an
  object for any time: nothing in a game should need the call.
- **`encodeURI`, `decodeURI`**, both with `Component`, `escape`, `unescape`, without `System.Uri`.
- **Hostile calls.** `Tests/hostile.py` calls every function a script can reach with frozen arrays, iterators that lie, getters that throw and the like, 20,000 calls for each seed. Only an exception of .NET
  or a hang is a failure; 60 seeds have none.

## Size

ARM64 code of IL2CPP, `-Os`, stripping level High, compressed, what it adds to an empty program (`UnityLocal/size.sh` with `LIBRARY`, 2026-12-25). A group is what goes when its `Setup` method is empty; what
two groups share is in neither.

| | download | machine code |
|---|---:|---:|
| the engine with its parser and all groups | 647,009 | 973,868 |
| `String` | 50,469 | 43,712 |
| of it `normalize`, with the tables of .NET | 29,827 | 9,996 |
| `RegExp` | 39,062 | 30,128 |
| `Array` | 25,059 | 46,756 |
| `Object` and `Reflect` | 19,650 | 40,456 |
| `Map`, `Set` and the weak ones | 11,644 | 24,124 |
| of it the methods of `Set` from 2025 and `groupBy` | 3,839 | 7,216 |
| `Promise` | 9,613 | 18,696 |
| `JSON` | 8,175 | 18,360 |
| `Math` | 7,963 | 17,088 |
| `Number` | 7,131 | 15,768 |
| `Iterator` with its helpers | 6,522 | 12,892 |
| `WeakRef`, `FinalizationRegistry` | 5,023 | 9,136 |
| `Function` | 4,112 | 7,080 |
| `encodeURI` and the like | 2,699 | 5,324 |

What cost much and gave nothing: `Uri.IsHexDigit` for `0x` numbers brought 90 KB of `System.Uri`. A `List`, `Queue` or `Dictionary` of a struct is compiled again for each struct, 13 to 21 KB of machine code
each: `Rows<T>` is the list and the queue here and has three methods, and in place of nine lists, two queues and a dictionary it made the engine 66,152 bytes smaller to download and 209,940 in machine code.
One array of pairs in `Math` was 14 KB of machine code.

TypeScript, its types and what has code, is 56,848 bytes of the machine code and 28,738 of the download, 5% and 4% of the engine with the whole library, in the same measure: against a copy whose parser has
`const bool m_TS = false`, without the cases of the compiler for it. The grammar of the types costs plain JavaScript nothing: 1,574,697 instructions to parse `games.js` instead of 1,629,151, and 53.23 million instead of 53.20
for 222 KB of the tests as one file (5.3 ms and 4.6 MB of garbage, before 5.2 and the same; NativeAOT, x64). 204 KB of TypeScript take 4.8 ms and 3.0 MB, 5% and 1% more than when brackets in types were skipped.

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
   For what a script may forbid use `Descriptors.cs`: `GetOwn` and `DefineOwn` with a `Descriptor`, `OwnKeysOf`, `CreateProperty`, `PutKey` (a write as strict code does it), `ToObject`, `Box` and `Unbox` for
   `new Number(5)`, `Construct` for what `new` does. **An array whose `Odd` is not null can be frozen: write to it with `SetElement` or `PutKey`, never into `Items`**, and a hole in it can be an accessor.
11. Names: `NameOf(text, true)` for a name that is kept, `KeyOf(ref value, add, out at, out name)` for a key of a script, which is a place (`at >= 0`) or a name. No state in static fields.
12. A large part of the language that few games need is a [module](Modules/README.md), with an assembly of its own. A smaller group that few scripts need is a nested class of `Runtime` that `Library.<Group>.Install(runtime)` makes, as `Buffers.cs` does. The core may name only an abstract class of `Objects.cs`
   (`ElementView`), never the group: then the linker takes it out of a program that does not call Install.
13. Tests are lines in a `.js` file in `Tests/`, whose last value is a text; `check.sh` compares each with Node. A loop over a library function belongs in `limits.sh`.
    A `double` becomes 8 or 16 bits only by way of `int`: `(short)d` of a larger number is another one on ARM64. Numbers become texts through `r.NumberText` and `Numerals`, never `ToString`.
14. `Tests/packages/run.py [NAME]... -- dotnet out/app.dll` runs 28 packages of npm, Prettier, Terser and Babel among them, as they come, with the module [Packages](Modules/Packages/README.md), against Node 24: lodash, ramda, underscore, immutable, immer, redux, rxjs, zod, dayjs, moment, xstate, mistreevous, matter-js, gl-matrix,
    mathjs, decimal.js and others. `packages.txt` has version, hash and what each needs; they are downloaded into a cache, never committed, and install nothing. Run it after a change of properties, shapes or the compiler: it found what test262 does not.

## Measured

**On programs that others chose**, Octane and JetStream 3, against QuickJS-ng and Jint: [JavaScriptBenchmarks](../JavaScriptBenchmarks/README.md). As IL2CPP code 1.07 of QuickJS-ng's time, 0.90 without *Use incremental GC*, and 2.6 of its peak memory (2026-12-25). What each kind of value takes is there too, and how long the collector stops a game.

Direct `eval`, `with` and the repairs from the npm libraries (`research/javascript-fixes` at 7ae8b687 against the core at 0dcd77b7), NativeAOT, x64, the best of 14 short processes: games 1.001, `more.js` 1.004; the core
twice 0.995 and 0.996. Ten files without the two, from the games to mathjs (113,388 instructions), compile to exactly as many instructions as before. The program is 181 KB larger. Not measured: IL2CPP.

The fixes for test262 (`research/javascript-fixes` at 31c8485c against the core at 12c6e681, with what other branches brought in between), NativeAOT, x64, the best of 10 short processes: games 1.005, `more.js` 1.008; the
old program twice 1.011 and 1.002. `missing_name` takes 1.16. In loops of a million, three processes: a function that adds up its `arguments` takes about 0.05 µs more for a call, `new` of a class with a private method
0.03 µs more, and calls of the method no more.

`Object`, `Function`, `Reflect` and `Boolean` against f86a4d2f, NativeAOT, x64, the best of 12 short processes, three times: the nine games take 1.04 to 1.07, `more.js` 1.04 (the same program twice: 1.00). It is not
work: by callgrind over `games.js` the loop runs 5,789,064 instructions instead of 5,784,589 and `Enter` as many as before, and the old engine with nothing new but the test for `Odd` takes 1.00 to 1.01. What
is left is where the code lies. Not measured as IL2CPP code. The program grows from 4.96 to 5.10 MB.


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

**What an error costs.** `Tests/throw.js` and the same loops in Lua, `throw.lua`: ns for one error that is thrown and caught, or one `try` or `pcall` without. IL2CPP code (Unity 6000.0, x64, incremental
collector, stripping level Minimal), the best of two rounds of four link orders; the engine twice gave the same to 6%. C Lua is 5.5.1 with clang `-O2`. Garbage in bytes, from .NET 10.

| | this engine | garbage | our Lua engine | garbage | C Lua |
|---|---|---|---|---|---|
| `no_error`: a `try` around a call | 26 | 0 | 152 | 0 | 45 |
| `value`: `throw a` | 37 | 0 | 2,970 | 1,378 | 168 |
| `error`: `throw new Error("x")`; `error("x")` in Lua | 438 | 224 | 5,834 | 2,664 | 419 |
| `mistake`: a field of undefined | 735 | 440 | 4,774 | 1,880 | 578 |
| `error_deep`: 20 calls down | 1,326 | 416 | 13,594 | 6,888 | 979 |
| `value_deep`: 20 calls down | 566 | 0 | 7,816 | 3,280 | 693 |
| `no_error_deep`: 20 calls | 696 | 0 | 1,501 | 0 | 558 |
| `stack`: the error and its stack as a text; `xpcall` with `debug.traceback` | 6,213 | 1,104 | 12,813 | 5,712 | 9,216 |

QuickJS-ng is not in the table: its source could not be fetched where this was measured. An error here is a value and a jump, while the Lua engine throws a .NET exception.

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

Errors, messages and console: 478 to 508 KB for JsEngine.dll, and the nine games take 1.00 of the time of the core at fd8c4199, `more.js` 0.99 (that core again: 1.00 and 1.01; ten rounds).

**The steps of the standard** in the library (`Tests/library`, 1,650 lines that Node gives too, and `LEFT-OUT.md`): what a proxy, a getter or an odd argument sees. JsEngine.dll went from 697 to 708 KB and the
NativeAOT program from 8,092 to 8,110 KB (against 0dcd77b7). The nine games take 0.997 of the time before, that program again 1.000, `more.js` 0.998 and 0.999 (25 rounds, x64); an element of a typed array costs what it did; the loop executes the same number of instructions in `game_vectors` and `game_entities`.
`Array.prototype` is an array and `Function.prototype` a function now, and the caches of the loop read from a `PlainObject` that shares their values, so a call of a method costs what it did.
`Array.fromAsync` is a script inside the library (`Scripted.cs`), compiled when somebody calls it. These changes have not been run against test262 yet: the number above is older.

Before the other groups of the library JsEngine.dll with the parser had 390 KB (`netstandard2.1`, Release), of which regular expressions and texts are 156 and their tables of Unicode about 65.

## Numbers

**Text.** `toString`, also with a radix, `toFixed`, `toPrecision`, `toExponential`, `parseFloat`, `parseInt`, `Number(text)` and `JSON` give what Node 24.22.1 gives, on every platform. 1,000,000 numbers (random bits,
halfway cases, denormals, neighbours of powers, 17 digits; `Tests/digits.js`, seeds 1 to 100 with 10,000 each) went through all of them on .NET 10, NativeAOT, Unity 6000.0.85f1's own Mono and as IL2CPP code for x64
and ARM64 (qemu): not one digit differs. No class library is asked, so there is nothing that a platform could do its own way.

**`+`, `-`, `*`, `/`, `%`, `Math.sqrt` and all that rounds** are the same on every device, by the rules of the hardware (IEEE 754). il2cpp calls a function for each operation, so clang joins no product and sum.
A NaN has the same bits in a buffer everywhere.

**`Math.sin` and its like are not.** The library of the device's system answers, and each has its own last digit: `Math.cos(0.1)` is 0.9950041652780258 on Linux and ...257 in Node. How many of 20,000 results are another
number, always by one or two last places (three for `cbrt`), 2026-12-25:

| | the engine on Linux, against Node | glibc 2.39 against Android's (NDK r27c) | Android's against Node | musl 1.2.4 against Node |
|---|---:|---:|---:|---:|
| `sin`, `cos` | 3.3%, 3.1% | 3.1%, 2.9% | 0.9%, 0.9% | 0.9%, 0.9% |
| `tan`, `asin`, `acos`, `atan` | 3.7%, 5.3%, 6.8%, 5.0% | the same shares | 0 | 0 |
| `atan2` | 17.3% | 17.3% | 0 | 0.01% |
| `exp`, `log` | 8.9%, 6.2% | 0 | 8.9%, 6.2% | 8.8%, 6.2% |
| `log10` | 2.4% | 11.3% | 11.4% | 11.4% |
| `sinh`, `cosh`, `tanh` | 2.0%, 8.0%, 0.2% | 0.1%, 0, 0.2% | 1.9%, 8.0%, 0 | 0.4%, 8.3%, 4.6% |
| `asinh`, `acosh`, `atanh` | 2.7%, 3.2%, 0.04% | 0.01%, 0, 0.04% | 2.7%, 3.2%, 0 | 2.9%, 3.3%, 0.03% |
| `pow`, `**` | 0 | 0 | 0 | 0.04% |
| `log2`, `log1p`, `expm1`, `cbrt`: made from the others | 11%, 13%, 10%, 15% | | | |
| `hypot`, `sqrt` | 0 | 0 | 0 | 0 |

.NET, Mono and IL2CPP on one x64 PC gave the same numbers, since all ask glibc; IL2CPP for ARM64 with glibc differs from that in 4% of `cbrt` and 0.02% of `asinh`. But glibc also chooses by processor: without FMA
instructions 0.1% of `sin` differ and 0.04% of `pow`, so two PCs can disagree. A Web build has a library made from musl. Not measured, because they are not to be had here: the libraries of Apple and Windows and
those of real phones, whose Android has its own version. Expect the same of them.

**For a game that runs in lockstep on several devices, or replays inputs**, one last digit is enough: it grows until a comparison goes the other way. Such a game needs

- the module [DeterministicMath](Modules/DeterministicMath/README.md): all of the table in C#, the same bits everywhere;
- `RandomSeed`, and no `Date.now()`, `performance.now()` or timers in what must repeat;
- no numbers from Unity that are not the same either: `Mathf.Sin`, physics, `Time.deltaTime`.

**The speed of numbers and texts**, ns for one number in a loop of `sink += ('' + a[i]).length`, of which 20 are the loop's and 36 QuickJS-ng's; the best of 4 runs in turn on one core, x64, 2026-12-25; QuickJS-ng v0.19.0 with `clang -O2`. *Before* is what toString with a radix, `toPrecision` and
`toExponential` took until they stopped to make arrays and to write digits that nobody sees:

| | NativeAOT | IL2CPP | before | QuickJS-ng |
|---|---:|---:|---:|---:|
| `'' + x`: 0 to 7,000; 9 digits | 92, 94 | 117, 129 | 76, 74; 121, 137 | 92, 96 |
| `'' + 123.45` | 109 | 156 | | 375 |
| `'' + x` with 17 digits; `1.2e-100` | 180, 195 | 273, 297 | | 312, 1,750 |
| `toFixed(2)`, `toFixed(0)` | 102, 96 | 144, 137 | | 117, 102 |
| `toPrecision(4)`, `toExponential(3)` | 102, 106 | 148, 152 | 359, 367; 469, 453 | 129, 133 |
| `toString(16)` of 9 digits | 137 | 141 | 609; 2,125 | 82 |
| `toString(36)` of a fraction | 250 | 305 | 672; 2,250 | 391 |
| `+'4242'`, `+'123.45'` | 62, 66 | 60, 66 | | 98, 152 |
| `+` of 17 digits, `+'1.2e-100'` | 109, 164 | 133, 211 | | 211, 641 |
| `parseFloat('123.45')`, `parseInt('123456789')` | 62, 86 | 66, 109 | | 160, 129 |
| `JSON.stringify` of 1,000 whole numbers, of 123.45, of 17 digits | 55, 68, 144 | 106, 102, 250 | | 78, 359, 289 |
| `JSON.parse` of the same | 38, 53, 109 | 44, 66, 141 | | 82, 109, 156 |

Behind QuickJS-ng are the whole numbers as a text (from 0 to 1,023 the text is kept, which costs nothing) and `toString(16)`: as IL2CPP code a third of that is the new text, and each character that is written is checked.

## Typed arrays

**Safe.** The data is one `byte[]`. A number is read and written through a span of its own few bytes, whose bounds .NET and IL2CPP check, or through an index; there is no `Unsafe` and no
`MemoryMarshal`. If the engine is wrong about a length, a script gets other bytes of its own buffer or a .NET exception. A NaN that comes out of a buffer is always the plain one: the tag of a
`Value` is in the bits of a NaN, and a script can write any bits, so without this it could make an "object" out of a number. `buffers.js` tries this through each way to read.

**One representation is enough.** An array of the kind itself (`double[]`) beside the bytes would save a nanosecond or two. ns for one access, not inlined, 2026-12-25, x64, one core:

| | NativeAOT | IL2CPP, Unity 6000.0 |
|---|---:|---:|
| read a double: `double[]`, `BinaryPrimitives`, `BitConverter`, shifts | 2.8, 2.8, 2.9, 3.7 | 4.4, 4.4, 4.4, 4.8 |
| write a double: `double[]`, `BinaryPrimitives`, shifts | 2.8, 3.7, 7.5 | 1.2, 3.4, 3.6 |
| read a float: `float[]`, `BinaryPrimitives`, `BitConverter`, shifts | 3.2, 4.1, 5.2, 6.0 | 4.3, 4.2, 4.3, 4.2 |

**In a script**, ns for a round of `for (let i = 0; i < 1000; i++)`, of which the empty loop is 8:

| | plain array | `Float64Array` | `Float32Array` | `Uint8Array` |
|---|---:|---:|---:|---:|
| `s += a[i]`, NativeAOT | 19 | 24 | 25 | 25 |
| `a[i] = i`, NativeAOT | 16 | 27 | 28 | 29 |
| `i < a.length`, NativeAOT | 14 | 26 | | |
| `s += a[i]`, IL2CPP | 17 | 27 | 29 | 25 |
| `a[i] = i`, IL2CPP | 13 | 27 | 28 | 27 |
| `i < a.length`, IL2CPP | 13 | 27 | | |

So a typed array saves memory (8 bytes or less for an element instead of 16) and rounds as the language says, and is not faster than a plain one. The loop does not know typed arrays. With the same
test in the loop as for arrays, writing took 23 instead of 27 and reading no less, and programs without typed arrays needed 1% (games) and 2% (`more.js`) more instructions: left out.

**Without the call** the core has 4 KB more NativeAOT code than before. Installing takes 480,000 instructions, about 0.1 ms, and adds 75 KB of NativeAOT code; as IL2CPP code (x64, `-O3`, stripping High) 125 KB,
6 KB of data and 18 KB of metadata. Without it nothing of the group is in the program.

**test262** (`own.sh` of `research/javascript-conformance`, with the branches for objects, arrays, numbers and texts merged): 3,726 of the 5,898 runs in `TypedArray`, `TypedArrayConstructors`,
`ArrayBuffer` and `DataView` pass. 1,909 of the others need big integers, 176 `SharedArrayBuffer`, 44 the proposal for buffers that cannot change, 24 a second realm, 6 `Proxy`. 13 are left: `ArrayBuffer`
and `DataView` ask for the prototype of `new.target` after their arguments and not before the memory (8 runs), and the rest needs `with`, `new Number` or a global `this` in strict code.

**`BigInt64Array`, `BigUint64Array`** and the four methods of `DataView` are there with `Library.BigInts` too. Their elements never go through a `double`: some processors change the bits of a NaN on the way. They add 15 KB of
NativeAOT code (`buffers-big.js`, 170 lines as in Node). `Uint8Array` and the others take 0 to 4% longer in a loop that does nothing else, and the games the same time.

**Not there:** `SharedArrayBuffer`: a runtime belongs to one thread, so it is a second name for `ArrayBuffer`. The module [Atomics](Modules/Atomics/README.md) has it for libraries that ask.
An index written to an `ArrayBuffer` or a `DataView` itself (`buffer[0] = 1`, always a mistake) is a property, as in every other engine.

## Bits and bytes

What to use, with the ns of one operation without the loop around it (x64, 2026-12-25, one core, the best of 21 rounds; `Tests/bits-time.js`; before `& 255` and such had an instruction of their own). IL2CPP is Unity 6000.0.85f1 with `-O3`, QuickJS-ng v0.19.0 with `clang -O2`.

**Up to 32 bits: plain numbers.** `| & ^ ~ << >>` work on whole numbers of 32 bits and make no garbage. `>>> 0` gives the same bits without a sign, `| 0` with one, and `Math.imul` multiplies: `*` loses the lowest bits above 2 ** 53.

| | NativeAOT | IL2CPP | QuickJS-ng |
|---|---:|---:|---:|
| set a flag `f \|= 1 << 5`, test it `(f & 32) !== 0` | 11 | 11 | 10 |
| a round of a hash `h = Math.imul(h ^ byte, 16777619)` | 54 | 46 | 34 |
| a random number, xorshift32 | 46 | 36 | 38 |
| a better one, sfc32 with 128 bits of state | 104 | 96 | 82 |

**64 bits: `BigInt` for ids, two numbers for flags, 32 bits at a time for hashes and random numbers.** Each result of a `BigInt` is a new object, about 60 ns with Unity's collector, so it is for what you compare, look up and send and not for
what runs a thousand times in a frame. Whole numbers up to 2 ** 53 need none of it: `hi * 4294967296 + lo` is exact as long as `hi` is below 2 ** 21, so a time in microseconds is a plain number.

| | NativeAOT | IL2CPP | QuickJS-ng |
|---|---:|---:|---:|
| an id: `a === b` | 8 | 8 | 16 |
| `map.get(id)`, and with the id as a text | 43, 50 | 36, 42 | 38, 34 |
| 64 flags in a `BigInt`: `f \|= BIT`, `(f & BIT) !== 0n` | 36, 32 | 62, 68 | 31, 38 |
| 64 flags in two numbers: `hi \|= 1 << 8` | 11 | 11 | 10 |
| a round of FNV-1a with 64 bits | 104 | 212 | 121 |
| a random number, xorshift64 | 188 | 512 | 288 |
| `hi * 4294967296 + lo` | 5 | 6 | 15 |

The table under [Big integers](#big-integers) has some of these with the constants outside the function, where each use costs a little more. Cut to 64 bits with `BigInt.asUintN(64, x)`, once at the end of an expression: `BigInt.asUintN(64, (h ^ b) * P)`. An array for many of them is `BigUint64Array`, 8 bytes each instead of 64.

**Messages: `DataView` when another program says how the bytes lie, typed arrays when you do.** `DataView` takes any place and has the highest byte first, as network protocols do; `true` as the last argument is for the lowest first. Each call
costs about 65 ns. A typed array over the same buffer is an index and not a call, but an element of 4 bytes has to lie at a multiple of 4, and the lowest byte is always first.

| | NativeAOT | IL2CPP | QuickJS-ng |
|---|---:|---:|---:|
| `d.setUint32(4, v)`, `v = d.getUint32(4)` | 68, 63 | 74, 62 | 28, 31 |
| `u32[1] = v`, `v = u32[1]` | 27, 18 | 27, 18 | 10, 18 |
| the same 4 bytes one by one: `u8[4] = v >>> 24` .. | 104 | 96 | 50 |
| an id: `d.setBigUint64(8, id)`, `id = d.getBigUint64(8)` | 74, 68 | 74, 112 | 31, 38 |
| `b64[1] = id`, `id = b64[1]` | 27, 24 | 24, 68 | 16, 28 |
| **a message** of a kind, an id, x, y and health: `DataView`, 15 bytes, written and read | 396, 379 | 396, 429 | 162, 388 |
| typed arrays over one buffer, 20 bytes | 171, 146 | 154, 229 | 76, 288 |
| `JSON.stringify` and `JSON.parse`, 49 bytes | 717, 384 | 1,517, 1,317 | 1,883, 950 |

Make the buffer and its views once and use them for each message; `new DataView` for each is garbage. `bytes.slice(0, length)` is the copy to hand out.

## Big integers

**A value** is the tag `BigInt` and an object of 48 bytes that never changes: the sign and the size in two `ulong`, without an array. That is enough for 128 bits, so for a product or a shift of 64 bits before it is
cut to 64 again (`BigIntSmall.cs`). What is longer has a `uint[]` besides (`BigIntMath.cs`). The arithmetic is our own, because `System.Numerics.BigInteger` costs about 60 KB of machine code in
a Unity game. The core knows the class and `BigIntRules`, seven abstract methods; the loop has no case for big integers. Its slow paths ask when an operand is no number, and `-x`, `x++` and the counter of a
loop went from the loop into two methods, so it has fewer instructions than before.

**Plain numbers pay nothing.** By callgrind over the nine games (a third of their steps) the program runs 106,613,594 instructions instead of 106,717,696, the loop 62,993,958 instead of 63,071,943, and `Enter` as many as
before. In time (NativeAOT, x64, the best of 40 short processes) the games take 1.02 and `more.js` 0.99, the program before, twice, 1.00: with the old loop in the new program it is 1.01, so that is where the code lies.

**Limits.** The size of a result is asked of the memory limit before it is made; that of `x ** y` comes from the logarithm of `x`. Each row of a multiplication, a division and a conversion counts for the
time, and so do `===`, a `Map` and a literal in `new Function`. The most is 2 ** 30 bits, as in V8. A text of a million digits takes many seconds, because writing and reading digits is quadratic.
`limits.sh` has 325 cases. `mono.sh` runs `check.sh` with Mono. [faults](Tests/faults/README.md) plants 311 faults, one at a time, and says which test notices each.
`robust.sh` runs a minute of random programs against Node, broken texts and hosts that call at the wrong time; its first run, over some hundred thousand of each, is in [Tests](Tests/README.md#what-the-random-programs-found).

**Long products** are taken apart by Karatsuba's rule from 48 digits of 32 bits on. ns for one product, against rows alone:

| digits | 48 | 64 | 128 | 512 | 4,096 | 16,384 |
|---|---:|---:|---:|---:|---:|---:|
| rows alone | 2,589 | 4,561 | 18,092 | 302,632 | 19,000,000 | 305,000,000 |
| with Karatsuba | 2,707 | 4,147 | 12,336 | 118,421 | 3,000,000 | 29,000,000 |

**In a script**, ns with a round of the loop (x64, 2026-12-25, the best of 16 to 24 rounds, the programs in turn on one core). *Before* is with an array in each number. QuickJS-ng is v0.19.0 with `clang -O2`:

| | before | NativeAOT | IL2CPP | QuickJS-ng |
|---|---:|---:|---:|---:|
| `h = BigInt.asUintN(64, (h ^ 7n) * P)`, FNV-1a | 230 | 150 | 215 | 135 |
| `x = x * A + C & M`, a random number of 64 bits | 175 | 85 | 200 | 130 |
| xorshift64: three times `x ^= x << 13n & M` | 435 | 205 | 515 | 305 |
| `a + b` of one digit | 40 | 15 | 15 | 25 |
| `a & b`, `a % b`, `a >> 7n` | 45 to 60 | 25 | 60 to 65 | 45 to 85 |
| `a * b` of 64 bits | 60 | 25 | 65 | 55 |
| `a / b` of 128 by 64 bits | 105 | 35 | 70 | 145 |
| `BigInt.asIntN(64, a)` | 135 | 60 | 90 | 60 |
| `a === b`, `a < b`, `a < 5` | 10, 25, 50 | 10, 30, 30 | 10, 25, 25 | 25, 40, 40 |
| `BigInt(i)`, `Number(a)` | 60, 40 | 50, 25 | 85, 25 | 40, 45 |
| `String(a)`, `BigInt("..")` with 19 digits | 200, 135 | 50, 140 | 130, 190 | 100, 105 |

What is left is the new object: about 10 ns on .NET and 60 with Unity's collector, where `{}` takes 85. A number from 0 to 255 is made once and kept, which is why `a + b` is so short. `h = BigInt.asUintN(64, h << 1n ^ 5n)`
stands still at `3n` after 64 rounds and shows only that: 205 ns before, now 85, 70 as IL2CPP code, 55 in QuickJS-ng. With .NET's JIT it went from 440 to 165, FNV-1a from 665 to 260.
10,000 decimal digits: `*` by as many 385,000 ns, `/` by 5,000 525,000, to a text 2,500,000, from a text 480,000.

**Size.** ARM64 code of IL2CPP, `-Os`, stripping High (`UnityLocal/size.sh`): a program that calls `Install` has 20,340 bytes of machine code more, 15,625 to download, and without the call 3,088 and 2,327
stay in the core. NativeAOT, x64: 25 KB and 3.7 KB. JsEngine.dll has 600 KB instead of 586.

**As IL2CPP code** `bigint.js` and 32,000 random expressions gave the same as Node, under qemu for ARM64 with Unity 6000.0.85f1, once a fault that neither .NET nor NativeAOT shows was found: il2cpp cuts the quotient
of two `ulong` to 32 bits when it is one side of a `?:`. So write such a division as a statement of its own.

**Judged** by Node: `bigint.js` has 713 lines, among them all pairs of 49 numbers around 32, 53, 64 and 128 bits with each operator and all pairs of 22 lengths up to 1,601 digits, and `fuzz.py bigints` makes random expressions with sizes around the borders of a digit, in all bases, beside
numbers and texts: 1,000,000 agree. Of 24 faults planted in the long arithmetic the two find 23, and the last one changes no result; of 31 in the short one they find all. test262 (`own.sh` of `research/javascript-conformance`): 152 of the 154 runs under
`built-ins/BigInt` pass, the other two want a second realm; in all 70,805 instead of 70,187, and none got worse. 1,944 more needed `BigInt64Array` or `DataView` with it, which came later and was not counted yet.

**Different from Node:** `toLocaleString` is `toString`, without the commas of a language, and `2n ** -1n` says "Exponent must be non-negative".
