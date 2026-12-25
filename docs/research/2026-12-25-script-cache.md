# A cache of bytecode on the device

Date: 2026-12-25. Branch: `perf/script-cache`, on `next` 575376e3. IL2CPP code of Unity 6000.0.85f1's tools without the engine, incremental
collector on, no managed stripping; Linux x64, 4 cores of an Intel Xeon at 2.3 GHz. How to use it: [script-updates.md](../script-updates.md#compile-a-script-once-on-each-device).

Marks: [C] measured or read here, [U] an estimate. **Not measured: a phone, its flash, Unity itself, the browser.**

## Answer

- Later starts load in 0.63 (200 KB), 0.48 (640 KB in one file) and 0.59 (640 KB in 32 files) of the time [C].
- It pays from about 20 KB of scripts in all. At 5 KB it saves nothing [C].
- The first start takes 0.7 to 6 ms longer, for the hash and the search [C].

## Numbers

A fresh process each, one core, after `new Script` and one line of Lua. Medians of 30, ms [C]:

| | 5 KB | 20 KB | 200 KB | 640 KB | 32 files of 20 KB |
|---|---:|---:|---:|---:|---:|
| no cache | 2.43 | 4.68 | 27.1 | 83.4 | 78.3 |
| first start | 3.54 | 5.36 | 29.9 | 87.3 | 84.1 |
| later start | 2.44 | 3.29 | 17.1 | 39.8 | 46.1 |
| writing, on another thread later | 1.9 | 2.4 | 6.7 | 17.3 | 22.7 |

Two runs with the same program before gave 14.5 and 14.6 for a later start with 200 KB, against 26.7 and 27.8: 0.53 [C]. So 200 KB save 10 to 13 ms.

Where the time of a later start goes, 200 KB: the bytecode 14.4 ms, of which the check of its code is 6.5; SHA-256 2.0; the text as UTF-8 0.2; the file 0.2 [C].

Again with [GameStart](../../src/DevTools/Research/GameStart/README.md): `inputs.py DIR 5 20 200 640`, build as IL2CPP code, then
`app DIR cache none DIR/game-200.lua`, and twice `app DIR cache FOLDER DIR/game-200.lua` with a new folder.

## Decisions

- **SHA-256, not a faster hash.** A key that somebody can make collide would let the text of a mod put its code in the place of the game's. It costs 2 ms
  of the 17. `SHA256Managed` by name, because `SHA256.Create` can bring other algorithms into a player [U].
- **The check of the code stays,** 6.5 of 17 ms. `LoadVerifiedDump` would need proof that the file is the game's own. A key in the app is the same in every
  copy, so whoever has the app has the key [U]. A key made on each device and kept in its key store would do; nothing here can read those.
- **A checksum beside it,** because the check of the code cannot know that a price was 164 and not 165.
- **The game gives a version.** The number of the bytecode format does not change when the compiler makes better code for the same format.
- **Written from the function that was loaded,** on a thread of the pool: register code does not change while it runs, and breakpoints work on a copy. Stack
  code does change, so it is not cached.
- **Nothing is scheduled for a hit.** Starting a timer took 0.29 ms, more than the hash of 20 KB [C].

## How it was attacked

- Every byte of an entry changed in turn, cut after every 13th byte, zeros, one byte more, and the entry of another text: always compiled and written again [C].
- The whole unit suite with a cache for each text, however short, in Lua 5.5 and 5.2. The second run took 137,774 and 137,668 loads from the cache and
  gave the same results. What failed: tests that need the 4,096 characters, and tests of when the memory of a chunk is freed, which a waiting entry holds for three seconds [C].
- That run found one thing: a function with 70 and more loops in each other compiles, but the check refuses its bytecode as too costly. It was
  written again at each start; now it is not [C].
