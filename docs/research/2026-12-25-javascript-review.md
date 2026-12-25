# A second reader for the JavaScript engine

Date: 2026-12-25. Branch: `research/javascript-review`, with the core branch `research/javascript-on-registers` merged up to 67edd3dd, the Unity package up to 1593637c, the profiler up to 6e178918 and Temporal up to 0574dc01. x64 Linux, 4 cores
(Xeon, 2.1 GHz), .NET 10, il2cpp of Unity 6000.0.85f1, Node 22. Marks: [C] ran or read in the code, [S] secondary, [U] not tried.

Several sessions wrote [the engine](../../src/DevTools/Research/JsEngine/README.md) at the same time on one day, and nobody else had read it. The questions here: where does
a script get a wrong result without an error, what can a hostile script do to the game around it, what costs much as IL2CPP code, and what
will be hard to change later?

**Answer.** The core is sound: 32,000 random programs and later 19,800 more gave what Node gives [C]. The faults were in what is rare, and where the work of two
sessions met. 58 groups of faults are repaired, each with a test: 28 in the engine, 12 at [the border to C#](#the-border-to-c), 18 in [the newest parts](#the-newest-parts): hot reload, the profiler,
the short ways of the main loop, Temporal and sparse arrays. Before the repairs a script of one to three lines could end the
process, run for more than a minute under a limit of 200 ms, or take gigabytes under a limit of 30 MB. After them no program tried here does, on .NET and as IL2CPP code [C].

**Can a script reach what the game did not export?** No way was found [C]. What the exports themselves allow it can use to the full, and `JsGame` exports `GameObject.find` and `destroy` to every script: an engine for mods
needs its own, smaller exports. What is left is under [Not repaired](#not-repaired).

Lines are those of the branch after the repairs. Paths without a folder are in `src/DevTools/Research/JsEngine/Engine`.

## What was wrong, by harm

"Limit" is the 200 ms or 30 MB that the host had set. The last column is the commit.

### A script ends the process or gets a .NET exception out

| # | Where | The smallest script | It was | Commit |
|---|---|---|---|---|
| 0 | `Runtime.cs`, `IsTooDeep`; `Generators.cs`, `Library/Proxy.cs`, `Library/Function.cs`; the three parsers | `const f = () => eval("f()"); f()`, or `yield*`, `using`, `toString`, `toJSON`, a getter or `ownKeys` that calls itself through C# | a stack overflow, which ends the game. Such calls were counted up to 200, which optimized code does in 512 KB; what .NET runs first, and a debug build, takes up to 8 KB for each. 5 of 33 such scripts ended the process on 1 MB, 23 on 512 KB. Now .NET is asked whether 128 KB are left; none does on 256 KB. IL2CPP and Mono cannot be asked, and there [the count is enough](#the-stack-as-il2cpp-code) | 4d461664 |
| 1 | `Library/Disposable.cs:198` | an `AsyncDisposableStack` with 100,000 `defer(() => p)`, where `p` is a promise that cannot be awaited, then `disposeAsync()` | a stack overflow, which ends the game: each part called the next one. Now a loop | 667a3f5e |
| 2 | `Compiler.TypeScript.cs:160` | `const a0 = "xxxxxxxxxx"; const a1 = a0 + a0;` and so on for 28 lines of a `.ts` file; the same in an enum or a template | an `OutOfMemoryException` in the compiler, which folds constants; no limit looks there. A folded text now has at most 10,000 characters | a6e86264 |
| 3 | `Library/Console.cs` | `console.table` with names of 100,000 characters; an error with a text of 1 MB in 40 levels of lists | it asked for 3 GB, or made 6 GB: an `OutOfMemoryException`. Names, symbols and errors end after 10,000 characters now, as texts did | f7e1c982 |
| 4 | `Modules.cs:67` | an import that fails, or a loader of the host that throws, and the same import again | `NullReferenceException`: the half of the modules stayed in the list. Also a stack overflow by 3,000 modules in a row, now an error after 400 | a8c2ebb5 |
| 5 | `JavaScriptRegExp/Engine/UnicodeProperties.cs` | `/\p{7}/u` | `IndexOutOfRangeException` | 7c1de5cd |
| 6 | `Compiler.cs`, large literals | an object literal of 65 names in a function, called twice, and a name added to one of the two | the second object had the name too, and reading it was an `IndexOutOfRangeException` | 7635d40e |
| 7 | `Library/Function.cs:334` | `Function("}).call(function () {")` | a `NullReferenceException`, and `"}); (function () {"` was a function where it is a SyntaxError. Now the text must be one function | 9f37d122 |
| 8 | `Library/Array.cs`, `Library/Function.cs`, `Errors.cs`, `Properties.cs` | `splice` with a species that shortens the array; `Function.prototype.call` as the job of a promise; `super.x` where the prototype is null | three kinds of .NET exceptions | 53376dc8, 34cdf20d |
| 9 | `JavaScriptOnRegisters/Parsing/Lexer.cs:272` | `let 1s = ""` | an exception from `Substring`, since the parser went on after the first error | 08438a88 |

### No limit stops it, or none counts it

| # | Where | The smallest script | It was | Commit |
|---|---|---|---|---|
| 10 | `Convert.cs`, `Collections.cs`, `Runtime.cs:82` | `while (true) s === t` with two texts of 4 million characters; a `Map` whose keys collide; `f(...long)` | 2 to more than 60 s with a limit of 200 ms: one instruction was one step, whatever it did | 7b559d1f |
| 11 | `Properties.cs`, `Descriptors.cs`, `Errors.cs` | `"x" in p` in a loop, where `p` has 300,000 prototypes | 17 of 48 operations of this kind did not end within 12 s. Now each prototype is a step | 76870dc9 |
| 12 | `Rare.cs:381` | a function of 30,000 instructions without a jump back, called in a loop | 4.2 s with a limit of 200 ms. Long functions have an instruction now that counts them (`Op.Steps`) | 76870dc9 |
| 13 | `JavaScriptRegExp/Engine/CharSet.cs:26` | `new RegExp("[" + 27,000 characters + "]" ...)`, or `\p{L}` 20,000 times with `iu` | 6.5 to 9.4 s in one call. A pattern has a budget now, and is too large beyond | 7c1de5cd |
| 14 | `Api/Engine.cs:124` | 30 timers that each run up to the limit | one `Tick` took 30 times the limit. Now no timer starts after the limit, and a `Tick` takes at most twice as long | ef259591 |
| 15 | `Library/*.cs`, `MemoryMeter.cs` | `Array(5000).fill(o).join()`, where each `toString` gives a million characters; descriptions of symbols; `Object.keys` of a proxy; compiled code | 0.7 to 3 GB with a limit of 30 MB | 7b559d1f, 76870dc9 |
| 16 | `JavaScriptOnRegisters/Parsing/Parser.TypeScript.cs:1174` | 3,000 lines `namespace N { export let a1 = 1 }` | 3 s and about a gigabyte in the parser. Beyond 200,000 names in other blocks it is a SyntaxError | a6e86264 |

| 25 | `Objects.cs`, `Names`; `Runtime.cs`, `Interrupt` | `for (let t = 0; ; t++) ({})["enemy" + t] = 1` | `out of memory` after 300,000 names with a limit of 30 MB, although the script holds nothing: the table of names never got smaller. Above 16,384 names those that nobody asked for lately are held weakly now, since only the collector knows what C# still holds. 3,000,000 run | 74536c64, 651f0269 |
| 26 | `Library.cs`, `CompilesOn`; `Lexer.cs`; `Api/Engine.cs` | `engine.Run(text)` with 3 MB of source | 0.7 s with a limit of 30 ms, and 70 times its length in memory that no limit saw: `Compile`, `Run` and `Import` compiled before any clock ran. The parser and the compiler ask after each 1,024 words or statements now | 3e4b6cd9 |
| 27 | `Properties.cs`, `Shape.Without` | `delete units[id]` in an object of many names | 28 µs with 1,000 names, 700 with 20,000, and a copy of all names as garbage. Now 2.2 and 64 µs (IL2CPP: 3.2 and 42), and no garbage | e8cd1fc6 |

### Wrong results without an error

| # | Where | Script | It was | Commit |
|---|---|---|---|---|
| 17 | `Compiler.cs` | `var { o, p } = o` | `o` was written before `p` was read, so `p` came from the wrong object | 1b415d7c |
| 18 | `Compiler.cs` | `for (let i = 0, f = () => i; ...)` | the closure of the first part saw the `i` of the first round | 1b415d7c |
| 19 | `Compiler.cs` | `const { 128 names, ...rest } = o` | `rest` had all names: the operand has 8 bits | 1b415d7c |
| 20 | `Compiler.cs:759` | `x => { ~1; return x ^ -1; }` with `3n` | -4 and no TypeError: `~` keeps a marked -1 as its constant, and a -1 after it got the same one. Two sessions met here: the mark is of the big integers, the search through the constants of the faster start | da4ed58e |
| 21 | `Data.cs` | `[...a, , 1, 2, ...]` with more than 32 numbers | the hole became `undefined`: long literals met the spread | 62b9c432 |
| 22 | `Properties.cs`, `Library/Iterator.cs`, `Library/Function.cs:90` | `[...a]` with a hole where `Array.prototype` has an element; a private field added twice; `undefined[{ toString() { ... } }]` | the hole stayed; the second field won; the `toString` ran before the TypeError | a6358b83 |
| 23 | `Properties.cs` | `super[0]`; a name that no object ever had, read through a proxy above | `undefined` | 34cdf20d |
| 24 | `Compiler.cs`, `Compiler.Expressions.cs` | `delete a?.b`; the value of `try { 8 } finally { 9 }` as a program | refused as not there yet; 9 where 8 is right | 669ca84b |

What another session repaired before this one could: keys of ten digits, frozen arrays in `sort` and `reverse`, the order of the operands of `>`, and scripts of
100,000 links without nesting.

## The border to C#

`Interop/Runtime`, `Interop/Generator`, `Api/`, `Unity/Components` and the server of the debugger, read after the engine. Attacked with a project of its own: classes, structs, lists, delegates, events, enums and tasks,
exported and not.

### Repaired

| # | Where | What a script or a game does | It was | Commit |
|---|---|---|---|---|
| 28 | `Runtime.cs`, `Interrupt`; `Errors.cs` | C# calls a function of a script in a `try` and goes on, and the script calls that method in a loop | the limit was over once, C# caught it, and the script ran on **without any limit**. Now each next step ends it again | c662db51 |
| 29 | `Api/Engine.cs`, `SettleTask` | `task.then` where the result has a getter `then` that does not end | `Tick` never came back: results of tasks were given outside the clock | d8de98b4 |
| 30 | `Interop/Runtime/JsItems.cs` | a list of C# with a million numbers, again and again | one step for the time limit, whatever its length | d8de98b4 |
| 31 | `Interop/Generator/Writer.cs` | an event whose argument is a lazy `IEnumerable` that calls the script while it is read | the other arguments were overwritten. It is read into a list before the call begins | d8de98b4 |
| 32 | `Interop/Runtime/Runtime.Exports.cs` | C# makes a copy with `MemberwiseClone` | copy and original had one object in JavaScript, so a script changed the wrong one | d8de98b4 |
| 33 | `Interop/Runtime/JsCall.cs` | `Object.freeze(v); v.set(1, 2)` | the frozen value changed. Now an error | d8de98b4 |
| 34 | `Interop/Runtime/JsClass.cs` | `class A extends Enemy { constructor() { new Enemy(); super() } }`, or an error in a constructor | the wrong object of C# was attached, or `Attach` was impossible from then on | d8de98b4 |
| 35 | `Api/Engine.cs`, `JsRegistry.cs`, `Objects.cs` | `engine.Dispose()` while the game keeps an exported object, a delegate, a static event or a struct | the whole engine stayed in memory. Now each of these lets go of it | d8de98b4 |
| 36 | `Unity/Components/JsScripts.cs` | a damaged set of scripts | it asked for up to 2 GB for the signature, or raised an exception that `JsGame` does not expect. Now an `InvalidDataException` | 8e9dabb0 |
| 37 | `Unity/Components/JsGame.Start.cs` | a second start in the callback of the first | the old state was still there | 8e9dabb0 |
| 38 | `Unity/Components/JsGame.Reload.cs` | `import "../../../notes.json"` in the editor | any file of the developer's disk could be read. Now only `Assets/` and `Packages/` | 8e9dabb0 |
| 39 | `Unity/members.txt` | the repairs use ten types and members of .NET that nobody had looked for in Unity's class libraries | each is there, in 2021.3, 2022.3 and 6000.0: 626 of 626, looked up in the editors' own files | 0209788f |

### The questions

| Question | Answer |
|---|---|
| A member, type or object that is not exported? | No way found [C]. `Object.setPrototypeOf`, `defineProperty` and `__proto__` are refused for exported objects; a `Proxy`, an `Object.create` or a `Map` as `this` is a TypeError; `Reflect.construct`, `constructor` and `Symbol.species` give only exported classes. An object of a class that is not exported shows its nearest exported base, or is an error |
| Error objects? | They show `message` and `stack` of the script. The exception of C# is only for C# (`InnerException`) [C]. The message of an exception does reach the script: do not write a path or a key into one |
| What keeps C# objects alive, or loses one? | The object of C# holds the one of the script and the other way, and both go together. 200,000 objects that only C# held, with collections in between: no key of a `WeakMap` and no field of a script's class was lost, and all memory came back when C# let go [C]. A `Task` that never ends holds the engine until then |
| C# throws in the middle? | It is an error of the script that `catch` gets, and the engine goes on: 1,000 of 1,000 with the right message and the right variables [C] |
| Script calls C# calls script? | 200 levels, then a RangeError [C] |
| Another thread? | An `InvalidOperationException` in nearly all of 350,000 calls. **It was no lock**: within a second of racing a few calls met and gave wrong results [C]. In the editor and in development builds it is one now (`Engine.Threads.cs`), and says which thread met which; release builds are the same to the byte |
| A destroyed object of Unity? | An `Error` with Unity's text when it is used; `Debug.isAlive(o)` asks. A stub of Unity says so [C], a real editor was not tried [U] |
| Sets of scripts: `../x`, signature, two starts? | A name is only a key in a table, so `../x` reaches no file in a player. The signature is checked over the version and all files before anything of them is compiled [C]. An old set that was signed stays valid: a game that must not go back compares versions itself |
| The server of the debugger? | 6,449 damaged messages in 84 connections: it still answers, and the script ends as it should [C]. It listens on this machine only. Who reaches it can run code in the scripts, as with every debugger |

**For a game with mods** [C]: the limits count what scripts do, not the memory and the time of C# that they call; an enum takes every whole number of its type; a script of `JsGame` can destroy the
object that runs all scripts. The README has [the list of what is open](../../src/DevTools/Research/JsEngine/Interop/README.md#before-players-scripts-are-allowed).

## The newest parts

Hot reload, the profiler, the short ways of the main loop, the module Temporal and, seen shortly at the last merge, sparse arrays, all of the same day and read by nobody but their authors. "Said" means that the engine gives the reason and `JsGame` starts the
scripts again.

| # | Where | The smallest script or change | It was | Commit |
|---|---|---|---|---|
| 40 | `Op.Math` and `Op.MathCall` | `Math.floor((Math.floor = () => 7, 1.5))` | 7, and 1 in Node: `Math` was asked for after the arguments. Repaired twice: a merge lost the condition, and the core took what was dead then for a known gap. The one instruction is for arguments that call nothing else now, `Math.floor(f())` is a call as any other, and `check.sh` has it. The branch of the speed work still has the fault | bf38bf4b, ae1186ad, 7afd7a91 |
| 41 | `Properties.cs`, `Descriptors.cs` | `s[4294967294] = 1`, `Object.defineProperty(s, "1000000000", ..)` on an array | a property with a name, and `length` stayed, without an error. First a RangeError; since the core has sparse arrays (b54158f9) it is as in Node | 67c44821, 7afd7a91 |
| 42 | `Reload.cs`, what counts as the same text | a pattern `/a b/` that becomes `/a  b/`, or `/[/*]a/` | taken for the old one | f7a4995e |
| 43 | `Reload.cs`, classes | two class expressions with one name | they shared their private names: objects lost their own and had those of the other class | f7a4995e |
| 44 | `Reload.cs`, closures | two functions that share a variable whose first value changes | each got a variable of its own. Now they stay as they are, and it is said | f7a4995e |
| 45 | `Reload.cs`, `Compiler.Expressions.cs` | the first private method of a class | a TypeError in each object that lived | f7a4995e |
| 46 | `Reload.cs`, inner functions | two inner functions change places | both kept the old code | f7a4995e |
| 47 | `Reload.cs`, statics | any save, with `const A = class { static n = 0 }` | `A.n` was set back | f7a4995e |
| 48 | `Reload.cs`, the top of a file | `const L = LEVELS.map(l => l * 2)`, and another function in it | the old list stayed | f7a4995e |
| 49 | `Reload.cs`, `JsGame.Reload.cs` | an async loop that waits, a function that the game holds and the file has no more, a class that a function makes, an export that is gone, another parent in `const X = class extends ..` | the old code went on without a word. Now it is said | f7a4995e |
| 50 | `Debugger.cs` | 1,000 saves with a debugger | each kept the whole old text: 26.6 MB for a file of 4 KB. Now 1.55 MB, and 1.5 without a debugger | f7a4995e |
| 51 | `Profiler.cs` | a profile that nobody stopped, of an engine that nobody disposed | its thread kept the engine and woke up 1,000 times a second for ever: 20 of 20. Now 0 | 847c622d |
| 52 | `Profiler.cs` | a function whose samples all took no time | a `.cpuprofile` that nobody can read, in 4 of 12 runs. The profiler's author found it on the same day | 847c622d |
| 53 | `Profiler.cs` | a jump behind the 32,767th instruction of a function | its place was a negative number, and the time went to other lines: 48 of 48 samples in the test | 847c622d, b2236739 |
| 54 | `Modules/Temporal/NamedZones.cs` | `Temporal.ZonedDateTime.from("2024-01-01T00:00[A/B" + k + "]")` in a loop, when the host has a zone for each name | 989 MB under a limit of 30. The library counts itself now, and the page on modules says so for the next one | 27fd5a65 |
| 55 | `Properties.cs`, `WriteField` | an array with 65 places from 10^9 on, then `a.length = 5` | a `NullReferenceException` for the host: the names went away in place, and the shape that they were in was asked for one more | facde5bf |
| 56 | `SparseItems.cs`, `Shorten` | `while (true) { a.length = 9e8; a[9e8] = 1; a.length = 8e8 }` with 100,000 far items | 16 s under a limit of 700 ms: it sorted them all each time, and nobody counted that | facde5bf |
| 57 | `SparseItems.cs`, `Shorten` | `for (const k in l) if (k == 0) { l.length = 1; l[6e6] = 3 }` with something at 5,000,000 | the far place came although it was gone. The count for this stood where only near places come by | c8627fd5 |

**A lock for development** (6ee60d58). A second thread that meets the first gets an `InvalidOperationException` that names both, before anything is written, in the editor and in development builds. The test comes in through
16 entrances, and lets two threads race for 400 ms. In a release build the two methods have no body, so no call is left: `JsEngine.dll` without its debug data had the same SHA-256 before and after [C].

**Hot reload** has a rule that can be tested: after a save the game behaves as after a new start, but for its variables, or it says why not. `reload-fuzz.py` changes a random program, and compares the old objects with new
ones in an engine that never saw the old text. 28 of the first 1,500 changes broke the rule; after the repairs none of 10,500, of which 11% said why [C]. A save of a file with 2,000 functions takes about 0.1 s.

**The short ways.** What happens when a script replaces the library's function, or changes a prototype, between two calls? About 12,800 random programs that do this, and put it back in the middle, give what
Node gives [C]. Of 102 by hand 98 do. In two of the others a getter in the argument of `Math.floor(o.x)` replaces `Math.floor` and does it for this call too, and two have another text of a message.

**The profiler.** No code of a script runs inside a look at the stack. The checks, the limits and the hostile scripts give the same with it on, with its thread and without [C].

**Temporal** hooks in as one library with one object for its state, which is the right shape. Tried without a fault: 260,000 damaged files of a zone, of which 40,427 could still be read and calculated with; 300,000 names that nobody
has; a host that throws, or runs a script when it is asked for a zone; one library in 16 engines on four threads; 11 endless loops with large values under 200 ms, the longest 265 ms [C]. Its results against Node are
[its author's work](../../src/DevTools/Research/JsEngine/Modules/Temporal/README.md#tests) and were not repeated here [S]: Node 22 has no Temporal.

**Sparse arrays** (b54158f9) came with the last merge and were looked at shortly only: 21 endless loops with a place at 4294967290, 18 with 60,000 far items, and 18 scripts against Node, of which two take Node itself
longer than 8 s and one ends in the memory limit (1 [below](#not-repaired)) [C].

## The stack as IL2CPP code

`RuntimeHelpers.TryEnsureSufficientExecutionStack` is `return true` in libil2cpp of 2021.3 and 6000.0 (`icalls/mscorlib/System.Runtime.CompilerServices/RuntimeHelpers.cpp:93`), and Mono's
[never refuses](2026-12-25-mono-arm64-stack.md) [C]. So in Unity only the counts protect: 200 calls through C#, 200 levels in the parser, 400 in the compiler.

They suffice on x64 [C]. Built with Unity's own il2cpp (`Tests/il2cpp.sh`, `-O3`, 651f0269 but for its test), 44 recursions, each with less and less stack (`setrlimit`, steps of 16 KB) until the process died:

| Recursion through | The stack that all 200 levels need |
|---|---:|
| `eval` in `eval`, and at the bottom a text with 190 brackets | 272 KB |
| `sort` with the same text | 240 KB |
| `eval`, or a class field that makes the class again | 224 KB |
| `replace` with a pattern of 240 groups, `new Set(o)` | 208 KB |
| `toString`, `valueOf`, a getter | 192 KB |
| `yield*`, `ownKeys` of a proxy, `Reflect.get` | 176 KB |
| `toJSON`, `Reflect.apply`, `JSON.parse` of 100,000 brackets | 128 KB |

A main thread has 1 MB or more, and a thread of iOS 512 KB. Not measured: ARM64, a development build without optimization, and the editor on Mono, where a level takes more [U]. The frames of the game's own C# come on top.

## How it was tested

Counts of the tree at the end, unless a commit stands there [C].

| What | Result |
|---|---|
| The engine's own checks (`check.sh`, `limits.sh`, `Tests/Api`, `debugger.py`, `chains.sh`, `hostile.py`) | all pass, on .NET and, but for `Tests/Api` and `debugger.py`, also as IL2CPP code; `limits.sh` has 325 lines, `chains.sh` 12 recursions more, 57 tests of the API; new are `review.js` (36 lines) and about 100 of the limits |
| The border (`Interop/Tests/check.sh`), 22 checks new | 257 of 257, and in 96 runs with 16 at a time on four cores. Three of the older checks failed there now and then, by their own fault: repaired |
| `tools/check-devtools.py`, all programs of `src/DevTools` | 34 of 36, and 36 after two repairs of tests: one of those three, and two facts about variables that the parser check still had from before `eval`, red on the core too |
| `Unity/check.sh` with the class libraries of three editors | `PACKAGE_PASS` and `SAMPLES_PASS`, 669 of 669 members there |
| Random programs against Node: closures, loops, `try`, generators, destructuring, classes | 32,000, and 19,800 while the last repairs and merges went on, 0 different. 2,400 of them with a table of 16 names and a collection every 400th, which finds a name that is dropped too early |
| 145 programs by hand against Node, about what the assignment names, and direct `eval` and `with` | the differences left are V8's own (it reads `global` where the language says `flags`), texts of messages, and rows below |
| Random changes of a program that runs, against a new engine (`reload-fuzz.py`) | 10,500 on .NET and 400 as IL2CPP code: 0 wrong |
| Planted faults (`Tests/faults/check.py`), one at a time: the list of the speed work and the core with eight more | 203, all noticed. Four were not at first: a class decorator that is left out, the error of a limit that C# swallows, the same when C# throws it later, and 57 above, which was a fault of the engine and not of a test |
| Temporal (`Modules/Temporal/Tests/check.sh`, without a Node that has Temporal) | `TEMPORAL_PASS`, 108 lines on the side of the host |
| Patterns: the checks of `JavaScriptRegExp` against Chromium, 186,000 random ones against Node | 0 wrong; one bug of V8 (`/\B/u` inside a pair) |
| 132,000 scripts with changed words and characters, compiled here and in Node | 0 different |
| 83,000 texts of TypeScript with changed words, as scripts and as modules | no exception of .NET, no hang |
| `Tests/typescript.sh` against TypeScript 5.9.3 | passes: 238 lines, 31 errors, a game, 632 files and 802 lines of decorators as they should be. Random texts: see 10 below |
| Every function of the library in an endless loop with about 30 kinds of large values, limit 200 ms (4 ms for the sweep), also with a `try` inside the loop | nothing above 0.6 s, except `String(symbol)`, repaired |
| 312 hostile scripts by hand, each a process with a stack of 1 MB and a heap limit | none ends the process or runs above 2.5 s |
| Big integers, 6,000 rounds of 20 operations against Node | the same |
| Two engines on four threads | no difference, no exception. Nothing static is changed after its start but a table of Unicode properties, which has a lock now |

**Speed.** The core at 0dcd77b7 against this branch as it was then, `Tests/bench.sh`, 7 rounds, .NET 10 without tiers: the nine games 0.988 of the time (the same program again: 0.992),
`more.js` 0.976 (1.014). So the counting costs nothing that this can see [C]. Two ways that did cost, 18% in the pattern matcher and 5.5% in the main loop, were taken out again.

At the end the core at b63eeb93 against this branch, with the three repairs of the last round (651f0269):

| The time against the core, the best of | Nine games | The same program again | `more.js` | Again |
|---|---:|---:|---:|---:|
| .NET 10 without tiers, 5 rounds | 1.015 | 1.006 | 1.001 | 1.004 |
| IL2CPP, x64, `-O3`, 4 rounds | 0.995 | 0.999 | 0.995 | 1.001 |

Half of the 1.015 is one game, `game_events` with 1.07. Alone, over 8 rounds, it is 1.007 (the same program again 0.993): chance. .NET was measured a commit before 651f0269, which changes only what
runs when memory is short [C].

At the end the core at 67edd3dd against this branch at fbdb040b, .NET 10 without tiers, 4 rounds: the nine games 1.012 (the same program again 1.001), `more.js` 0.994 (0.992). The largest is again `game_events`, 1.05;
alone over 10 rounds it is 0.988 (0.993): chance. `Math.floor(f())`, where `f` is a function of the script, costs 11 ns more in each call, 46 for 35, since it is a call as any other; without a call in the argument
nothing changed [C]. Not measured again as IL2CPP code [U].

## Cost under IL2CPP

Read and counted in the assembly. The speed of both branches as IL2CPP code is [above](#how-it-was-tested); a phone is not measured [U].

- **Repaired** (4f5b21df): eleven collections of .NET over structs, and one `SortedSet`. il2cpp makes 17 to 29 KB of code for each
  ([measured before](2026-12-25-il2cpp-generics.md)). `Il2cppInstructions` looks for them in `JsEngine.dll` too now, and `Unity/check.sh` fails when there is one.
- That check failed on the core branch, since it takes warnings as errors: repaired (37f53aa2). After the next merge it found a new dictionary of a struct: repaired too.
- `HashSet` stays: 18 KB once, compressed, when the game has none of its own. The interpreter for Lua uses `KeySet`.
- Closures made in calls: two to four objects for each `await` of a thenable and for each element of `Promise.all` (`Library/Promise.cs`), two for each part of an `AsyncDisposableStack`. The rest is
  made once when an engine starts. A state object with one static delegate would do; only worth it when a measurement says so.
- `new Float64Array(n)` makes the text of an error that it does not raise (`Library/Buffers.cs:521`): garbage in each call.
- There is no boxing in the main loop, no LINQ, no `Enum.Parse`, no `Regex`, no reflection.

## Not repaired

By weight. Three that stood here first are repaired: the names, the limits for compiling, `delete` (25 to 27 above), and the stack is measured.

1. **A table by id is dense.** `byId[enemy.id] = enemy` with 1,000 ids in steps of 100,000 takes 1.6 GB and 1.5 s, and 300 in steps of 70,001 take 335 MB; Node needs some KB [C]. An array has room for each gap of up to
   a million places (`MostGap` in `SparseItems.cs`), 16 bytes for each hole. A game that numbers its things 100001, 200001 .. meets this. Right: when an array grows over a gap, count what is in it, as V8 does, and make it
   sparse when less than an eighth is used; and dense again when a quarter is. Until then: a `Map`, or an object, which has the better rule already.
2. **Few levels.** 200 calls through C# are few for a game: a flood fill with `neighbours.forEach(fill)` ends there with a RangeError, where V8 goes about 10,000 deep. With 272 KB for all of them
   ([measured](#the-stack-as-il2cpp-code)) there would be room for more on a main thread, not on a thread with 512 KB. The better way is `forEach`, `map` and `sort` in the main loop, without a call of C#.
3. **Two threads at once in a release build.** The check there is no lock, by decision: a development build has one.
4. **What C# does for a script is not counted**, neither its memory nor its time: `new Texture2D(8192, 8192)` in a loop fills the phone under any limit. A price for a method was decided against for now, since scripts
   are those of the game's own team. It stands in [the list](../../src/DevTools/Research/JsEngine/Interop/README.md#before-players-scripts-are-allowed) of what comes before scripts of players.
5. **`JsGame` is not for mods.** Every script has `GameObject.find`, `destroy` and all that the game exports. A game with mods needs a second engine with a list of what is allowed.
6. **`Engine.Compile` takes the names of a script at once.** `Compile("let x")` twice is a SyntaxError, and after one that never ran, `typeof x` is a ReferenceError [C]. The language
   does this when a script starts. A host that compiles all its scripts first can meet it.
7. **`string.GetHashCode` is the same in each run on Mono and IL2CPP**, so a script can choose texts that collide [S]. The steps are counted, so the time limit holds; `ownKeys` of a proxy and
   modules use `HashSet<string>`, which counts nothing. Right: one seeded hash for all tables of texts.
8. **Calls of 0.3 to 0.5 s.** One library call over a typed array of 40 to 50 MB is not cut in parts [C]. It ends, but late.
9. **The garbage collector shows.** When a `FinalizationRegistry` or `WeakRef` lets go depends on .NET, so two runs can differ. A game with replays should delete both globals.
10. **12 of 2,000 random texts** our parser and TypeScript's see in another way, such as `implements 5` [C]. `typescript.sh` counts them and does not fail. It failed on the core at 0dcd77b7, since its list did
   not know the newest names of the library, and passes at the end.
11. Small ones: `Rope.TextOf` takes twice its text for a moment; the set of `MemoryMeter` itself is not in its sum; the stack of a runtime never gets smaller; two messages name a value in another way than V8
   (`o[/'/]()`, `const { x = [/'/] } = null`).

## What a public face would freeze

- **Good as it is.** `Api/*.cs` shows no type of the inside: values are `JsValue`, errors `JsException`. `JsArguments` is a `ref struct`, so nobody keeps it.
- **`Tick`** needs its rule in the documentation: at most twice `TimeLimitMs`, and what did not run comes with the next one.
- **`MemoryLimit`** is 0 for "none" in `EngineOptions` and 0 for "nothing" in `Runtime`. One of them should change while nobody uses it.
- **`TimeLimitMs`** counts for each call from C#. A host that means "for each frame" has no way to say so. A budget for a frame is easier to add now.
- **Saved bytecode is far away.** `FunctionCode` belongs to one `Runtime`: its constants hold the global object, `Name`s, patterns, private names and literals; its caches hold shapes. Two engines
  with one script compile it twice. To share or save it, the constants need a form without objects and a step that links them. The longer the caches live in the same class, the more it costs.
- **16 bits.** An operand is a `short` (`Code.cs:127`), so a function has at most 32,767 instructions, constants and registers. Long literals have a way around it (`Data.cs`); generated
  code, such as a bundle in one function, does not. It is a clean SyntaxError.
- **The debugger** turns off some shortcuts when it is there (`m_Notes`): a fault in a shortcut goes away when somebody looks for it. `debugger.py` compares both ways, and has to stay.
- **Two shortcuts carry hidden conditions**: a rest parameter that is only spread, and a call of a variable that nobody assigns, which reads it after the arguments. Each new way to write to a variable must know
  of them. They have been right in all programs here.

## What was not read

The tables of `JavaScriptRegExp`, most of `Parser.cs`, `Parser.TypeScript.cs` and `Numerals.cs` (tested with the changed texts above only), half of `Debugger.cs`, what came with the last merges, such as the decorators
and the big integers for messages, and the arithmetic of `Temporal`, of which only the way into the engine, the zones and the limits were tried.

The branch of the speed work has fault 40 by itself: at 704cddfb, with changes of `Math` inside of its own arguments, 60 of 2,000 random programs differ from Node, without them 0 of 6,400 [C]. Its commits up to there are
in this branch by way of the core, without the fault. Not in it are the newest ones of the Unity package (f27896ef), of the speed work (8f7585b4) and of Temporal (41a6ecc2), but for 47afe05c, which the package needs.

Not run: a real Unity editor or player with the engine in it, Mono, ARM64, a phone, test262.

`tools/quick-check.sh` (at 12f2a6d8) passes but for two checks of the interpreter for Lua, of which the branch changes no file [C]. The official tests of Lua need .NET 8, which this machine has not; with .NET 10
(`DOTNET_ROLL_FORWARD=Major`) they are as their list says. And `RegisterLoop` calls `RegisterTrap` and `StepsByInstruction`, which `inlining.txt` does not have: that comes from the main line or
from this machine, and was not looked into [U]. In the shared tools the branch changes `Il2cppInstructions`, whose result for `MoonSharp.Interpreter.dll` is as before: nothing found.
