# Known numbers: not built. Mixed numbers: built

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

What the count found beside it is worth more: [a float that meets an integer](#what-costs-more-a-float-that-meets-an-integer). That is
[built](#mixed-numbers-what-was-built): the nine games take 0.92 of the time.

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

The lead session agreed to a fix. It is on `perf/mixed-numbers`, and the next part describes it.

## Mixed numbers: what was built

Base: `93970b0e` and this note's counter. Lua 5.5.

**What each operation costs**, in machine instructions as NativeAOT code, x64, without the loop's 81 [S] (`mixed.lua`):

| | two integers | two floats | one of each, before | now |
|---|---:|---:|---:|---:|
| `<` | 58 | 61 | 543 | **112** |
| `<=` | 60 | 63 | 627 | **117** |
| `+` `-` `*` `/` | 58 to 61 | 60 | 180 to 185 | **146 to 150** |
| `%` | 64 | 264, now 230 | 265 | **230** |
| `//` | 64 | 175, now 141 | 176 | **141** |
| `^` | 215 | 213 | 214 | 214 |
| `==` | 74 | 154 | 176 | 176 |
| `-x` | 393, now **51** | 49 | | |
| `t[k]`, `t[k] = v` with a whole float as key | 116, 160 | 141, 231 | | |
| numeric `for`, a float step | 81 | 77 | | |
| start of a loop by 1, with its end | 317, now 381 | | | |
| ... by another step | 906, now 386 | | | |
| ... with a float bound or step | | 909, now 639 | 909 | **645** |
| `math.floor`, `math.abs` | 532, 534 | 546, 532 | | |
| `math.max`, `math.fmod` | 676, 1,697 | 677, 1,690 | 694, 1,728 | 694, 1,728 |

**How often they are mixed**, in percent of all register instructions [S]. The libraries are the 28 of `src/DevTools/Libraries` (on `batch/2026-12-25-a`) with their
own tests, 2.0 billion instructions, both language versions together; a Lua 5.2 chunk has none of these instructions and only makes the shares smaller:

| | Nine games | 28 libraries |
|---|---:|---:|
| `<`, `<=` | 2.60 | 0.001 |
| `+` `-` `*` | 1.36 | 0.47 |
| `/` | 0 | 1.03 |
| `%` | 0.30 | 0.54 |
| `//`, `^`, `==`, bits | 0 | 0.000 |

So `<` and `<=` pay in games, `/` and `%` in libraries. `==`, `^`, keys, loops and the library functions are near the cost of their pure forms or are never mixed: left alone.
`-x` of an integer is rare and was one branch.

**How, in the first version.** What is in the engine now is [version b below](#as-unity-code). The four comparisons leave to one place in the loop instead of four copies of the slow path. It converts both numbers to floats. If those differ, their
order is the answer: the float nearest to an integer never lands on the other side of a float, so the rounding can hide a difference but not turn it around. Only when both
come out equal does the exact `NumberLess` or `NumberLessEq` decide (2^53 + 1 against 2^53, `math.maxinteger` against 2^63). A nan is equal to nothing and less than nothing.
**This needs nothing from the compiler**: a constant marked as "exactly a float" would save little more than the conversion of one integer [U], and need more
instructions in the loop.

`+ - * / % //` of two numbers that are not both integers go to one small method. Both helpers stay outside the loop's method, with their type tests. Written into it,
their variables cost calls of functions 2%.

**.NET's compiler needs a look of its own** [S]. With the type tests in the loop it stopped inlining `RegisterCodeOf`, which every call runs, and `pcall_ok` took 1.09 and
`while_loop` 1.05 of the time, where NativeAOT showed 1.00 and 1.01. That method is marked for inlining now. `DOTNET_JitDisasm=RegisterLoop` shows the calls that are left.

**What it brings** [S]. Time: x64, the base twice as often as the new build. NativeAOT: 9 rounds of 7; .NET 10 without tiers: 8 rounds of 10.

| | NativeAOT: instructions | best time | median | base against itself | .NET: best time | base against itself |
|---|---:|---:|---:|---:|---:|---:|
| `game_entities` | 0.823 | 0.755 | 0.749 | 0.986 | 0.766 | 1.000 |
| `game_particles` | 0.828 | 0.822 | 0.815 | 0.973 | 0.862 | 0.994 |
| `game_results` | 0.870 | 0.806 | 0.798 | 0.995 | 0.871 | 0.993 |
| `game_vectors` | 0.947 | 0.937 | 0.941 | 0.997 | 0.967 | 1.013 |
| The other five | 0.998 to 1.003 | 0.985 to 1.010 | 0.988 to 1.005 | 0.998 to 1.025 | 0.959 to 1.011 | 0.985 to 1.034 |
| **Nine games** | **0.938** | **0.920** | **0.914** | | | |

The other loops take 0.997 of the instructions; the worst are `while_loop` with 1.014, `method_get` with 1.012 and `meta_lt` with 1.011. On .NET seven of them were timed: 0.98 to
1.01, but `pcall_ok` 1.03. A negative integer in `%` or `//` costs 19 instructions more than before. The DLL grows by 512 bytes.

### After `perf/register-numbers`

Another session wrote the comparisons and the start of integer loops by 1 at the same time (`94d17653`). Both are joined here. Its comparisons cost the same (`<` within 5 instructions, `<=` 7
fewer) and stand in the loop four times; the one place of this branch stays. Of the loop start came this [S]:

- The nine games start 1,301 loops, all by 1. Of the 7.6 million that the libraries start, 38% have another step, one has a float bound.
- A loop by another step still went through the stack code, 906 instructions with its end. Now `ForIntegers` starts every loop over integers in place, and `ForPrep` all others, for both engines.
  Neither is in the loop's method, so a loop by 1 costs 64 more than in `94d17653` and every other case 260 to 520 less. The method is smaller for it: 632 bytes of frame on .NET instead of 728.
- `94d17653` alone also loses the inlining of `RegisterCodeOf` on .NET, but no call got slower there: `pcall_ok` takes 0.955 of the batch's time, on this branch 0.972. So the loss
  is a reason to measure, not a cost by itself. `VmLoops/inlining.py` shows it, and `quick-check.sh` runs that.

Time as NativeAOT code against `batch/2026-12-25-a` (`ce71c4a8`), best of 9 rounds of 7. `94d17653` against itself: 0.988 to 1.012.

| | `94d17653` | this branch |
|---|---:|---:|
| `game_behaviour` | 0.698 | 0.719 |
| `game_entities` | 0.778 | 0.766 |
| `game_particles` | 0.808 | 0.774 |
| `game_events` | 0.819 | 0.814 |
| `game_results` | 0.929 | 0.856 |
| `game_vectors` | 0.967 | 0.952 |
| `game_path`, `game_inventory`, `game_parse` | 0.987 to 1.007 | 0.988 to 0.998 |
| **Nine games** | **0.880** | **0.867** |

The other loops take 0.991 of the instructions of `94d17653`, the worst 1.008. One thing got slower, on .NET only: an iteration of `while_loop` takes 7.4 ns instead of 6.8.

### As Unity code

The lead session timed both branches as IL2CPP code: Unity 6000.0, x64, incremental collector, best of 20 rounds in turn, against `ce71c4a8` [S]. There the shared place
and its helper lose to the four copies: 0.917 for the nine games, 0.889 for `94d17653`. `game_results` 0.935 against 0.871, `game_behaviour` 0.916 against 0.832. The likely reason: `NoInlining`,
right for .NET and NativeAOT, stays a call in il2cpp's code [U].

Three versions followed, 15 rounds, against `d5fe8041` [S]:

| | | Nine games | Text programs |
|---|---|---:|---:|
| the base against itself | | 1.002 | 1.003 |
| a, `dc88aeff` | the short start of loops by 1 back in the loop | 0.973 | 1.007 |
| **b, `b467f7c0`** | a, and `NumberLess` or `NumberLessEq` in each of the four comparisons | **0.968** | **0.996** |
| c, `23b7125a` | the places of b, with the comparison of floats, and the helpers inlined by force on IL2CPP | 0.970 | 1.000 |

One game moves by up to 1.9% in the base against itself, so under 2% on a game and under 0.5% on the mean is noise. **b is in the engine**: `game_behaviour` 0.929, `game_particles` 0.942,
`game_path` 0.954, `game_events` 0.988, `game_parse` 1.000. b and c are the same within the noise, and b has less code. As NativeAOT code the three
differ by 0.5% on the games, and b makes calls 2% dearer: **what NativeAOT says of a helper does not hold for Unity.**

Proof of b on `batch/2026-12-25-c`: 40,000 runs of programs of the kind `mixed` and 20,000 of all kinds, half of them on each engine, equal to Lua 5.5.1; 2,000 programs on the build that moves the
stack; the unit suite as NativeAOT code.

**The stack engine** has no such path. Its fused instructions for Lua 5.5 handle mixed numbers already (`FusedNumberOp`): 15 to 65 instructions more than two of one kind [S]. Unchanged.

**Proof.** Two unit tests: every pair of 26 numbers around 0, 2^53, 2^63, inf and nan gives the same on both engines, and a mixed operation leaves no operand for the
stack code (this one fails without the change). Random programs: `numbers.py` has a kind `mixed`, an integer and a float next to each other, 40,000 programs equal to Lua 5.5.1 on both
engines, and 10,000 of it and the older kinds; Lua 5.2, `quick.sh` on both engines; the build that moves the stack, 2,000.

## What was not done

The instructions for known numbers by hand; IL2CPP, ARM64 and Mono for both parts; games larger than the nine. A larger game could have more arithmetic on locals; its numbers still come from fields.

## Again

Commands: [KnownNumbers](../../src/DevTools/Research/KnownNumbers/README.md).
