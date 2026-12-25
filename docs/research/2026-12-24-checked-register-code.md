# Checked register code: the rules for the block in a dump

2026-12-24, on `feat/checked-register-code` (f91f1db0), which is `feat/register-vm-dumps` 8823934a merged with
`feat/checked-bytecode` 748041fe. Machine: 4 cores of an Intel Xeon at 2.1 GHz, Linux x64, .NET 8. Tool:
`src/DevTools/Research/CheckedBytecode`. Marks: [C] read in the source at the place named or measured here,
[U] expected and not shown.

## Since 2026-12-25: a dump of register code alone

What follows was written for register code as a block behind the stack code of the same dump. Stack code is not in such a dump any more
([one engine](2026-12-25-one-engine.md)), and `Execution/VM/RegisterCheck.cs` is the check, by itself. What changed in the rules [C]:

- **Rule 8 is gone** with the stack instruction that it compared with. What it held is in the register code and has rules of its own: an instruction
  that remembers a field has a cache that no other has, and the key of the cache is a name; a function inside has its number, and
  its upvalues are locals or upvalues of the function around it; each function but the first is inside exactly one other, in the order in which
  the compiler numbers them.
- **Positions** exist, for each instruction, statement and function. The stack addresses of rules 2 and 9 are gone.
- **Rule 1** asks for no stack code: the counts of the header have to fit each other, and the parameters come first among the locals.
- The refusals are the same, "bad binary format (register code: ...)", but for counts that cannot be: "Invalid register code".

The attack has a model of the new form (`Block.cs`) and changes positions, keys, names of locals, upvalues and the order of functions too:
60,000 changed dumps while it was built, and at `d3373316`, with poisoned registers, 750,000 with changed fields, 150,000 more with `HANDOVER=1` and
200,000 with changed bytes. No failure: 352,822 of these 1,100,000 broke no rule and ran, the others were refused or stopped by the limit. Seven were "slow" on a
machine with five times too much to do; alone two are, 2.7 s against the tool's 2 s: scripts without end, stopped, with every few instructions measured.

What it costs: 193 files with 452 KB of source, 500 KB of dumps, .NET 10 on the machine below, medians of 31 rounds, twice: 22.8 and 23.1 ms from source, 12.5
and 12.6 from the dumps with the check, 6.6 without (`CheckedBytecode time 31`). So the check is nearly half of a load, where it was a quarter beside the
one of stack code.

## The question

A dump made with `ScriptOptions.RegisterVm` ends with the register code of its functions
([2026-12-24-register-engine-plan.md](2026-12-24-register-engine-plan.md), point 5). The stack code of a dump is
checked at every load ([2026-12-24-checked-bytecode.md](2026-12-24-checked-bytecode.md)); the register code was
not, and a load went over it. There is to be no way to load it unchecked. What does the register loop take for
granted that a file can break, and what rules make each of those impossible?

## What the register loop takes for granted

Read in `Execution/VM/Processor/Processor_Registers.cs`, all [C]:

| What | Where | What a file could do with it |
|---|---|---|
| A register is `bp + x` in the array of the value stack, with no look at `x` | every instruction | Read and write the frames of other functions |
| A frame is not cleared when a function starts | `RegisterStart`, line 108; the call instruction | Read what other functions left there: values of the host, and the value of another function's `...` |
| The value of `...` is a number that names a range of the value stack | `RegisterVarArg`, line 928 | Any number read as `...` is a range of the caller's choice. A `...` that lies inside its own range recurses without end, which ends the process |
| The three registers of a numeric `for`, the constants of `LoadN` and of arithmetic with a constant are read as numbers | `ForLoop`, line 2259 | A wrong number only; listed because the stack code that takes the function over reads them the same way |
| `InitField`, `InitName`, `InitArray` cast the register to a table and write past its metatable | line 2336 | An exception that is no Lua error; a write that a read-only table of the host forbids |
| "All the values" of a call or of `...` lie above the frame and are counted in one variable | `open` | The next instruction reads as many values as an earlier one left |
| Names, counts, field caches and the way of a call come from the stack instruction at `Stack[pc]` | `m_RootChunk.Code[p.Stack[pc - 1]]` | Another instruction's name or count; an index out of a table of the chunk |
| `JoinStr` with no values makes a string of the top of the value stack | `ExecToStr`, `Processor_InstructionLoop.cs` line 1727 | Read the last register of the frame, written or not |
| A memory measurement forgets the locals that their scopes call unused | `ForgetDeadRegisters`, line 264 | Nothing unsafe: the value is nil afterwards |
| With a debugger, a function changes to stack code at the start of a statement, at the address and with the number of temporaries that the block names | `RegisterCheckpoint`, line 190 | Stack code that starts with a stack it was not checked for. Not since 2026-12-25: a debugger looks at register code as it is |

