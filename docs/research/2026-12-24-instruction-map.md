# Where the machine instructions of register code go

Date: 2026-12-24. IL2CPP code of `batch/2026-12-25-b` (75ea6a5c), Unity 6000.0, incremental collector, Lua 5.5, register engine.

## Where the next 20% are

1. **No single instruction holds them.** In the nine games the largest one that is not a call has 10% of all machine instructions, in the text programs 8%.
2. **Lua calls and returns: 20% of the games.** A call and a return with one result take 433 machine instructions, 100 of them four write
   barriers. **Guess: 5% to win.**
3. **Reads and writes of tables: 32%, in six instructions.** A field that holds a number takes 114 where about 54 are needed. **Guess: 5% to 8%.**
4. **Fetch and dispatch: 16%.** 26 for each instruction where about 16 are needed: four of them load from the native stack or store
   there what clang had no register for. **Guess: 0 to 6%**, and nothing in C# controls it directly.
5. **Write barriers: 9%, in the texts 10%** (also counted in the other items), 25 machine instructions each. Only fewer stores of references help.
6. **New tables and strings: 10%. C# functions: 11%.** Arithmetic, comparisons, jumps and moves: 24% in 25 kinds, each at 1.5 to 2 times its minimum.
7. So 20% need calls, tables and dispatch together. All that is above the minimum adds up to 39%, and no safe C# gets all of that.
8. **In the text programs the loop is not the place:** 55% are C# functions with their calls: 30 the work itself (patterns, formats,
   copies), 15 the way in and out, 6 barriers and 4 memory.
9. **One cheap find: names that C# put into a table.** `math`, `math.pi`, `("x"):len`: the cache finds the entry, but the key is another object with the
   same text, so each read compares the characters, 119 machine instructions. **`math.pi` takes 40 ns, `mine.pi` 19 ns** [measured, x64].
10. That is 1% of the games and 3% of the text programs, for a few lines: after a match the cache takes the key object of the table.

## The nine games

ARM64, the mean over the games, each with the same weight. [counted], except "Least" and "To win".

- **Run**: percent of the register instructions that run. **Share**: percent of all machine instructions, with those of the C# methods and libil2cpp called.
- **Hit path**: the most frequent path, in the loop + in called functions, from one dispatch to the next. **Mean**: over all paths.
- **Least**: an estimate for safe C#: 16 to fetch and dispatch, 4 for the place of a register, 3 for a type test, 1 for a load, 4 to store a number and 8 a
  reference. A "g" marks a plain guess. **Barriers** come on top of it. **To win**: percent of all, if the mean fell to the least plus barriers.

