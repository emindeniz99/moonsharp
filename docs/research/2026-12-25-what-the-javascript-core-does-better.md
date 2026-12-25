# What the JavaScript core does better than our Lua, and what of it Lua can have

2026-12-25. The analysis is of the engine before the changes; [what was built from it](#what-was-built) is at the end. Compared: `perf/caught-errors` (8c1829b7: batch h with one change to errors, which the games do not use) and the engine of
`src/DevTools/Research/JsEngine` on `research/javascript-on-registers` (24df7518). Both as IL2CPP code of Unity 6000.0 on x86-64 with the
incremental collector, Lua 5.5 with register code. The nine games are the same programs. Marks as in the [README](README.md). Not run: a phone.

## The answer

JavaScript takes 0.745 of Lua's time over the nine games [C]. **It is not the size of a value and not the four values inside an object.** Its own switches show it:
with values of 24 bytes as ours it takes 0.742, and with every value in an array beside the object 0.759 [C]. What is left, largest first:

1. **A small table is three times as large as the object.** `{x = 1, y = 2}` takes 368 bytes in Lua, 128 in JavaScript, 144 there without the values inside [C, from the layouts].
2. **A read that goes through `__index` is searched for in part each time.** 16% of the instructions of `game_entities`, one comparison of shapes in JavaScript [C].
3. **`setmetatable` and `ipairs` are calls of library functions**, `new` and `for of` are instructions [C].
4. **Write barriers**: Lua makes 1.2 to 2.2 times as many [C].

Several results and `...` are not among them: `game_results` takes the same time in both.

## Numbers

Time: ns for one step, the least of 15 runs in each of five rounds, best of four link orders; the last three columns are fractions of Lua. Instructions by callgrind [C].

| | Lua, ns | JS | JS, 24-byte values | JS, nothing inside | Instructions, Lua | JS |
|---|---:|---:|---:|---:|---:|---:|
| `game_vectors` | 1,070 | 0.47 | 0.47 | 0.52 | 12,575 | 6,592 (0.52) |
| `game_path` | 148,252 | 0.51 | 0.52 | 0.55 | 1,574,399 | 1,204,719 (0.77) |
| `game_inventory` | 10,282 | 0.66 | 0.65 | 0.64 | 124,420 | 78,149 (0.63) |
| `game_behaviour` | 532 | 0.70 | 0.68 | 0.70 | 6,793 | 5,730 (0.84) |
| `game_events` | 675 | 0.71 | 0.70 | 0.70 | 9,120 | 7,025 (0.77) |
| `game_entities` | 7,573 | 0.75 | 0.77 | 0.75 | 110,385 | 91,321 (0.83) |
| `game_particles` | 4,014 | 0.99 | 0.96 | 1.00 | 72,187 | 72,624 (1.01) |
| `game_results` | 238 | 1.00 | 1.00 | 0.99 | 3,234 | 3,032 (0.94) |
| `game_parse` | 2,630 | 1.23 | 1.24 | 1.24 | 25,649 | 36,766 (1.43) |
| **mean** | | **0.745** | **0.742** | **0.759** | | |

Where the instructions are, Lua / JavaScript [C]:

| | Collector, clearing, copying | Allocation | The loop itself | Everything else |
|---|---:|---:|---:|---:|
| `game_vectors` | 4,466 / 1,754 | 331 / 202 | 4,999 / 4,056 | 2,780 / 580 |
| `game_path` | 127,165 / 200,124 | 24,533 / 23,150 | 878,558 / 838,505 | 544,143 / 142,940 |
| `game_inventory` | 68,014 / 35,519 | 3,931 / 4,627 | 20,909 / 22,343 | 31,566 / 15,661 |
| `game_behaviour` | 404 / 198 | 87 / 105 | 5,750 / 4,742 | 552 / 684 |
| `game_events` | 465 / 229 | 87 / 90 | 5,591 / 4,231 | 2,978 / 2,474 |
| `game_entities` | 5,009 / 3,712 | 2,849 / 1,030 | 74,912 / 78,567 | 27,614 / 8,012 |

The two loops are about equal. **The difference is in what the loop calls, and in the garbage.**

In `game_path` the time (0.51) is much less than the instructions (0.77). Both miss the caches as rarely (about 2,000 and 3,400 misses of the first
level for one search). Lua reads memory 1.7 times as often, writes 1.4 times as often, mispredicts 1.5 times as many conditional jumps, and marks 1.4 times as many
references for the collector, each with an atomic instruction [C, callgrind's model]. That these make up the rest is a sum that fits, not a measurement [U].

## The questions

**Can a Lua table that has only text keys be an object with a shape until something else is done to it?** Yes in principle; `Table.m_List` does the same for lists of
numbers. What it has to keep: the order of `next`, a key set to nil during a traversal, `rawset`, weak tables, the memory limit, dumps of constructors, and
C# that reads entries. All of it is in `Table.cs` (3,100 lines), and each way in needs the step out of the shape. The gain comes from the size: a slot takes 24 bytes and an entry
48, because the entry has the key, the hash and the next one of its chain. JavaScript without values inside is the model for it, so a table does not need values inside itself.

**16-byte values?** No gain here: 0.742 against 0.745. That agrees with the numbers of that engine's own README on NativeAOT, where the trial saw 3%. Lua 5.5 would also need a place for
its 64-bit integers, which do not fit beside a tag.

**Write barriers.** For one step, Lua / JavaScript: `game_vectors` 53 / 32, `game_behaviour` 36 / 17, `game_path` 4,129 / 2,962, `game_entities` 391 / 313 [C]. A
part of ours is the key of each entry of a new table, which a shape has once for all. Where the 36 of `game_behaviour` come from I have not looked up; that is a short task with
`barriers.sh`.

**A call.** In the loop of `game_behaviour` and `game_events` Lua needs 1,000 to 1,400 instructions more for about six calls, so up to 200 for a call [C for the sum,
U that all of it is calls]. JavaScript's `Enter` writes five numbers and one reference; our frame has twelve fields.

**`...` and several results.** Several results cost nothing extra. In `game_events` our four methods for `...` take 1,500 instructions of 9,120, JavaScript's three 1,170. At most 4% of that one game.

## What Lua can have, by gain for the risk

The gains are worked out from the counts above, not built [U].

| | What | Gain | Risk | Work |
|---|---|---|---|---|
| 1 | **Room for two entries, not four, in a table whose constructor names one or two fields.** 368 to 272 bytes for `{x, y}` | A quarter of the garbage of such tables: about 7% of `game_vectors`, 1 to 2% of `game_path` | Low: a capacity of 2 is a power of two, and growing exists | 1 hour |
| 2 | **The fields of `Table` in another order.** il2cpp keeps the order of the source, with holes: 120 bytes take 128, sorted they take 112 | 16 bytes for each table there is, also while it lives | None that I see; .NET and Mono sort them already | 15 minutes |
| 3 | **`ipairs` in a `for` without a call**, and reading a list there in the loop | `game_path` up to 8%: the 109 calls take about 650 instructions each | Low: the loop knows the iterator of `ipairs` already, and would have to know `ipairs` itself; a changed `ipairs` must still be called | 2 to 3 hours |
| 4 | **`setmetatable(t, mt)` as an instruction** when the global is the library's function | `game_vectors` about 7%, every class that makes objects | Low to medium: `__metatable` and `__mode` go the long way | 2 hours |
| 5 | **A table remembers the constructor that made it, until it gets a new key.** A cache then knows by one comparison that a name is not in the table, and goes to `__index` without a search | `game_entities` 5 to 10%, `game_vectors` 3 to 5%: each call of a method | Medium: one more thing that every insert has to clear; the values stay where they are | 4 to 6 hours |
| 6 | **Text-keyed tables with a shape**, values in an array beside it | On top of 1 to 5: 15 to 20% of `game_vectors`, 10 to 20% of `game_inventory`, a table of eight fields 560 to about 350 bytes | High: a second form of the central class, and 50 KB of code or more as IL2CPP code | 2 to 4 days |
| 7 | A frame with fewer fields | Perhaps 5 to 10% of `game_behaviour` and `game_events` | Medium: errors, coroutines and the debugger read the frames | 1 day |

**Proposal:** 1 and 2 at once, then 3 and 4, each measured on its own. 5 before 6: it takes the search away without a second kind of table, and its result says what is left for 6. Not:
16-byte values, and values inside the table.

What this cannot say: no phone was measured. The ratios on the older phone core were a little smaller (0.54 and 0.60 for `game_vectors` and `game_path`, from the lead's message).

## How it was measured

`Rivals/javascript.sh` built `js16`, `js24` and `jsnoinline`; the Lua programs are those of [VmLoops](../../src/DevTools/Research/VmLoops/README.md). Four link orders, all programs in turns on
one core under the lock. Instructions: callgrind, for JavaScript the difference between five calls of a game and one, divided by four; for Lua the harness's own marks. Sizes: the
structs that il2cpp wrote, in the collector's steps of 16 bytes with one byte more than was asked for. A second series of times gave 0.750 for the mean.

## What was built

Proposals 1 to 5, on `perf/smaller-tables`, each measured on its own as IL2CPP code: x86-64, incremental collector, Lua 5.5, four link orders in turns, the least of 5 runs in each of
4 rounds (the games 8). Fractions of the time at d3572750, each column with the ones before it [C]:

| | 1 and 2 | and 5 | and 3 | and 4 |
|---|---:|---:|---:|---:|
| `{x, y}` | 0.80 | 0.79 | 0.82 | 0.79 |
| five names | 0.73 | 0.73 | 0.73 | 0.74 |
| `{x, y}`, then a third key | 1.43 | 0.99 | 0.98 | 0.98 |
| `setmetatable({x, y}, C)` | 0.84 | 0.86 | 0.85 | 0.78 |
| the same and a method of it | 0.88 | 0.87 | 0.86 | 0.82 |
| `ipairs` over nothing / over four values | 1.00 / 1.00 | 1.00 / 1.00 | 0.32 / 0.47 | 0.33 / 0.48 |
| `pairs` over four fields | 0.98 | 0.99 | 0.66 | 0.67 |
| `game_vectors` | 0.93 | 0.91 | 0.91 | 0.90 |
| `game_path` | 0.95 | 0.95 | 0.82 | 0.82 |
| `game_inventory` | 0.92 | 0.94 | 0.94 | 0.93 |
| **the nine games** | **0.974** | **0.975** | **0.959** | **0.958** |

The noise is 0.02 to 0.03 for one game: `game_behaviour`, `game_events`, `game_entities`, `game_particles`, `game_parse` and `game_results` show nothing. The first column is from an
earlier series. The DLL grew by 1,536 bytes.

What came out otherwise than proposed:

- **1:** exact room makes the next key dear, 1.43 of the time. So a constructor learns: when one of its tables got another key, the next ones have room (`ConstructorSites`).
- **5** needs no new field: `Table.Shape` is the number of the constructor, negative, until the entries change. `game_entities` gained nothing where 5 to 10% were expected. Its objects are made
  with `target = nil` and get `target` later, which takes them off the shape. Shapes that follow a table from key to key repaired that, for 2.5% fewer instructions of the game and no time
  that could be measured, so they are not in.
- **3 and 4** are paths of the call, not new instructions, so dumps, the debugger and the limits did not have to learn them. 3 covers `pairs` too.
- **4** shows in the calls themselves (0.91 of the time), and in no game beyond the noise.

**The barriers of `game_behaviour`** (40 for one step, 5.8 calls) [C]: 12 are the function in the frame, set by the call and cleared by the return. 25 are objects copied into registers, the
closures and `w`, where another object was before. JavaScript does not clear its frame at the return, which would save 6 here. That belongs to proposal 7.

**What is left for 6**, tables with a shape and an array of values [U, from sizes and counts]: `{x, y}` takes 256 bytes now and would take 208. A table of six fields would go from 448 to 304. The
collector's part of `game_vectors` is 2,873 of 10,706 instructions now, so about 5% are left there instead of 15 to 20. `game_inventory`, where it is half, could gain about 10%. The searches on
the way to `__index` that a shape would save are gone for most objects. For 2 to 4 days, a second form of `Table` and 50 KB or more of a player, I would not build it now.
