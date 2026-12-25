# Programs that work on text, as register code

Date: 2026-12-24. Branch: `perf/strings-registers`, on `batch/2026-12-24-y` b0048b0e. Harness:
[VmLoops](../../src/DevTools/Research/VmLoops/README.md) with `strings.lua`, eight programs: `game_parse` and seven written for this from what
games do with text. Machine: Linux x64, 4 cores of an Intel Xeon at 2.3 GHz, NativeAOT code of .NET 8, one core, CPU time.

Marks: [C] measured or read here, [S] measured by another session, [U] an estimate or an assumption. The machine had no Unity files; the times as IL2CPP code
are another session's. **Not measured: ARM64, a phone.**

## Answer

- **Such programs take 0.62 of the time they took (Lua 5.5; 0.61 as Lua 5.2)**, and 1.4 times that of real Lua in C, where it was 2.3 [C].
- The time went into the call of a library function and into reading the pattern again, not into the loop: `s:find("b", 1, true)`
  took 2,579 instructions, of which the search itself was about 130 [C].
- What is left against Lua is mostly the instruction loop, and the text conversion of numbers.

## The programs

ns for one operation, the least of 25 runs in 5 processes; "again" is the base a second time. Bytes from `GC.GetAllocatedBytesForCurrentThread` [C].

| Program | Before | After | Ratio | Again | Lua 5.5.1 | After / Lua | Before / Lua | Bytes before | after |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| `game_parse`: `k=v;` with gmatch | 2,723 | 1,444 | 0.53 | 0.99 | 918 | 1.57 | 2.97 | 1,328 | 800 |
| `text_csv`: 8 lines of 6 cells | 24,352 | 10,735 | 0.44 | 0.99 | 7,960 | 1.35 | 3.06 | 15,264 | 8,304 |
| `text_dialogue`: 10 lines, trimmed and matched | 21,837 | 10,979 | 0.50 | 1.01 | 11,140 | 0.99 | 1.96 | 5,066 | 3,874 |
| `text_hud`: four `string.format` | 1,085 | 1,014 | 0.93 | 1.00 | 766 | 1.32 | 1.42 | 176 | 176 |
| `text_concat`: `..` in a loop, `table.concat` | 3,118 | 2,654 | 0.85 | 1.00 | 1,600 | 1.66 | 1.95 | 3,627 | 2,395 |
| `text_json`: a reader as rxi's | 29,361 | 17,821 | 0.61 | 1.00 | 10,400 | 1.71 | 2.82 | 2,407 | 2,215 |
| `text_find_sub`: a split with plain find | 18,333 | 8,675 | 0.47 | 1.00 | 6,800 | 1.28 | 2.70 | 6,075 | 5,819 |
| `text_bytes`: byte, sub, char | 11,340 | 8,796 | 0.78 | 1.00 | 5,680 | 1.55 | 2.00 | 1,051 | 1,051 |
| **Geometric mean** | | | **0.616** | 0.998 | | **1.41** | 2.29 | | |

Lua was built with `gcc -O2` from the source of lua.org. The nine games of `ops.lua` without `game_parse` stay as they were, within 0.92 to 1.02
(`game_vectors` once 1.08, then 0.97 to 0.99 in three repetitions, the base against itself 0.99). Over the 110 loops of `ops.lua` the instructions are 0.91 of before.
Some loops show 1 to 1.7% more; of the three that were counted again at a larger scale (`method_get`, `tconcat_num`, `game_events`) none had more than 0.5% [C].

**As IL2CPP code** (Unity 6000.0, x64, incremental collector, the best of 15 in turn, 77512e51 against 45cdabe2) the eight programs take 0.613 [S]: `game_parse` 0.523,
`text_csv` 0.441, `text_dialogue` 0.503, `text_hud` 0.945, `text_concat` 0.930, `text_json` 0.579, `text_find_sub` 0.494, `text_bytes` 0.680. The nine games take 0.925, all of
it from `game_parse`.

## What was changed

| Change | What it cost before |
|---|---|
| A field cache keeps the key object that the table holds. | `byte` in a chunk and the `byte` that C# registered are two string objects, so each read compared the characters: 51 instructions of 916 for `s:byte(2)`. |
| A pattern is taken apart once (`LuaPatternCode`): items, a table of 256 characters for each set, and for each item the character that has to come next. | `SingleMatch`, `MatchClass`, `MatchBracketClass` and `ClassEnd` read the pattern again at each character: 21% of `text_csv`, 25% of `text_dialogue`. |
| Parentheses are no recursion, and nothing is put back after a failed try: a pattern has no alternatives, so which capture is open at an item never changes. | A call for each parenthesis; the trim pattern `^%s*(.-)%s*$` made two for each character. |
| Register code calls `find`, `match`, `sub`, `byte`, `len` and `tonumber(x)`, and steps an iterator of gmatch, without a frame, a context or an argument list; the results go to the registers that the call names. | About 1,400 instructions a call, and for a step of gmatch a list of its arguments, 100 bytes. |
| `a .. b .. c`: the first instruction of the chain knows how many follow, and joins up to eight values. | One string for each `..`. |

**How errors stay the same.** A pattern with a mistake is known when it is taken apart, and then the general call runs it: the matcher raises the
error where Lua does, when the match comes to the mistake, with the C function in the traceback. A chain with a value that is no string runs one
instruction at a time.

**Limits.** 32 patterns of up to 128 characters are kept for each script. The memory limit is charged when one is made; a measurement drops all of
them, so they never keep a script above its limit. A long pattern counts while it is taken apart. A step of the matcher counts as before; a joined chain counts
as many instructions as it has `..`.

