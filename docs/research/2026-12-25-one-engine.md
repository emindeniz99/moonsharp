# One engine: the delete of the stack engine

Date: 2026-12-25. Part 1 was written at `10add8ab`, the rest at the end of the work, on `refactor/one-engine`; `fbd2eeac` is the last commit with the stack
engine. [C] is read in the code or measured there, [S] comes from another page, [U] is an estimate. Paths are below `src/MoonSharp.Interpreter`.

The owner's decision: the stack engine is deleted once everything runs on register code. This
page says what stood in the way, and what went with it. It continues [the list of the readers of stack code](2026-12-25-stack-code-readers.md).

## Summary

- **The stack engine is gone** [C]. Every function runs as register code, a load makes nothing else, and a dump holds nothing else. What asked for it gets a
  clear error: `RegisterVm = false`, its bytecode, and a chunk with a function of more than 16,000 registers (part 5).
- **What it saves:** 8,368 lines of the library, 79,872 bytes of the DLL (916,992 to 837,120), and 90,060 bytes of the download at High on
  ARM64 (IL2CPP, compressed), 96,947 at Minimal (part 4).
- **The results that it gave stay as a test.** 28 tests ran a program on both engines and compared. What the stack engine gave for each of
  their cases is recorded now, and register code is checked against that (part 3).
- **Two faults came to light** (part 3): `AutoYieldCounter = n` would have run n + 1 instructions after the delete, and an error at the start of a function named the
  next function of its chunk, which had been so for a day.

## 1. The nine shapes

All of them have register code now. `RegisterVm_TheFunctionsThatStayStackCode` listed them, and went with the last one: a
construct that the register compiler does not know ends the load [C]. For each: where the compiler gives up, why, and what moves it. Days are [U].

