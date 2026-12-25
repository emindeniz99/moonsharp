# Register VM, second look

Date: 2026-12-24. Branch `spike/register-vm-2` (a prototype, not for merging), compared with the stack VM of `a14a943`:
fused instructions, inline caches, arguments in place ([2026-12-24-vm-instructions.md](2026-12-24-vm-instructions.md)).
It replaces the October prototype ([register-vm-spike.md](register-vm-spike.md)).

Every statement was measured or tested here unless it says otherwise.

## The answer

1. **Yes, registers are still worth it, and for whole programs, not only for loops.** The nine game programs take 0.63 of the time on Mono,
   0.70 as a NativeAOT program and 0.76 on .NET 8. The seven numeric loops of October take 0.58, 0.60 and 0.63.
2. The gain is smaller than in October (0.39 to 0.66 on loops and calls), because the stack VM took over what it could.
3. All of Lua runs as register code now: every function of the corpus scripts, `TestMore` and the benchmark loops.
4. **For whom:** scripts that compute, call their own functions and use fields. Scripts that spend their time in the library or in C# gain 0 to 10%,
   and callbacks from C#, coroutine switches and `__call` run up to 10% more instructions.
5. **It costs now** 61 KB of DLL (+12%), 108 KB as native code (+3.7%), 11% of the time of `load` and 18% more memory per chunk, because both
   kinds of code exist.
6. **Finished,** with the stack code gone, the DLL would be about as large as today, and a chunk would keep about 43% of the memory (computed).
7. What is left is mostly the debugger and the dump format: roughly 1,500 lines, beside the 3,100 that exist.
8. **There is a cheap step before it, for memory and not for speed:** the stack VM with its code in 32-byte structs without references. A chunk keeps
   half of the memory, a full garbage collection with 200 large chunks loaded takes a tenth of the time, speed is that of today or a
   little better, `load` takes 4% longer, and the DLL grows by 2.5 KB. It is finished and tested: `docs/research/2026-12-24-struct-code.patch` on `spike/register-vm-2`.
9. Against that step registers still take 0.64 of the time of the game programs on Mono and 0.70 as a NativeAOT program.
10. **As IL2CPP code** (Linux x64, no engine) the game programs take 0.66 of the time and the loops 0.65, for 2.7% more program. Below the 0.8 that I would
    ask for. Recommendation: take the struct code, then build the register VM on top of it. ARM64 is not measured; a run is prepared
    (`arm64-bench.yml`) and has not been started.

## Speed

Time per operation, the best round, and register code / today's stack code: below 1 is faster. 14 rounds on Mono 6.8, 24 on NativeAOT
and on .NET 8 (10 for the numeric loops), each with a second process of the base. "x86" is the ratio of the x86-64
instructions that callgrind counts.

**The game programs**

| Loop | Mono ns | Mono | NativeAOT ns | NativeAOT | .NET 8 ns | .NET 8 | x86, Mono | x86, .NET 8 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| `game_entities` | 17,238 to 9,147 | 0.53 | 12,181 to 7,443 | 0.61 | 9,961 to 6,401 | 0.64 | 0.61 | 0.59 |
| `game_vectors` | 1,765 to 1,359 | 0.77 | 1,473 to 1,171 | 0.79 | 1,297 to 1,138 | 0.88 | 0.76 | 0.74 |
| `game_particles` | 11,311 to 6,639 | 0.59 | 8,592 to 6,397 | 0.74 | 7,547 to 5,609 | 0.74 | 0.62 | 0.60 |
| `game_path` | 277,217 to 173,154 | 0.62 | 231,155 to 160,431 | 0.69 | 211,632 to 151,416 | 0.72 | 0.66 | 0.65 |
| `game_events` | 1,430 to 723.2 | 0.51 | 1,086 to 583.8 | 0.54 | 861.1 to 552.7 | 0.64 | 0.55 | 0.57 |
| `game_inventory` | 18,097 to 13,409 | 0.74 | 12,275 to 10,147 | 0.83 | 11,238 to 9,697 | 0.86 | 0.80 | 0.75 |
| `game_results` | 423.2 to 256.0 | 0.60 | 322.0 to 215.5 | 0.67 | 272.4 to 212.2 | 0.78 | 0.62 | 0.61 |
| `game_behaviour` | 1,178 to 566.0 | 0.48 | 858.2 to 465.6 | 0.54 | 659.0 to 480.1 | 0.73 | 0.55 | 0.57 |
| `game_parse` | 5,499 to 4,986 | 0.91 | 3,765 to 3,574 | 0.95 | 3,316 to 3,048 | 0.92 | 0.92 | 0.93 |
| **Geometric mean** | | **0.63** | | **0.70** | | **0.76** | **0.67** | **0.66** |
| Two processes of the base | | 0.98 to 1.02 | | 0.97 to 1.03 | | 0.98 to 1.07 | | |

**The seven loops of the October note**

