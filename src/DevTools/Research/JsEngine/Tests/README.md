- `check.sh PROGRAM...`: the games, `more.js`, `semantics.js`, `errors.js`, `language.js`, random programs, random regular expressions and random big integers against Node, and `numbers.js`, `json.js` and `dates.js` (in three time zones) with random numbers and dates.
- `digits.js`: random and hard numbers through everything that writes and reads one, a hash for each 500; its last line has the seed, how many, and the number of a block to see in full. `same-math.js`: the module `DeterministicMath` against Node, bit by bit.
- `robust.sh PROGRAM...`: about a minute in four processes. Random functions with generators, `async`, private names, patterns, `finally`, `eval`, `with`, proxies and big integers inside each other (`fuzz_mixed.py`), and declarations of several parts in every place where one can stand, whose calls give something of another kind at each run (`fuzz_parts.py`), against Node; the texts of
  the tests cut, doubled and mixed by characters and bytes, which must be a `SyntaxError` where Node says so and may never be an exception of .NET, a hang or too much memory; and C# that uses engines from callbacks, after `Dispose`, from a second
  thread and with scripts that throw in every getter; and modules that get new texts while their objects live, against an engine that begins with the newest text (`Robust/`); and the random programs in every way that a script can run: from the text, from the three kinds of bytecode files, from the cache, compiled late or whole, as a script, a module, a package and a file of npm, after a reload, with a debugger, a profiler, `RecordHeap` and limits, and ended by a limit at some step (`Ways/`). `SCALE=100` is a hundred times as much and `FROM=5000` others; every line of a fault has the seed that makes it again. `shrink.py PROGRAM SEED K` makes the function K of a file of `fuzz.py mixed` as small as it gets.
- `review.js`: what [the review](../../../../../docs/research/2026-12-25-javascript-review.md) found, one line for each fault. `check.sh` runs it like the other files here.
- `bytecode.sh PROGRAM...`: files with compiled code ([Bytecode.md](../Bytecode.md)): every test from a text, from files and from what a `JsCache` has kept must print the same, files made by hand and random damage must end in a `JsException`. After a change of the instructions raise
  `Bytecode.Version` and run it with `UPDATE=1`. A minute on four cores; `MORE=25000` damages 100,000 files in one and a half. `test262-bytecode.patch` makes the host of `research/javascript-conformance` run test262 from files, with `JS_BYTECODE=places` or `source`.