| Shape | Where it gives up | Why | What moves it | Days |
|---|---|---|---|---|
| `{ f(), x = g() }`: a call or `...` as the last positional value, named fields after it | `RegisterCompiler.cs:1986` | All values of the call lie open at the top of the frame; the fields that follow need registers above them | **Done:** a new instruction, `ROp.Pack`, makes one value of all the open ones, and the `InitArray` at the end takes it apart. Storing the positional values at once would have changed what `{ f(), [1] = v }` holds and the order of `pairs`. The check of a dump lets no other instruction read a packed value; the register code in a dump has the number 3 (`RegisterVm_ACallBeforeANamedField`, `CheckedRegisters_SeveralValuesAsOneGoWhereTheyBelong`) | done |
| `a, t[f()] = 1, 2`: a call as an index among several targets | `:898` | MoonSharp gives a userdata all values of the call as indexes; they are open, and the other targets need registers | **Done:** `ROp.Pack` of the row above, and `N = 1` of `SetTableM` and `GetTableM`, whose key is then the packed value. `t[f()] += 1` of Luau's syntax is the same shape. The register code in a dump has the number 4 (`RegisterVm_ACallAsAnIndexAmongSeveralTargets`) | done |
| `x[1, 2] = 3`: several indexes | `:890` | The same: the indexes are a list | **Done:** the indexes lie side by side, `ROp.Open` says that they are the open values, and the rest is the row above (`RegisterVm_SeveralIndexes`) | done |
| More than 120 arguments | `:2061` | The count is in `RInstr.N`, a signed byte | **Done:** a new instruction, `ROp.Open`, says that the values from a register on are the open values of the call that follows, also with the values of a last call or `...` behind them; the call takes them as it takes those of `f(g())`. The check of a dump knows it; the register code in a dump has the number 2 (`RegisterVm_ACallWithManyArguments`, `CheckedRegisters_OpenArgumentsHaveValues`) | done |
| More than 100 variables in one `for ... in` | `:1194` | The count of the variables is an operand of `IterCall`; 100 is a chosen limit | **Done:** the count is in the `IterCall`, which has 16 bits for it, and the `ForEach` before it says so with the largest byte. A loop with fewer than 127 variables has the instructions it had (`RegisterVm_AGenericForWithManyVariables`) | done |
| A constructor with more than 100 fields "as written" | `:1972` | The registers of the fields are reserved side by side, and the check of a dump looks at each at every jump | **Done:** no registers are reserved any more. Each value gets the next register, as on the value stack of stack code, and positional values that lie side by side are one `InitArray`, so the check has nothing to look at. A list with more than 2,000 waiting values stores them in parts. The counts of `NewTable` are only the room to make, and more than 32,767 are cut to that (`RegisterVm_ALongConstructorWithCalls`) | done |
| Parameters after `...`: `function(..., a)` | `:173` | The parameter's register is not its position | Lua refuses this source (`')' expected near ','`). **Done, and still accepted** in Lua 5.2: refusing it would stop scripts that run today, and [a test](2026-12-24-checked-bytecode.md) holds what it does. The parser says that this `...` is a parameter with one value, as it always was, and no list; its register is its position then (`RegisterVm_AParameterAfterVarArgs`) | done |
| An environment of its own (`Script.LoadFunction` with a table) | `:157`, `LoadsEnv` | The local `_ENV` was defined in front of the parameters, so no argument was in the register of its position | **Done:** the parser defines it after the parameters, and register code reads it from the first upvalue at the entry, as stack code does (`RegisterVm_AFunctionWithItsOwnEnvironment`) | done |
| Blocks or expressions nested about 100 deep | `:485`, `MaxDepth = 100` | The register compiler calls itself for each level, as the check of a dump does | **Done:** what the parser takes, 200 levels, has register code. Two things were deep without being nested: a chain (`a + b + c`, `a or b`, `a.b.c`, `f()()()`) is a tree as deep as it is long, and the compiler now goes down it 32 operands at a time; `a .. b .. c` and `a ^ b ^ c` are loops. 5,000 links take 70 KB of stack. Measured with 190 levels on .NET 10: 199 KB for blocks where the parser takes 148, 223 for `if` where it takes 178, and no more than the parser for calls, tables, functions and loops; on Mono never more. The limit is 450 calls, which only operators of rising priority in each other meet, 38 times `x or x and x == x .. x + x * -x ^ (`: a syntax error then, with the parser's words; Lua ends at 22 of them (`RegisterVm_ChainsOfAnyLength`, `RegisterVm_NestingAsDeepAsTheParserTakes`, `RegisterVm_OperatorsNestedTooDeepAreASyntaxError`, three lines in `EndlessRecursions.cs`) | done |
| More than 32,767 instructions, constants, field sites or inner functions | `:198`, `:233` | `RInstr.A`, `B`, `C` are 16 bits: jump targets, indexes into `K`, cache sites | **Done,** see below (`RegisterVm_AFunctionOfAnyLength`) | done |

**What was left:** a chunk with a function of more than 16,000 registers, one for each local in all its blocks and one for each value
that waits, such as the arguments of a call. An instruction names a register with 16 bits, of which the sign says
"constant". Lua stops at 200 locals and 255 registers. Such a chunk was stack code as a whole. It is the syntax error "function or
expression needs too many registers" now, Lua's words (`Load_ManyUpvalues`, `RegisterVm_MoreRegistersThanAnInstructionCanName`).

**The long function** is the one that real games have: a data file that is one table of 15,000 entries.

- **Jumps** say how many instructions they go on or back, where they named the target. So only a long way needs more than
  16 bits, and not every jump at the end of a long function. When one does not fit, the function is compiled once more,
  and each of its jumps is a short one over a `JmpX`, which has 32 bits for its target.
- **Constants** after the first 32,768 are loaded into a register by `LoadKX`, also where an instruction could name them.
- **Accesses to fields** after the first 32,768 have no cache. They are `GetTable` and `SetTable` with the name as the key.
- **Inner functions** have a number of 32 bits.