| Loop | Mono ns | Mono | NativeAOT ns | NativeAOT | .NET 8 ns | .NET 8 | x86, Mono | x86, .NET 8 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| `empty_loop` | 8.4 to 6.8 | 0.80 | 5.7 to 4.2 | 0.73 | 5.0 to 4.1 | 0.83 | 0.71 | 0.71 |
| `int_math` | 40.8 to 21.0 | 0.51 | 26.9 to 18.1 | 0.67 | 22.4 to 19.4 | 0.87 | 0.61 | 0.53 |
| `float_math` | 74.5 to 36.0 | 0.48 | 46.9 to 26.2 | 0.56 | 47.3 to 24.8 | 0.52 | 0.59 | 0.50 |
| `function_call` | 87.8 to 54.9 | 0.63 | 78.5 to 43.3 | 0.55 | 73.2 to 41.5 | 0.57 | 0.54 | 0.54 |
| `fib_recursive` | 40,150 to 24,742 | 0.62 | 31,804 to 19,605 | 0.62 | 30,508 to 18,605 | 0.61 | 0.57 | 0.57 |
| `numeric_loop` | 341,039 to 210,333 | 0.62 | 230,914 to 138,279 | 0.60 | 200,539 to 133,483 | 0.67 | 0.64 | 0.59 |
| `nbody` | 8,985 to 4,150 | 0.46 | 6,428 to 3,217 | 0.50 | 6,308 to 2,984 | 0.47 | 0.52 | 0.49 |
| **Geometric mean** | | **0.58** | | **0.60** | | **0.63** | **0.59** | **0.56** |
| Two processes of the base | | 0.95 to 1.04 | | 0.95 to 1.03 | | 0.98 to 1.06 | | |

`game_parse` spends its time in `string.gmatch`, `game_inventory` and `game_path` a part of it in new tables. No VM
changes those.

Over all 91 loops of VmLoops the x86 instructions are 0.78 (Mono) and 0.75 (.NET 8). More instructions than the stack VM, by more than 2% on
either runtime:

| Loop | Mono | .NET 8 | Why |
|---|---:|---:|---|
| `coro_create`, `coro_resume`, `coro_switch` | 1.05 to 1.11 | 1.04 to 1.07 | A switch leaves and enters one more method |
| `meta_call` | 1.09 | 1.10 | `__call` moves its arguments, then the function starts through the general way |
| `tsort_cmp100` | 1.09 | 1.03 | One callback from C# per comparison |
| `pcall_err` | 1.06 | 1.03 | The error is made by the stack code's method |
| `str_len`, `str_byte_char` | 1.04, 1.05 | 0.97, 0.94 | A result of a library function is stored a second time |

## Struct code on the stack VM

The missing control: the same opcodes and the same stack, with only the storage of the code changed. An instruction is 32 bytes: two
opcodes, five integers, a slot, and an index into an array of constants, field accesses, symbols or names. The source location is an
integer in an array beside it. Nothing in it is a reference. The compiler writes these structs; there is no object per instruction any more.

| | Today | Struct code | Register VM |
|---|---:|---:|---:|
| Game programs, time on Mono (12 rounds) | 1 | 0.96 | 0.62 |
| The same as a NativeAOT program (14 rounds) | 1 | 0.99 | 0.70 |
| Numeric loops, time on Mono (8 rounds) | 1 | 1.00 | 0.58 |
| The same as a NativeAOT program (12 rounds) | 1 | 0.97 | 0.59 |
| Game programs, x86 instructions, Mono, NativeAOT, .NET 8 | 1 | 0.98, 1.00, 0.99 | 0.67, not counted, 0.66 |
| `ops.lua`, 147 functions: memory it keeps, .NET 8 | 879 KB | 471 KB | 1,034 KB |
| The same, Mono | 944 KB | 496 KB | 1,067 KB |
| Memory per function (that divided by 147), .NET 8 | 6.0 KB | 3.2 KB | 7.0 KB |
| Full collection with 200 copies loaded, .NET 8 | 129 ms | 14 ms | 152 ms |
| The same, Mono | 93 ms | 16 ms | 106 ms |
| `load` of `ops.lua`, .NET 8 | 1,618 µs | 1,684 µs | 1,941 µs |
| The same, Mono | 3,344 µs | 3,488 µs | 3,844 µs |
| DLL | 501,248 | 503,808 | 562,688 |
| MoonSharp's share of a NativeAOT program | 2,905,000 | 2,930,456 | 3,012,792 |

(Best time over the best time of the base. A second process of the base gives 1.00 in each of the four rows, single loops 0.97 to 1.04. The middle of the
ratios of each round is within 0.02 of these. .NET times were too noisy that hour. The collectors are .NET's without the concurrent mode and Mono's SGen.
Unity has the Boehm collector, which was not measured; it also has to visit every object.)

**Garbage per operation is the same in all three** for every game program, from 0.2 to 99,390 bytes, except `game_parse`: 2,136 bytes,
2,008 with registers.

It passes everything that today's VM passes: the unit suite on .NET 8 (1515), as a NativeAOT program (1510), on Mono and in the embedded runner without a
failure, the corpus in its three modes, 72,000 random programs with the output of today's VM. Dumps of 21 files are the same byte for byte.

What it took to be as fast: the first version ran 4% more instructions than today as a NativeAOT program. Three changes removed them: integer constants
in the instruction itself, one local variable less in the loop, and a frame that no longer stores the location of its call and the names of its
locals, which only errors and the debugger ask for. Calls are 3% (Mono) to 13% (NativeAOT) faster for it.

The register VM of this note has the instruction objects of today's VM behind it. On top of struct code it would keep less, about 0.6 MB for
`ops.lua` (computed), until the stack code goes.

## Where the gain comes from

October's note guessed: cheaper operands, because an instruction is a struct with integers and constants stand in an array.
**That guess was wrong for today's stack VM.** Two small prototypes on the stack VM test it
(`docs/research/2026-12-24-struct-instructions.patch` on `spike/register-vm-2`, against `a14a943`; the unit suite passes with
the first one, 1515 of 1515, and was not run with the second):

| Change to the stack VM | Numeric loops, Mono | Game programs, Mono | Game programs, .NET 8 | DLL |
|---|---:|---:|---:|---:|
| Struct array, integer operands, constants inside | 1.01 | 1.01 | 1.02 | +0.5 KB |
| The same and one opcode for each combination of operands (`+ - *` and comparisons) | 0.87 | 0.97 | 1.01 | +38 KB |
| Register code, for comparison | 0.58 | 0.63 | 0.76 | +61 KB |