- `limits.sh PROGRAM...`: endless loops and endless memory, stopped by the host's limits.
- `bench.sh ROUNDS NAME=PROGRAM...`: medians.
- `typescript-compiler/`: the compiler of TypeScript itself in the engine: `app tsc` of the host and `node.cjs` check a folder, or a list of test cases, and must say the same.
- `unity-mono.sh UNITY_DATA OUT`: the host on Unity's own Mono, `OUT/app`; with `DEBUG=1` as an editor whose Code Optimization is Debug.
- `debugger.py`, `debugger-forms.py`, `debugger-fuzz.py`, `vscode.sh` and `JS_DEBUG=step check.sh`: the debugger, see [its page](../Debugger/README.md#tests).
- `profiler.py`: the profiler against the times that a script measures itself, and its files, see [its page](../Profiler.md#tests). `JS_PROFILE=/dev/null check.sh` runs all tests with it.
- `../Modules/faults.py Jsx` and `Packages`: planted faults for the tests of these [modules](../Modules/README.md), whose pages say how to run them.
- `typescript-cases/cases.sh`: the test cases of TypeScript itself, with a table by folder: [README](typescript-cases/README.md).
- `typescript.sh PROGRAM...`: the `.ts` files of `typescript/` against `transpileModule` of the package `typescript` and Node, and what our parser takes against its parser. `errors.txt` holds wrong texts after the message, line and column that they must give. `game/` is a game of 14 files, against Node and TypeScript's checker with `../types`, and `game-errors.txt` small ones that are wrong. `typescript-library.cjs` compares `../types` with what the engine has, name by name; `typescript-library.txt` is the difference. `typescript-random.cjs` writes random texts for the last part, valid ones and the same with one token changed (`SEEDS`, `FROM`). It downloads the package once, by hash.
- `Api/`: `dotnet run -c Release` there: the public types, the samples of `../API.md`, and that the page names every public member.
- `JS_HEAP=1 check.sh PROGRAM..`: the same with a note of the place of each object, see [Heap.md](../Heap.md).
- `il2cpp.sh UNITY_DATA OUT`: the host as an IL2CPP program for Linux x64, `OUT/app`, in about two and a half minutes. `check.sh`, `bytecode.sh`, `limits.sh` and `chains.sh` take it as their program: run them on it whenever branches are joined. `ARCH=arm64` makes the same for the processor of phones, which qemu runs ([what it needs](../../UnityLocal/README.md#il2cpp-for-arm64)): `x & 0xfffff` was wrong there and nowhere else.
- `bits-time.js`: no test but a measurement, `PROGRAM run bits-time.js`: what bits, big integers and the bytes of a message cost, for [Bits and bytes](../README.md#bits-and-bytes).

## What the random programs found

The first runs of `robust.sh`, 2026-12-25: about 1,700 files of 1,000 functions, in 1,100 of them each function called four times with other values, 41 on Mono 6.8 and nine under a debugger that steps; 940,000 broken texts, of which Node was asked about 820,000; 30,000 hosts; and 20,000
modules with six new texts each. After the last repair the last 300 files gave no other difference than the exceptions below. All is repaired, with a test (`mixed.js`, `ticks.js`, `syntax.js`, `Api`) and, but for `for (f() of list)`, a planted fault for each:

| What | Now |
|---|---|
| `` `${list} sorted ${list.sort()}` `` and `'' + a + f()`: an object was asked for its text after the later parts had run, so the list was there sorted twice | at once, when a later part can change something |
| `for await` over a list and `yield*` in an async generator went on a job too early, so two async functions could finish in another order than in Node | the same job for each of 49 cases |
| a function with `eval` in the condition of a loop did not see the variables around it: a `ReferenceError` | it does |
| `x++` asked an object for its number twice | once |
| ids from 1000000000 to 4294967294 as names of an object were not among the whole numbers in `Object.keys`, `for (k in o)` and `JSON` | in order |
| `a[3000000000] = 1` left the length of an array as it was, without a word | 3000000001, since arrays can be sparse |
| `for (k in o)` gave names that were gone: from a list that was shorter for a while or whose holes moved, or from a prototype that was changed | it does not |
| `for (f() of list)` was a `NotSupportedException` when compiled | a `ReferenceError` when it gets there, as in Node |
| `arguments` in an arrow function of a static block, and `{ arguments }` in a field, were let through | a `SyntaxError` |
| `UnhandledError` that disposes of the engine while another error waits: `NullReferenceException` | the rest is dropped |
| `Keys()` of a big integer: `NullReferenceException` | none |
| a module loader that calls `Import` for what is being loaded: `NullReferenceException` or `KeyNotFoundException` | an error that says that the loader cannot import |
| a second thread that uses an engine while the first one compiles was not noticed | `InvalidOperationException`, as while a script runs |
| a loader that throws while `Reload` asks for a module: half of it stayed, and the next `Import` was a `NullReferenceException` | nothing stays |
| `Reload` took the end of `/https?:\/\//`, and what stands in a template in a template, for a comment: a changed value behind it on the line was not seen | it reads patterns and templates |
| `async ({ b }) => () => b` in a loop: the compiler ended with a `NullReferenceException`, since the parser counted `b` as a variable of the function around | it compiles (`parts.js`, as the next three) |
| `a = [,] = f()` left nothing in `a` | what `f` gave |
| `let { a = (v = other), b } = v` took `b` from the new `v` | from the first one |
| `join` asked a proxy, or an object with getters, for all items and then made texts of them | one after the other |

The third round, the same programs through all ways (`Ways/`), found what random texts alone could not:

| What | Now |
|---|---|
| A module, or a file of CommonJS, that a limit cut while it loaded was broken for as long as the engine lived: each `Import` gave the old limit again | the next `Import` runs it again |

What the maker leaves out, because the engines differ there on purpose or Node is wrong: `localeCompare` and `normalize` beyond ASCII, the names `stack` of errors, `Math.floor(await x)` while somebody replaces `Math.floor`, and `{ a, ...rest }` of an object with a getter `a`, which Node
22 reads twice. "With one that has no end" are files whose lists or texts grow until Node or this engine gives up, or where one of them ends with a `RangeError` for what the
other still takes: a call with 90,000 arguments, a text of 500 MB, getters that call themselves.
- `reads-fuzz.py COUNT SEED`: random functions with chains such as `o.a.l[i].b`, `arguments`, `f.call`, `f.apply` and callbacks, which the engine reads or passes on in one step, and what every variable has at the end. `check.sh` runs it too.
- `declarations-fuzz.py COUNT SEED`: random functions of declarations with several parts, calls, patterns and assignments that use each other's values, which read every variable at the end. `check.sh` runs 2,000 for each seed.
  It was written after `let i = f(), { x } = i` had left nothing in `i`: test262 has patterns by the thousand, but reads what they declare and not again what they were given, and `fuzz.py mixed` made its values new for
  each pattern. On that engine 5% of these functions are wrong; on the repaired one 3,772,000 were the same as in Node.
