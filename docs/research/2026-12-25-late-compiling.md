# The memory of a load, the reader of the text, and compiling late

Date: 2026-12-25, on `perf/load-time`, from `e1f8cace` (`batch/2026-12-25-s`). It goes on from [what a load costs](2026-12-25-after-one-engine.md#what-a-load-costs-now).
[C] is read in the code or measured here, [S] was told by another session, [U] is an estimate. IL2CPP means Unity 6000.0's own tools on Linux x64, High stripping, incremental
collector, no engine. The texts: 204 KB of game code that `GameStart/inputs.py` writes, its first 20 KB, and 120 KB written by hand (the samples and research programs of this
repository, each file in a function).

## Summary

- **The collector takes less of a load in a game than in a benchmark** [C]: 20% of the instructions with an empty heap, 13% with 16 MB of live objects beside it, 5% with 64. What is left of
  the memory is its making, about a fifth of the instructions.
- **Arrays that grow are a tenth of the bytes,** and only one kind of them matters. The length of the text could size nothing that counts [C].
- **The reader was beatable:** done. A load takes 0.87 to 0.90 of the instructions and 0.93 of the time (95% range 0.90 to 0.96), for 1 KB more in the DLL [C].
- **Compiling a function at its first call would not pay here** [C for the shares, U for the sum]. A load that still finds each syntax error saves half of its cost for a function that nobody
  calls, and pays half again for one that somebody does. In 30 libraries, each used by ten lines, 52% of the code is in functions that are called: the sum is 1.02.
- **The same idea fits bytecode better** [U]: there is no syntax to check, and half of the code left alone is half of the work saved. It could take the load of bytecode from 0.51 to about 0.30 of
  that from source. First a phone should say whether 0.51 is still felt.

## Where the memory comes from

All allocations of a later load of the 204 KB, by Mono's profiler [C]. 4.3 MB, 21 times the text; 2.0 MB of them stay with the loaded script.

| What | Bytes | Share | Objects | After the load |
|---|---:|---:|---:|---|
| The syntax tree | 2,065,000 | 48% | 42,300 | garbage |
| Code: instructions, constants, line numbers, keys | 1,013,000 | 24% | 5,900 | stays |
| The text as bytes, strings of numerals | 507,000 | 12% | 7,100 | 209,000 stay |
| Names in scopes: symbols, blocks, what a function takes from outside | 404,000 | 9% | 8,200 | about a third stays [U] |
| Positions of statements | 285,000 | 7% | 5,800 | stays |
| Other | 27,000 | 1% | 460 | |

**How often do arrays grow?** Hardly. The arrays of the compiler serve one function after the other and keep their length, and each result is copied out at its exact length.
What grows [C]:

- the fields of table constructors, 4, 8, 16 and so on: 1,480 arrays with 311,000 bytes, 7% of a load, in a text with many tables. Collected in a list that all constructors share they
  would be half as many bytes: 0.4% of the instructions [U]
- what a function takes from outside: 43,000 bytes, 1%
- the table of names, once in a while for the whole script

**What could be sized by the length of the text?** Nothing with a gain. The one array that is as long as the text is the text as bytes, and it has its exact length. The rest goes by
the number of functions, tables and names, which the length does not tell.

### The collector, in a benchmark and in a game

The collector starts when enough was allocated since the last time, and what is enough grows with the heap. A load of the 204 KB allocates about 4 MB. Counted over 200 loads, and over 40 with callgrind [C]:

| Live objects beside the load | A collection after | Collections for each load | Instructions of a load | Of them the collector |
|---|---:|---:|---:|---:|
| none | about 1 MB | 5 | 106.4 M | 20% |
| 16 MB | 9 to 15 MB | 0.32 | 97.1 M | 13% |
| 64 MB | 33 to 41 MB | 0.11 | 89.4 M | 5% |
| any, `GC_DONT_GC=1` | | 0 | 84.8 M | |

The first load of a program with an empty heap has 20 collections, and each frees next to nothing: the tree lives until the end. So [game-start.md](../game-start.md) has the bad case. In a game one load in three to
nine meets a collection, and most of what that one marks belongs to the game. With Unity's incremental collector its work is spread over frames; a phone may differ [U].

Two things were left alone. Dropping the tree of each function when it is compiled would take 2 MB off the peak, but makes as much garbage, so as many collections. Switching the collector off for the load is the game's
choice: it takes 5 to 13% of the instructions out of the load, not out of the game, since the 4 MB count towards the next collection.

## The reader

Instructions without collections, `GC_DONT_GC=1`, by callgrind [C]:

| | Before | Words by numbers | Numerals, white space | The text as bytes | |
|---|---:|---:|---:|---:|---:|
| 204 KB | 97.9 M | 93.4 | 92.1 | **84.7** | 0.865 |
| 20 KB of it | 9.7 M | 9.3 | 9.1 | **8.4** | 0.867 |
| 120 KB by hand | 59.8 M | 57.4 | 57.4 | **53.6** | 0.896 |
| `json.parse`, 150 KB | 36.7 M | | | **32.3** | 0.879 |

- **Words by numbers.** A word was read, hashed two characters at a time, and compared as a string with the known word of that hash: 216 instructions for each comparison. Up to 16 ASCII
  characters are two 64-bit numbers now, collected while the word is read; equal numbers are equal words. 0.4% of the words in the text by hand are longer. The hash is a product with two secret
  factors, and the place in the table comes from its upper bits, which depend on each character.
- **The text as bytes.** il2cpp calls a function for each character of a string, about 15 instructions, 400,000 times in this load. An element of an array is read in place. A copy of the text
  as `char[]` had been [tried and not kept](2026-12-25-load-time.md#tried-and-not-kept), because it takes twice the text. But each load turns its text into bytes at the end, since that is how a script keeps it. It
  does so first now. A character that is not ASCII is a byte of 128 or more, and the lexer asks the string for it.

The time of the first load, right after a full collection: 60 rounds in random order, the lower quarter of the times, and 95% ranges from resampling. *Again* is a copy of the program of before, and shows
the noise [C]:

| | Before | Again | After | After / before |
|---|---:|---:|---:|---:|
| 204 KB, nothing else in the heap | 19.1 ms | 19.2 | 17.1 | 0.90 (0.85 to 0.95) |
| 204 KB, 64 MB beside it | 13.3 ms | 13.4 | 11.8 | 0.89 (0.81 to 0.95) |
| 20 KB | 3.1 ms | 3.1 | 2.9 | 0.92 (0.85 to 0.99) |
| 20 KB, 64 MB beside it | 2.3 ms | 2.3 | 2.1 | 0.94 (0.86 to 1.01) |
| 120 KB by hand | 14.6 ms | 14.4 | 14.0 | 0.96 (0.88 to 1.03) |
| 120 KB by hand, 64 MB beside it | 10.0 ms | 9.9 | 9.5 | 0.95 (0.87 to 1.05) |
| **All six** | | **1.00** (0.98 to 1.03) | | **0.93** (0.90 to 0.96) |

For the text by hand alone the time proves nothing; there the instructions have to do. The machine (Xeon, 2.3 GHz, 4 virtual cores) is
shared: in 15 rounds the medians of the program and its copy were between 0.93 and 1.15 of each other.

Mono takes as long as before, .NET is within its noise. 24,334 texts, whole and damaged, give the same dumps and errors, and 30 libraries print what they printed [C].

**Where it stops.** No other place is worth 5%. Of the 84.7 M: making objects and arrays 13.7, spread over 63,000 of them; write barriers 4.5, over 351,000 stores; finding a name in its scopes 4.8;
counting each key of a chunk once 2.3; the reader still has 26, of which no part has more than 4.

## Compiling a function at its first call

The JavaScript engine of the same owner does this and won a third of its load [S; its page was not at hand here]. What it would be here:

### What a load would still do

It has to find the end of each function, which takes the whole reader, because `end` closes five kinds of block. It has to say which locals of the outer function the inner one takes, because the code of the
outer one depends on it: a captured local is closed at the end of its block. And it should find every syntax error. So it is the parser with its scopes, without the tree and the compiler [C, by the profile of the 84.7 and the 53.6 M]:

| | 204 KB | By hand |
|---|---:|---:|
| Reader | 31% | 26% |
| Parser itself | 11% | 11% |
| Scopes | 8% | 12% |
| **A check without code** | **50%** | **49%** |
| Tree: its objects | 23% | 23% |
| Compiler | 27% | 28% |

A function that is called is then read again from its text: its whole cost comes on top. With *c* as the share of the code in functions that are called, and *t* outside of functions, a load and
its calls cost *t* + (1 - *t*) (0.5 + *c*) of today's. **It pays only when less than half of the code is called.**

### How much is called

30 libraries, each by about ten lines that use it, on Lua 5.5.1 with a hook, weighed by instructions (`src/DevTools/Libraries/called.py`) [C]:

| Library | Bytes | Functions | Called | Of the code in functions | Load and calls, of today's [U] |
|---|---:|---:|---:|---:|---:|
| busted | 294,757 | 677 | 266 | 43% | 0.94 |
| penlight | 181,804 | 431 | 95 | 25% | 0.78 |
| luaunit | 126,555 | 183 | 81 | 60% | 1.08 |
| luassert | 66,142 | 165 | 77 | 56% | 1.05 |
| argparse | 57,956 | 114 | 72 | 53% | 1.03 |
| inspect | 9,792 | 25 | 22 | 96% | 1.40 |
| all 30 | 1,173,049 | 2,690 | 1,212 | **52%** | **1.02** |

A game's own scripts are called more than a library is, if not all in the first frame. To win a third, seven eighths of the code would have to stay uncalled, or the check would have to be cheaper than half.

**A cheaper check** that only looks for the end of a function costs a third of the load, the reader with a count of blocks: 0.88 for the 30 libraries, 0.64 for penlight [U]. It says nothing about `x = = 3` in a function until somebody calls it, and
it cannot say what the function takes from outside without following the names, so each local would have to be treated as captured, which costs the games.

### What it would cost

- **Errors late.** With the full check: "function or expression needs too many registers", and the memory and time limit of a script, which now stop a load, would stop a call. With the cheap check
  each typing error in a function: a player would find what the load of the first start finds today, and **Compile Scripts at Build** would have to compile everything to find it before.
- **Time in the middle of a frame.** About 54 µs for each KB of a function on the desktop. The phone took three times as long as the desktop for the same load, so about 0.2 ms for each KB there [U]. Of
  3,011 functions of the libraries half have less than 180 bytes, one in a hundred more than 4 KB: 0.8 ms in the frame in which it is first called [U].
- **Memory.** The text is there anyway, one byte for each character, so it costs nothing more. A function that nobody has called would keep the names that it takes from outside, their kinds and its place in the text, about
  250 bytes [U], and save its code, about 7 KB for each KB of text with its positions and symbols. With 48% of the code uncalled a loaded script would hold about 0.7 of what it does [U]. This is the better
  half of the idea.
- **Everything that looks at code before it runs** has to compile first: `Script.Dump` and `string.dump`, the [cache for bytecode](2026-12-25-script-cache.md), a debugger that attaches or sets a breakpoint, the list of functions of the profiler, a script that is
  reloaded while it runs. The cache is the hard one: it writes on another thread what the first start has compiled.
- **Code:** a second way through the parser, or a parser that can leave the tree out. More than the 4 KB of the DLL that this job had [U].

**So: not for source.** A game that feels its loads has two answers that exist: bytecode, made in the build or kept by the cache, for half of the cost; and one file in each frame.

### The same for bytecode

A load of bytecode is 43.1 M instructions for the 204 KB, 0.51 of source; without the check 20.1 M, 0.24. In time it is 0.42 to 0.52, and 0.18 to 0.27, medians of 9 without a copy for the noise [C]:

| | | |
|---|---:|---:|
| The check of the code, function by function | 23.1 M | 53% |
| Reading the functions | 19.7 M | 46% |
| The rest | 0.4 M | 1% |

Nothing here needs an earlier pass: the end of a function could be a number in front of it, what it takes from outside is written down, and no syntax error can come. A function that nobody has called would stay as the bytes
of the dump, about 1 KB for each KB of text and not 7. With the shares of the libraries a load would do 0.13 + 0.87 × 0.52 = 0.58 of its work: **about 25 M, 0.30 of source** [U].

What it costs: the format gets a new number; a damaged function is refused when it is called and no longer when it is loaded, so a host that takes dumps from strangers needs the check of today as a choice, and
`Script.CanLoadDump` has to look at everything; a debugger and a dump of a dump read all of it. The time in the frame of the first call is half of that from source. Checking alone at the first call, with the functions read at the
load, is the small version: 0.78 of today's load of bytecode [U].

It is not proposed as the next step. 204 KB of bytecode take 8 ms on the desktop with an empty heap, and nobody knows what they take on a phone now.

## For a phone

No phone has run anything of this day. The 80 ms from source, 54 from bytecode and 33 without the check are from `af03d33f` on a Moto G Play (2024), for 199 KB [S]. What the session with the Mac should run, with
the same app and the same text as then, release, High stripping, incremental collector on:

1. **The load again, three commits:** `af03d33f` as the control, `2ba7dbbe`, and the end of this branch. From source, from bytecode, and `LoadVerifiedDump`, the first load of a process and later ones. Expected against the control, from
   the desktop: source 0.57, so about 46 ms, and bytecode 0.48, about 26 ms. If bytecode stays below 30 ms, late functions in bytecode are not worth their cost.
2. **What does the collector take of a load there?** `GC.CollectionCount(0)` before and after 50 loads, in the app as it is and with 32 MB of small objects made before, and the mean time of a load, not the median, which hides
   the loads that meet a collection. Then the same with `GarbageCollector.GCMode = GarbageCollector.Mode.Disabled` around each load. When that saves more than a tenth with the 32 MB, `game-start.md` should say how to
   switch the collector off in a loading screen; the desktop says 5 to 13%.
3. **What a function costs in a frame:** `LoadString` of one function of 1, 4 and 16 KB, 100 times each, the median and the longest. This is what late compiling would put into the frame of a first call. Above 0.5 ms for each KB it is
   out for good.
4. **The nine games** on the same three commits, to see that nothing else moved.

Build one of the commits twice and measure the copy as if it were a fourth: a difference inside its range is noise. Report the median and the spread, the temperature state of the phone, and whether the order of the commits was turned each round.

## Run it again

```sh
export U=/path/to/Unity/Editor/Data W=/a/folder/outside     # what is built there holds Unity's code
python3 src/DevTools/Research/GameStart/inputs.py $W/in
tools/upm/stage-local-package.sh
mkdir -p $W/load && INCREMENTAL=3 ARCH=x64 RULE_SET=Experimental DEFINES=UNITY_6000_0_OR_NEWER src/DevTools/Research/UnityLocal/unity-il2cpp.sh $U $W/load \
  src/DevTools/Research/UnityLocal/il2cpp/Load.cs $W/in/game.lua later 5
cp -r $W/load/build $W/again                                             # and the other commit in a folder of its own
python3 src/DevTools/Research/UnityLocal/load-times.py 60 $W/in/game.lua $W/load/build $W/again $W/other/build
cd $W/load/build
GC_DONT_GC=1 valgrind --tool=callgrind ./app $W/in/game.lua count 5     # less the same with 1, by four; dump and verified for bytecode
BALLAST=16 GC_PRINT_STATS=1 ./app $W/in/game.lua count 201               # "Marking for collection #N": a number can stand there twice
```

The allocations: `reload` in [Research/Parser](../../src/DevTools/Research/Parser/README.md#garbage-of-a-reload) with `mprof-report` (Ubuntu's `mono-utils` and `libmono-profiler`). The shares of the libraries: `src/DevTools/Libraries/run.py`, then
`src/DevTools/Libraries/called.py $W/called`.
