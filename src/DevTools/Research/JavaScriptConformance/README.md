# test262 for a JavaScript engine in C#

A runner for [test262](https://github.com/tc39/test262), the conformance tests of ECMAScript, with the engine behind a small interface. Made on
2026-12-25 for [our engine](../JsEngine/README.md), and proven on two others. The tests are downloaded at pinned commits, never committed here.

## Is the runner right?

A difference from what an engine publishes about itself was taken as a fault of this runner until something else was shown.

| | Published | Here | |
|---|---|---|---|
| Jint 4.18.2, test262 `3655e746` | its CI passes all but the 92 files on its list | **102,515 runs, 102,515 passed** | the same |
| QuickJS-ng 0.19.0, test262 `e4fbf577` | 64 errors in 82,550 runs | **94 in 83,120** | the same 64, and 30 that its own runner does not show |

The 30, each explained:

- **26 of `Atomics`.** `test262.conf` of QuickJS-ng says `Atomics=!tcc # atomics are broken in recent versions of tcc`. Its runner takes the comment
  for a part of the value and skips all tests of the feature, with any compiler. Without the comment its own runner says 90 errors in 83,116 runs.
- **4 in the wrong phase.** An error has to come while the text is parsed, not when it is linked or run. Its runner does not look at the phase.
- Its list of files also drops three files whose names differ from another's only by a zero before a number: 4 runs, all good.

`SelfCheck` runs before every run: 23 small tests with a known outcome. Most of test262 passes when nothing is thrown, so an engine that loses errors
would look good otherwise.

## The numbers to steer by

Files of test262 `e4fbf577`; a file passes when it does as sloppy and as strict code. All folders, all features and the order for a new engine
are in [tables.md](tables.md).

| | Tests | QuickJS-ng passes | Jint passes |
|---|---:|---:|---:|
| All of test262 | 53,790 | 45,043 | 53,707 |
| What [left-out/new-engine.txt](left-out/new-engine.txt) leaves, a proposal | 43,374 | 43,201 | 43,367 |

QuickJS-ng has no `Intl`, `Temporal` or `Atomics.waitAsync`. Jint had the data of ICU and a time zone database, from its own test project; the plain
package passes fewer tests of `Intl`.

**The order** ([tables.md](tables.md#an-order-for-a-new-engine)) comes from the syntax tree of each test and of the harness files that it includes, not from
the front matter, which names only what came after ES5. What it says:

1. Before any test runs, `assert.js` and `sta.js` need functions, `var`, `try`, loops, `switch`, `new` and parts of `Object`, `Array`, `String` and `JSON`.
   With that alone 6% of `test/language` can run.
2. Object literals, destructuring, classes, parameters, generators and `let` belong to the first third: most tests of the language are written once for
   each kind of function and class. Eighteen additions are two thirds, 27 are 91%.
3. Async generators and private names look exotic and open 1,427 and 1,559 tests. `with` opens 280, tagged templates 43, `?.` 29. **So the count says what the
   tests need, not what a game needs**: `?.` and templates come first for people.
4. In the library, with the language complete, the error types, `Symbol`, the typed arrays, `Math`, `Number`, `Function` and `Reflect` give three quarters.

It cannot see methods: a test that calls `[].flat()` needs `Array` here, no more. 4,680 tests have to be refused while they are parsed. An engine that
refuses everything passes them, so do not count them as progress: look at the numbers without them, or at them only once the feature is in.

## Run it

```sh
export JS_CONFORMANCE=~/.cache/javascript-conformance       # about 650 MB
./setup.sh                                                  # test262 twice, QuickJS-ng (compiled with cc), two files of Jint
dotnet build -c Release Bench
bench="dotnet Bench/bin/Release/net10.0/bench.dll"
$bench run jint --left-out left-out/new-engine.txt --expected expected/jint.txt             # 2 min with 4 cores
$bench run quickjs-ng --left-out left-out/new-engine.txt --expected expected/quickjs-ng.txt # 1 min
$bench run jint --only test/language/statements/class/ --out class.tsv                      # each result with its message
# The proof above
$bench run jint --tests $JS_CONFORMANCE/test262-jint --left-out left-out/jint.txt --timeout 60
$bench run quickjs-ng --left-out left-out/quickjs-ng.txt
# The tables
$bench census census.tsv; $bench run jint --out j.tsv; $bench run quickjs-ng --out q.tsv
python3 table.py census.tsv left-out/new-engine.txt QuickJS-ng=q.tsv Jint=j.tsv > tables.md
```

- **`--expected FILE`**: exit 1 for a failure that is not on the list, one with another outcome, a line whose test passes now, and a line whose test did
  not run. The list may only get shorter: `--shorten` takes lines out and never adds any. Without the file the first run makes it.
- **`--left-out FILE`**: what an engine leaves out by decision, by feature or path, each line with its reason.
- `$bench random quickjs-ng jint 0 20 --out r.tsv` and `$bench eval jint 'print(1)'` are for the random programs. One process runs 20 programs in a few seconds; start several for more.
- `--jobs`, `--timeout` (30 seconds) and `--memory` (2,048 MB) are for one test. A test that crashes, hangs or takes too much costs one worker process;
  it runs once more alone before it counts. With nothing left out Jint has one crash and two hangs in `test/staging`, and the run ends in 5 minutes.

## Our engine

```sh
./own.sh                                   # all of it, about a minute with 4 cores: what got better and WORSE, exit 1 when something got worse
./own.sh test/language/expressions/        # a part
./own.sh --engine ../../../../../other-checkout/src/DevTools/Research/JsEngine/Engine --out results.tsv
./own.sh --staging                         # test/staging: the tests that the engines gave test262, most from SpiderMonkey, 20 seconds. A number of its own: they are not reviewed as the others are
./own.sh --shorten                         # before a commit: takes what passes now out of expected/own.txt and writes own.md anew
```

The first time it downloads test262 (260 MB). It needs neither Jint nor QuickJS-ng. [own.md](own.md) has the numbers by folder and the 40 most frequent causes.

- **`test/staging`** is left out of the table above. 2,571 of its 2,753 runs pass (93%), 154 need what is not there (another realm, `SharedArrayBuffer`), and 28 fail; `expected/staging.txt` names them, and
  [What fails in staging](#what-fails-in-staging) says why.
- **`quickjs-tests.py dotnet out/app.dll`** runs QuickJS-ng's own 126 `tests/*.js`, at the commit of `setup.sh`, in five seconds. 92 of them are tests that need nothing of that engine: 64 pass, 26 fail in Node too (texts of errors,
  limits of QuickJS-ng), 2 fail in ours alone: `test_base64.js` wants `atob` and `btoa`, and `test_domexception.js` wants `DOMException`. Both belong to browsers and not to the language, so a host adds them. None ends in an
  exception of .NET or hangs. `expected/quickjs-tests.txt` names them.
- **`expected/own.txt`** has every test that does not pass, by folder; the head of `Bench/KnownFailures.cs` says how. It may only get shorter. After a merge conflict in it take either side and run `--shorten`.
- **Not there yet** is counted apart from failed: the engine threw `NotSupportedException`, said "not there yet" in an error, or a script asked for a global of the standard that is missing. A method that is missing
  counts as failed. A text that has to be refused and was read is a failure, whatever the compiler says after it.
- A test that was not there yet and now ends in an exception of C# is WORSE too: it says where to look. After a merge that brings a part of the language, make the list anew (delete it, run `--shorten`) and say so in the commit.
- **Limits**: 5 seconds and 512 MB inside the engine, 10 seconds and 2 GB around it.
- **Typed arrays and big integers** are groups that a host asks for, and the adapter does. `$262.createRealm` and `agent` are not there: a runtime has one global object and one thread.
- **An error's kind** is the first word of its text, as `Evaluate` gives nothing else to C#.
- Of the passes 8,324 are texts that must be refused, which the parser does alone.

### What fails

With `research/javascript-fixes` at b2f360b8d 81,175 of 82,908 runs pass, and 43,721 of the 43,780 under `test/language`. 1,436 are not there yet. The 297 that fail:

| Runs | Cause |
|---:|---|
| 118 | Immutable buffers, a proposal: `transferToImmutable`, `sliceToImmutable` |
| 104 | `Atomics` and `SharedArrayBuffer`, which are on `research/javascript-atomics` |
| 38 | `error.stack` as an accessor of `Error.prototype`, a proposal; here it is a property of the error, as in Node |
| 5 | Imports of the type `bytes`, a proposal |
| 6 | A script that declares a name which another one has in the way: `$262.evalScript` runs what the engine refuses |
| 4 | `super[key] += 1` looks for the prototype after it made a text of the key |
| 4 | `flat` and `flatMap` read a proxy inside an array before the rest of it is asked for |
| 4 | Turns of promises: `yield*` with a `then` that is a getter, and how often `constructor` is read |
| 14 | One each: a place above 999,999,999 in the order of keys, `localeCompare` of two ways to write a letter, `export { x as "0" }`, two modules with `await` side by side, a splice of 2 ** 53 items, and others |

No run ends in an exception of C#.

### What fails in staging

| Runs | Whose fault | Cause |
|---:|---|---|
| 14 | left out on purpose | `f.caller` and `f.arguments` ([why](../JsEngine/README.md)) |
| 8 | our limits | A regular expression of 16 million characters, 2 million blocks in one text, a replacement of 2 ** 36 characters: they end with "out of memory", as they should |
| 2 | not there | `Atomics` |
| 2 | nobody's | `block-scoped-functions-annex-b-arguments.js` and `regress-602621.js` want the opposite of test262's own `block-decl-func-skip-arguments.js` |
| 2 | ours | `superPropOrdering.js`: `super.x = f()` looks for the prototype after `f` ran. Node does the same, SpiderMonkey does not |

## Random programs: what test262 does not see

`bench random ENGINE ENGINE FROM COUNT` makes programs of 40 independent pieces, runs them in both engines, compares what they print and shrinks each piece that differs.
QuickJS-ng against Jint, in three rounds; after each one the generator was told to avoid what was understood:

| Round | Programs | Pieces compared | Different |
|---|---:|---:|---:|
| 1, before artefacts of the comparison itself were out | 875 | 33,145 | 1,812 |
| 2 | 2,300 | 87,388 | 106 |
| 3 (seeds 10000 to 13999) | 3,860 | 146,252 | 41 |

**Both engines pass nearly all of test262, and both have faults that a script can meet.** Each was reproduced alone (`bench eval`):

| Engine | Fault | What the standard says |
|---|---|---|
| Jint | `for (let v of <throws>)`: when the head throws, its scope stays, and an outer `let` cannot be read any more: "Cannot access 'i' before initialization". `ForIn/OfHeadEvaluation` in `JintForInForOfStatement.cs` puts the old scope back without a `finally`. One shrunk piece ended in a `NullReferenceException` | The old scope comes back |
| Jint | `generator.return()` at a `yield` inside an expression runs the rest of the expression: with `f(yield 1)`, `f` is called | It ends there; `f` is not called |
| Jint | A script that recurses in `toString` ends the process (stack overflow). As the bench sets it up, without a limit for recursion | An error that a host survives |
| Jint | `"0".startsWith("0", 2147483648)` is true | false |
| Jint | `new Uint8Array([5]).reduce(f, undefined)` takes the `undefined` for "no initial value" | It is the initial value |
| Jint | `new Int16Array(1).fill(1.7976931348623157e308)` gives -1; `-0 in new Uint8Array(1)` is false; `BigInt()` gives `0n`; `JSON.stringify(Array.prototype)` gives `{}` | 0; true; TypeError; `[]` |
| Jint | `/\b/` matches beside `İ` (U+0130), though not beside `é` or `ß`; the group in `/(a*)*/.exec("b")` is `""` | No match; `undefined` |
| QuickJS-ng | `({..."abc"})` is empty | `{0: "a", 1: "b", 2: "c"}` |
| QuickJS-ng | `[{}].values().drop(1).next()` leaks each dropped object; a debug assertion ends the process when the runtime is freed | |
| QuickJS-ng | The iterator of an array-like object with `length: -1` goes on after its end; `Array.from` of one took all memory | Not at all |
| QuickJS-ng | `"x".anchor()` without an argument throws | `<a name="undefined">` |

Open in the standard, so no fault of either: the digits of `toString(radix)` of a fraction and of `Math.hypot` (though 0 for `Math.hypot(5e-324)` and infinity for `Math.hypot(1e200, 1e200)`
in Jint are poor), sorting with a comparator that contradicts itself, messages, the order of the properties of built-in objects, `caller` on sloppy functions. `new Date("2021-02-29T00:00:00Z")`
is 1 March in QuickJS-ng and invalid in Jint; the standard's text is on Jint's side.

Of round 3 more than half were sorts with such a comparator, messages in texts, and the globals of the bench. Not looked into: six groups of 20 programs ended early in Jint's stack overflow, one in a
`join` over 2,147,483,647 elements, which is no fault. For a new engine two entries matter most: scopes after an exception, and `return()` of a generator.
Nothing was reported to either project.

## A new engine

Implement `IEngine` and `IRealm` (`Core/Engine.cs`): a realm with `print` and `$262`, run a script, run a module, run jobs, and say in which phase an
error came. Add it to `Create` in `Bench/Program.cs`. [Bench/JintEngine.cs](Bench/JintEngine.cs) is 218 lines, half of it for what Jint keeps internal.

## On IL2CPP

`Core` is `netstandard2.0` and C# 9, without processes, reflection or code made at run time. `OnDevice` runs the tests of one zip file (`bench pack`) in one process:
a journal says what is running, so a crash or a hang costs one start of the app, and the next start goes on behind it.

**It has not run on IL2CPP**: the machine had no Unity. `DeviceCheck` runs the same code on NativeAOT and on Mono, all 44,709 runs of `test/language` with
QuickJS-ng. Both gave the results of the worker processes: 44,205 passed, 504 failed, in 37 and 44 seconds.

## Files

| | |
|---|---|
| `setup.sh`, `quickjs/bench.c` | Downloads at pinned commits; QuickJS-ng behind six C functions, with the `$262` of its own `run-test262.c` |
| `Core/` | Reads a test, runs it, judges it; the lists; `SelfCheck`; `OnDevice` |
| `own.sh`, `own.md`, `expected/own.txt` | Our engine |
| `Bench/` | Worker processes, the engines, the census, the random programs, `pack` and `device` |
| `DeviceCheck/` | `OnDevice` on NativeAOT and Mono |
| `left-out/` | What each engine leaves out. `make.py` writes those of QuickJS-ng and Jint from their own configurations |
| `expected/` | Known failures with `left-out/new-engine.txt` |
| `table.py`, `tables.md` | The tables |

Licences: test262 BSD-3, QuickJS-ng MIT, Jint BSD-2. Nothing of them is in this repository.
