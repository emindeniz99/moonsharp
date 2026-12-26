# Our JavaScript engine on programs that others chose

[Octane](https://github.com/chromium/octane) (`570ad1cc`) and [JetStream 3](https://github.com/WebKit/JetStream) (`3ed0cccc`), the well-known benchmarks of browsers, in [our engine](../JsEngine/README.md), QuickJS-ng 0.19.0 and Jint 4.18.2.
None of their code is in this repository.

**On 2026-12-25, our engine at `ed7a4f6c5`, 4 cores of a shared x64 server.** Geometric means over 72 programs, with QuickJS-ng as 1. Lower is better. [results.md](results.md) has each program.

| | Octane, 15 | JetStream, 57 | All | Load | Peak memory |
|---|---:|---:|---:|---:|---:|
| QuickJS-ng 0.19.0, C, `clang -O2` | 1 | 1 | 1 | 1 | 1 |
| **Ours as IL2CPP code**, Unity 6000.0, its default collector | 1.00 | 1.09 | **1.07** | 1.16 | 2.62 |
| **The same without *Use incremental GC***, a setting of the player | 0.90 | 0.91 | **0.90** | 0.99 | 2.53 |
| **Ours on .NET 10** | 0.94 | 0.88 | **0.89** | 3.47 | 7.27 |
| Jint 4.18.2 as IL2CPP code, 70 programs | 10.34 | 9.34 | 9.53 | 9.43 | 4.94 |
| Jint 4.18.2 on .NET 10, 70 programs | 4.81 | 4.22 | 4.34 | 9.29 | 14.43 |

**On 2026-12-26 the memory work and late compiling stand together** (branch `research/javascript-join-b`). As IL2CPP code with the default collector, the means of four link orders of each, two processes for each, on a restless machine:

| | Time | Load | Peak memory |
|---|---:|---:|---:|
| QuickJS-ng 0.19.0 | 1 | 1 | 1 |
| The core before the join | 1.11 | 1.23 | 2.87 |
| **Joined** | **1.06** | **1.16** | **2.68** |

`first-inspector-code-load`, the worst below, takes 0.75 of QuickJS-ng's time now, and `octane-raytrace` 0.76. The worst are `chai-wtb` (2.5), `lazy-collections` (2.0) and `octane-zlib` (1.9). A single program can be off by a quarter here:
ten that looked slower than before the join need 0.97 to 1.02 of the instructions. The rest of this page is of the day before, without late compiling.

- **As IL2CPP code** ours is faster than QuickJS-ng in 29 programs and needs more than 1.2 of its time in 23; without the incremental mode it is faster in 42 and needs more than 1.2 in 13. The best is `octane-regexp` (0.48), the worst
  `first-inspector-code-load` (2.54), which does nothing but compile.
- **Without the incremental mode** the programs take 16% less time on average, with longer pauses. In it each write of a reference tells the collector, and what died waits longer for its end.
- **Against Jint** on the same runtime: it takes 8.2 times as long as ours as IL2CPP code and 4.6 times on .NET, where it allocates 5.9 times as much.
- **Memory is where we lose everywhere:** the peak is larger than that of QuickJS-ng in all 72 programs. See [Memory](#memory).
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
| first-inspector-code-load | 2.54 | 2.38 | collector 45%, reading and compiling 33%, other 12%, texts, copying 8% |
| multi-inspector-code-load | 2.48 | 2.37 | collector 45%, reading and compiling 33%, other 12%, texts, copying 8% |
| chai-wtb | 2.11 | 1.84 | collector 26%, other 26%, the loop 19%, properties 12%, texts, copying 9% |
| lazy-collections | 1.76 | 2.15 | the loop 39%, other 25%, calls 14%, generators, promises 13%, collector 7% |
| prismjs-startup-es6 | 1.72 | 1.59 | collector 31%, other 23%, the loop 17%, regular expressions 11%, texts, copying 8% |
| bigint-noble-ed25519 | 1.70 | 1.64 | big integers 40%, the loop 22%, collector 21%, other 10% |
| doxbee-async | 1.57 | 1.10 | collector 54%, other 19%, the loop 12%, generators, promises 6% |
| proxy-vue | 1.51 | 1.83 | the loop 29%, collector 25%, other 23%, reading and compiling 8%, properties 6% |
| babel-wtb | 1.44 | 1.04 | collector 29%, the loop 24%, other 16%, reading and compiling 12%, texts, copying 8% |
| base64-sp | 1.42 | 1.33 | the loop 45%, other 15%, collector 15%, texts, copying 14%, properties 7% |
| proxy-mobx | 1.40 | 1.98 | collector 31%, the loop 25%, other 24%, properties 7%, reading and compiling 5% |
| octane-code-load | 1.38 | 2.29 | collector 43%, other 22%, reading and compiling 18%, texts, copying 13% |
| jsdom-d3-startup | 1.38 | 1.18 | the loop 31%, collector 26%, other 17%, properties 14%, reading and compiling 5% |
| mobx-startup | 1.34 | 1.51 | the loop 44%, collector 20%, other 15%, properties 10%, calls 8% |
| octane-raytrace | 1.33 | 1.54 | the loop 32%, collector 29%, other 22%, calls 6%, texts, copying 6% |
| stanford-crypto-aes | 1.30 | 1.87 | the loop 76%, collector 8%, properties 6%, other 5% |
| sync-fs | 1.29 | 1.21 | the loop 37%, other 28%, collector 16%, calls 8%, properties 6% |
| date-format-xparb-sp | 1.27 | 1.23 | other 34%, the loop 33%, texts, copying 11%, collector 10%, properties 8% |
| babylon-wtb | 1.25 | 1.44 | the loop 46%, other 21%, collector 18%, texts, copying 7% |

Not counted, since valgrind takes too long with them: `octane-zlib`, `typescript-lib`, `babylonjs-startup-es6`, `babylonjs-scene-es6`.

- **The collector** is the largest item in eight of these 19: 25 to 55% where scripts make much that lives shortly, and 45% when code is loaded. Marking alone is 10 to 25% there, clearing new memory 7 to 11%, the write barriers of the incremental
  collector 2 to 6%. On .NET the same programs do well: `doxbee-async` takes 0.87 there and 1.57 as IL2CPP code. So whatever allocates less helps twice.
- **To load code** is to make a syntax tree of all of it, while QuickJS-ng makes its code as it reads. Most functions of a bundle never run: to compile a function at its first call would save that part, though not the tree. Since then the engine does so, and makes no tree of the functions inside either.
- **The loop** is 76% of `stanford-crypto-aes`: whole numbers and arrays, with 1.9 times the instructions of QuickJS-ng.
- **Generators** (`lazy-collections`) copy their registers out and in at each step: 13%.
- **Big integers** (`bigint-noble-ed25519`): the division costs about what it does in QuickJS-ng, whose digits have 32 bits too. The multiplication takes 2.2 times as many instructions, and the results cost
  the collector 21%.
- **`f.apply(this, arguments)`** made an object for the arguments and began a new loop: `octane-raytrace` does it for each `new`. It does neither any more.

## Memory

`sizes.js` (`ours/app program LIST`, with that file's path in `LIST`) makes 40,000 of each and asks how much more is in use after a collection. Bytes as IL2CPP code on Unity 6000.0:

| | Before | Now | On .NET 10 | QuickJS-ng |
|---|---:|---:|---:|---:|
| `{}` | 128 | 114 | 104 | 122 |
| `{ a, b, c, d }` | 128 | 114 | 104 | 154 |
| `{ a .. h }` | 241 | 227 | 192 | 243 |
| new of a class with 6 fields | 208 | 194 | 160 | 186 |
| `[]` | 128 | 80 | 64 | 105 |
| `[1, 2]` | 160 | 160 | 120 | 146 |
| `[]` with 10 pushes | 395 | 395 | 344 | 332 |
| an item of an array of 1,000 numbers | 20 | 20 | 16 | 17 |
| a function that sees no variable | 114 | 114 | 96 | 121 |
| a function that sees a variable of its own | 209 | 210 | 160 | 194 |
| a text of 10 characters | 57 | 56 | 48 | 49 |
| a text of 100 characters | 241 | 241 | 224 | 146 |
| a piece of 1,000 characters of a long text | 2048 | 2048 | 2024 | 1056 |
| `new Map()` | 413 | 211 | 184 | 194 |
| an entry of a Map of 1,000 | 66 | 66 | 45 | 90 |
| an entry of an object as a map, 1,000 | 55 | 55 | 43 | 17 |
| a Promise that waits, with a then | 801 | 654 | 488 | 979 |
| a generator that was begun | 1302 | 1314 | 992 | 738 |
| a call of an async function that waits | 670 | 597 | 488 | 1311 |
| an Error | 338 | 308 | 272 | 542 |

- **IL2CPP's collector adds a byte to each object and rounds to 16.** So an object of 112 bytes takes 128 and one of 104 takes 112, and an array of values always loses 16. .NET shows none of that: measure sizes as IL2CPP code.
- **What an async function or an old stack held.** Unity's collector takes each word in the frame of a running C++ function for a reference. One old word kept all of the first round of `jsdom-d3-startup`, 124 MB, as long as the main script ran.
  And a function that awaits saved the registers of calls that were over: 200 MB in `typescript-lib`. Both are repaired, and what the collector marks is now what the engine reaches, to the megabyte.
- **A call makes no object:** 40 bytes for its frame and 16 for each register, in two arrays that stay for the next call.
- **Garbage per round** is 0.91 of what it was, over the programs that make any. `string-unpack` 73 to 6 MB (`toString(36)` made 4 KB for each number), `doxbee-promise` 132 to 77, `bigint-noble-ed25519` 194 to 127.
- **The peak is still 2.6 times that of QuickJS-ng**, which counts references and frees at once. `esprima-next` holds 25 MB between two of its files, and its peak is 203 MB. Three parts:
  - 17 MB are the runtime with an empty script. QuickJS-ng has 2.
  - The heap grows by a third each time, before the collector has gone through it.
  - In the incremental mode, Unity's default, most collections are partial: what was marked once stays until a full one, each 20th.
- **A game can choose.** With *Use incremental GC* off the same programs take 0.84 of the time and 0.97 of the peak, with [longer pauses](#pauses). And `GC.Collect()` after a level is loaded makes room for what follows: a table of
  12 MB in a script (`flightplanner`) peaks at 294 MB and leaves 67.

## Pauses

A made-up game as IL2CPP code: things with a class, vectors, items, a `Map` and a function, 200 of which move in each of 3,000 frames, while 1,000 small objects a frame are made and die. The longest time that a frame took more than the usual
one: the median of seven processes, with the least and the most. *Incremental* is Unity's default, *whole* is without *Use incremental GC*.

| Living objects | Longest stop, incremental | Longest stop, whole | `GC.Collect()` | The machine alone |
|---:|---:|---:|---:|---:|
| 6 MB | 3.0 (2.7, 3.7) ms | 2.4 (1.8, 5.9) ms | 1.9 ms | 0.3 (0.2, 0.7) ms |
| 21 MB | 6.2 (6.1, 6.2) ms | 11.9 (11.4, 14.7) ms | 10.3 ms | 0.2 (0.2, 0.3) ms |
| 61 MB | 6.4 (6.3, 6.7) ms | 57.8 (40.7, 59.8) ms | 39.9 ms | 0.2 (0.1, 0.5) ms |

- **With the setting a stop stays at about 6 ms**, whatever lives: 3 ms are what the player gives the collector in a frame, and the last step may take 3 more. More writes, up to 10,000 things a frame at 61 MB, or five times the garbage
  change little: 6.2 to 6.7 ms, once 9.4.
- **Without it a stop grows with what lives:** 58 ms at 61 MB are three to four lost frames at 60 a second, and a phone will be slower than this server. It came 7 times in 3,000 frames, at 21 MB 14 times.
- **Under about 6 MB** it is the other way round: a whole collection takes 2 ms, less than the steps.
- **Little garbage helps both:** with 100 dead objects a frame in place of 1,000 there was 1 whole collection in 3,000 frames and not 14, and the longest step of the incremental mode was 1.1 ms.

What objects that stay add to each whole collection. Every collection pays this again, for as long as they live:

| 10,000 of | Bytes each | In the order of the memory | Mixed, as after a while of play |
|---|---:|---:|---:|
| `{}` | 129 | 0.18 ms | 0.48 ms |
| `{ x, y }` | 129 | 0.17 ms | 0.49 ms |
| `{ a, b, c, d }` with 4 texts | 129 | 0.22 ms | 0.66 ms |
| `{ a .. h }` | 243 | 0.36 ms | 1.18 ms |
| `[1, 2, 3, 4]` | 210 | 0.40 ms | 1.22 ms |
| an array of 100 numbers | 2,144 | 4.92 ms | 8.91 ms |
| a Float64Array of 100 | 1,607 | 0.86 ms | 2.09 ms |
| a text of 20 characters | 96 | 0.09 ms | 0.12 ms |
| a function that sees one variable | 193 | 0.30 ms | 1.00 ms |
| a Map with 2 entries | 646 | 1.01 ms | 3.72 ms |
| a thing of the game: 8 objects and a text | 1,869 | 6.69 ms | 16.38 ms |

- **So 10,000 small objects cost about half a millisecond, 10,000 things of a game with 9 parts 16.** In the order in which they were made it is a third; a game mixes them with time.
- **Numbers belong into typed arrays:** the collector looks at each place of an ordinary array, since an object could be there. 100 numbers cost four times as much there as in a `Float64Array`.
- **Texts are nearly free**, since nothing can be in them.

Not measured: a phone, which will take longer, and Unity's own player: the program calls the collector once a frame as the player does. [pauses.md](pauses.md) has all rows.

```sh
Tests/il2cpp.sh UNITY_DATA whole; INCREMENTAL=3 Tests/il2cpp.sh UNITY_DATA steps         # in ../JsEngine
./pauses.py ../JsEngine/steps/build/app ../JsEngine/whole/build/app                       # seven minutes
```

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
