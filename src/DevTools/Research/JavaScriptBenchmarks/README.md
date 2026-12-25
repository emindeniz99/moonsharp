# Our JavaScript engine on programs that others chose

[Octane](https://github.com/chromium/octane) (`570ad1cc`) and [JetStream 3](https://github.com/WebKit/JetStream) (`3ed0cccc`), the well-known benchmarks of browsers, in [our engine](../JsEngine/README.md), QuickJS-ng 0.19.0 and Jint 4.18.2.
None of their code is in this repository.

**On 2026-12-25, our engine at `a35726071`, 4 cores of a shared x64 server.** Geometric means over 72 programs, with QuickJS-ng as 1. Lower is better. [results.md](results.md) has each program.

| | Octane, 15 | JetStream, 57 | All | Load | Peak memory |
|---|---:|---:|---:|---:|---:|
| QuickJS-ng 0.19.0, C, `clang -O2` | 1 | 1 | 1 | 1 | 1 |
| **Ours as IL2CPP code**, Unity 6000.0, its default collector | 1.05 | 1.21 | **1.17** | 1.28 | 2.75 |
| **Ours on .NET 10** | 0.92 | 0.96 | **0.95** | 3.52 | 7.80 |
| Jint 4.18.2 as IL2CPP code, 70 programs | 10.34 | 9.34 | 9.53 | 9.43 | 4.94 |
| Jint 4.18.2 on .NET 10, 70 programs | 4.81 | 4.22 | 4.34 | 9.29 | 14.43 |

- **As IL2CPP code** ours is faster than QuickJS-ng in 25 programs and needs more than 1.2 of its time in 31. The best is `octane-regexp` (0.51), the worst `first-inspector-code-load` (3.50), which does nothing but compile.
- **Against Jint** on the same runtime: it takes 8.2 times as long as ours as IL2CPP code and 4.6 times on .NET, where it allocates 5.9 times as much.
- **Memory is where we lose everywhere:** the peak is larger than that of QuickJS-ng in all 72 programs. A part is the runtime itself, 20 MB for a program that keeps nothing.
- **All 72 programs run in ours and in QuickJS-ng.** In Jint `octane-zlib` takes more than 150 seconds, as IL2CPP code `typescript-lib` too in one of two tries, and `js-tokens` says that its result is wrong.
- These are programs for browsers and servers. A game's scripts are in [VmLoops](../VmLoops/README.md).

## Repaired on the way

| What | Before | After |
|---|---:|---:|
| Functions of more than 32,767 instructions: `babel`, `babylonjs` twice, `typescript-lib`, `mandreel` | refused | run |
| The line of an error in a text of megabytes was counted from its beginning, for each frame: `chai` / QuickJS-ng | 22.4 | 2.3 |
| Mono and IL2CPP hash a text up to its first character 0, with which the compiler's keys for whole numbers began: load of `mandreel` | 8.3 s | 0.5 s |
| The same for a script's own keys: 20,000 texts that begin with a 0 in a `Map` | 2,400 ms | 5 ms |
| `new RegExp(text)` with the same text compiled it again: 200,000 times | 6,299 ms | 92 ms |

## Why we lose where we lose

Instructions of the processor, by `causes.py`, for the programs above 1.2:

| Program | Time / QuickJS-ng | Instructions / QuickJS-ng | Where ours go |
|---|---:|---:|---|
| first-inspector-code-load | 3.50 | 2.17 | collector 44%, reading and compiling 35%, other 12%, texts, copying 8% |
| multi-inspector-code-load | 2.82 | 2.17 | collector 44%, reading and compiling 35%, other 12%, texts, copying 8% |
| bigint-noble-ed25519 | 2.64 | 1.95 | big integers 34%, collector 29%, the loop 19%, other 11% |
| chai-wtb | 2.33 | 1.83 | collector 26%, other 25%, the loop 21%, properties 12%, texts, copying 8% |
| prismjs-startup-es6 | 2.24 | 1.48 | collector 31%, other 19%, the loop 19%, regular expressions 12%, texts, copying 8% |
| octane-code-load | 1.96 | 1.76 | collector 45%, reading and compiling 22%, other 18%, texts, copying 11% |
| lazy-collections | 1.94 | 2.07 | the loop 43%, calls 14%, generators, promises 13%, texts, copying 11%, other 10% |
| doxbee-async | 1.80 | 1.10 | collector 55%, other 14%, the loop 13%, generators, promises 6%, texts, copying 5% |
| base64-sp | 1.79 | 1.33 | the loop 47%, collector 16%, texts, copying 14%, other 12%, properties 7% |
| jsdom-d3-startup | 1.73 | 1.19 | the loop 32%, collector 28%, other 15%, properties 13%, reading and compiling 5% |
| prettier-wtb | 1.68 | 1.13 | the loop 49%, collector 17%, other 16%, properties 7%, calls 5% |
| proxy-vue | 1.61 | 1.74 | the loop 35%, other 23%, collector 21%, properties 7%, reading and compiling 5% |
| proxy-mobx | 1.58 | 1.80 | the loop 31%, collector 28%, other 22%, properties 8%, calls 5% |
| babylon-wtb | 1.47 | 1.39 | the loop 58%, collector 17%, other 12%, texts, copying 7% |
| crypto-sha1-sp | 1.42 | 1.24 | the loop 86%, other 6%, collector 4% |
| esprima-next-wtb | 1.41 | 1.16 | the loop 66%, collector 17%, other 11% |
| mobx-startup | 1.39 | 1.48 | the loop 45%, collector 19%, other 14%, properties 10%, calls 8% |
| sync-fs | 1.36 | 1.20 | the loop 40%, other 22%, collector 16%, calls 8%, properties 6% |
| string-unpack-code-sp | 1.33 | 1.26 | collector 45%, texts, copying 22%, other 12%, regular expressions 8%, the loop 6% |
| babel-wtb | 1.31 | 1.05 | collector 30%, the loop 24%, other 15%, reading and compiling 12%, texts, copying 8% |
| octane-pdfjs | 1.30 | 1.03 | the loop 45%, other 17%, collector 16%, texts, copying 10%, properties 6% |
| stanford-crypto-aes | 1.28 | 1.89 | the loop 78%, collector 8%, properties 5%, other 5% |
| octane-raytrace | 1.27 | 1.46 | the loop 37%, collector 31%, other 16%, calls 6%, texts, copying 6% |
| stanford-crypto-sha256 | 1.26 | 1.60 | the loop 90%, collector 4% |
| stanford-crypto-pbkdf2 | 1.24 | 1.60 | the loop 89%, collector 4% |
| doxbee-promise | 1.23 | 1.08 | collector 60%, other 16%, the loop 9%, properties 5%, calls 4% |
| validatorjs | 1.21 | 0.92 | collector 32%, other 20%, the loop 16%, texts, copying 9%, regular expressions 7% |

Not counted, since valgrind takes too long with them: `octane-mandreel`, `octane-zlib`, `typescript-lib`, `babylonjs-scene-es6`.

- **The collector** is the largest item in ten of these 27: 30 to 60% where scripts make much that lives shortly, and 45% when code is loaded. Marking alone is 10 to 25% there, clearing new memory 7 to 11%, the write barriers of the incremental
  collector 2 to 6%. On .NET the same programs do well: `doxbee-async` takes 0.75 there and 1.80 as IL2CPP code. So whatever allocates less helps twice.
- **To load code** is to make a syntax tree of all of it, while QuickJS-ng makes its code as it reads. Most functions of a bundle never run: to compile a function at its first call would save that part, though not the tree.
- **The loop** is 78 to 90% of `stanford-crypto` and `crypto-sha1`: whole numbers and arrays, with 1.2 to 1.9 times the instructions of QuickJS-ng.
- **Generators** (`lazy-collections`) copy their registers out and in at each step: 13%, and up to 11% for the copying.
- **Big integers** (`bigint-noble-ed25519`): the division costs about what it does in QuickJS-ng, whose digits have 32 bits too. The multiplication takes 2.2 times as many instructions, and the arrays of the results cost more than both
  in the collector.
- **`f.apply(this, arguments)`** makes an object for the arguments and begins a new loop: `octane-raytrace` does it for each `new`.

## Reads of a property that miss the cache of their place

Counted in [TypeScript's compiler checking a game](../JsEngine/TypeCheck/README.md), where 5.5 million did:

| | Reads |
|---|---:|
| of an object, found in the engine's second cache, which all places share | 3,682,000 |
| of an object, in neither | 169,000 |
| of a text, nearly all `charCodeAt` and `codePointAt` | 1,676,000 |
| of a function, an array, a number | 73,000 |

- **The shapes:** half of the misses of objects are at 110 places that see more than 64 shapes, a third at 518 places with 17 to 64, as is usual for `node.kind` on the nodes of a tree. Caches of two or four shapes for a place would catch 3%.
- **The second cache**, which came with the core after that count, is the right answer: it catches 96% here, 97% in `octane-typescript`, 94% in `babylon-wtb` and 63% in `jsdom-d3-startup`. That one makes 69,000 pairs of shape and name, for
  512 entries, and has many getters.
- **Texts** are what remains. They do find their method in the cache of the place, but behind a call out of the loop: `charCodeAt` 1.0 million times here, 2.7 million in `octane-typescript`, 2.2 in `babylon-wtb`. Next is `f.call`, 0.4 to
  0.5 million in two of them.

## How

```sh
./setup.sh                                              # both suites and QuickJS-ng by commit into ~/.cache/javascript-benchmarks (or JS_BENCHMARKS)
clang -O2 -DNDEBUG -D_GNU_SOURCE -w -I QJS quickjs.c QJS/{quickjs,libregexp,libunicode,dtoa}.c -lm -lpthread -o quickjs     # QJS: quickjs-ng in that folder
INCREMENTAL=3 ../JsEngine/Tests/il2cpp.sh UNITY_DATA ours                                                                   # Unity's default collector
INCREMENTAL=3 MAIN=$PWD/Jint.cs DLLS=FOLDER ../JsEngine/Tests/il2cpp.sh UNITY_DATA jint                                     # FOLDER: Jint, Acornima and Unsafe from NuGet
./compare.py "ours=$PWD/ours/app program" "quickjs=$PWD/quickjs"                                                            # two minutes; --rounds 4 for numbers that hold
./causes.py ours/build/app $PWD/quickjs octane-raytrace                                                                     # where the instructions go, by valgrind
```

- **The programs** are Octane's 15 and those of the list that JetStream itself runs. Its lists come out of its own driver, and each program does what it does there, but that [programs.txt](programs.txt) says how many rounds: as many as give
  QuickJS-ng about 0.4 seconds. All check their results, as they do there.
- **Left out** (`left-out.txt` in the folder has each by name): what needs WebAssembly, workers or `Intl`, what JetStream leaves out itself, the copies of Octane in it, and three programs that need `RegExp.lastMatch`, which neither our
  engine nor QuickJS-ng has: `Basic`, `WSL` and `OfflineAssembler`.
- **Time** is that of all rounds but the first. Each program runs in a process of its own, in a random order, three at a time on fixed cores of a shared machine. That machine can take twice as long for seconds, so the shortest time of
  *each round* over the processes counts. Two runs with four rounds differ by about 2%; with one round a program can be off by a factor of two.
- **Load** is until the end of the first round, with reading and compiling. **Garbage** is what a round allocates, which .NET counts and IL2CPP does not; QuickJS-ng counts references. **Peak** is the largest size of the process.
- **On .NET 10** both run with `TieredCompilation=0`, so that no round waits for a better compiled one.
