# A second reader for the JavaScript engine

Date: 2026-12-25. Branch: `research/javascript-review`, with the core branch `research/javascript-on-registers` merged up to 0dcd77b7. x64 Linux, 4 cores
(Xeon, 2.1 GHz), .NET 10, Node 22. Marks: [C] ran or read in the code, [S] secondary, [U] not tried.

Several sessions wrote [the engine](../../src/DevTools/Research/JsEngine/README.md) at the same time on one day, and nobody else had read it. The questions here: where does
a script get a wrong result without an error, what can a hostile script do to the game around it, what costs much as IL2CPP code, and what
will be hard to change later?

**Answer.** The core is sound: 32,000 random programs and later 7,200 more gave what Node gives [C]. The faults were in what is rare, and where the work of two
sessions met. 24 groups of faults are repaired, each with a test. Before the repairs a script of one to three lines could end the process, run
for more than a minute under a limit of 200 ms, or take gigabytes under a limit of 30 MB. After them no program tried here does [C]. What is left is under
[Not repaired](#not-repaired); the first three of these should be decided before a game uses the engine.

Lines are those of the branch after the repairs. Paths without a folder are in `src/DevTools/Research/JsEngine/Engine`.

## What was wrong, by harm

"Limit" is the 200 ms or 30 MB that the host had set. The last column is the commit.

### A script ends the process or gets a .NET exception out

| # | Where | The smallest script | It was | Commit |
|---|---|---|---|---|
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

## How it was tested

Counts of the tree at the end, unless a commit stands there [C].

| What | Result |
|---|---|
| The engine's own checks (`check.sh`, `limits.sh`, `Tests/Api`, `debugger.py`, `chains.sh`, `hostile.py`) | all pass; `limits.sh` has 284 scripts, 34 tests of the API; new are `review.js` (34 lines) and about 100 of the limits |
| Random programs against Node: closures, loops, `try`, generators, destructuring, classes | 32,000 before the last merge and 7,200 after it, 0 different |
| 129 programs by hand against Node, about what the assignment names | the differences left are V8's own (it reads `global` where the language says `flags`), texts of messages, and rows below |
| Patterns: the checks of `JavaScriptRegExp` against Chromium, 186,000 random ones against Node | 0 wrong; one bug of V8 (`/\B/u` inside a pair) |
| 120,000 scripts with changed words and characters, compiled here and in Node | 0 different but `with`, which is not there |
| 63,000 texts of TypeScript with changed words, as scripts and as modules | no exception of .NET, no hang |
| `Tests/typescript.sh` against TypeScript 5.9.3 | the same on this branch and on the core: 186 lines, 28 errors, a game and 628 files as they should be. **It fails on both**, see 8 below |
| Every function of the library in an endless loop with about 30 kinds of large values, limit 200 ms (4 ms for the sweep), also with a `try` inside the loop | nothing above 0.6 s, except `String(symbol)`, repaired |
| 250 hostile scripts by hand, each a process with a stack of 1 MB and a heap limit | none ends the process or runs above 2.5 s |
| Big integers, 6,000 rounds of 20 operations against Node | the same |
| Two engines on four threads | no difference, no exception. Nothing static is changed after its start but a table of Unicode properties, which has a lock now |

**Speed.** The core at 0dcd77b7 against this branch, `Tests/bench.sh`, 7 rounds, .NET 10 without tiers: the nine games 0.988 of the time (the same program again: 0.992),
`more.js` 0.976 (1.014). So the counting costs nothing that this can see [C]. Two ways that did cost, 18% in the pattern matcher and 5.5% in the main loop, were taken out again.
Not measured as IL2CPP code [U].

## Cost under IL2CPP

Read and counted in the assembly, not measured on a player [U].

- **Repaired** (4f5b21df): eleven collections of .NET over structs, and one `SortedSet`. il2cpp makes 17 to 29 KB of code for each
  ([measured before](2026-12-25-il2cpp-generics.md)). `Il2cppInstructions` looks for them in `JsEngine.dll` too now, and `Unity/check.sh` fails when there is one.
- That check failed on the core branch, since it takes warnings as errors: repaired (37f53aa2).
- `HashSet` stays: 18 KB once, compressed, when the game has none of its own. The interpreter for Lua uses `KeySet`.
- Closures made in calls: two to four objects for each `await` of a thenable and for each element of `Promise.all` (`Library/Promise.cs`), two for each part of an `AsyncDisposableStack`. The rest is
  made once when an engine starts. A state object with one static delegate would do; only worth it when a measurement says so.
- `new Float64Array(n)` makes the text of an error that it does not raise (`Library/Buffers.cs:521`): garbage in each call.
- There is no boxing in the main loop, no LINQ, no `Enum.Parse`, no `Regex`, no reflection.

## Not repaired

By weight. The first three change how the engine is built and belong to the core session.

1. **The table of names never shrinks.** A game that makes new keys all the time (`o["enemy" + id]`) holds each for ever. With a limit of 30 MB it is
   `out of memory` after about 300,000 names, although the script holds nothing [C]. `README.md` says it as a gap. Right: after `MemoryMeter` has walked, drop the names
   that nobody reaches, when no C# call is open (`m_NativeDepth == 0`). Compiled code, caches, shapes and the fields of `Runtime` must all be walked first: a name dropped
   too early gives two names for one text, and wrong results without an error.
2. **`delete` copies all names.** 2 µs with 100 names, 40 µs with 1,000, 130 µs with 5,000 and 0.9 ms with 20,000, where Node takes 0.2 to 0.4 µs [C]
   (`Properties.cs:147`). `delete units[id]` is common in games. Right: an object with a shape of its own (above 64 names) leaves a gap, and closes them when half are gaps.
3. **To compile has no limit when the host does it.** `Engine.Compile`, `Run` and `Import` parse and compile before any clock runs; a source of 3 MB took
   0.6 s here [C], and a phone is several times slower [U]. Only `Function` and `eval` inside a script are counted. Right: a limit for the length of a source, or the same countdown in the parser.
4. **`Engine.Compile` takes the names of a script at once.** `Compile("let x")` twice is a SyntaxError, and after one that never ran, `typeof x` is a ReferenceError [C]. The language
   does this when a script starts. A host that compiles all its scripts first can meet it.
5. **`string.GetHashCode` is the same in each run on Mono and IL2CPP**, so a script can choose texts that collide [S]. The steps are counted, so the time limit holds; `ownKeys` of a proxy and
   modules use `HashSet<string>`, which counts nothing. Right: one seeded hash for all tables of texts.
6. **Calls of 0.3 to 0.5 s.** One library call over a typed array of 40 to 50 MB is not cut in parts [C]. It ends, but late.
7. **The garbage collector shows.** When a `FinalizationRegistry` or `WeakRef` lets go depends on .NET, so two runs can differ. A game with replays should delete both globals.
8. **`typescript.sh` fails on the core branch.** `types/` and `typescript-library.txt` do not know what the last sessions added: `BigInt`, `WeakRef`, `DisposableStack`,
   `encodeURI` and more, so an editor marks right code as wrong [C]. And of 2,000 random texts our parser and TypeScript's see 12 in another way, such as `implements 5`.
9. Small ones: `Rope.TextOf` takes twice its text for a moment; the set of `MemoryMeter` itself is not in its sum; the stack of a runtime never gets smaller; two messages name a value in another way than V8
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

The tables of `JavaScriptRegExp`, most of `Parser.cs`, `Parser.TypeScript.cs` and `Numerals.cs` (tested with the changed texts above only), `Debugger/Json.cs`, `Debugger/Protocol.cs` and half of `Debugger.cs`.
Not run: Unity, IL2CPP, Mono, a phone, test262, `tools/quick-check.sh`. The branch changes nothing of the interpreter for Lua; in the shared tools it changes `Il2cppInstructions`,
whose result for `MoonSharp.Interpreter.dll` is as before: nothing found.