**What may run in the middle of these steps:**

- *A string metatable or a `string.find` that the script or the host replaced.* The method is looked up at each call as before, and the fast step hangs on the function
  object of the library, not on its name. An `__index` that is a function takes the general way.
- *The interrupt handler in the middle of a match.* It may call Lua, also the string library: the match state is taken from the script while a match uses it, so the inner
  call makes its own, and the registers stay in the same array. When the handler stops the script, that state is dropped. `find` and `match` have written no result then.
- *A yield, or anything else, in `__concat`.* The join looks at all its values before it does anything. With one that is no string or number it does nothing, and the
  instructions run one by one, each with its metamethod.
- *The memory limit in the middle.* A measurement drops the kept patterns; the match that runs holds its own. An error leaves neither texts nor a half-made pattern behind.
- *A second script.* Patterns, match state and buffers are fields of the `Script`. An iterator of gmatch that a host carries into another script brings its own pattern, with
  the classes of the script that made it.

**What belongs to whom.** The N of a Concat is in the register code of its chunk and goes with it. The patterns, the match state and the buffers belong to the `Script` and
know no chunk: a kept pattern has its own reference to its text and stays until another takes its place or a measurement drops all of them, also when the chunk that
used it is gone. That is at most 32 patterns of 128 characters. An iterator of gmatch keeps its subject and its pattern itself. The key object that a field cache keeps
is in the cache, so it goes with the chunk.

**Work.** As `feat/safe-by-default` counts it: a set with characters from 256 on is looked through for each such character, `%1` counts its length, a replacement each `%0`,
taking a pattern apart its length and 256 characters for each class in a set. For characters below 256 the length of a set costs nothing any more, and is counted as before.

**Size.** `MoonSharp.Interpreter.dll`: 771,072 to 777,728 bytes, 6.5 KB more.

## What is left

- **`string.format`** is 1.3 times Lua (0.8 [since](2026-12-25-library-calls.md#stringformat-in-one-pass)). Reading the format is about 14% of a call [C]; a format taken
  apart once would give perhaps half of that [U]. Not done: small for its size.
- **The instruction loop**: 80 instructions for a step of an empty `for`, 20 of them to fetch and dispatch [C]. It is 45% of `text_json` and `text_bytes`.
- **`gsub`, `upper`, `char`, `table.concat`, `table.insert(t, v)`** keep the general call or the fast call of stack code. The general call is
  two fifths shorter [since](2026-12-25-library-calls.md).
- **Tables**: about 40% of the garbage of `text_csv` are the rows and their growth [U].
- **Numbers as text** in `..` and `format`: another branch.
- `#s` and `s:byte(i)` as instructions: not worth it by the counts. The loop does `#s` itself, and of the 660 instructions of `s:byte(2)` 118 are the function; the rest
  is the method lookup, the loading of the argument and the loop.

## Joined with the batch of 2026-12-25

`perf/number-text` had put a text and a number into one string for stack code only. Register code does it now, and a chain of at most 200 characters is written into the same
buffer. `string.byte` gives the UTF-16 unit in Lua 5.5. The times above are from before that. Again after the merge, against batch/2026-12-25-b bb0cdb37, 15 runs in 3
processes: 0.634 for the eight programs (the base again 1.000), 1.42 times Lua's time: `game_parse` 0.57, `text_csv` 0.47, `text_dialogue` 0.55, `text_hud` 0.95,
`text_concat` 0.78, `text_json` 0.58, `text_find_sub` 0.50, `text_bytes` 0.82. The DLL is 7,168 bytes larger than that batch's.

## Checks

- Unit suite: .NET 10 2,503 of 2,503 as Lua 5.5 and as Lua 5.2; NativeAOT 2,485 of 2,485; Mono 0 failed of 2,386; the embedded runner 0 failed of 2,421. With
  `REGISTER_VM=0` 2,501 of 2,503: two new budgets that only register code keeps, which are now set for stack code or skipped there and pass.
- Corpus 454 of 454 from source, under `tr_TR`, from bytecode and with `REGISTER_VM=0`. HostCheck, ApiCheck, BinaryCompatCheck, the compile with Roslyn 3.8 and
  Il2cppInstructions pass.
- Against real Lua 5.2.4 and 5.5.1: 480,000 random pattern calls in the two versions (`programs/patterns.py`, seeds 1 to 4, 11, 12, 21 to 24 and 101 to 108; the last 240,000 on the final code), 0 differ. `against-lua.sh 7`: 3,000
  programs, 0 differ. `quick.sh` with Lua 5.2.4 and `limits.sh 7` in both versions: no findings.
- Against the base build: 60,000 random library calls in each version, written as direct calls: the same output but for the clock and one address.
- Not run: the unit suite as IL2CPP code, `barriers.sh` (it needs Unity's files), ARM64, a phone, the Java tests, the browser builds.

`programs/patterns.py` is new: random patterns, broken ones too, on random texts, called as a game calls them. The first version of the change had two mistakes, which the unit
suite found: captures read after a search without a match, and a long pattern of 50 bytes a character. A third, the memory limit that did not see a pattern while it
is taken apart, came up with the test written for it. A fourth came after the first report: a join that the memory limit stopped left its texts in the array, and the
next chain got them at its end, a wrong string after a caught "not enough memory". `limits.sh 32 5.2` found it, where seeds 7, 21 and 31 had found nothing. Five faults
of this kind are planted by `tools/controls` now.
