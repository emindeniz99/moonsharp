# A second reader for the JavaScript engine

Date: 2026-12-25. Branch: `research/javascript-review`, with the core branch `research/javascript-on-registers` merged up to 11eacc31 and the Unity package up to 53b2353a. x64 Linux, 4 cores
(Xeon, 2.1 GHz), .NET 10, il2cpp of Unity 6000.0.85f1, Node 22. Marks: [C] ran or read in the code, [S] secondary, [U] not tried.

Several sessions wrote [the engine](../../src/DevTools/Research/JsEngine/README.md) at the same time on one day, and nobody else had read it. The questions here: where does
a script get a wrong result without an error, what can a hostile script do to the game around it, what costs much as IL2CPP code, and what
will be hard to change later?

**Answer.** The core is sound: 32,000 random programs and later 19,800 more gave what Node gives [C]. The faults were in what is rare, and where the work of two
sessions met. 40 groups of faults are repaired, each with a test: 28 in the engine, 12 at [the border to C#](#the-border-to-c). Before the repairs a script of one to three lines could end the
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
| The engine's own checks (`check.sh`, `limits.sh`, `Tests/Api`, `debugger.py`, `chains.sh`, `hostile.py`) | all pass, on .NET and, but for `Tests/Api` and `debugger.py`, also as IL2CPP code; `limits.sh` has 302 scripts, `chains.sh` 12 recursions more, 47 tests of the API; new are `review.js` (36 lines) and about 100 of the limits |
| The border (`Interop/Tests/check.sh`), 18 checks new | 253 of 253 |
| `Unity/check.sh` with the class libraries of three editors | `PACKAGE_PASS`, 626 of 626 members there |
| Random programs against Node: closures, loops, `try`, generators, destructuring, classes | 32,000, and 19,800 while the last repairs and merges went on, 0 different. 2,400 of them with a table of 16 names and a collection every 400th, which finds a name that is dropped too early |
| 145 programs by hand against Node, about what the assignment names, and direct `eval` and `with` | the differences left are V8's own (it reads `global` where the language says `flags`), texts of messages, and rows below |
| Patterns: the checks of `JavaScriptRegExp` against Chromium, 186,000 random ones against Node | 0 wrong; one bug of V8 (`/\B/u` inside a pair) |
| 132,000 scripts with changed words and characters, compiled here and in Node | 0 different |
| 83,000 texts of TypeScript with changed words, as scripts and as modules | no exception of .NET, no hang |
| `Tests/typescript.sh` against TypeScript 5.9.3 | passes: 238 lines, 31 errors, a game, 632 files and 802 lines of decorators as they should be. Random texts: see 9 below |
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

1. **Few levels.** 200 calls through C# are few for a game: a flood fill with `neighbours.forEach(fill)` ends there with a RangeError, where V8 goes about 10,000 deep. With 272 KB for all of them
   ([measured](#the-stack-as-il2cpp-code)) there would be room for more on a main thread, not on a thread with 512 KB. The better way is `forEach`, `map` and `sort` in the main loop, without a call of C#.
2. **Two threads at once in a release build.** The check there is no lock, by decision: a development build has one.
3. **What C# does for a script is not counted**, neither its memory nor its time: `new Texture2D(8192, 8192)` in a loop fills the phone under any limit. A price for a method was decided against for now, since scripts
   are those of the game's own team. It stands in [the list](../../src/DevTools/Research/JsEngine/Interop/README.md#before-players-scripts-are-allowed) of what comes before scripts of players.
4. **`JsGame` is not for mods.** Every script has `GameObject.find`, `destroy` and all that the game exports. A game with mods needs a second engine with a list of what is allowed.
5. **`Engine.Compile` takes the names of a script at once.** `Compile("let x")` twice is a SyntaxError, and after one that never ran, `typeof x` is a ReferenceError [C]. The language
   does this when a script starts. A host that compiles all its scripts first can meet it.
6. **`string.GetHashCode` is the same in each run on Mono and IL2CPP**, so a script can choose texts that collide [S]. The steps are counted, so the time limit holds; `ownKeys` of a proxy and
   modules use `HashSet<string>`, which counts nothing. Right: one seeded hash for all tables of texts.
7. **Calls of 0.3 to 0.5 s.** One library call over a typed array of 40 to 50 MB is not cut in parts [C]. It ends, but late.
8. **The garbage collector shows.** When a `FinalizationRegistry` or `WeakRef` lets go depends on .NET, so two runs can differ. A game with replays should delete both globals.
9. **12 of 2,000 random texts** our parser and TypeScript's see in another way, such as `implements 5` [C]. `typescript.sh` counts them and does not fail. It failed on the core at 0dcd77b7, since its list did
   not know the newest names of the library, and passes at the end.
10. Small ones: `Rope.TextOf` takes twice its text for a moment; the set of `MemoryMeter` itself is not in its sum; the stack of a runtime never gets smaller; two messages name a value in another way than V8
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

The tables of `JavaScriptRegExp`, most of `Parser.cs`, `Parser.TypeScript.cs` and `Numerals.cs` (tested with the changed texts above only), half of `Debugger.cs`, and what came with the last merges: the decorators,
the big integers for messages, and `Reload` as the Unity package uses it now (read where it compiles, not where it moves objects).

Not run: a real Unity editor or player with the engine in it, Mono, ARM64, a phone, test262, `tools/quick-check.sh`. The branch changes nothing of the interpreter for Lua; in the shared tools it changes
`Il2cppInstructions`, whose result for `MoonSharp.Interpreter.dll` is as before: nothing found.
