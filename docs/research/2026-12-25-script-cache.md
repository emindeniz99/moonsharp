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

## Games with many files

`main` requires each file; the texts are in memory, as a `TextAsset` or a download has them. After the merge with `next` c35ab30c, medians of 15, ms [C]. The
`cache` step of GameStart with many files does the same without `require`.

| Files | 5 of 40 KB | 20 of 10 KB | 100 of 5 KB | 100 of 3 KB | 200 of 2 KB |
|---|---:|---:|---:|---:|---:|
| no cache | 25.1 | 27.4 | 68.9 | 44.6 | 51.6 |
| first start | 28.1 | 31.2 | 76.9 | 43.7 | 51.6 |
| later start | 15.4 | 18.2 | 46.5 | 43.9 | 52.2 |
| later, entries not in the memory of the system, ext4 | 17.5 | 21.6 | 57.2 | | |
| the same on a compressed disk image | 18.8 | 26.4 | **74.7** | | |
| after an update of one file | 19.1 | 19.4 | 48.2 | | |
| after an update of a quarter of them | 18.7 | 22.3 | 55.4 | | |
| after an update of all | 28.0 | 31.1 | 76.7 | | |

- **There is a case where a later start is slower:** 100 files of 5 KB on the slow disk, 74.7 against 68.9. A file of 5 KB saves 0.22 ms, and a file that has to come
  from the disk takes 0.11 ms more on ext4 and 0.28 on the image. What a phone's flash takes is not measured.
- **The two columns on the right are below the limit of 4,096 characters** and get nothing. With a limit of 512 they take 32.7 and 41.4 at a later start,
  51.7 and 61.1 at the first. On a disk that is not in memory that gain would be gone, so the limit stays.
- **Written:** 200 to 554 KB at the first start, about the size of the scripts. A later start without a change opens no file for writing (`strace`). So a week with three starts
  a day and one update of 200 KB of scripts writes about 200 KB, and one update a day 1.5 MB. Old entries stay until there are 16 MB.
- **What would repair both:** all entries in one file that is read once. Then small scripts could be in it too. Not built [U].

## Decisions

- **SHA-256, not a faster hash.** A key that somebody can make collide would let the text of a mod put its code in the place of the game's. It costs 2 ms
  of the 17. `SHA256Managed` by name, because `SHA256.Create` can bring other algorithms into a player [U].
- **The check of the code stays,** 6.5 of 17 ms. `LoadVerifiedDump` would need proof that the file is the game's own. A key in the app is the same in every
  copy, so whoever has the app has the key [U]. A key made on each device and kept in its key store would do; nothing here can read those.
- **A checksum beside it,** because the check of the code cannot know that a price was 164 and not 165.
- **The game gives a version.** The number of the bytecode format does not change when the compiler makes better code for the same format.
- **Written from the function that was loaded,** on a thread of the pool: register code does not change while it runs, and breakpoints work on a copy.
- **Nothing is scheduled for a hit.** Starting a timer took 0.29 ms, more than the hash of 20 KB [C].

## How it was attacked

- Every byte of an entry changed in turn, cut after every 13th byte, zeros, one byte more, and the entry of another text: always compiled and written again [C].
- The whole unit suite with a cache for each text, however short, in Lua 5.5 and 5.2. The second run took 137,774 and 137,668 loads from the cache and
  gave the same results. What failed: tests that need the 4,096 characters, and tests of when the memory of a chunk is freed, which a waiting entry holds for three seconds [C].
- That run found one thing: a function with 70 and more loops in each other compiles, but the check refuses its bytecode as too costly. It was
  written again at each start; now it is not [C].
