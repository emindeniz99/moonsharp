# Do the tests notice faults?

`python3 check.py` plants the faults of [faults.txt](faults.txt) one at a time in a copy of the sources (four copies at the same time), builds the engine and
runs the test that the fault names (`test`). If that one does not notice, the others follow until one does: what `check.sh` runs, `chains.sh` and `limits.sh`; or, for
code that no script reaches, the suites `api` (`Tests/Api`), `border` (`Interop/Tests`), `bytecode` (`bytecode.sh`), `debugger` (`debugger.py`) and `unity` (the package on stubs of Unity).
It names the test that noticed, and every fault that none does. It ends with 1 for one of these, and for a fault whose lines are no longer in the sources: write it anew then.

- `python3 check.py limit parser`: those with one of these words in the name. `--all`: every test that notices, not only the first.
- A fault is a list of whole lines and what stands there instead, not a patch with line numbers: the sources change every day. The lines must be there once.
- For a new fast path, a new limit or a new cache, add a fault that breaks it. If nobody notices, a test is missing, or the code is not needed.
- test262 is not asked (`own.sh` of the branch `research/javascript-conformance`), so a fault that is not noticed here can still be noticed there.

The first run, 2026-12-25: 66 of 84 were noticed. Eight of the others were in what a
script may not write (`syntax.js` now has 690 texts, and `failing/rest.js` a message), seven are noticed by `noticed.js` and `limits.sh` now. Two were in code that
nothing needed, which is gone, and one changed nothing that a script can see: other faults stand in their place. On the way the new tests found faults of the
engine itself: `delete a?.b` and `async(a, ...b)` did not compile, `delete this?.#a` was let through and ended the host, strict functions could have the name
`static`, `let` or `yield`, and an async generator did not ask for `then` of `Object.prototype`.

The second set, the same day: 58 faults in big integers, `eval` and `with`, `accessor` and the refusal of decorators, the border to C#, the public types, the debugger and new
scripts after a release. 44 were noticed, among them all in big integers and in the scripts of a release. Two tests were there and could not see what they were for: the text of the interval
test was cut before the place that counts, and the loop of the time limit in the debugger ended before anybody looks at the clock. On the way:
`eval(["1 + 1"])` ran the text in the array, and an own function `eval(...all)` got `false` as its second argument.

18 faults in the walk that says who holds an object (`heap-`), the same day: 16 were noticed. An error in an instruction that makes an object, inside a `try`, and a way through a prototype that is shorter than
the one that is meant were in no test, and are now. Two more came later, one of them a fault that really was there for an hour: `table[i] = f()` in C# takes the table
before it calls `f`, which made a larger one, so some objects had 0 bytes. The page about the heap showed it, no test did.