(Best of 8 rounds on Mono, 4 on .NET 8. The struct array runs 2 to 3% more x86 instructions on Mono and as many as before on .NET.)

(These two kept the instruction objects beside the structs, so they say nothing about memory.)

So the layout of an instruction is worth nothing for speed. One opcode per combination helps arithmetic only. What is left is what
registers are: every operand has a fixed place, so no instruction asks where its operands are, moves the top of the stack
or clears a slot, and a value goes from a call, a table or an operation straight to its variable. Doing that on the stack VM
takes the stack depth at compile time, which is register code by another name.

A call between two register functions stays in the loop, copies no argument and writes the result once, into the variable that
wants it. That is most of the gain in `function_call`, `fib_recursive` and the method programs.

## What the prototype does

- **All of Lua.** Every function of the corpus scripts (15), of `TestMore` (495) and of the VmLoops cases (147) has register
  code. In October it was 20% and 65%. What still falls back, as a whole function: `t[a, b]` on a userdata, `Script.LoadFunction`
  with an environment, `{ f(), x = g() }` when the call is last and gives several values, more than 120 arguments, more than
  100 nested levels, more than 8,000 registers or 32,767 instructions.
- **One frame layout.** Since the parameters are the first locals of the stack code, a register is the slot that the stack
  code gives the local, and a loop keeps its state where the stack code does. Between two statements a register frame *is* a stack frame.
  A debugger that attaches in the middle goes on in the stack code at the next statement, by changing one address.
- **8 bytes per instruction**, and 4 for the address of the stack instruction it stands for. That one number gives the source position, the
  variable names of error messages, the names of `debug.getinfo` and the inline cache, which both kinds of code share.
- **Slow paths are the stack VM's.** A metamethod, a coercion or a call into C# runs the method that exists, with the
  operands pushed above the frame.
- **Coroutines** run register code. A yield leaves the loop with an address, as every call into other code does.
  `AutoYieldCounter` works at every instruction.

`ScriptOptions.RegisterVm` turns it off per `Script`.

## What it costs today, with both VMs in the DLL

| | Stack VM | Both, register code off | Both, on |
|---|---:|---:|---:|
| DLL, netstandard2.0 Release | 501,248 | | 562,688 (+12.3%) |
| The same, gzip -9 | 213,208 | | 231,007 (+8.3%) |
| MoonSharp's share of a NativeAOT program | 2,905,000 | | 3,012,792 (+3.7%) |
| The same, gzip -9 | 1,352,893 | | 1,410,119 (+4.2%) |
| `load` of `ops.lua` (147 functions), .NET 8 | 1,680 µs | 1,640 µs | 1,870 µs (+11%) |
| The same, Mono | 3,403 µs | 3,383 µs | 3,782 µs (+11%) |
| Memory that the chunk keeps, .NET 8 | 879 KB | 931 KB | 1,033 KB (+18%) |
| The same, Mono | 944 KB | 949 KB | 1,067 KB (+13%) |

The five corpus scripts, 1 to 4 functions each, take 4 to 31% longer to load on .NET 8 and 9 to 13% on Mono, apart from one whose times were noise.
They keep 16 to 18% more memory. The best of 1,200 loads each.
Register code is about 700 bytes per function. The 52 KB with register code off are fields that the prototype adds to each instruction and symbol.

Of the 879 KB that `ops.lua` keeps on .NET, about 610 KB are its 5,861 stack instructions (objects of 88 bytes, and two
references each). Its register code, 2,871 instructions with constants, scopes and statements, takes about 105 KB. Without the
stack code a chunk would keep about 43% of what it keeps today (computed, not measured).

## Is it correct

- 22,535 different random programs of [Lua52/programs](../../src/DevTools/Research/Lua52/README.md) print the same with register code
  and without on the final code: results, error texts, names and positions. An earlier run found one bug, the order of evaluation of `t.x = a, b`.
- `RegisterVmSpikeTests` runs about 34,000 sources both ways: operators on every kind of value, lists in every place
  that takes one, logic, constructors, closures, loops, coroutines, metamethods, errors.
- The unit suite passes with register code on: 1529 of 1529 on .NET 8 (1515 and 14 new ones, 2 skipped), 1522 of 1522 as a NativeAOT program, no failure on Mono 6.8
  (1366 passed, 93 skipped) and in the embedded runner, which compiles the sources as Unity does (1456 passed, 3 skipped). The corpus passes in its
  three modes, 259 of 259 each, limits included.

Six tests turn register code off, and each is a difference that a host or a maintainer would see:

| Tests | Why |
|---|---|
| 4 that count instructions (`CompilerFusionTests`, `ProcessorLoop_AutoYieldCountsEveryInstruction`) | Register code runs fewer |
| `ProcessorLoop_LeavesNoObjectInAFreeSlot` | A register keeps its last value until it is used again. All are cleared when the call from C# returns, so inside one long call an object can live longer than today |
| `CallPath_ArgumentReadersAndReturnWithoutDynValues` | In `f(none(), 1)`, with `none` returning nothing, a C# function gets nil. The stack VM passes `Void`; Lua passes nil |

`AllocationBudget_ProtectedCallWithNewMessageHandler` allows 8 bytes more, for a field in each closure.

## What a full move would take