| Instruction | Run | Share | Hit path, ARM64 | Hit path, x64 | Mean | Least | Barriers | To win |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| call of a Lua function (1) | 6.0 | 13.0 | 163 + 45 | 176 + 30 | 375 | 140 g | 50 | 6.4 |
| call of a C# function | 2.1 | 11.3 | 180 + 1820 |  | 3679 |  | 651 |  |
| `GetTableI` | 8.5 | 10.4 | 71 + 37 | 83 + 34 | 153 | 54 | 9 | 6.1 |
| `GetField` | 11.4 | 9.4 | 71 + 43 | 82 + 41 | 143 | 54 | 12 | 5.0 |
| `NewObject` | 1.0 | 6.5 | 58 + 923 | 63 + 785 | 1541 |  | 384 |  |
| `SetTableI` | 3.3 | 5.9 | 87 + 61 | 162 + 223 | 388 | 60 | 26 | 4.6 |
| `Ret1` | 1.6 | 2.8 | 146 + 79 | 149 + 54 | 227 | 90 g | 50 | 1.1 |
| `Self` | 2.0 | 2.7 | 97 + 264 | 98 + 298 | 358 | 90 | 42 | 1.7 |
| `Move` | 6.7 | 2.7 | 55 + 25 | 60 + 0 | 65 | 32 | 13 | 0.8 |
| `RetN` | 0.9 | 2.4 | 267 + 95 | 301 + 70 | 362 | 130 g | 50 | 1.2 |
| `AddI` | 4.6 | 2.3 | 65 + 0 | 75 + 0 | 72 | 42 |  | 0.9 |
| `LoadK` | 6.5 | 2.2 | 50 + 0 | 61 + 0 | 59 | 30 | 7 | 0.8 |
| `GetUpval` | 3.4 | 2.1 | 62 + 32 | 66 + 29 | 93 | 33 | 22 | 0.9 |
| `GetTabUp` | 1.7 | 2.0 | 79 + 205 | 90 + 243 | 285 | 58 | 25 | 1.4 |
| `LtIJf` | 2.8 | 2.0 | 79 + 44 | 85 + 46 | 100 | 35 |  | 1.3 |
| `ForLoopI` | 3.7 | 1.8 | 71 + 0 | 81 + 0 | 67 | 44 |  | 0.6 |
| `Ret0` | 1.4 | 1.7 | 137 + 54 | 143 + 41 | 191 | 80 g | 25 | 0.8 |
| `Concat` | 0.7 | 1.5 | 69 + 488 | 78 + 206 | 593 |  | 75 |  |
| `ForEach` | 1.8 | 1.4 | 53 + 175 | 130 + 79 | 217 | 80 | 32 | 0.7 |
| `SetField` | 1.0 | 1.3 | 80 + 62 | 88 + 69 | 170 | 60 | 2 | 0.8 |
| `EqIJf`, `EqIJt` | 2.0 | 1.3 | 67 + 0 | 76 + 0 | 115 | 38 |  | 0.9 |
| `ModIK` | 1.8 | 1.2 | 72 + 0 | 84 + 0 | 103 | 45 | 8 | 0.6 |
| `LeIJf` | 2.2 | 1.2 | 66 + 0 | 69 + 0 | 73 | 35 |  | 0.6 |
| `LenI` | 1.9 | 1.1 | 70 + 4 | 78 + 4 | 109 | 40 | 7 | 0.6 |
| `MulIK` | 1.7 | 1.0 | 70 + 0 | 77 + 0 | 72 | 37 |  | 0.5 |
| `MulI` | 1.9 | 1.0 | 66 + 0 | 98 + 58 | 97 | 42 | 3 | 0.5 |
| `InitArray` | 0.4 | 1.0 | 64 + 544 | 71 + 513 | 667 |  | 125 |  |

(1) With `CallT` and `IterCall`, and with C# functions on the short path that does not reach `Internal_ExecCall`.

What the means hide: `SetTableI` 388 against 148 on the hit path is new keys and arrays that grow; `GetTabUp` 285
is item 9 above; `Self` 358 is a method that another object of the class was asked for last: the lookup first searches the object's own fields again.

## The text programs

`game_parse` and the seven of `strings.lua` (branch `perf/strings-registers`; the engine here is without that branch's changes).

| Instruction | Run | Share | Hit path, ARM64 | Mean |
|---|---:|---:|---:|---:|
| call of a C# function | 8.4 | 55.2 | 281 + 2304 | 4693 |
| call of a Lua function (1) | 5.2 | 9.6 | 148 + 630 | 652 |
| `Self` | 7.3 | 8.1 | 89 + 315 | 456 |
| `Concat` | 5.3 | 7.9 | 73 + 470 | 561 |
| `SetTableI` | 3.7 | 3.7 | 144 + 254 | 589 |
| all others | 70.1 | 15.5 | | |

## How, and what this does not say

- ARM64: qemu wrote down each block of instructions that ran (`-d exec,nochain`), for whole runs: 1 to 14 million machine instructions, 1,300 to 102,000 register
  instructions per program. A check by single steps gave 57.5 register instructions for a step of `game_events`; this gives 57.6. What runs before the first and after the
  last register instruction is left out.
- x64: single steps through the first 400,000 machine instructions of ten of the programs, so a rare path can come first there (`SetTableI`, `ForEach`).
- Without collections (`GC_DONT_GC=1`): the marking is not in here.
- The atomic instruction of a barrier is a call of 6 instructions here, a loop of 4 on a phone.
- **Instructions are not time.** A division, a wrong prediction and a cache miss count as one or none.
- Two `.lua` files that use the same names do not have the problem of item 9: 48 ns against 48 ns for four fields.
