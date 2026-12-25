# A plan: the register VM as the engine

Date: 2026-12-24. The owner agreed to it the same day; step 1 is on branch `feat/register-vm`. It builds on the
measurements of [2026-12-24-register-vm-2.md](2026-12-24-register-vm-2.md) and on the plan for code per chunk
(`2026-12-24-chunk-code-plan.md` on `batch/2026-12-24-d`).

Marks: [S] measured, [C] read in the code or tested, [U] an estimate or an assumption.

## Answer

1. Build it on **struct code** ([2026-12-24-struct-code.md](2026-12-24-struct-code.md), "B" in the lead's list), not on instruction objects. B halves the memory of loaded code, and a
   collector that marks less is part of the speed on phones [S].
2. Six steps. Each one passes all suites and can be the last one. The first four can be turned off with one option.
3. **The point of no return is step 5**, when dumps hold register code. Until then a host that finds a fault sets `RegisterVm = false`.
4. A host sees four changes in all: fewer counted instructions, other addresses in `IDebugger`, one new dump format, and nil in the place of
   "nothing" for a middle argument.
5. Lua 5.5 comes after step 6 and is written once, in register code. If it has to come earlier, it goes into the stack code and its chunks
   fall back.
6. Size at the end: a DLL of about today's (24 KB of IL in, 24 KB out) and less than half of today's memory per chunk [U]. In between: up to +61 KB [S].

## The shape

**One object per function, reached from the closure.** Today's prototype has it: `Closure.Register` is a `RegisterProto` with the instructions, the
constants, the statement table and the scopes of that function [C]. So the register engine frees code from the first day: when the last closure and the last
frame of a chunk are gone, nothing points to its functions. `Script` must not list them. The source text needs step 3 of the plan for code per chunk.

| Array of a function | Element | Holds references |
|---|---|---|
| Instructions | 8 bytes: opcode, a small number, three operands of 16 bits | no |
| Position of each instruction | 4 bytes | no |
| Constants | 24 bytes, `LuaValue` | yes |
| Field sites | key and inline cache | yes |
| Statements, scopes | numbers | no |
| Inner functions, names | references | yes |

Two lessons of B go in at once: a field site is reached by a small inlined method with the allocation in another one (2 to 3% on field-heavy
programs), and whatever only an error or the debugger needs is found when they ask, not stored at each call (3 to 13% on calls) [S].

Addresses count from 0 in each function. An address alone then means nothing: `InterpreterException.InstructionPtr`, a frame's return address and
the debugger's `ByteCodeTarget` need their function beside them [C].

**Room for integers.** An instruction has a byte for the opcode and about 80 are used [C]. Lua 5.5's branch gives an integer a type of its own that shares
the eight bytes of the double, so the test for two floats fails on it and nothing gets slower [C]. Register code keeps that rule: `AddRR` tests for
two floats, everything else goes to the shared slow path. Three kinds fit later without a new layout: float (today), integer (`AddRRInt`, chosen by the
compiler from literals and loops, or written over the first one at run time), and unknown. What must not happen is a second test in the shared slow path:
the 5.5 branch lost 1.2 to 1.7% on every row on Mono through two conditional expressions there (the lead's report).

## The steps

| # | Step | What a host can notice | What tells us that it is safe | Way back | Work [U] |
|---|---|---|---|---|---|
| 0 | B on the batch branch | Nothing | All suites; dumps byte for byte the same; random programs against the old build | revert | in work elsewhere |
| 1 | Register code beside it, **off** by default. Everything the batch gained since `a14a943` has register code or falls back as a whole function | Nothing, but a larger DLL | All suites in both settings; the memory limit's tests; the share of functions that fall back, printed by a test that fails when it grows | the option | 1 to 2 weeks |
| 2 | The three costs below | Nothing | `count.sh` rows not above 1.02 of the stack code | the option | days |
| 3 | **On** by default | Fewer counted instructions (`InterruptHandler`, `AutoYieldCounter`, host limits); nil in `f(none(), 1)` | The corpus's limits suite with new numbers; one release with the option in it; a run in a Unity player and on an ARM64 device | the option | days |
| 4 | The debugger on register code | `IDebugger` addresses count register instructions; the instruction listing is another text | The debug adapter's tests and the "every program with a debugger attached" run, in both settings | the option | 1 to 2 weeks |
| 5 | Dumps hold register code | Dumps of earlier versions: refused with a clear message, or translated | Corpus in the bytecode mode; damaged dumps (`Hostile`); a dump of each format in the tests | **none**: new dumps do not run on the stack code | 1 week |
| 6 | The stack code goes: its loop, fusion, `Compile` methods, old dump format | `RegisterVm` does nothing any more | All suites; size | none | 1 week |

The order is not free. The debugger has to come before dumps, because a chunk that comes from a dump has no stack code to leave to. Step 6 must not wait long
after 5: from step 1 to step 6 each change of the language is made twice. **That is the main cost of the whole plan**, more than the lines.

What to compile when both exist (steps 1 to 4): only register code, and stack code when somebody needs it (a debugger attaches, `string.dump`, a
fallback). Today the prototype compiles both at once, which is most of its +11% of load time and +18% of memory [S]. Compiling again
from the text costs a parse at that moment. The text is there as long as the chunk is [C]. Not tried [U].

## The way to the default

The owner decided on 2026-12-24 (as the lead reports it): the engine becomes the default for everybody when all checks pass and the
reviewer agrees, and one setting turns it off. The switch is a commit of its own. This list changes the order of the steps above: Lua 5.5
and bytecode come before the switch.

| # | What stands in the way | What proves it done | State |
|---|---|---|---|
| 1 | A call from C# into a Lua function cost 13 to 20% more (NativeAOT, ARM64) | The `host_` and `lua_` loops of `ClrCalls`: no row above 1.05, in instructions and in time on ARM64 | instructions below; ARM64 not run |
| 2 | Each number written to a register is a write barrier in Unity's default mode (incremental collector) | `numeric_loop` and `float_math` as IL2CPP code with barriers, near their times without | done: the nine games take 0.72 of the time of the stack engine with the incremental collector and 0.65 without (IL2CPP, x64, measured by the lead) |
| 3 | Loading took 15 to 24% longer, because both forms are compiled | `load_tiny` and `load_5kb` not above 1.02, in instructions and as IL2CPP code | done: instructions below |
| 4 | Lua 5.5 | Its suites and random programs, engine on against off | done, all of it |
| 5 | Chunks from bytecode ran as stack code | The corpus in bytecode mode on register code; damaged dumps leave the script usable | a dump holds it; a load takes it when a check of it is there |
| 6 | Functions stay stack code and nobody is told | A list in the documentation with the reasons, and a test that fails when the list grows | done: [register-code.md](../register-code.md). No way to ask at run time: nobody needs one yet |
| 7 | The review, and all suites on every runner, engine on and off | The counts in the report | each time |

**Point 1.** `RegisterLoop` passed or held a `LuaValue` by value in some 45 places. .NET and Mono give each a place in the method's frame and clear all
of them at every entry: 1,056 bytes, 110 of the 233 instructions for an empty function [S]. The loop now passes references, small methods beside
it hold the copies, and a return to C# does not clear the registers twice. **Rule: no `LuaValue` by value inside `RegisterLoop`.**

Instructions against `next` (`583abeb5`), x64, `ClrCalls` with `REGISTER_VM=1` [S]:

| | Before | Now | Engine off, before | Engine off, now |
|---|---:|---:|---:|---:|
| NativeAOT, 26 loops of `host_` and `lua_` | 1.156 | 0.981 | 1.023 | 1.014 |
| Mono, 26 loops | 1.100 | 0.983 | 1.017 | 1.007 |

The highest row as NativeAOT code is 1.054. A function that adds its two arguments takes 43 instructions fewer than on the stack engine, one that
returns its argument 62 more. With the engine off, the 105 loops of `VmLoops` take 1.002 of the time on Mono (best of 7
rounds; the same build against itself 1.001), measured one small step before the last.

**Point 3.** 18% of the instructions of a load went into fusing the stack code, which only its own loop profits from. A function with register code runs
as stack code only for a debugger, and that runs the original instructions. So only functions that fall back are fused, and the compiler's lists
stay for the next load. Instructions against `next` at `6d62eacd` [S]:

| | NativeAOT, before | now | Mono, before | now |
|---|---:|---:|---:|---:|
| `load_5kb` | 1.122 | 0.958 | 1.137 | 0.985 |
| `load_tiny` | 1.192 | 0.976 | 1.216 | 1.006 |

Compiling the stack form only when something asks for it would save at most the 13% that its compiler takes, and needs the syntax tree or a second parse,
and error positions of their own (step 4). Not worth it before that step. One thing gets slower: a function that a debugger moved to the stack code and
left runs unfused until it returns.

**Point 5.** A dump has the register code in a block after everything else, with its length in front (flag 8 of the header). This differs from step 5 above,
where dumps hold only register code: the stack code stays in, so nothing is lost for a debugger and there is still a way back. The block has a version of its own;
each function has its length and all counts before its arrays, and addresses of stack code count from the start of the function, so that a check can read it
without trust in anything before it. `Processor_RegisterDump.cs` describes the bytes.

The stack code of a dump is checked at every load (`DumpCheck.cs`), and so is the register code, by rules of its own (`DumpCheck_Registers.cs`,
[2026-12-24-checked-register-code.md](2026-12-24-checked-register-code.md)): a `Script` with the option takes the register code of a dump that passes,
and one without it does not read the block. There is no way to load a block unchecked.

Size [S], bytes, every `.lua` file of the repository above 1 KB that compiles, 44 files with 188 KB of text as Lua 5.2:

| Dump | Before | Now, stack code | Now, with register code |
|---|---:|---:|---:|
| with lines | 328,191 | 281,666 (-14%) | 414,280 (+26%) |
| without lines | 246,003 | 245,725 | 378,339 (+54%) |
| with lines, `gzip` | 138,836 | 137,087 | 209,819 (+51%) |

The first form of the block took 162 KB of the first row, this one takes 133: which operands an instruction has comes from its opcode, a small register shares a byte with
the step to the next stack address, statements and scopes take one byte in the usual case, and what a function does not have is not there. A location now says how
many instructions have it. 120,000 dumps with the block, half with random bytes changed and half changed by somebody who knows the format
(`CheckedBytecode`), did nothing that a script could not do. As Lua 5.5 the numbers are the same within 1%.

**The size of the loop's method matters twice** [S]. (1) Every `ref LuaValue` variable of a case that lives over a call is a place in the frame, and
all are cleared at each entry: with the instructions of Lua 5.5 there were about 100, 1,040 bytes. The cases share six now, and 336 bytes are left. (2) The compiler of
.NET stops inlining after a budget. With 5.5 it ran out in the middle of the method: 40 `Peek`, 12 `Set` and four `SetNumber` in the later
cases, `Call` and `Ret1` among them, had become calls. The slow paths save their position with a method that is not inlined, and all of
those are inlined again. Both together took the 105 loops as NativeAOT code from 0.797 to 0.775 of the stack engine (Lua 5.2 mode) and from 0.788
to 0.772 (5.5 mode). To look: `DOTNET_JitDisasm=RegisterLoop` with `DOTNET_TieredCompilation=0`, and search it for calls of these methods.

**The state for the switch** [S]: `batch/2026-12-24-p` (`c48d529f`) joined, instructions of the engine on and off against that batch.

| | All 105 loops, on | Nine games, on | All, off |
|---|---:|---:|---:|
| Lua 5.2 mode, NativeAOT | 0.776 | 0.664 | 0.997 |
| Lua 5.5 mode, NativeAOT | 0.773 | 0.715 | 0.997 |
| Lua 5.2 mode, Mono | 0.747 | 0.633 | 0.995 |
| Lua 5.5 mode, Mono | 0.743 | 0.669 | 0.995 |

Dearer than on the stack engine: `coro_switch` (1.04 to 1.09), `pcall_err` (1.02 to 1.06), `coro_create` (1.02 to 1.04), `str_upper` (up to 1.09), and by 2% or less `tinsert_front`, `str_byte4`, `load_tiny` and a few calls of C#
functions. `grid2d_read` shows 2.1 on Mono in the 5.5 series: a collection of what the loops before it left falls into it, and its own code runs
the same instructions as alone (0.60).

**A debugger that attaches in the middle of a run** [S]. `src/DevTools/Research/Debugger/midway` attaches at a random `print` of a random program, steps,
notes the call stack and the variables of six frames, assigns locals and detaches, on both engines. It found one crash (the view of the value
stack read registers that calls had used) and four places where register code said too early or too late that a local is in scope: the end of an
iteration, a closure's local after its block, the closing of a block and of a function. After the fixes 3,750 programs with about 107,000 stops
are equal but for one, where the stack engine shows a local that `goto` has left. **Running a debugger on register code itself (step 4) brings
the user nothing while the stack code exists.** It is needed before the stack code can go, not before the switch.

**The seams between both kinds of code** [S]. A program, `mix.py`, put a construct without register code into a random half of the
functions of random programs; since every construct has register code, `SPLIT=mixed` of
`src/DevTools/Research/Lua52/programs/modes` loads every other function as stack code instead. 1,900 such programs give the same on both engines: as they are, with a yield every seven instructions and
after a stop by the host (Lua 5.5), and with a debugger midway (43,000 stops). The unit test `RegisterVm_BothKindsOfCodeCallEachOther` goes 200 calls deep, alternating, with
an error, a yield, an endless loop that the host stops, a memory limit and a debugger that leaves after 1 to 200 stops. With `feat/await` joined in a
scratch copy, the 1,974 runs of `AwaitHarness` are the same on both engines, also mixed (four seeds) and with waits 200 calls deep. One difference: the position of an error in
the continuation of a C# tail call ([MIGRATING.md](../MIGRATING.md#scripts-run-as-register-code)).

**The stack that grows in the middle of an instruction** [S]. The loop holds the array of the value stack in a variable. A push can replace the array, and
the loop then has to fetch it again. `src/DevTools/Research/StackStress` makes every push that adds a slot do that and looks for reads and writes of
the old array. It found one lost write: after `global x = v` (Lua 5.5) the loop went on with the old array, so the next writes to locals were
lost until the next call. All other uses were reads directly after the growth, of values that nobody had changed yet: a second operand after the push of the first. Both
operands go up together now. The stack engine showed nothing. The growing also clears the old array: a reference to it that is left in a
native frame kept 20 tables alive in an IL2CPP player.

**What Lua 5.5 costs a 5.2 script on the stack engine** [S], 105 loops counted against the version before it. NativeAOT: 3.4% more
instructions. 2.6 of these points come from the layout of `LuaValue`: `Integer` and `Number` share their bytes, and .NET does not keep the
fields of such a struct in registers, so every copy goes through memory. The form without that, `MOONSHARP_COMPACT_VALUES`, takes 0.7% more.
It changes the other cases so (compact against shared bytes; Lua 5.5 mode, all loops):

| | stack engine | register engine |
|---|---|---|
| NativeAOT | 0.975 | 0.996 |
| Mono | 1.010 | 1.014 (numeric loops up to 1.09) |

Mono shows no cost for 5.2 scripts in either form (0.993). IL2CPP, which decides, is not measured: its C++ compiler can treat both
forms otherwise. Two sharp edges of the compact form: it converts bits through `BitConverter`, and 32-bit x86 may change them.

## Three costs to fix (step 2)

Instructions per operation on Mono [S]:

| | Stack | Register | Where the difference is |
|---|---:|---:|---|
| `coro_switch` | 5,341 | 5,811 (+470) | `RegisterFinish` 210, `StackAddress` 128, `ClearRegisters` 69, less what the stack loop does |
| `meta_call` | 3,249 | 3,579 (+330) | `RegisterStart` 171, `RegisterFinish` 154, `StackAddress` 92 |

- **`RegisterFinish`** looks up the instruction that waited for a call and stores its result. A `Call` into one variable, the common one, can
  be finished where the callee returns, as a call between two register functions does already.
- **`StackAddress`** turns a register address into the stack address that error positions use. It goes away with addresses of its own (step 4), and
  before that a C# call can ask for it only when it raises an error, as B does with the location of a call.
- **`RegisterStart`** is the general way into a function. `__call` moves the arguments up by one and can then use the way of a normal call.
- **A register keeps its last object** until it is used again; all are cleared when the call from C# returns [C]. Inside one long call an object can
  live longer than today. The compiler knows where the scope of a local ends and already closes captured ones there. Clearing at each end of a
  scope costs an instruction per block and iteration, which is what the stack VM pays [U]. Cheaper: clear only registers that hold no number for certain, at the end of a
  loop and not of each iteration; clear what lies above the running frame when a coroutine suspends. Then an object lives at most until its loop ends.
  To decide by measuring both.

`f(none(), 1)`, with `none` returning nothing, gives a C# function nil. That is Lua's behaviour. It stays and goes into MIGRATING with step 3.

## The collector is part of the speed

`game_vectors` gained nothing as IL2CPP code (1.00). The lead's instruction counts there say why: without the collector's marking (`GC_mark_from`) registers
take 0.81 of the instructions, close to Mono (0.77) and NativeAOT (0.79). The marking itself grew by 54%.

On Mono the program's work splits so [S]: of 22,100 instructions per operation 11,000 are the same in both VMs (tables, their entries, field caches,
`setmetatable`), the stack VM's own part is 11,100 and the register VM's 6,100. About 3,800 of the shared part are allocation, clearing memory, hashing and
`setmetatable`.

The lead then ran the program with and without the other loops of `ops.lua` loaded, as IL2CPP code (counts inside the instruction loop, in millions; as
reported, the raw files were not seen here):

| | `ops.lua`, stack | registers | `vectors.lua`, stack | registers |
|---|---:|---:|---:|---:|
| All instructions | 554.7 | 485.0 (0.87) | 555.1 | 456.3 (0.82) |
| Marking | 53.0 | 81.8 | 48.8 | 53.5 |
| Collections | 23 | 30 | 44 | 47 |
| Marking per collection | 2.30 | 2.73 (+18%) | 1.11 | 1.14 (+3%) |

So **the loaded code is the cause**. With all loops loaded each collection marks 18% more, which is the size of the register code beside the stack code, and there
are 30% more collections. With this program alone both nearly go. What registers keep alive is worth 3% at most here. Why there are more collections
at the larger heap was not looked into; it is the collector's own timing.

Two rules follow. Arrays whose elements hold no reference are not scanned (the lead's reading of il2cpp), so instructions stay structs of numbers. And each object that
hangs on an instruction costs at every collection of the whole game, also while no Lua runs. That is the case for B under the registers. **The Mono and .NET
collectors do not show this effect** in the times above, so every step needs one run as IL2CPP code, with the collections counted, before it is called faster on phones.

One gain is known for programs of this kind: a constructor such as `{x = 1, y = 2}` hashes the text of each field name every time, 473 of the
instructions above, four hashes per operation [S]. The batch branch has ended that for the stack VM (`InitFieldF` adds the field through its inline cache,
which knows the hash) [C]. `InitField` of register code needs the same in step 1.

## How to know that both are equal

What found faults in the prototype and in B, in order of worth:

1. Random programs with register code on and off, compared to the byte with error texts, names and positions. One fault, in the order of evaluation.
2. The unit suite with the option in both settings.
3. Dumps against the build before, byte for byte (step 0 to 4).
4. The corpus, limits included, in three modes.
5. A debugger attached at a random instruction.

Missing and needed before step 1 is done: random programs that load their functions one by one, in chunks of their own (results cross chunks), programs with
Luau's syntax, and programs under a memory limit.

## When to stop

- After step 1: more than 5% of the functions of real scripts fall back, or a suite needs an exception that a script could see.
- After step 3: the game programs are above 0.8 on an ARM64 device. Then B stays and the register code goes, which costs one revert.
- Before step 5: any open fault that only the option hides.

## For the owner

1. Whether to build it at all. The lead has decided for it, off by default; ROADMAP still has the decision of 2026-10-29 to wait for a real player. The IL2CPP
   run had no engine and no ARM processor.
2. Dumps of earlier versions at step 5: refuse them (nothing to write) or translate them (about 500 lines [U]).
3. Whether GitHub's ARM64 machines may be used for the run that `arm64-bench.yml` describes.

Not known to this plan: how the memory limit's accounting and Luau's loops look in register code. They are not in the prototype's base.
