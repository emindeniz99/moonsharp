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

- **`Object`, `Function`, `Reflect`, `Boolean`**, in full but for proxies. `objects.js` has 149 lines that agree with Node. `new Function` compiles a text at run
  time: a host that does not want that deletes `Function` and its `constructor`. A bound function takes one of the 200 levels of C# calls.
- **Attributes of elements.** `Object.freeze([1, 2])` or a getter at `a[0]` gives the array an `OddItems` (`Descriptors.cs`). The values stay in `Items`, so reading is as fast as before; the loop leaves
  writing to an array that has one to `SetElement`.

- **Waiting.** A generator or an async function that waits is a copy of its registers and a place in its code (`Generators.cs`). Promises are in `Library/Promise.cs`; the host runs what they
  have waiting with `RunJobs()` and hears of rejections that nobody handles through `UnhandledRejection`. `iterators.js` compares the order of all of it with Node.
- **TypeScript.** Types are dropped; `enum`, `namespace`, `import a = N.b` and parameter fields have code (`Compiler.TypeScript.cs`), with the output of `tsc` for ES2022 as the judge
  (`typescript.sh`). A `const enum` is an object as with `isolatedModules`, and its uses are constants. An exported variable of a namespace is a property of its object, inside too. An import that
  no code uses is not loaded. Field initializers see parameter fields, as with the older targets. `export =` and `import x = require()` are errors that say what to write instead.

- **Modules.** The host sets `ModuleLoader`, which gives a name and a text for a specifier, and calls `ImportModule(specifier)` and then `RunJobs()`. A variable that a module exports is a cell
  that the importing functions hold like a captured variable, so an import costs what a closure costs. `import()`, `import.meta.url`, cycles and `await` at the top work (`Tests/modules/`).

Not there: `Date`, `Proxy`, typed arrays, big integers, `with` and direct `eval`, `using`, `Array.fromAsync`, `getOrInsert`, `Iterator.concat` and `zip`. `NotSupportedException` says so while it compiles where it is syntax.

test262, with the runner of `research/javascript-conformance`: 66,231 of 82,908 runs pass (80%), under `language` 40,546 of 43,780 (93%); 12,926 need something of the list above. Different from the standard on purpose so far: private methods are found through the prototype, not added to each object; a class that is evaluated twice has the same private names; `arguments` has the values of the call, also after an assignment to a parameter; a `var` of the body with the name of a parameter is that parameter, also for functions in defaults.

Known gaps: a boxed value or a `Map` cannot have elements (`Object(1)[0] = 1` is an error); a place above 999,999,999 is a name and comes after the smaller ones; `Function.prototype` is no function itself; `arguments` is an array and not tied to the parameters; a private name is one for each class in the source, not for each time the class is made; a changed `Symbol.iterator` of arrays is not asked when a rest parameter is only passed on; modules with `await` at the top run one after the other and not side by side; `ns.name` through a namespace object is a getter and slower than an import by name; a function of a module in a
cycle is there only when that module starts; generators inside generators go 200 deep; a function declared in a block is not
visible around it in code that is not strict; the table of names never shrinks; `delete` takes time for all names of the object; an array cannot have holes of more than a million places.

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
12. Tests are lines in a `.js` file in `Tests/`, whose last value is a text; `check.sh` compares each with Node. A loop over a library function belongs in `limits.sh`.

## Measured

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