"Full" means that the stack code goes away. The sizes are of the prototype (lines of C#, with comments) or estimates.

| Part | State | What is left | Lines |
|---|---|---|---:|
| Compiler | 1,410 lines, all of Lua | The fallbacks above. Positions and names of its own instead of the stack instruction's address | 200 |
| Loop | 1,670 lines | The shared methods (`ExecIndex` and others) with register operands instead of a push | 400 to 600 changed |
| Error names | Borrowed | Lua's `getobjname` over register code; `FindProducer` goes | 150 |
| Coroutines | Done | Nothing | 0 |
| Instruction limits | Work, lower counts | New expected counts in the tests and the corpus's limits suite, a line in MIGRATING | small |
| Debugger | Leaves to the stack code | The owner wants it on register code (ROADMAP, 2026-10-29): stops at statements, which the statement table has; steps inside one need its position per instruction. The address that `IDebugger` gets changes its meaning | 300 to 500 |
| Dump format | Dumps hold stack code and run on the stack VM, without register code | A new format. Old dumps are refused, as after earlier format changes, or translated from stack to register code (500 lines more) | 300 |
| Memory limit | The branch that adds one was not pushed yet, so not tried | Tables, strings and closures come from the same constructors and methods. The value stack grows through the same method. New places that allocate: none | small |
| `string.dump`, `debug` library, Hardwire, source generator | Work | Nothing | 0 |

The parts that would go away (loop, fusion, `Compile` methods, bytecode and dump) are 24 KB of IL. The register parts are
24 KB. So the DLL ends near its size of today, and is 61 KB larger while both exist.

**The risk is in the middle.** While both exist, every change to the language runs twice, and each kind of code has bugs of
its own. Coming from there, the order would be: register code on by default with the stack code behind it, the debugger, the dump format,
then remove the stack code. The whole-function fallback and the comparison with the stack code hold until the last step.

## IL2CPP

The owner decided on 2026-10-29 to wait for a real IL2CPP player. This is the nearest thing without a licence: `il2cpp.sh` builds both VMs with
Unity's own linker, il2cpp and libil2cpp and runs them without the engine ([UnityLocal/README.md](../../src/DevTools/Research/UnityLocal/README.md)).
The lead session of this work ran it with Unity 6000.0.85f1 on Linux x64, stripping Minimal, `42ef7c5d` against `a14a943`, 9 rounds on a core of its own.
The numbers are as it reported them; this session has not seen the raw files.

| Loop | Register / stack |
|---|---:|
| `game_entities` | 0.55 |
| `game_vectors` | 1.00 |
| `game_particles` | 0.60 |
| `game_path` | 0.66 |
| `game_events` | 0.47 |
| `game_inventory` | 0.87 |
| `game_results` | 0.62 |
| `game_behaviour` | 0.48 |
| `game_parse` | 0.92 |
| **Game programs, geometric mean** | **0.66** |
| `empty_loop` | 0.81 |
| `int_math` | 0.73 |
| `float_math` | 0.61 |
| `function_call` | 0.62 |
| `fib_recursive` | 0.62 |
| `numeric_loop` | 0.71 |
| `nbody` | 0.52 |
| **Numeric loops, geometric mean** | **0.65** |
| Two processes of the base | 0.99 to 1.03 |

An earlier run of 2 rounds gave 0.67 and 0.65. The program grows from 13,101,816 to 13,456,344 bytes (+2.7%; gzip -9 +97 KB) and `global-metadata.dat` by
12,468 bytes.

So NativeAOT (0.70 and 0.60) was a fair stand-in. One row was not: `game_vectors` gains nothing (1.00, against 0.77 on Mono and 0.79 as a NativeAOT program).
The lead's instruction counts say why: without the marking of Unity's collector registers take 0.81 of its instructions, and the marking grew by 54%,
because both kinds of code are loaded: with this program alone the row is 0.82 of the instructions, marking included ([2026-12-24-register-engine-plan.md](2026-12-24-register-engine-plan.md)). It was not measured with the struct code, on ARM or in an engine.

To run it again:

```sh
src/DevTools/Research/RegisterVm/il2cpp.sh <Unity>/Editor/Data /tmp/regvm          # about an hour with 2 jobs
APPS=1 src/DevTools/Research/RegisterVm/il2cpp.sh <Unity>/Editor/Data /tmp/regvm   # measure again
```

### What the C++ of the loop does

Branch `perf/register-il2cpp`, from `feat/register-vm-lua55` 98e70a8f: Unity 6000.0's il2cpp, clang 18, x64, `VmLoops` with Lua 5.5, no other objects in the heap unless said [S].

- **It does nearly what .NET does.** Register code needs 0.70 of the instructions of stack code in the nine games (.NET 0.67), and 0.68 to 0.70 of the time in four link
  orders without the incremental collector, 0.68 with it. The commit before Lua 5.5, 99248545, had 0.62 to 0.65; a first measurement elsewhere said 0.83, which did not come back here.
- **Clearing at the entry is nothing:** three `CodeInstruction`, 96 bytes. An instruction of register code takes 72 to 104 of the processor, 28 of them to fetch it.
- **`pc` was in memory.** `RegisterFinish(p, bp, ref pc, ref open)` gave its address away, so each instruction stored it and the next one waited for it, on .NET and Mono too. Now the call gets
  copies. On ARM64 without the incremental collector `pc` is in a register and those two accesses are gone (read in the code, not timed). With it, Unity's default, and on x64 clang has
  too few registers and still puts it on the stack: [below](#the-loop-with-lua-55-on-arm64).
- **A cast to a class that is not sealed** takes ten instructions and four reads; `Table` and `Closure` are sealed now. And the check of a stored value's owner asked for an interface, which is a search in
  il2cpp, also for strings: `game_inventory` 0.92 of the instructions.
- All of it: the nine games 0.91 to 1.005 of the time in four orders, 0.96 on average; 0.98 with the incremental collector. Instructions on Mono 0.985, on .NET 8 0.999, with register code off 0.997 and 0.999.
- **`game_parse` gains little because it is the library:** 0.96 of the instructions. Of its 42,000, the loop has 5,000; patterns, `tonumber`, strings and the call of C# functions are the rest and the same in both engines.
- **The collector does not mark more because of registers.** With these small programs alone in the heap there were 25% more collections for the same allocations. With 7 MB of other objects it is the other way round: 32 collections
  with stack code and 17 with register code in `game_inventory`, 40 and 22 in `game_vectors`. A collection is 3 to 8% longer.

## Lessons

- **Measure the reason, not only the result.** October's reason (cheap operands) would have led to a struct array on the stack VM. It took an
  hour to build and gains no speed.
- **Ask what else a change is good for.** The first struct array kept the old objects and looked useless. Without them it halves the memory.
- **Store numbers in place.** `slot = LuaValue.FromNumber(x)` makes a loop on Mono 1.3 to 1.4 times slower than setting the three fields,
  with fewer instructions. The October prototype lost to today's stack VM on Mono for that reason alone.
- This machine had slow phases of minutes, 1.8 times slower, also with nothing else running here. A pair of runs in one of them
  differs by 40%. `aba.sh` runs the base twice in every round and can add rounds from another time; the best of all agree to 1 to 7%.
- .NET needs a core for its compiler thread. Pinned to one core, a loop stays in slow code for the whole run.
  `ab.sh` sets `DOTNET_TC_CallCountingDelayMs=0` now, so that the fast code is there before the first measurement.
- `count.sh` includes a fixed part of 1.5 to 10 million instructions per case. At its default scale of 0.04 that pulls ratios
  towards 1. The tables here use 1 and 0.3.

### The loop with Lua 5.5 on ARM64

[C] Since Lua 5.5 the loop has 103 instructions instead of 73, and on x64 the register engine took 5 to 10% more time for 2% more instructions. On ARM64 it
hardly costs anything: 17 small loops, `99248545` against `9c429441`, clang 18 for ARM64, counted under qemu with
[arm64.py](../../src/DevTools/Research/VmLoops/arm64.py), what `RegisterLoop` does itself. Not timed: no ARM64 machine here has Unity's il2cpp.

| Against `99248545` | Instructions | Memory accesses |
|---|---:|---:|
| incremental collector on, scripts in Lua 5.2 | 1.001 | 1.034 |
| incremental collector on, scripts in Lua 5.5 | 1.006 | 1.104 |
| off, Lua 5.2 | 0.975 | 0.998 |
| off, Lua 5.5 | 0.991 | 1.086 |

- **The size of the loop is not what puts variables on the stack.** With the incremental collector the fetch of an instruction reads four of them in the old loop
  (`debug`, `pc` and two more) and five in the new one, and writes `pc` in both. Nearly each case calls the write barrier, about 12 variables live across
  those calls, and ARM64 keeps ten registers in a call. Without the collector's barriers the new loop reads four and writes none.
- So moving the rare cases of Lua 5.5 out of the loop would at best bring back the old loop, with the same write. Not done.
- **Fewer variables did not help.** Without `resume`, collector off, clang put another variable on the stack, and written again: three writes per
  iteration of the addition loop instead of none. Without `resume` and `upvalues`, collector on, the fetch reads five as before. Both dropped.
- What Lua 5.5 adds in memory accesses is mostly the loop: a `for` over integers counts its iterations in a register of its own, four accesses more.

## Calls between C# and Lua

[C] Measured with [ClrCalls](../../src/DevTools/Research/ClrCalls/README.md): 98 loops over the kinds of call, Lua 5.5, generated bindings.
Register code makes the loop faster, and such a call spends its time outside the loop. So at first it gained nothing. "Before" is
`a86bd012`; register code against stack code, geometric means:

| | Before | After |
|---|---:|---:|
| NativeAOT, time | 0.988 | 0.954 |
| .NET 8, time | 0.992 | 0.968 |
| Mono, instructions, generated bindings | 0.991 | 0.969 |
| Mono, instructions, reflection | 0.997 | 0.985 |

What games run most, NativeAOT, nanoseconds per call:

| | Stack | Register, before | Register, after |
|---|---:|---:|---:|
| C# calls a Lua function: `Action`, no argument | 56.8 | 55.1 | 48.5 |
| C# calls a Lua function: `Action`, one number | 90.4 | 87.6 | 78.9 |
| C# calls a Lua function: `Func`, two `int`s and an `int` back | 106.6 | 104.3 | 96.9 |
| Lua calls a method with an `int` | 93.1 | 91.9 | 87.3 |
| Lua calls a method with an object | 103.1 | 100.7 | 97.3 |
| Lua reads an `int` property | 73.3 | 72.0 | 66.9 |
| A C# event with a Lua handler | 81.1 | 77.9 | 70.8 |

Where the instructions went (Mono's profile):

- **The result of every C# call and member** went through `RegisterFinish`, which handles every kind of instruction and clears room for
  its copies at each entry: 125 instructions. `RegisterFinishCall` does a call that wants no result or one; `RegisterMember` reads a member straight
  into its register: 107 fewer per member.
- **A Lua function that gets more arguments than it takes**, as an event handler that ignores them, made the end of the call clear and
  search the frames: 155 instructions. The extra arguments are dropped at the start now.
- **The start of a call from C#** looked up the same fields several times: 19 instructions.

What still costs more than on the stack, on NativeAOT: `a.b == c` with objects (1.10), writes of a property that is not a number (1.05 to
1.09), `Obj.Static()` (1.05). In Mono's instructions also a call from C# of a function that does nothing, with no or one argument (1.03 and
1.04). The other loops and the game programs of VmLoops stay as they were (0.997 and 0.998), but for `select(i, ...)` in a loop (1.03).
Tried and dropped: a separate path for functions without `...` in `RegisterStart` (7 instructions), the quick finish for every
instruction with one result (games 1.005), and the pops of
`Processing_LoopValue` out of line (1).

The times are the least of 14 (NativeAOT) and 7 (.NET) runs in turns. A single run can be off by a factor of two on this machine: the first
one here said that register code took 1.7 times as long.

### The same as IL2CPP code

[C] 2026-12-24, `9c429441` (before) and `e7f1517b` (after): Unity 6000.0's il2cpp with the incremental collector, Unity's default; clang 18, x64, 4 cores,
Lua 5.5, generated bindings. Least CPU time of 70 (calls) and 60 (games) runs in 14 and 12 rounds, all variants in turns, in each of four link orders;
geometric means over the orders.

| Register against stack code | Before | After | After, by link order |
|---|---:|---:|---|
| 97 loops of ClrCalls | 0.992 | 0.974 | 0.971, 0.981, 0.974, 0.970 |
| the 13 in which C# calls Lua | 0.998 | 0.986 | |
| the other 84 | 0.992 | 0.972 | |
| nine games of VmLoops | 0.721 | 0.728 | 0.727, 0.736, 0.726, 0.721 |

The change itself, after against before: register code 0.985 in the calls and 1.004 in the games, stack code 1.004 and 0.995.

So the gain is there and about half of NativeAOT's (0.988 to 0.954). Nanoseconds, least of all runs, mean of the four orders:

| | Stack | Register, before | Register, after |
|---|---:|---:|---:|
| C# calls a Lua function: `Action`, no argument | 158 | 155 | 155 |
| C# calls a Lua function: `Action`, one number | 191 | 189 | 186 |
| C# calls a Lua function: `Func`, two `int`s and an `int` back | 208 | 206 | 202 |
| Lua calls a method with an `int` | 193 | 195 | 184 |
| Lua calls a method with an object | 240 | 244 | 232 |
| Lua reads an `int` property | 203 | 200 | 188 |
| A C# event with a Lua handler | 173 | 172 | 170 |

Four of the 97 loops take more than 1.05 of the time of stack code, in every link order. The instructions are the slope between two numbers of
operations, counted with `steps.sh`:

| | Time, stack | Register | | Instructions |
|---|---:|---:|---:|---:|
| `Obj.Static2(i, 2)` | 260 | 282 | 1.09 | 1.06 |
| `Obj.Static0()` | 213 | 229 | 1.07 | 1.06 |
| `x = o.Thing == item` | 676 | 716 | 1.06 | 1.08 |
| `new_struct` | | | 1.05 | not counted |

`Obj.Static0()` and `o.Thing` pay for a question: `ExecIndex` asks `IsMethodCall` for each member that it reads, and there `StackAddress` searches the frames for
the stack instruction, 70 instructions instead of 20. The register instruction knows the answer: only that of `o:f()` reads a method to call it. [S]

The first 7 rounds alone gave 1.012 before and 0.964 after, with single loops off by up to 1.9 in one order: something else ran on the machine. One of 20
values moved by more than a fifth between the two series. Four link orders that agree are the sign that it is quiet.
### Members and comparisons of objects

[C] The next step, from `e7f1517b`, with two more loops (a Lua function that C# calls with an `int`, a `float` and a string): 100 loops,
register code against stack code, as NativeAOT code 0.978 before and 0.898 after, on .NET 8 0.978 and 0.888. NativeAOT, nanoseconds:

| | Stack, before | Register, before | Stack, after | Register, after |
|---|---:|---:|---:|---:|
| `o.Thing == item`, two objects | 274.0 | 307.2 | 146.0 | 117.2 |
| `o.Text = str` | 78.0 | 81.3 | 74.2 | 57.6 |
| `o.Position = v`, a struct | 78.9 | 85.8 | 81.5 | 61.3 |
| `o.Int = i` | 77.2 | 73.5 | 78.5 | 50.3 |
| `x = o.Int` | 68.1 | 67.9 | 70.3 | 48.8 |
| `x = o.Position.x` | 183.5 | 196.4 | 187.3 | 155.4 |
| `Action<int, float, string>` | 118.1 | 111.5 | 118.3 | 110.1 |
| the same with an `int` back | 111.1 | 107.0 | 110.4 | 105.4 |

- **A member by its name** went over the stack to `ExecIndex` and `ExecIndexSet`, which start with everything that a table can need. For
  an object, register code asks its descriptor at once: about 465 of 1,976 instructions less for a read of an `int` on Mono, 540 of 2,237
  for a write of a string.
- **`==` of two objects** was a call of a C# function, with its frame, context and arguments, that called `Equals`. Both engines call
  `Equals` directly now, unless the type has an `__eq` of its own or the host a converter for objects: 3,140 of 6,529 instructions less
  on the stack engine. An exception in `Equals` has the same message; its Lua call stack no longer shows the place twice.
- The stack engine could read and write members the same way. Not done here.

Not taken: a test before `RegisterFinishCall` for the values of `select(i, ...)`. That loop gained 1.7%, `x // 1` and others lost 1%.

#### As IL2CPP code

[C] 2026-12-24, `545bd522` (before) and `495e5bba` (after), measured as [above](#the-same-as-il2cpp-code): incremental collector on, x64, Lua 5.5, least of 70 runs
in 14 rounds, four link orders. The 99 loops are those of `495e5bba` in both programs.

| Register against stack code | Before | After | After, by link order |
|---|---:|---:|---|
| 99 loops of ClrCalls | 0.987 | 0.898 | 0.901, 0.895, 0.896, 0.900 |
| the 15 in which C# calls Lua | 0.987 | 0.986 | |
| the other 84 | 0.987 | 0.883 | |
| nine games of VmLoops | 0.746 | 0.739 | 0.745, 0.726, 0.747, 0.737 |

The change itself, after against before: register code 0.910 in the calls and 1.000 in the games, stack code 1.000 and 1.010. That is as much as NativeAOT gains.

No loop takes more than 1.05 of the time of stack code. The three above 1.03: `params_3` 1.041, `#list` 1.039, `dlg_text` 1.036. `params_3` is the only one that got worse with the change (1.007 before). The four that did before, in nanoseconds:

| | Stack, before | Register, before | Stack, after | Register, after |
|---|---:|---:|---:|---:|
| `x = o.Thing == item` | 670 | 718 | 407 | 295 |
| `Obj.Static0()` | 209 | 228 | 213 | 160 |
| `Obj.Static2(i, 2)` | 249 | 280 | 254 | 210 |
| `Vec.__new(i, 2, 3)` | 501 | 535 | 501 | 457 |
| for comparison, `x = o.Int` | 201 | 191 | 202 | 134 |

## Between two instructions

Before any instruction the loop can stop at a checkpoint. There a coroutine yields, the interrupt handler calls Lua, a debugger comes, or the memory
is measured. All of them take two things for granted: what lies above the count of the value stack is free, and a local that is not in use has
nothing that anybody reads. A review of 2026-12-24 found a case where that was wrong, and the search for others of its kind found two more [C]:

| Fault | What went wrong | Repair |
|---|---|---|
| `{ f(), [k] = v, ... }` | The values of `...` wait above the frame while `f()` and `k` go in. The first InitArray put the count back to the frame, and a checkpoint cleared them: 1 table in 300,000, or a crash with `AutoYieldCounter` | Only the InitArray that takes them puts it back |
| `local ok = a == b`, `local n = (a + b) * f()` | A new local also holds the parts of its value, or gets it on two ways. It counted as unwritten until the end of the statement, and a measurement in between dropped it: nil | It counts from the first instruction that writes it (`RegisterCompiler.FirstWrite`) |
| `for x in iterator` | IterCall writes the variables and IterTest reads the first. They counted from the body on, so a measurement between the two ended the loop | They count from the IterCall on |

A measurement comes from a memory limit or from `Script.MeasureMemory` in a handler, so the last two need one of them. No odd host is needed: with an `InterruptHandler` that
measures, 427 of 3,000 loops over an iterator ended early [S, the reviewer's run].

**The rule:** between two instructions the count is the end of the frame, or the end of the open values when an instruction has left some (`open`), and only the
instruction that takes them lowers it. These are all the places in `Processor_Registers.cs` that lower the count or read above it. The question for each: can a checkpoint, a
yield, a growth, a measurement, a debugger or a call of C# come before the last read?

| Place | What is above | Can something come between? |
|---|---|---|
| `InitArray` | the open values of the constructor | yes, the fault above; now no |
| `Call`, `CallT`: count = the end of the arguments | free temporaries of the caller, above its arguments | no: nothing live is there |
| `Call` into register code: count = the frame of the callee | arguments that it does not take | no: nobody reads them, and `RegisterStart` clears them |
| `Ret1`, `leave`, `returned` | the results, in the registers of the callee | no: copied down at once, then the count covers those that stay open |
| `RetN` past a `<close>` | the results | the calls of `__close` run above them: the count covers them |
| `RESULTS_TRAP`: the results of a C# function | the results, above its arguments | no: the count covers them until they are copied |
| `RegisterSpread`, `RegisterVarArg` | the values of a list that it lays out | the memory limit can measure: the count covers them first; a growth copies the whole array |
| `RegisterVarArgTable` | free registers from its first one on | no |
| `RegisterIndexMany`, `RegisterIndexSetMany` | the keys of `t[f()]` | a metamethod can run anything: the keys are copied before |
| `RegisterMember`, `RegisterFinishCall`, `RegisterFinish` | the result | no: copied to its register, then the count goes down |
| `ForPrepI`, `RegisterForEachPrep` | the three values of the loop | `__iter` can run anything, on copies below the count; after it, no |
| `RegisterCallable`: the call of a table | the last argument, moved up by one, one above the registers | yes, the fourth fault, below: the call stack can grow; the count covers it now |
| `RegisterReturn` of a `pcall` | nothing: the results are already down | no |
| `RegisterCheckpoint` for a debugger | temporaries | only at the start of a statement, where none is in use and no list is open |

**Two rules that the table takes for granted:**

- **An instruction stores `SavedPc` before it does anything that can reach a reader:** a call, a charge of memory, an error, a callback. All readers take the place of the function from
  there. With an old one a measurement would drop locals that are in use since.
- **`ForgetDeadLocals` looks at the instruction that runs, or at the next one.** While an instruction runs that is `SavedPc - 1`, and it reads `SavedPc`. When the frame says that results wait
  (`Results > 0`: at a checkpoint, and when a `pcall` has returned into the frame) that instruction is done, and it reads `SavedPc + 1`. Whoever sets `Results` for another reason moves that line.

**A charge can measure too** [C]. Under a memory limit whatever counts bytes can measure: a string, a table, a closure, a larger value stack, and a call, when the call
stack has to grow for it. The first version of this table missed that for the call of a table. With `getmetatable(t).__call = function(f) return f() end` 110 of 376 memory limits ended in
a `NullReferenceException` for the host instead of "not enough memory" (another session's count). All charges go through `Script.Charge`, `ChargeString` and `CheckBuffer`: `StackStress`
measures at every one of them, and replaces the call stack at every call. It shows the fault at the first such call, and no other in the unit suite and the random programs.

**Who asks what is in use** (`RegisterProto.Scopes`: `From` to `To` is where a name means the local, `Written` the first instruction that writes it):

| Who | What it asks | What it does with the rest |
|---|---|---|
| A measurement of the memory (`ForgetDeadRegisters`) | locals from `Written` to `To` | drops them; free temporaries of the running instruction are not counted, and stay |
| Letting go, for the collector (`ForgetDeadLocals`): at each yield, and at a checkpoint every 10,000 instructions, in the last 16 calls | the same | drops them. A closure that shares one gets the value for itself first |
| `ClearRegisters`: at a yield, a checkpoint, a return to C# | what is above the count | clears it |
| The debugger's list of locals and `dynamic.eval` (`IsDeclared`) | locals from `From` to `To` | shows them without a value, changes nothing |
| A debugger that attaches (`RegisterCheckpoint`) | the same, at the start of a statement | marks them, as stack code finds them there |
| An error that unwinds with `<close>` variables, and `coroutine.close` | nothing: the values that wait are in a list of their own (`m_PendingCloses`) | |
| A coroutine that is thrown away | nothing: it goes with its stack | |

Until this review a value could also stay too long. Stack code clears the variables of a block at its end, register code only when a function returned: a coroutine that
did `do local level = load() ... end` and then yielded once in a frame kept the level for good, without a memory limit. It lets go at the yield now. It costs nothing that could
be measured: 266 ns for a yield and a resume before, 266 to 270 after. What can still stay longer than in stack code: what a
free temporary of a running statement holds, while a metamethod or a getter that it called waits, and the variables of a frame deeper than 16 calls, until they are used
again, the function returns or the memory is measured.

**Where the registers end** (`m_RegisterTop`). Above the count of the stack nobody looks, so `ClearRegisters` clears what calls have left there, up to the highest place that they
used. It then took the end of the innermost function as the new one. That was too low in two cases: the registers of a caller can end after those of the function
it called, and values with an open end lie after all of them. *Could a live value be cleared, or not be counted?* No: only what is above the count is cleared, and the registers of a caller
above its call are free. *Could one stay too long?* Yes: what the caller put there afterwards stayed in the idle `Script` when it had returned, until another call used the
slot. The first repair looked at the last 64 calls, because "one that is 64 calls away would need more than all between them have". That was wrong, and a second reviewer found it: a caller
with 200 temporaries does need more than 64 small calls. `big() r(66) f({}, ... 100 tables ..., f({}, ... 100 tables ...))` with a `table.sort` at the bottom of `r` left 64 tables in the
idle `Script`. No measurement counted them either: it clears and counts up to that same place, so a memory limit missed whatever they hold [C, 74 tables after `MeasureMemory` at a
depth of 62]. Now the search goes on until not even the largest frame of the `Script` (`ByteCode.LargestFrame`) could end higher. To keep the old place instead would be right too,
but a script that was deep once would clear all of that again at the end of every callback. `table.sort` with a callback takes the same time as before, also below 150 or 9,000 calls with a function
of 250 registers in the script. `StackStress` checks at each instruction, and when a call from C# has returned, that nothing lies above the place that is said to be the end; it does not look
below 40 calls, so it could not find this. **What must stay true:** `LargestFrame` is the largest of all code that a `Script` can run. Register code gets there only through
`ByteCode.AddRegisterCode`, which raises it; code from a dump and code that is kept for each chunk have to go the same way.

**What looks for it now:** `StackStress` does in random bursts, at every instruction, what a checkpoint may do (the unit suite, random programs); `RegisterVm/yields.sh` yields
after every 1 to 13 instructions and measures there, in CI. With the three faults put back one at a time it prints 41, 1,231 and 46 differences in 2,450 programs. Twelve seeds,
29,400 programs and 30 million yields, print none now. It also compares at each line that a program prints how many tables and functions the value stack refers to: register
code may not hold more than stack code. Without the letting go that failed at 1,840 of 3,121 places, now at none of 19,812 (six seeds).

## Repeating it

```sh
export WORK=/tmp/regvm V=src/DevTools/Research/VmLoops
git worktree add --detach /tmp/base a14a943 && cp $V/*.sh $V/numeric.lua /tmp/base/$V/ && cp -r $V/aot /tmp/base/$V/
(cd /tmp/base && AOT=1 $V/build.sh base); AOT=1 $V/build.sh reg
(cd /tmp/base && git apply $OLDPWD/docs/research/2026-12-24-struct-code.patch && AOT=1 $V/build.sh struct)
$V/aba.sh base struct,reg 14 mono game_                               # or aot, or core
OPS=$PWD/$V/numeric.lua $V/aba.sh base struct,reg 14 mono                # the seven loops of October
$V/count.sh base mono game_ 0.3; $V/count.sh reg mono game_ 0.3   # x86 instructions; numeric.lua with scale 1

# load time and memory: load/ with -p:MoonSharpDll=..., then "load [off] files"
# functions with register code: t1 coverage files
# random programs: REGISTER_VM=0 turns register code off in Lua52/msrun
```

Intel Xeon at 2.1 GHz, 4 cores, Linux x64, a virtual machine of its own. .NET SDK 10.0.402 with the 8.0.32 runtime, Mono 6.8, valgrind 3.22.

**ARM64:** `src/DevTools/Research/RegisterVm/arm64-bench.yml` runs the three builds as NativeAOT programs on `ubuntu-24.04-arm` and `macos-15`. It lies
outside `.github/workflows`, so it does not run, and it has never run. Checked here: its patch applies and its commands work on Linux x64.

**Not run here:** Unity, IL2CPP (see there), Unity's Mono, ARM, Windows, macOS, the browser and Java hosts.
