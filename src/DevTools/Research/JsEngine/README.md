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
  does (`console.js`, 314 lines the same) and call no getter. `ConsoleDepth` is 2, `ConsoleLength` cuts a call at 100,000 characters.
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
  program with invariant globalization, as `Host` is; `localeCompare` has the order of ICU for ASCII and code units for the rest.

- **The language.** Functions with defaults, rest and patterns; arrow functions, which take `this`, `super` and `arguments` with them; classes with `extends`, `super`, fields, static blocks,
  accessors, computed and private names; destructuring; spread; `switch`, `for-in`, `for-of`, labels, `?.`, `??`, templates and all assignment operators. `language.js` has 106 lines that agree
  with Node.

- **`Object`, `Function`, `Reflect`, `Boolean`**, in full. `objects.js` has 149 lines that agree with Node. `new Function` compiles a text at run

- **Typed arrays**, if the host calls `Library.Buffers.Install(runtime)`: `ArrayBuffer` with `resize` and `transfer`, the ten kinds from `Int8Array` to `Float64Array` with `Float16Array`, and `DataView`
  (`Library/Buffers.cs`, `buffers.js`). [Below](#typed-arrays) is what they cost.

  time: a host that does not want that deletes `Function` and its `constructor`. A bound function takes one of the 200 levels of C# calls.
- **Big integers**, if the host calls `Library.BigInts.Install(runtime)`: literals in all bases, all operators, comparisons with numbers and texts, `BigInt()`, `asIntN`, `asUintN`, `toString` in every base
  (`Library/BigInt.cs`, `Library/BigIntMath.cs`, `bigint.js`). [Below](#big-integers) is what they cost. Without the call `BigInt` is not defined and a literal is a syntax error.

- **Attributes of elements.** `Object.freeze([1, 2])` or a getter at `a[0]` gives the array an `OddItems` (`Descriptors.cs`). The values stay in `Items`, so reading is as fast as before; the loop leaves
  writing to an array that has one to `SetElement`.

- **Proxies** (`Library/Proxy.cs`), with all traps and the checks of what they say. A proxy has an empty shape of its own, so the caches never know it and the loop has nothing about it. `for-in` asks for the
  descriptors of all keys before its first step.

- **Waiting.** A generator or an async function that waits is a copy of its registers and a place in its code (`Generators.cs`). Promises are in `Library/Promise.cs`; the host runs what they
  have waiting with `RunJobs()` and hears of rejections that nobody handles through `UnhandledRejection`. `iterators.js` compares the order of all of it with Node.
- **TypeScript.** Types are dropped; `enum`, `namespace`, `import a = N.b` and parameter fields have code (`Compiler.TypeScript.cs`), with the output of `tsc` for ES2022 as the judge
  (`typescript.sh`). Types are read by the grammar of TypeScript 5.9's parser, so a wrong one is refused with its line and column; what only its checker finds is not looked for. In 64,000 random texts
  no valid one was refused; of those with one token changed about 1 in 75 is judged differently, mostly `?T` and `!T`, which TypeScript refuses only in its checker. A `const enum` is an object as with `isolatedModules`, and its uses are constants. An exported variable of a namespace is a property of its object, inside too. An import that
  no code uses is not loaded. Field initializers see parameter fields, as with the older targets. `export =` and `import x = require()` are errors that say what to write instead.

- **Modules.** The host sets `ModuleLoader`, which gives a name and a text for a specifier, and calls `ImportModule(specifier)` and then `RunJobs()`. A variable that a module exports is a cell
  that the importing functions hold like a captured variable, so an import costs what a closure costs. `import()`, `import.meta.url`, cycles and `await` at the top work (`Tests/modules/`).

- **Numbers and dates.** No runtime reads or writes a number for the engine: Mono misreads some and throws for `1e999`. `Numerals.cs`, beside the parser, finds the shortest digits, exact ones for
  `toFixed` and its like, and the nearest number of a text. Local time is one fixed zone that the host sets, `TimeZoneMinutes` and `TimeZoneName`, UTC if it does not; `RandomSeed` makes
  `Math.random` repeat itself. `toLocaleString` of numbers and dates writes American English whatever is asked for, and knows `minimumFractionDigits` and `maximumFractionDigits` only.
- **JSON** reads and writes without calling itself, so a text of 100,000 levels works. The language says that a setter of `Date` reads the time before it asks for its arguments; V8 does it after.

Not there: daylight saving time, `JSON.rawJSON` and the third argument of a reviver, `Math.sumPrecise`, `with` and direct `eval`, `using`, `Iterator` with its helpers. `NotSupportedException` says so while it compiles where it is syntax.

test262, with the runner of `research/javascript-conformance`: 64,304 of 82,908 runs pass (77%), under `language` 40,103 of 43,780 (91%), and none ends in an exception of C#; 13,339 need something of the list above. Different from the standard on purpose so far: private methods are found through the prototype, not added to each object; a class that is evaluated twice has the same private names; `arguments` has the values of the call, also after an assignment to a parameter; a `var` of the body with the name of a parameter is that parameter, also for functions in defaults.

Known gaps: `push`, `pop` and the other methods of arrays do not ask yet whether an element or the length is fixed, except where they add; a place above 999,999,999 is a name and comes after the smaller ones; `Function.prototype` is no function itself; `arguments` is an array and not tied to the parameters; a private name is one for each class in the source, not for each time the class is made; a changed `Symbol.iterator` of arrays is not asked when a rest parameter is only passed on; modules with `await` at the top run one after the other and not side by side; `ns.name` through a namespace object is a getter and slower than an import by name; a function of a module in a
cycle is there only when that module starts; generators inside generators go 200 deep; a function declared in a block is not
visible around it in code that is not strict; the table of names never shrinks; `delete` takes time for all names of the object; an array cannot have holes of more than a million places.

- **Arrays, `Map`, `Set`, `WeakMap`, `WeakSet`**: all of ES2020, and `at`, `findLast`, `toSorted`, `toReversed`, `toSpliced`, `with`. The methods with a function read `this` item by item; the others work
  on an array, and what is only like one is copied and written back. The sort merges places in a list, so it is stable and loses nothing when the function lies. The entry of a weak collection is a private
  property of its key: the values of a `WeakMap` that is gone stay as long as their keys. `array.js`, `array-iterate.js` and `collections.js` have 214 lines, `arrays-fuzz.py` makes random calls.
  Not as in Node: `Array.prototype` is no array itself, an array of more than 67 million items is refused, `next` of one kind of library iterator works on another, and what a method calls
  with an object that is only like an array can come in another order.

## Size

ARM64 code of IL2CPP, `-Os`, stripping level High, compressed, what it adds to an empty program (`UnityLocal/size.sh` with `LIBRARY`, 2026-12-25), without the rest of the library:

| | download | machine code |
|---|---:|---:|
| the engine with its parser | 391,941 | 714,420 |
| of it the methods of arrays | 20,274 | 33,692 |
| of it `Map`, `Set` and the weak ones | 11,474 | 17,620 |

One call of `Uri.IsHexDigit` for `0x` numbers had brought 90 KB of `System.Uri` with it. A `List`, `Queue` or `Dictionary` of a struct costs 13 to 21 KB of machine code
for each struct, since all its methods are compiled again for it. `Rows<T>` is the list and the queue here and has three methods: with it in place of nine lists, two queues and a dictionary the engine
with the whole library is 66,152 bytes smaller to download and 209,940 in machine code.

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
12. A group that few scripts need is a nested class of `Runtime` that `Library.<Group>.Install(runtime)` makes, as `Buffers.cs` does. The core may name only an abstract class of `Objects.cs`
   (`ElementView`), never the group: then the linker takes it out of a program that does not call Install.
13. Tests are lines in a `.js` file in `Tests/`, whose last value is a text; `check.sh` compares each with Node. A loop over a library function belongs in `limits.sh`.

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

Errors, messages and console: 478 to 508 KB for JsEngine.dll, and the nine games take 1.00 of the time of the core at fd8c4199, `more.js` 0.99 (that core again: 1.00 and 1.01; ten rounds).

Before the other groups of the library JsEngine.dll with the parser had 390 KB (`netstandard2.1`, Release), of which regular expressions and texts are 156 and their tables of Unicode about 65.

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

**Not there:** `BigInt64Array`, `BigUint64Array` and the four methods of `DataView` for them: `ElementView` gives a `double`. `SharedArrayBuffer`: a runtime belongs to one thread, so it would be a second name for `ArrayBuffer`.
An index written to an `ArrayBuffer` or a `DataView` itself (`buffer[0] = 1`, always a mistake) is an error that says "not there yet".

## Big integers

**A value** is the tag `BigInt` and an object with its digits, a `uint[]` that never changes, and the sign. The arithmetic is our own, because `System.Numerics.BigInteger` costs about 60 KB of machine code in
a Unity game. The core knows the class and `BigIntRules`, five abstract methods; the loop has no case for big integers. Its slow paths ask when an operand is no number, and `-x`, `x++` and the counter of a
loop went from the loop into two methods, so it has fewer instructions than before.

**Plain numbers pay nothing.** By callgrind over the nine games (a third of their steps) the program runs 106,613,594 instructions instead of 106,717,696, the loop 62,993,958 instead of 63,071,943, and `Enter` as many as
before. In time (NativeAOT, x64, the best of 40 short processes) the games take 1.02 and `more.js` 0.99, the program before, twice, 1.00: with the old loop in the new program it is 1.01, so that is where the code lies.

**Limits.** The size of a result is asked of the memory limit before it is made; that of `x ** y` comes from the logarithm of `x`. Each row of a multiplication, a division and a conversion counts for the
time, and so do `===`, a `Map` and a literal in `new Function`. The most is 2 ** 30 bits, as in V8. A text of a million digits takes many seconds, because writing and reading digits is quadratic.
`limits.sh` has 45 cases.

**Long products** are taken apart by Karatsuba's rule from 48 digits of 32 bits on. ns for one product, against rows alone:

| digits | 48 | 64 | 128 | 512 | 4,096 | 16,384 |
|---|---:|---:|---:|---:|---:|---:|
| rows alone | 2,589 | 4,561 | 18,092 | 302,632 | 19,000,000 | 305,000,000 |
| with Karatsuba | 2,707 | 4,147 | 12,336 | 118,421 | 3,000,000 | 29,000,000 |

**In a script**, ns with a round of the loop, of which the empty loop is 4 (NativeAOT, x64, 2026-12-25):

| | |
|---|---:|
| `a + 1` with numbers | 7 |
| `a + b`, `a & b`, `a % b` of up to 64 bits | 43 to 47 |
| `a * b` of 64 bits, `a++` | 65 to 75 |
| `a / b` of 128 by 64 bits, `BigInt.asIntN(64, a)` | 108 to 143 |
| `a === b`, `a < b`, `a < 5` | 11, 30, 56 |
| `String(a)` and `BigInt("..")` with 19 digits | 210, 133 |
| 10,000 decimal digits: `*` by as many, `/` by 5,000, to a text, from a text | 385,000, 525,000, 2,500,000, 480,000 |

**Size.** ARM64 code of IL2CPP, `-Os`, stripping High (`UnityLocal/size.sh`): a program that calls `Install` has 20,340 bytes of machine code more, 15,625 to download, and without the call 3,088 and 2,327
stay in the core. NativeAOT, x64: 25 KB and 3.7 KB. JsEngine.dll has 600 KB instead of 586.

**As IL2CPP code** `bigint.js` and 32,000 random expressions gave the same as Node, under qemu for ARM64 with Unity 6000.0.85f1, once a fault that neither .NET nor NativeAOT shows was found: il2cpp cuts the quotient
of two `ulong` to 32 bits when it is one side of a `?:`. So write such a division as a statement of its own.

**Judged** by Node: `bigint.js` has 664 lines, among them all pairs of 22 lengths up to 1,601 digits, and `fuzz.py bigints` makes random expressions with sizes around the borders of a digit, in all bases, beside
numbers and texts: 900,000 agree. Of 24 faults planted in the arithmetic the two find 23, and the last one changes no result. test262 (`own.sh` of `research/javascript-conformance`): 152 of the 154 runs under
`built-ins/BigInt` pass, the other two want a second realm; in all 70,805 instead of 70,187, and none got worse. 1,944 more need `BigInt64Array` or `DataView` with it.

**Different from Node:** `toLocaleString` is `toString`, without the commas of a language, and `2n ** -1n` says "Exponent must be non-negative".
