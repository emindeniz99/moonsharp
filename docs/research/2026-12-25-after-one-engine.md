# After one engine: what two engines had left, and the way from text to code

Date: 2026-12-25, on `refactor/after-one-engine`, from `c35ab30c` (the first commit of `next` without the stack engine) to `32dd2080`. [C] is read in the
code or measured there, [U] is an estimate. Paths are below `src/MoonSharp.Interpreter`. It goes on from [the delete itself](2026-12-25-one-engine.md).

## Summary

- **1,600 lines less in the library** (3,306 gone, 1,687 new), with the same results. The DLL has 858,624 bytes, not 873,472, and a
  game's download is 21 KB smaller (ARM64, High stripping, compressed: 3,042,272 to 3,021,025 bytes, measured as in
  [the delete](2026-12-25-one-engine.md#4-what-went)) [C].
- **A script loads in about 0.9 of the time** in an IL2CPP program, because the parser makes nothing any more that only stood between the text and the
  code. It makes 10% less garbage, and a loaded script holds 4% less [C].
- **The nine games are as fast as before:** 0.998 of the instructions (0.989 to 1.006) [C].
- **What is left of a load is memory and reading the text.** No third form of the code stands in between to take out ([below](#what-a-load-costs-now)).

## What existed only because there were two engines

Found by a small program on Roslyn that lists each interface and each virtual call with one implementation, each parameter that gets one value
from everywhere, each field that nobody reads and each method that nobody calls, and then by reading [C].

| Gone | It was |
|---|---|
| The numbers of functions as addresses in a list of instructions, the table that led from them to register code, and a second search for the register code of each closure | How the two engines named a function. A closure gets its code when it is made, and a chunk has one list, `ByteCode.Functions` |
| 8 of the 72 bytes of each call, two flags of a frame, and the fields in `Processor`, `ByteCode` and the debugger that only wrote | What a stack frame had and a register frame did not need |
| `IClosureBuilder`, `IVariable`, two interfaces with one implementation; `RuntimeScopeFrame` and half of `RuntimeScopeBlock` | The joints between the tree and two compilers |
| A second limit of the value stack, set after the first | The stack engine's 131,072 values |
| The word "register" in some 80 internal names, where it only told one engine from the other | `RegisterNewTable` read as if something was registered. It stays where registers are meant: `RegisterLoop`, `LiveRegisters` |

Public names stayed. `ScriptOptions.RegisterVm` is `[Obsolete]` for one version.

**One thing cost speed first** [C]: with the small helpers out of the way, NativeAOT began to inline four slow paths into the loop, had no budget left for the
instructions after them, and the games took up to 1.011. The four are `NoInlining` now (`IndexAt`, `IndexSetAt`, `IndexMany`,
`IndexSetMany`), and the games took 0.996.

## From text to code

The parser makes a tree of the chunk, and the compiler goes through it once. There were more things than that:

| Between the two | Now |
|---|---|
| An object with the fields of each function, for the compiler; one for its locals; the text itself as a node with two of the same | The node of the function has the fields, and a chunk is such a node |
| A node around the statements of each block, and one around the values of each `return` | Arrays |
| A `DynValue` in each literal, and a literal for the name in `{ name = value }` | The value as the VM has it, and a string |
| An expression for each local variable that a statement defines | The symbol |
| A position object for each call, and a token in each assignment for the operator of `x += 1` | Two numbers. Only a statement needs a position |
| Three numberings of the operators: bits in the tree, texts for `-`, `not` and `#`, an enum in the engine | One enum, `Operator`, and one place that computes: a constant expression, `dynamic.eval` and the loop ask the same method |
| A list of the places for breakpoints, beside the positions of the code | A debugger gets them from the code, as it did for a dump |

The first six changed no code that comes out: the dumps and the error texts of the 46 sources in `src/DevTools/Research/Parser`, whole and with
300 kinds of damage each, are the same to the byte [C], with one difference on purpose: `//` of two number literals is computed at load in Lua 5.5 too, as `+` and `/`
are. 1,805 constant expressions give what Lua 5.5.1 gives, but for the known `-0.0 - 0`.

The last one moves one kind of breakpoint: `global x` of Lua 5.5 has no code, so it is no place for one any more
([MIGRATING](../MIGRATING.md)). In 734 loads of 187 sources nothing else differs [C].

### Measured

IL2CPP code of Unity 6000.0's own tools, Linux x64, High stripping, the incremental collector on, no engine around it. "First" is the first load
of a process, "later" the median of the loads after it. Medians, in turn with `c35ab30c`; instructions by callgrind [C].

| | Before | After | | Instructions |
|---|---:|---:|---:|---:|
| 20 KB, first | 4.1 ms | 3.5 ms | 0.87 | 0.82 |
| 20 KB, later | 1.86 ms | 1.69 ms | 0.91 | 1.01 |
| 200 KB, first | 23.1 ms | 17.7 ms | 0.77 | 0.86 |
| 200 KB, later | 16.5 ms | 15.2 ms | 0.92 | 0.92 |

25 processes for each cell; two more series of 25 and 11 gave 0.86 to 0.88, 0.92 to 0.94, 0.79 to 0.80 and 0.89 to 0.91. **The 0.77 is a lucky size:**
a collection that fell into the load falls behind it now. The first load of ten texts from 18 to 190 KB took 0.79 to 0.92 of the time, 0.87 in the geometric mean, and that is
the number to expect.

On .NET 10, per KB of source, over 45 sources [C]:

| | Before | After |
|---|---:|---:|
| Allocated by a load | 27,474 bytes | 24,741 |
| Held by a loaded script | 10,272 to 10,280 bytes | 9,883 |

Not run: a phone, ARM64, Unity itself.

### A whole start

The numbers of [game-start.md](../game-start.md) were from `af03d33f`, when a load made stack code and register code. Against that, with all of `next` and this
branch, 204 KB of source load in 15.9 ms and not 25.6, as bytecode in 7.9 and not 16.2, and a start with 50 bound types takes 21.7 ms and not 31.6, with bytecode 13.6 and not 22.3
(one machine, incremental collector on, [results](../../src/DevTools/Research/PageNumbers/results-2026-12-25-start.md)) [C]. Most of that is the stack code that a load
no longer makes; a tenth of the load is from here.

## What a load costs now

A later load of the 200 KB, 119 million instructions as IL2CPP code, by callgrind, each function by itself [C]:

| | |
|---|---:|
| Collector, clearing and copying of memory | 30% |
| Reading the text: lexer, names, characters of the string | 31% |
| Compiler, from the tree to the code | 9% |
| Parser, the tree | 7% |
| Allocation, il2cpp's own code around it | 5% |
| Scopes | 3% |
| Other: numbers, dictionaries, the text as bytes, sorting out constants | 15% |

So a compiler that writes code while it parses, as Lua's does, could save the tree: its 7%, and what its objects cost the collector [U]. Against that
stands what the compiler knows from the whole tree: which locals a closure takes, which are written once, how long an expression is. It is not planned.
The nearer steps are in [what a load holds](2026-12-25-kept-by-a-load.md): positions and symbols as numbers, which also make fewer objects.

## Tools that read the interpreter from outside

Six developer tools name internal members or patch the source, and five of them had stopped, two before this branch: the census of a loaded script and
`research.patch`. They work again, and `tools/check-devtools.py` runs the census too. With them, on this code [C]: 24,000 damaged dumps with poisoned registers gave no wrong result
(`CheckedBytecode`), and 700 random programs gave the same with a value stack that moves at every push (`StackStress`).

## The suites after it

On Linux x64, 2026-12-25, with `next` of that evening (0e362921) merged in [C]. IL2CPP ran on `87a3abc7`, NativeAOT and Java on `b5cb0dc6`, .NET on `ef4dbb43`
and again on `87a3abc7`, Mono and the other runners on `5162c4c6`, which has two unused parameters more.

| Where | Passed | Failed | Skipped |
|---|---:|---:|---:|
| .NET 10, Lua 5.5 and 5.2, each | 3,026 | 0 | 2 |
| NativeAOT | 3,001 | 0 | 27 |
| Mono, `net45` | 2,823 | 0 | 128 |
| IL2CPP of Unity 6000.0.85f1, Minimal, incremental collector (`UnityLocal/unity-il2cpp.sh`) | 2,751 | 0 | 107 |
| Java hosts: worker, CoreCLR, NativeAOT | 1,471 | 0 | 0 |

Also: 135 planted faults, all noticed. 95,520 answers of programs with odd values, the same as before. 3,000 random programs against Lua 5.5.1, none differs;
1,190,340 yields in 700 programs, 2,076 runs out of memory and 389 stops, no finding. 33 of 33 developer tools. The write barriers of
Unity's incremental collector are those of before; the list that `VmLoops/barriers.sh` compares with was still that of stack code and is new.

No phone, no editor of Unity, no browser, no macOS and no Windows ran it.