No instruction of register code is rewritten while it runs [C], so there is nothing that a later rewrite assumes.

## The rules

`Execution/VM/DumpCheck_Registers.cs`, `CheckRegisterCode` (line 82), runs for every function of the block before
the function is taken. It follows every way through the function once per state, like the check of the stack code,
and joins the states where ways meet. A state is: up to which temporary the registers have values, which
registers have none, which hold a number or a fresh table, whether "all the values" lie above the frame, and how
many values wait to be closed.

1. **The function.** One block per function; its locals, its `...` and its parameters are those of the stack code;
   constants and instructions are those of the dump's Lua version; the names of a constructor differ.
2. **Inside.** Every instruction exists, every jump stays in the function, no way runs past the end, and every stack
   address lies in the same function (`CheckRegisterJumps`, line 204).
3. **Registers.** Every register lies in the frame. A read needs a value on every way to it: a temporary below the
   top, a local inside a scope that an instruction has written. A call takes the registers from its function on,
   which have no value afterwards.
4. **Scopes** are in order, nested, one per local, and written no later than they start (`CheckRegisterScopes`,
   line 261). A local is read only inside its scope.
5. **`...`** has the scope of the whole function, is never read as a value and never written, and the instructions
   that spread it take no other register.
6. **Kinds.** The three registers of a numeric `for` hold numbers, constants read as numbers are numbers, and
   `Init*` writes only into a table that `NewTable` or `NewObject` made and that nothing else has read since.
7. **All the values** are taken by the next instruction, from where they were left.
8. **The stack instruction** of an access, a call, a return, a closure, a generic `for` or a to-be-closed variable is
   the one that does the same; a field cache belongs to one field of the stack code (`Cache`, line 787).
9. **Statements** (`CheckStatement`): at each start every local in scope has a value, which a debugger shows. No way
   reads a temporary above the number that the statement names, because a checkpoint clears it (`m_LiveTo`). Until
   2026-12-25 the frame also had to be what the stack code expects at the address of the statement (`CheckHandOver`):
   a debugger went on in stack code there.
10. **Bounds.** The work is at most 64 steps per instruction, scope and statement plus 4,096 (line 107), the saved
    states 8 per instruction plus 1,024, charged to the memory limit and the interrupt handler like the stack check.

`Processor_RegisterDump.cs` refuses before that what cannot be read: counts beyond the bytes that are left, a frame
shorter than the locals, an address outside the chunk.

## Does compiled code pass?

`run` over every `.lua` and `.t` file of the repository with `REGISTER_VM=1`: 315 chunks compile (Lua 5.2 and 5.5),
313 dumps load with their register code and run; the other two hold a string that no dump can hold [C]. The unit
suite is 2,519 of 2,519 [C].

The first run refused 22 chunks, by two rules: "a statement that starts with a local without a value" and "the
scopes of the locals". Both were faults of the compiler, not of the rules, and both give wrong results from source,
with no dump involved [C]:

| Fault | How to see it | Cause | Fix |
|---|---|---|---|
| A generic `for` over any iterator but `next` and `ipairs` ends early | `RegisterVm`, an interrupt handler that calls `Script.MeasureMemory()`, 200,000 loops of three iterations: 1,199,704 iterations and not 1,200,000 | The loop variables were declared at the body. `IterCall` writes them and `IterTest` reads the first before that; a measurement between the two forgot it | `Tree/RegisterCompiler.cs` line 1113: in use from `IterTest` on |
| `local x = a and b or c` is nil | The same handler, 400,000 times: 18 nil | The value is written in two places with a jump between; the local counted as written after the last | `FirstWrite`, line 441: in use from the first instruction that writes the register |

Tests: `RegisterVm_AMeasurementKeepsTheVariablesOfAGenericFor`, `RegisterVm_AMeasurementKeepsAValueThatTwoWaysWrite`.

### Everything that the compiler makes

After the merge of the final engine (`feat/register-vm-dumps` at `00c48514`, format `0x171`) the question was asked
of all compiled code, not of the files alone. `research.patch` has a switch for it: with `MOONSHARP_CHECKALL=<file>`
every chunk that a `Script` compiles with register code is dumped and sent through the check, and the file takes
the counts and each refusal with its source. Runs on .NET 8, Linux x64, with `REGISTER_VM=1` [C]:

| What compiled | Chunks | Functions | Refused at the end |
|---|---:|---:|---:|
| The unit suite, Lua 5.2 | 100,833 | 129,284 | 0 |
| The unit suite, Lua 5.5 and Luau's syntax | 121,652 | 174,415 | 0 |
| The conformance corpus, `--bytecode` | 399 | 1,000 | 0 |
| 9,700 random programs, each as Lua 5.2 and as Lua 5.5 | 15,809 | about 230,000 | 0 |

2,820 chunks of the unit suite cannot be dumped (upvalues, or a string that no dump holds), and 4,907 loads were
refused by what the tests themselves set (`BinaryChunks.Refused`, a memory limit, an interrupt handler). The random
programs come from the generators of the branch `test/fuzz-await-55` (`programs.py`, `deep.py` with all its kinds,
`kinds.py`, `luau.py`, `luau_pairs.py`, `luau_loops.py`); 3,591 of their 19,400 compilations are the syntax of the
other language.

On the way to those zeros the runs refused code of the compiler eight times over. Three were one fault of the
compiler, five were rules or budgets of the check [C]:

| Refused | Whose fault | What it was | Repair |
|---|---|---|---|
| `goto continue` past `local x` to a label that ends the block (1 chunk of the unit suite) | Compiler | `x` was still in scope at the label, with whatever its register held: a frame is not cleared, so that can be a value of an earlier call. No script reads it; a debugger that attaches at the label shows it and takes it over into the stack code | The scope of a local that a forward jump passes ends where the jump lands (`EndSkipped`, by the engine's author, in place of three repairs of this branch) |
| `continue` in a `for` or `while` past a later local of the body (20 of 400 random Luau loops) | Compiler | The same at the end of the iteration | The same |
| `continue` in a `repeat` past a local that the condition has in scope (1 test of the unit suite, loading its own dump) | Compiler | The same, and here the condition may read the local: Luau refuses the script when it does, so nothing reads it | The same: nothing can name the local from there on |
| `return f()` and `return ...` with a to-be-closed variable in scope; a return out of a generic `for` in Lua 5.5 | Rule 7 | `CloseFrom` stands between the call and the return, and the loop keeps the values: the calls of `__close` run above them | The values pass through `CloseFrom` |
| A lambda, `\|x\| x + 1` (2 chunks) | Rule 9 | Its body has no statement, so its first instructions name the first stack instruction of the function | The bound is the start of the function; every instruction that reads its stack instruction asks for its kind anyway |
| Long chains of `or` and `and` with calls (10 of 9,700 random programs) | Budget | The states ever made were counted, 8 ints for an instruction | What is held at one time is counted, 32 ints for an instruction. Measured over 234,399 functions: at most 11.8 held, and at most a tenth of the work budget used. A function that still goes over a budget is refused with `register code: the function ... is too costly to check; send this script as source` (2026-12-25; before, it ran as stack code without a word, and the runs above counted it as accepted). It happens: 3 of 10,500 random Luau programs, each a constructor of 4,000 to 6,000 values that the compiler holds in the frame at once, with conditions, a call and a named entry among them; none in the libraries, the corpus or the unit suite. The cause is the form of a state, one mark for each register without a value, so 4,000 marks at each target of a jump: with the budget lifted the check of such a dump took 0.7 s where the compiler takes 0.04. That a constant is a number is kept only in the registers of a numeric `for` now, which repaired a fourth program (225 ms to 58 ms). The other three load since the compiler's repair of 2026-12-25 (`28da056b`, by the engine's author): a constructor that is evaluated as written, because a call stands before a named field, gave every value its register at the start, and those were the marks; now at most 100 wait with a register, else the function stays stack code. No source is known to reach the budget any more (25,809 random programs of the author, none refused), and the test of the refusal uses changed code |

The same runs on the join with the engine's last state and with code per chunk (`batch/2026-12-25-b`; the compiler's
own repair `EndSkipped` in place of the three above, 2026-12-25) [C]:

| What compiled | Chunks | Functions | Refused by the check |
|---|---:|---:|---:|
| The unit suite, Lua 5.2 | 160,087 | 195,099 | 0 |
| The unit suite, Lua 5.5 and Luau's syntax | 181,689 | 241,829 | 0 |
| The conformance corpus, `--bytecode` | 402 | 1,008 | 0 |
| 10,500 random Luau programs, each as Lua 5.2 and as Lua 5.5 | 16,806 | not counted | 0 |

