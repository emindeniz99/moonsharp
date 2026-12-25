# Atomics

`SharedArrayBuffer` and `Atomics`, as a [module](../README.md):

```cs
var engine = new Engine(new EngineOptions { Libraries = { JsAtomics.Library } });
engine.Run("const a = new Int32Array(new SharedArrayBuffer(16)); Atomics.add(a, 0, 5); Atomics.load(a, 0)"); // 5
```

It adds `JsLibrary.TypedArrays` when the game did not. `BigInt64Array` works if the game has `JsLibrary.BigIntegers`.

## Does a game need it?

**No, not for itself.** They are for threads that share memory, and an engine is one thread. Two cases are left:

- **A library that names `SharedArrayBuffer` or `Atomics` without asking whether they exist** stops with a ReferenceError without the module. None of the 23 libraries of `Tests/packages` does; programs that Emscripten made
  with threads, and code that wants to know the class of any buffer, can.
- **`Atomics.waitAsync` with `Atomics.notify`** wakes who waits for a place in memory. In one thread a promise says the same with less.

## What one thread means

- **Each operation is right for one agent.** Nobody comes between the read and the write of `Atomics.add`, because there is nobody, so it is the plain operation.
- **`Atomics.wait` always throws a TypeError**, which is the standard's answer for an agent that may not block, as the main thread of a browser is one. Its arguments are looked at first. It would stop the game: no other thread
  could wake it.
- **`Atomics.waitAsync` works**, since it blocks nobody. `notify` and the clock of `Engine.Tick` wake it, and its promise runs as any other.
- **Nothing is shared between two engines.** An object of one engine is refused by another, a `SharedArrayBuffer` too. C# can give the same `byte[]` to two engines with `NewBytes`; if they run on two threads, that is
  a race that `Atomics` does not know of.
- What waits, and the memory of a buffer, count for the limits of the engine.

## What it costs

ARM64 code of IL2CPP (Unity 6000.0.85f1, `-Os`), bytes, measured by `../size.sh`:

| | machine code | metadata | download |
|---|---:|---:|---:|
| stripping level Minimal, Unity's default | 13,752 | 5,740 | 10,075 |
| High | 13,752 | 5,516 | 7,265 |

Without the module a game is what it was: 5,228,040 bytes of machine code, 9,823,416 of the file and 1,710,532 of metadata at Minimal, 3,965,632, 7,647,376 and 1,170,996 at High, before and after. The engine knows
nothing of it: a `SharedArrayBuffer` is a buffer of the engine whose object has a kind that only the module knows, and the methods of `ArrayBuffer`, which have to refuse it, ask that only when the module is there.

## test262

610 tests that are not in `staging` are about the two (e4fbf577). `Tests/test262.sh` says what it leaves out, and why; those are neither passed nor failed:

| tests | | |
|---:|---|---|
| 109 | left out | they start a second agent, and an engine is one thread |
| 7 | left out | they are for an agent that may block |
| 3 | left out | their timeout needs a clock that the runner does not move; `atomics-tests check` has one |
| 491 | run, 978 runs with and without strict mode | 946 runs pass |
| 12 | of those, 24 runs | fail: `ArrayBuffer`s that cannot change, a proposal that the engine does not have |
| 4 | of those, 8 runs | need a second realm, which the engine does not have |

`Tests/atomics.js` gives the 368 lines of Node 24 on .NET 10 and as IL2CPP code (Unity 6000.0.85f1, High) for x64 and ARM64 (qemu). Two things are as the standard says and not as in V8 13: when an argument makes the buffer shorter, a place that is gone is a RangeError, and `Atomics.isLockFree(4.5)` is true.

## Tests

```sh
dotnet build Tests -c Release -o /tmp/atomics
dotnet /tmp/atomics/atomics-tests.dll run Tests/atomics.js   # 368 lines, the same as: node -p "$(cat Tests/atomics.js)"
dotnet /tmp/atomics/atomics-tests.dll check                  # what waits, the clock, the limits, two engines
Tests/test262.sh RUNNER                                      # with the runner of the branch research/javascript-conformance: 10 seconds
```
