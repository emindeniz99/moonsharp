# Instructions for known numbers: not built

Date: 2026-12-24. Item 6 of the plan in `2026-12-24-next-engine-verdict.md` (on `batch/2026-12-25-a`). Base: `b0048b0e`, register code, Lua 5.5
unless it says otherwise. Marks: [S] measured, [C] read in the code, [U] an estimate.

## The question

In Lua 5.5 `AddI` tests for two integers, then for two floats. Where the compiler can prove what a register holds, an instruction without
the tests would do. How much of the work of a game is that?

## Answer

**Almost none. It stops at the first step, the count.** The three instructions by hand were not written.

1. Of the arithmetic that the nine games execute, 14.9% has two operands whose kind is certain inside one function [S]. The limit for going on was a fifth.
   The mean of the games, each with the same weight, is 23.8%, above a fifth: games with little arithmetic raise it. So the share alone
   does not decide, and point 2 does.
2. Those tests are at most 0.13% of the machine instructions of the games. If the proven instructions **cost nothing at all**, the games
   would run 1.0% fewer. The limit was 3% of the time [S].
3. No `<` or `<=` in the games has two certain operands [S].
4. Numeric loops are another world (85% certain), and the plan says that they are no reason alone.

What the count found beside it is worth more: [a float that meets an integer](#what-costs-more-a-float-that-meets-an-integer).

## The count

`src/DevTools/Research/KnownNumbers/count.sh` builds a copy of the interpreter that counts each register instruction and looks at its operands. Then it goes
through the finished code of each function, over all paths, and keeps for each register: integer, float, one of both, unknown. Known are
constants, loop counters, `/` and `^`, and what arithmetic makes of known values. Two paths that differ give "one of both" or unknown. Table reads, parameters,
upvalues, results of calls and captured locals are unknown. That is more than a compiler in one pass would find, so the shares are upper limits
for one function. The tool compares each proof with what the registers held; none was wrong.

| Lua 5.5, scale 0.1 | Arithmetic, share of all register instructions | Both certain | A constant and an unknown | Seen: integers | floats | one of each |
|---|---:|---:|---:|---:|---:|---:|
| `game_entities` | 9.6% | 1.1% | 0 | 5% | 75% | 20% |
| `game_vectors` | 15.5% | 0 | 0 | 0 | 71% | 29% |
| `game_particles` | 25.6% | 2.9% | 58.3% | 2% | 93% | 5% |
| `game_path` | 24.1% | 20.9% | 21.5% | 100% | 0 | 0 |
| `game_events` | 5.9% | 29.3% | 41.3% | 100% | 0 | 0 |
| `game_inventory` | 18.4% | 55.6% | 25.9% | 100% | 0 | 0 |
| `game_results` | 11.8% | 33.3% | 33.3% | 33% | 19% | 48% |
| `game_behaviour` | 4.4% | 71.4% | 28.6% | 100% | 0 | 0 |
| `game_parse` | 1.9% | 0 | 0 | 100% | 0 | 0 |
| **Nine games together** | 14.5% | **14.9%** | 26.6% | 42% | 47% | 12% |
| Seven numeric loops | 48.4% | 85.2% | 7.8% | 59% | 41% | 0 |

The other instructions of the nine games together:

| | Share of all | Both certain | A constant and an unknown |
|---|---:|---:|---:|
| `<`, `<=` | 5.8% | 0 | 69.3% |
| `==` | 1.9% | 31.3% | 3.1% |
| Stores into fields, tables and upvalues: the value | 5.3% | 4.6% | |
| `Move`: the value | 5.4% | 7.2% | |
| `t[k]`: the key | 10.3% | 79.9% | |

"Together" weighs a game by the instructions it runs at the scale of `ops.lua`. Lua 5.2 gives the same shares. With captured locals as good as others and every `#t` an integer, which no
compiler may assume, 17.9% are certain (mean of the games 38.3%).

The reason: the numbers of a game live in fields (`self.timer`, `pos.x`, `vy[i]`) and arguments (`dt`). One function does not know
them, and after a table read everything built on it is unknown. `nbody`, the most numeric program here, has 1.9% certain.

## The most it can bring

Machine instructions as NativeAOT code, x64, callgrind [S]. One `AddI` takes about 60 with the loop's part: 58 with two integers, 60 with
two floats. The tests are 4 of them for integers and up to 8 for floats [C, in the machine code].

| | Tests of proven instructions | Also with one operand known, constants and keys included | Proven arithmetic free of cost |
|---|---:|---:|---:|
| `game_entities` | 0.01% | 0.44% | 0.04% |
| `game_vectors` | 0 | 0.08% | 0 |
| `game_particles` | 0.05% | 3.55% | 0.35% |
| `game_path` | 0.30% | 2.21% | 2.23% |
| `game_events` | 0.08% | 0.53% | 0.62% |
| `game_inventory` | 0.35% | 0.69% | 2.63% |
| `game_results` | 0.21% | 0.43% | 1.60% |
| `game_behaviour` | 0.19% | 0.82% | 1.44% |
| `game_parse` | 0 | 0 | 0 |
| **Mean** | **0.13%** | **0.97%** | **0.99%** |

The second column takes 8 instructions off each one, which is more than one known operand saves. These are instructions, not time, and
x64, not ARM64 or IL2CPP. The distance to 3% is large enough for that [U].

**Write barriers.** A known number saves none. `SetNumber`, `SetInteger` and `Set` already look first and store a reference only where it changes [C, `LuaValue.StoreObject`],
so a number over a number has no barrier today. What would go is the look: one load and one branch.

## What costs more: a float that meets an integer

`if self.hp > 0` with a float in `hp` compares a float with an integer. In the nine games 44.9% of `<` and `<=` do that, and 11.5% of the arithmetic [S].
The instruction finds neither two integers nor two floats, saves its position, pushes both operands and calls `ExecLess` of the stack engine
[C, `ROp.LtIJf` and the three beside it]. Machine instructions, without the loop's 81 [S]:

| | two integers | two floats | one of each |
|---|---:|---:|---:|
| `x < 0`, `x < 0.0` | 58 | 61 | **543** |
| `x + y` | 58 | 60 | 181 |

What it takes from a game: the same programs with float literals in four comparisons (`50.0` and `0.0` in `Entity:update`, `100.0` in `game_vectors`, `0.0` in `game_particles`), no
change of the engine. Time: best of 9 rounds of 9, NativeAOT, x64 (Xeon, 2.3 GHz, 4 shared cores). The last column is the same
program against itself.

| | Instructions | Time, best | Time, median | Noise, best and median |
|---|---:|---:|---:|---:|
| `game_entities` | 0.888 | 0.897 | 0.902 | 1.013, 1.046 |
| `game_vectors` | 0.950 | 0.975 | 0.965 | 1.026, 0.996 |
| `game_particles` | 0.813 | 0.675 | 0.650 | 0.859, 1.002 |

The time of `game_particles` is noisy; its instructions are not. `game_vectors` is within the noise in time.

**Proposal, not built:** before the way to the stack engine, the four instructions ask `IsNumber` of both and call `NumberLess` or `NumberLessEq`, which exist and are
exact for every pair [C, `Processor_Integers.cs`]. Arithmetic does this already (`arithmetic_of_integers`). It needs no analysis, no new instruction and no
change of the register code, so nothing for the checker of dumps to learn. It adds four cold calls to the loop's method: count the
other loops too.

## What was not done

The instructions by hand, IL2CPP, ARM64, Mono, and games larger than the nine. A larger game could have more arithmetic on locals; its numbers still come from fields.

## Again

Commands: [KnownNumbers](../../src/DevTools/Research/KnownNumbers/README.md).