66,409 loads of the suite were refused by what the tests set: `BinaryChunks.Refused` 66,389, a memory limit 18, an
interrupt handler 2. Before the jump pointers of the stack check
([2026-12-24-checked-bytecode.md](2026-12-24-checked-bytecode.md), "As built") 22 of the 16,806 random chunks were refused, by
the stack check and not by these rules.

The zero of the last row was not true: a function over the budget ran as stack code then and was counted as accepted.
With the refusal, on `batch/2026-12-25-d` (`71eb3259`, 2026-12-25), and with the switch checking a chunk whatever the
Script's `BinaryChunks` says [C]:

| What compiled | Chunks | Functions | Refused by the check |
|---|---:|---:|---:|
| The unit suite, Lua 5.2 | 195,001 | 251,259 | 0 |
| The unit suite, Lua 5.5 and Luau's syntax | 218,057 | 342,634 | 1: the test that builds a function too costly to check |
| The conformance corpus, from bytecode and from source | 402 | 518 | 0 |
| 10,500 random Luau programs, each as Lua 5.2 and as Lua 5.5 | 16,806 | not counted | 4 chunks of 3 programs, all "too costly to check" |

3,212 more loads of the suite were not checked: 3,161 where a test loads on another thread while the switch holds the
Script, 40 at a memory limit, 11 at an interrupt handler.

Test for all of them: `CheckedRegisters_CodeOfTheCompilerKeepsTheRules`, which fails without each repair. The unit
suite is 2,539 of 2,539, and the same with `REGISTER_VM=1`, where the tests that dump load their own register code.

## The attack

`attack block` changes one to three things in the block of a seed's dump (`Block.cs`: every operand, the operation,
the stack address, instructions swapped, copied, removed, inserted and repeated, every field of the header,
constants, statements, scopes, name lists, the code of one function for another); `both` changes the block or
the stack code at each change; `format` and `bytes` are the attacks of the stack check, here on dumps with a block.
194 seeds. The arena loads each dump from a function in register code and reports an exception that is no Lua
error, a value of the host in the results, a changed local of the caller, stacks that are not empty afterwards,
more than two seconds or 256 MB.

With `research.patch`, two more things are seen:

- The registers of a new frame that have no value yet are poisoned (`MOONSHARP_STACKPOISON=1`): a read of one fails
  or shows in the results. Compiled code never does it: the 194 seeds and all files run with it [C].
- `HANDOVER=1`: the interrupt handler runs every 1 to 12 instructions, measures the memory, and attaches a
  debugger at a call between the first and the 40th. The instruction loop compares the depth of the value stack
  with what the stack check worked out, before every stack instruction (`MOONSHARP_DUMPTRACE=1`). Compiled code:
  18,624 runs of the seeds, 1,335,255 instructions compared, none differs [C].