A function that fits has the instructions that it had. The nine games take 0.27% more instructions with the relative
jumps (0.6% at most, `game_vectors`; NativeAOT, callgrind, `VmLoops/count.sh`, 2afa1012 against this change), and 0.6%
fewer than before this branch. The other way, absolute jumps with a list of far targets, would have cost them nothing,
and a second kind of target in the compiler, the check of a dump and the names in errors.

## 2. What else needed stack code

All of it is done [C].

| What | Now |
|---|---|
| **A debugger** | Breakpoints, steps, a pause and an attach in the middle of a run are of register code. `IDebugger.SetByteCode` gets its instructions as text, `GetAction` a line of that text. 3,000 random programs, 117,000 stops with the variables of all frames: a debugger that is there from the start and one that comes in the middle show the same (`src/DevTools/Research/Debugger/midway`) |
| **The register compiler behind the stack compiler** (group D) | It reads the syntax tree alone, breadth first: the functions and their upvalues, positions from the statements and expressions, names, statements and scopes. |
| **A dump** | Holds register code; number 0x172. `RegisterCheck.cs` checks register code by itself, with rules for what the stack code said before: positions, inner functions and upvalues, caches and their keys. 1,100,000 changed dumps with poisoned registers: refused, an error of the script or a stop, nothing else ([attack](2026-12-24-checked-register-code.md#since-2026-12-25-a-dump-of-register-code-alone)) |
| **Chunks from bytecode without register code** | "bad binary format (the chunk has no register code: make this bytecode again with this version)"; dumps of earlier versions are refused by their number, with the same advice |
| **Group A**, register code that read a stack instruction | [What each read became](2026-12-25-stack-code-readers.md#done) |
| **Groups B and C**, errors, `debug`, the identity of a function | From the register code of the frame. The number of a function is its place in the chunk, from 6 on; `InterpreterException.InstructionPtr` is -1 |
| **The loop around register code** | Of the 5,339 lines of `Processor_InstructionLoop.cs` 3,125 stay: the entry, four ways back into register code, and the functions that its instructions share (`Index`, calls of C#, metamethods, errors) |

## 3. Tests and tools

**Tests that compared the two engines.** For 28 tests the stack engine was the reference: they ran each case with register code and without. Without a second engine
each would compare register code with itself and pass whatever it gives. So the results of the stack engine were recorded before the delete, at `c9424860`
in both versions of Lua (`StackEngineResults.Recorded.cs`, 445 KB, each text once; `src/DevTools/record-results.py` wrote it).
Register code gave the same in 27 of the 28 there [C]. The other is `RegisterVm_ADebuggerThatAttachesShowsTheLocals`: the stack engine stopped at more places by design, and
its record is that of register code. The waits of a script in every position (`src/DevTools/Research/AwaitHarness`, 6,344 results) are kept the same way.

**What went,** because its subject did:

| Test | Reason, and where the same is asked |
|---|---|
| 18 of the `Checked_*`, `BinDump_AWrongInstructionCountIsRefused`, `BinDump_DamagedJumpsEndTheLoadAndLeaveTheScriptUsable` | They damage a dump of stack code. Each rule that register code has too is in one of the `CheckedRegisters_*`, two of them new: `InstructionsAreOfTheLanguage` and `WhatWaitsToBeClosedCountsAsMemory`. `Checked_FusedInstructionsDoWhatTheirPartsDo` has none, because nothing is fused any more |
| `ProcessorLoop_LeavesNoObjectInAFreeSlot` | A rule of the value stack of stack code. `RegisterVm_LetsGoOfObjectsWhileTheCallRuns` asks it of registers |

**What changed:**

- The other `Checked_*` damage a dump of register code. `Checked_OneChangedNumberDoesNotLeaveTheSandbox` changes each operand of each instruction of a program by up to 16
  either way and has a host whose locals no dump may see.
- The second run, with `RegisterVm = false`, is out of the tests of 28 files.
- Another number: the instructions of a loop in five tests of `CompilerFusionTests` and in `ProcessorLoop_AutoYieldCountsEveryInstruction` (2,930, not 2,937). Two programs
  of `MemoryLimit_Stacks` fill the stack through `...`, because register code does not keep the arguments that they had waiting. Another text: `Load_ManyUpvalues` and `RegisterVm_MoreRegistersThanAnInstructionCanName` expect the syntax error, and
  `CallPath_ArgumentReadersAndReturnWithoutDynValues` gets nil where stack code passed `Void`.
- `BinDump_TheFlagsSayWhatADumpHolds`, `BinDump_WithoutLocationsLeavesOutTheLocationTable` and `BinDump_EachCheckOfTheReaderRefusesItsDamage` ask the same of
  the format of register code.

**Two faults that this found** [C]:

- `m_AutoYieldExecuted--` in the loop looked like a line of the stack engine, which counted the instruction that enters register code. Without
  that engine it was one too many: a coroutine with `AutoYieldCounter = n` ran n + 1 instructions. The first list of this page had the test as "gets another number". The
  comparison with the old tree, instruction by instruction, said that it was a fault. The line is out, and the counts are those of register code before.
- An error before the first instruction of a function had the position of the next function of the chunk (`t:(10,20-22): not enough memory` for a line that nobody
  calls), or `bytecode:6` for a stop. The planted fault `chunk-first-instruction` went unnoticed after the delete, and led there. Repaired before the delete, in a commit of its own.

**Tools:**

- The four runs of the unit suite are two, in Lua 5.5 and 5.2. `REGISTER_VM=0` ends the test runners and `moonsharp-host` with a message.
- `tools/controls/faults`: of 137 planted faults 8 are gone with their guard, 3 are planted anew where the code is now, and all 129 are noticed.
- `CallMetamethod` and its trap are gone, though part 4 had kept them: they told a metamethod from "nothing was called" when a function began at the address after the
  operator. Register code returns to addresses below the first function, so the two cannot be the same. The fault that guarded it showed that.
- `src/DevTools/Research`: no program chooses an engine any more. `VmLoops`, `ClrCalls` and `RegisterVm/il2cpp.sh` compare two commits. The last commit with the stack engine is the
  parent of the delete.
- `src/Unity/PhoneTest` measures Lua 5.5 and 5.2. The last run with both engines is [engines on a phone](2026-12-25-engines-on-a-phone.md).

## 4. What went

It was found by cutting the entries of the stack engine, the loader, the dump and
the loop, then letting .NET's linker say what the public API no longer reaches, then by hand what a shared function did for stack code, and last by
a program that lists the private members which nothing reads.

| What | Lines |
|---|---:|
| `Execution/VM/Processor/Processor_InstructionLoop.cs`: the loop, the `Exec` functions of opcodes, fused compare, arithmetic, field access | 2,214 of 5,339 |
| `Execution/VM/DumpCheck.cs` | 1,154, all |
| `Execution/VM/ByteCode.cs`: instructions, their tables, `Emit_*` | 729 of 1,070 |
| `Execution/VM/InstructionFusion.cs` | 711, all |
| `Execution/VM/Instruction.cs`, `CodeInstruction.cs`, `OpCode.cs` (the operators of arithmetic stay), `Execution/InstructionFieldUsage.cs` | 574 |
| `Compile` and what it calls in 38 files: `Tree/Statements`, `Tree/Expressions`, `Tree/Loop.cs`, `Execution/Scopes/LoopTracker.cs` | 1,559 |
| `Processor_VariableNames.cs`, `Processor_CallInfo.cs`, `Processor_BinaryDump.cs`, `Processor_Integers.cs`, `Processor_Debugger.cs`, `Processor_Builtins.cs`, `BreakpointTraps.cs`, `Processor_ToBeClosed.cs`: the halves for stack code | 1,024 |
| A few lines in 11 more files: `SymbolRef.cs`, `Processor_Scope.cs`, `ValueStack.cs`, `Processor_Registers.cs` and others | 146 |
| `DataStructs/FastStack.cs`, nothing else uses it | 217, all |

With what the last list found 8,601 lines, and 233 come in their place [C], comments among them that explained register code by "as the stack code does".

**What it saves** [C]. The program is `tools/size/probe/Program.cs`, built by `src/DevTools/Research/UnityLocal/size.sh` with Unity 6000.0.85f1's own linker, il2cpp and
libil2cpp: `-Os`, incremental collector. High is the rule set "Experimental" of `size.sh`. File and metadata, compressed; each program ran, those
for ARM64 under qemu. It has no engine in it, so it is no player [U for the phone's bytes; [one was within 0.6%](2026-12-25-binding-size.md#the-library)].

| Program | `fbd2eeac` | without the engine | Less |
|---|---:|---:|---:|
| ARM64, High | 3,126,482 | 3,036,422 | 90,060 |
| ARM64, Minimal | 3,991,273 | 3,894,326 | 96,947 |
| x64, High | 3,172,189 | 3,080,172 | 92,017 |

Of the 90,060 bytes at High on ARM64 79,187 are native code and data and 10,873 metadata. Uncompressed the file is 140,012 bytes smaller and the metadata
33,156. Measured before [the faster start](2026-12-25-start-and-text.md) was merged; the DLL gets smaller by the same 79,872 bytes with it (916,992 to 837,120) and without it (912,896 to 833,024).

**Speed:** the nine games take 0.999 of the instructions of before, 0.991 to 1.001 (NativeAOT, callgrind, `VmLoops/count.sh`, `fbd2eeac` against the delete). Time and memory of a load, and the size of a dump, do not change
with the delete: they changed when a load left the stack code out ([numbers](../MIGRATING.md#a-load-makes-register-code-alone-and-a-dump-holds-nothing-else)).

## 5. What a host sees

What it has to do is in [MIGRATING](../MIGRATING.md#the-stack-engine-is-gone). No public name is gone.

1. **`ScriptOptions.RegisterVm = false`** throws `NotSupportedException` with what to do; the property is `[Obsolete]`. A host that turned it off gets fewer
   counts in `InterruptHandler` and `AutoYieldCounter`, and `f(none(), 1)` passes nil where stack code gave a value of type `Void`; and in
   `for k in a, b, f()` of Lua 5.5 the second result of `f` is closed at the end, as in Lua, which stack code forgot.
2. **Bytecode of stack code** is refused in every script. `Script.CanLoadDump` says so.
3. **A function that needs more than 16,000 registers** is a syntax error.
4. **`Script.MeasureMemory` and the memory limit** count 252 bytes less for each chunk and 36 less for each function.

What stays as it is: `DebuggerAction.ActionType.ByteCodeStepIn`, `-Over` and `-Out` are steps by statement;
`IDebugger.SetByteCode` and `GetAction` have the text of register code; `Closure.EntryPointByteCodeLocation` and `WatchItem.Address` are the number of a
function in its chunk; `InterpreterException.InstructionPtr` is -1.

Decided on the way: `function(..., a)` stays accepted in Lua 5.2, because refusing it would stop scripts that run, and
nesting goes as deep as the parser takes it. `IDebugger.SetByteCode` lists register code: a debugger that shows it goes on working.

## 6. The suites after it

Of the delete, `497ac00e`, on Linux x64, 2026-12-25 [C]:

| Where | Passed | Failed | Skipped |
|---|---:|---:|---:|
| .NET 10, Lua 5.5 and 5.2, each | 2,940 | 0 | 2 |
| NativeAOT | 2,915 | 0 | 27 |
| Mono, `net45` | 2,738 | 0 | 128 |
| IL2CPP of Unity 6000.0.85f1, Minimal, incremental collector (`UnityLocal/unity-il2cpp.sh`) | 2,740 | 0 | 107 |
| Java hosts: worker, CoreCLR, NativeAOT | 1,471 | 0 | 0 |

A phone (Moto G Play) passed its four tests, 42 of 42 each, with batch 36, which runs register code alone and still held the stack engine [S: reported by who
ran it]. The delete itself has run on no phone, in no editor and in no browser.
