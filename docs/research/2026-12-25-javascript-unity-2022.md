# The JavaScript engine as IL2CPP code of Unity 2022.3, and on ARM64

Date: 2026-12-25. Branch `research/javascript-unity-2022`, with the core `research/javascript-on-registers` merged up to c892c182; test262 ran at e04bc1e9c, the suites and the speed at 59abdbd2.
Until now the [JavaScript engine](../../src/DevTools/Research/JsEngine/README.md) had run as IL2CPP code with 6000.0 alone. This is linker, il2cpp, libil2cpp and class libraries of 2022.3.62f3,
stripping High, incremental collector, and 6000.0.85f1 beside it, on Linux without the engine and the editor ([UnityLocal](../../src/DevTools/Research/UnityLocal/README.md)). The C++ compiler is
clang 18 with Unity's flags, not Unity's own. ARM64 is a program for Linux under qemu. Marks: [C] confirmed by a run, [U] unconfirmed.

## Result

[C] 2022.3 does what 6000.0 does and is as fast. The faults that came up were the engine's or its tests', on every version of Unity.

| | 2022.3, x64 | with the search for missing write barriers | 6000.0, x64 | 2022.3, ARM64 |
|---|---|---|---|---|
| test262, 82,908 runs | 81,149 pass, 323 fail, 1,436 not there yet | the same but 4 at the time limit; 7,949 million references, none without a barrier | each run as on 2022.3 | the same but 20 at the time limit, which pass with a longer one |
| `Tests/check.sh`, against Node | all as Node | all, also with the debugger in steps; 160 processes, 331 million references, none missing | all | 74 files as on x64 but for the last digit of `Math.cbrt` |
| `limits.sh`, 325 cases | all | | all | |
| `debugger.py`, 118 checks, and `debugger-fuzz.py`, 110,302 requests | all | all | | |
| `robust.sh` | 23,000 cases, 0 wrong | | | |
| 23 packages of npm | as Node | as Node | as Node | |
| TypeScript's compiler over a folder, 483 lines | as Node | | as Node | |
| Temporal: 107 checks and nine random files, 194,235 lines | as on .NET | the same program | as on .NET | as on .NET |
| The border to C#, 236 tests | | all | | |
| The Unity package: samples, and 47 tests as a finished game, 57 as a development build | | all | | |

## Speed

[C] 400 rounds in turns on one core of a quiet machine (x64), four link orders, 6000.0 a second time as the control. A ratio is the median over the rounds.

| | 2022.3 | 6000.0 | 2022.3 / 6000.0 | 6000.0 twice |
|---|---:|---:|---:|---:|
| Nine games, incremental collector | | | 1.010 | 1.002 |
| Nine games, collector at once | | | 1.008 | |
| 190 KB of script, parsed and compiled, ms | 22.5 | 22.6 | 1.000 | 1.001 |
| the same, the first time in a process, ms | 28.4 | 28.2 | 1.003 | 1.000 |
| `throw 1` and `catch`, ns | 37 | 38 | 1.000 | 1.000 |
| `throw new Error("x")` and `catch`, ns | 291 | 284 | 1.008 | 1.003 |
| A field of `null`, caught, ns | 477 | 474 | 1.006 | 0.998 |

`game_events` is furthest apart, 1.030. The incremental collector costs the nine games 1.17 on both.

## Errors that a script catches

[C] A .NET exception takes 1.86 times as long on 2022.3, whose libil2cpp looks up its own address for each method on the stack. So none may stand between `throw` and `catch`. A count of all C++
exceptions in the suites found that errors of a running script never were one; a wrong pattern in `new RegExp`, a wrong text in `eval` and `new Function`, and `import()` of a wrong module were. They
are a value now. `ErrorsThatScriptsCatchAreNoExceptions` in `Tests/Api` counts them for 31 errors.

| ns, caught | 2022.3 before | 2022.3 now | 6000.0 before | 6000.0 now |
|---|---:|---:|---:|---:|
| `new RegExp("(")` | 21,000 to 33,000 | 974 | 9,000 to 13,000 | 964 |
| `eval("(")` | 25,000 to 37,000 | 9,823 | 18,000 to 27,000 | 9,958 |

"Before" is from a busier machine. Still exceptions: a text that is too long or nested too deep, a pattern that is too large to compile, and what the engine does not have yet.

## What was wrong

| Fault | Where | Repair |
|---|---|---|
| `x & 65536` was 0 | ARM64 only | b4e811a4 of `research/javascript-numbers`, taken over |
| `Math.cbrt(Number.MAX_VALUE)` was `-Infinity` | everywhere | 899a9a2a |
| A stop of the debugger on a statement that begins with `list[i].pos.x` ended the program | everywhere, since c72bc283 | in the merge e04bc1e9 |
| After a saved file, 54 to 73 of 200 random changes started all scripts again, against 21 on .NET | IL2CPP, both versions | 59abdbd2 |
| Tests that did not compile or did not hold as IL2CPP code: the border, two limits that race, the package | | 432b9cc9, 3f084f40, 809f38e6 |

**Casts.** What an integer gets from a double that it cannot hold is not the same on x64 and ARM64. `CAST_CHECK=1` ([CastCheck.cpp](../../src/DevTools/Research/UnityLocal/il2cpp/CastCheck.cpp)) notes each
such cast while a program runs on a PC. [C] In `check.sh` the engine had them in 18 places, and test262 found no other kind. Two were wrong, the 16 bits above. The other 16 are casts to `int` of the form
`(int)d == d`, which is false for both answers. No cast to 64 bits came up; those for dates and large integers stand behind a check of the range. A place that no test reaches is not in the count.

**Reload.** Unity's collector takes everything on the stack that looks like an address for an object. Old functions seemed held by what ended calls had left there. Calls write over it now, before the collection.

## Left

- **`profiler.py` fails as IL2CPP code on both versions.** After a collection the sleep of the sampling thread begins anew, so what runs in the first millisecond after one gets no time in the profile and the
  next function gets it. Without garbage in the script the numbers are right. Not repaired: it is a matter of how the profiler takes its samples.
- `Math.cbrt` differs between x64 and ARM64 by one step in the last digit for 180 of 10,060 numbers [C]; the reason is probably the C library [U], and a phone has another one.
- Not run: a real phone or player, macOS, Windows, 2021.3, ARM64 with the search for missing barriers, and speed on ARM64, which qemu cannot tell.