| Round | Changed dumps | Failures |
|---|---:|---|
| `block`, `both`, no patch, first rules | 52,600 | 25: an index outside the field caches. A named access with cache −1 passed, because −1 stood for "no cache" in the rule |
| `block`, `both`, no patch, after that | 120,000 | 0 |
| `block`, `both`, poisoned | 600,000 | 9: `JoinStr` with no values read the last register of the frame. Rule 8 has "no values" since |
| `block`, `both`, `format`, `bytes`, poisoned, final rules | 1,100,000 | 0; 915,390 stack instructions compared, none differs |
| the same four with `HANDOVER=1`, final rules | 650,000 | 0; 17,876,376 stack instructions compared, none differs |
| `block`, `both`, poisoned, after `CloseFrom` passes the values on | 650,000 (150,000 with `HANDOVER=1`) | 0; 5,345,850 compared, none differs |
| the same after the merge of the final engine, the lambda bound and the new budget, with `reg.lua` among the seeds | 650,000 (150,000 with `HANDOVER=1`) | 0; 4,844,167 compared, none differs |
| `block`, `both`, `format`, `bytes`, poisoned, on the join with the engine's last state (`EndSkipped`, the fallback to stack code) and with jump pointers in the stack check | 1,300,226 (150,000 with `HANDOVER=1`; 250,000 `format` on stack code alone) | 0; 5,165,538 compared, none differs. One try took 11.5 s: the tool, not the check (below) |
| the same with new seeds, on code per chunk (`batch/2026-12-25-b`, addresses from 0 in each load) | 1,300,226 | 0; 5,244,086 compared, none differs |
| the same with new seeds and eight programs that join strings, on `batch/2026-12-25-c` (the join of several `Concat` in one, positions and names of fields made again at load, the refusal of a function too costly to check; `f1337caf`) | 1,300,258 | 0; 3,721,245 compared, none differs. Two flags of the harness in the debugger mode: one load that a changed constant makes run to the instruction limit took 2.1 s against the 2 s of the harness, as before; one "352 MB allocated" was seen once and did not come again, alone or among the 200 seeds around it, and is not explained |
| a shorter run with new seeds after `batch/2026-12-25-d` came in (`f68e1bca`) | 410,258 | 0, and no flag; 1,302,726 compared, none differs |
| with the frames of register code joined in by hand (`d21652eb` and `71eb3259`, before the branch existed) | 1,300,298 | 0; one "slow" flag of the known kind (an interrupted script over the harness's 2 s); 3,998,101 compared, none differs |
| after the reader that takes a dump in blocks and the compiler's repair of long constructors (`966863b5`), with 450,000 of random bytes for the reader | 1,500,298 | 0; one "slow" flag of the same kind; 4,120,378 compared, none differs |
| with `batch/2026-12-25-e` (calls from C#, lists, weak tables) and the frames joined in (`1207449f`) | 1,500,298 | 0; two "slow" flags of the same kind (one seed script, interrupted, with every instruction measured: 2.4 and 2.5 s); 4,090,622 compared, none differs |
| a function of one script given to another, `1207449f`, nine ways (`Script.Call`, an argument, a value returned by C#, `pcall`, a coroutine, a metamethod, an iterator, a callback, a dump loaded in the other script), each engine on each side | 40 calls | 0: each is refused as "owned by another script" before any code of it runs; a dump loaded in a second script runs there |

Of the dumps of the last two rounds about a third run: a change that breaks no rule is another program, or the same
one (a scope that ends later, a statement less).

The slow try was a mutant that calls itself without end, in a `HANDOVER=1` round whose interrupt handler measures
the memory before every instruction: 30,000 measurements, each of a call stack that is one frame deeper. The same
recursion from source, with no dump, takes 2.1 s with that handler and 0.03 s with one that only counts [C]. The
later round had no such try.

## What this does not show

- The attack sees a read of a register that was never written, an exception, a leak, time and memory. It does not
  see a register of a wrong kind that happens to do no harm in the seeds, nor a wrong result. Rules 5, 6 and 8 rest
  on the reading above more than on the attack [U].
- A new register instruction, or a new field that the loop takes from the stack instruction, needs its rule; the
  attack with both switches is how to find out whether it has one.
- Not run: Unity, IL2CPP, macOS, Windows.

## Cost

Loading 156 files of the repository (375 KB of source), median of 21 rounds of three loads, in one process under the
benchmark lock [C]:

| Load | ms | |
|---|---:|---|
| From source, with register code | 48.5 | |
| Dump with the block, by a script without the option (block not read) | 24.8 | the two runs differ by 3.2% |
| Dump with the block, read, checked and taken | 32.1 | 1.51 times as fast as source |

Reading and checking the block takes 7.3 ms of the 32.1. The dumps are 730 KB with the block and 493 KB without.

On code per chunk (`a10b2221`, 2026-12-25), 180 files, 418 KB of source, 836 KB of dumps with the block, the same
method with a switch for the stack check too, two runs under the lock (.NET 8, x64, JIT) [C]:

| Load | ms, run 1 | run 2 |
|---|---:|---:|
| From source, with register code | 24.3 | 23.5 |
| Dump, no check, block not read | 11.8 | 11.7 |
| Dump, stack check, block not read | 15.2 | 15.1 |
| Dump, stack check, block read and checked | 20.1 | 19.9 |
| SHA-256 of the same dumps | 0.75 | 0.74 |

The stack check is 3.4 ms, a sixth of the checked load; reading and checking the block is 4.9 ms, a quarter. The
checked dump loads in 83% of the time of its source, the unchecked one without register code in 49%.

**Check once and keep a hash?** A hash costs 0.75 ms here, so a second load of a known dump could take about 12.5 ms
plus the read of the block, against 20.1. It is not built, for three reasons. The hash has to be kept where no player
can write it: beside the file it is the "trust this file" switch that the design refuses, and inside the process it
helps only a host that loads one dump twice in a run, which a host does better by keeping the function. .NET's SHA-256
uses the processor's instructions; Unity's is managed code and was not measured [U]. And the numbers that decide are
IL2CPP's, which nobody has yet (ROADMAP).
`MoonSharp.Interpreter.dll` (netstandard2.0, Release) grows from 781,312 to 798,208 bytes.
