# One engine: what the stack engine is still needed for

Date: 2026-12-25. Part 1 was written at `10add8ab`, the rest at the end of the work, on `refactor/one-engine` at `76a58482`. [C] is read in the code
or measured there, [S] comes from another page, [U] is an estimate. Paths are below `src/MoonSharp.Interpreter`.

The owner's decision: the stack engine is deleted once everything runs on register code and a phone has run it. This
page says what stood in the way, and what goes with it. It continues [the list of the readers of stack code](2026-12-25-stack-code-readers.md).

## Summary

- **Nothing needs the stack engine any more** [C], except a script that asks for it (`RegisterVm = false`), bytecode of such a script, and a chunk
  with a function of more than 16,000 registers. A load makes register code alone, and a dump holds it alone.
- **The delete is one command:** `python3 src/DevTools/Research/OneEngine/delete.py` takes 8,328 lines out of 66 files, by a list of lines. It has not
  been run on any branch: the lead says when.
- **It was tried in a copy** [C]: that builds, 2,912 unit tests pass in each version of Lua, and the 62 that do not are listed in part 3. The corpus
  passes from source and from bytecode, 470 of 470, and the official tests of Lua 5.5.1 stop where they stop today.
- **What it saves:** 78,336 bytes of the DLL (912,384 to 834,048), and 89 KB of the download at High on ARM64 (89,256 bytes, IL2CPP,
  compressed), 96 KB at Minimal.
- **What a host can still see change** is in part 5: four things.

## 1. The nine shapes

All of them have register code now. `RegisterVm_TheFunctionsThatStayStackCode` listed them, and went with the last one: a
construct that the register compiler does not know ends the load, and one way back to stack code is left, for a chunk with a function
of too many registers [C]. For each: where the compiler gives up, why, and what moves it. Days are [U].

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

**What is left:** a chunk with a function of more than 16,000 registers, one for each local in all its blocks and one for each value
that waits, such as the arguments of a call. An instruction names a register with 16 bits, of which the sign says
"constant". Lua stops at 200 locals and 255 registers. Such a chunk is stack code as a whole. Two tests hold that MoonSharp loads it:
`Load_ManyUpvalues` (60,000 locals, and as many upvalues) and `RegisterVm_MoreRegistersThanAnInstructionCanName`. When
the stack engine goes, it becomes the syntax error "function or expression needs too many registers", Lua's words.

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
| **The register compiler behind the stack compiler** (group D) | It reads the syntax tree alone, breadth first: the functions and their upvalues, positions from the statements and expressions, names, statements and scopes. The stack compiler runs only for `RegisterVm = false` and for the chunk of part 1 |
| **A dump** | Holds register code or stack code, never both; number 0x172. `RegisterCheck.cs` checks register code by itself, with rules for what the stack code said before: positions, inner functions and upvalues, caches and their keys. 1,100,000 changed dumps with poisoned registers: refused, an error of the script or a stop, nothing else ([attack](2026-12-24-checked-register-code.md#since-2026-12-25-a-dump-of-register-code-alone)) |
| **Chunks from bytecode without register code** | "bad binary format (the chunk has no register code: make this bytecode again with this version)" where `RegisterVm` is on; dumps of earlier versions are refused by their number, with the same advice |
| **Group A**, register code that read a stack instruction | [What each read became](2026-12-25-stack-code-readers.md#done) |
| **Groups B and C**, errors, `debug`, the identity of a function | From the register code of the frame. The number of a function is its place in the chunk, from 6 on; `InterpreterException.InstructionPtr` is -1 |
| **The loop around register code** | Of the 5,339 lines of `Processor_InstructionLoop.cs` 3,125 stay: the entry, four ways back into register code, and the functions that its instructions share (`Index`, calls of C#, metamethods, errors) |

## 3. Tests and tools

The 62 tests of the unit suite that fail in the copy without the stack engine, in both versions of Lua [C]:

- **Go**, because they are about stack code itself: the 23 `Checked_*` of `CheckedBytecodeTests` (`DumpCheck`; the rules of register code have the
  24 `CheckedRegisters_*`); 7 of `CompilerFusionTests` (`Arithmetic_LocalAndConstantOperandsAreOneInstruction`, `Compare_ConditionIsOneInstruction`,
  `Compare_WhileConditionIsOneInstruction`, `Constructors_FieldOfALocalOrAConstantIsOneInstruction`, `Folding_ConstantOperandsAreOneOperand`,
  `ForLoop_EmptyIterationIsOneInstruction`, `Loops_AnIterationWithoutABodyIsTwoInstructions`); `BinDump_AWrongInstructionCountIsRefused`,
  `BinDump_DamagedJumpsEndTheLoadAndLeaveTheScriptUsable`; `ProcessorLoop_LeavesNoObjectInAFreeSlot` (its twin is
  `RegisterVm_LetsGoOfObjectsWhileTheCallRuns`), `Debugger_GetsTheBytecodeOfALoopInLuausSyntax`, `RegisterVm_RunsFewerInstructionsPerIteration`.
- **Lose their second side**, the run with `RegisterVm = false`: the `(False)` of 11 `RegisterVm_*` tests (the nine shapes, `ChainsOfAnyLength`,
  `NestingAsDeepAsTheParserTakes`), `RegisterVm_ADebuggerThatAttachesShowsTheLocals`, `RegisterVm_ADumpHoldsTheRegisterCode`,
  `RegisterVm_CompilesLua55`, `RegisterVm_TheMemoryLimitCountsTheCodeOfALoadAtOnce`, `MemoryLimit_Stacks`,
  `CallPath_ArgumentReadersAndReturnWithoutDynValues`, `Lua55_DumpNamesItsLanguageVersion`, `BinDump_TheFlagsSayWhatADumpHolds`,
  `BinDump_WithoutLocationsLeavesOutTheLocationTable`, `BinDump_EachCheckOfTheReaderRefusesItsDamage`.
- **Get another number or text:** `Load_ManyUpvalues` and both `RegisterVm_MoreRegistersThanAnInstructionCanName` (the syntax error),
  `ProcessorLoop_AutoYieldCountsEveryInstruction`, `MeasureMemory_CountsCompiledCode`, `MeasureMemory_FindsWhatOneObjectAloneHolds`,
  `BinDump_TheFormatHasANewNumberWhenTheInstructionsChange`.

Also:

- The four runs of the unit suite (`REGISTER_VM` 1 and 0, Lua 5.5 and 5.2) become two. `ci.yml`, `hosting.yml` and `arm64.yml` name the variable.
- `tools/controls/faults`: the faults with `REGISTER_VM=0` are in stack code and go; the others lose the variable.
- `src/DevTools/Research`: `VmLoops`, `RegisterVm`, `CheckedBytecode`, `AwaitHarness` and `Rivals` switch engines to compare. They go on running;
  their numbers of the stack engine end with the last commit that has it.
- `src/Unity/PhoneTest` measures both engines. The last run with both is the record to keep ([engines on a phone](2026-12-25-engines-on-a-phone.md)).

## 4. What goes

`src/DevTools/Research/OneEngine/delete.txt` has every line, for the files as they are at `76a58482`; `delete.py` applies it, and refuses when one of the
files has changed since (its first lines say what to do then). It was found by cutting the entries of the stack engine, the loader, the dump and
the loop, then letting .NET's linker say what the public API no longer reaches, and then by hand what a shared function did for stack code.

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

Together 8,328 lines, and 114 come in their place [C]. After it the comments that explain register code by "as the stack code does" need a reading.

Measured on the copy [C]:

| | With the stack engine | Without | |
|---|---:|---:|---:|
| `MoonSharp.Interpreter.dll`, `netstandard2.0` | 912,384 | 834,048 | -78,336 |
| A program with the library as IL2CPP code, stripped file | 9,754,672 | 9,543,584 | -211,088 |
| Its machine code | 5,173,369 | 5,037,990 | -135,379 |
| Its metadata | 1,796,896 | 1,762,908 | -33,988 |
| **File and metadata, compressed** | 4,041,596 | 3,944,706 | **-96,890** |
| What a chunk `a = 1` holds, by the memory limit | 1,940 | 1,688 | -252 |

The program is `tools/size/probe/Program.cs`, built by `src/DevTools/Research/UnityLocal/size.sh` with Unity 6000.0.85f1's own linker, il2cpp and libil2cpp:
x64, `-Os`, Minimal, incremental collector, `edf6746f` and the copy at that commit. It has no engine in it, so it is no player [U for the phone's bytes;
[one was within 0.6%](2026-12-25-binding-size.md#the-library)].

The same at `d3c900d3`, before and after `delete.py`, file and metadata compressed. High is the rule set "Experimental" of `size.sh`; each program ran, the ones
for ARM64 under qemu [C]:

| | With the stack engine | Without | |
|---|---:|---:|---:|
| ARM64, High | 3,126,162 | 3,036,906 | **-89,256** |
| ARM64, Minimal | 3,991,053 | 3,894,786 | **-96,267** |
| x64, High | 3,171,871 | 3,080,351 | -91,520 |
| ARM64, High: machine code alone, not compressed | 4,283,972 | 4,144,476 | -139,496 |

Unity's linker crashed once in seven builds (x64, High, with the stack engine) and not when the same build ran again.

**Until the delete this branch costs a player 12,877 bytes more** than the commit it began from (`121698ab`: 4,028,719), more than the 5 KB that a change
should cost. The reason: both engines are still there, and each now stands alone. The check of register code no longer leans on the one of stack code, a dump
has a writer and a reader for each, and the register compiler finds positions, names and functions that the stack compiler found for it. With
the delete it is 84,013 bytes less than before the branch.

Time and memory of a load, and the size of a dump, do not change with the delete: they changed when a load left the stack code out
([numbers](../MIGRATING.md#a-load-makes-register-code-alone-and-a-dump-holds-nothing-else)). The nine games take 1.002
of the instructions of `next` (`d5943c74`) on this branch and 1.003 in the copy, at most 1.006 (`game_results`, `game_behaviour`): NativeAOT, callgrind,
`VmLoops/count.sh`.

## 5. What a host can still see change

No public name has to go.

1. **`ScriptOptions.RegisterVm = false` does nothing.** Proposal: the property stays, `[Obsolete]` with the reason. A host that turned it off gets fewer
   counts in `InterruptHandler` and `AutoYieldCounter`, and `f(none(), 1)` passes nil where stack code gave a value of type `Void`; and in
   `for k in a, b, f()` of Lua 5.5 the second result of `f` is closed at the end, as in Lua, which stack code forgets.
2. **Bytecode of stack code** is refused in every script, as it is today where the option is on. `Script.CanLoadDump` says so.
3. **A function that needs more than 16,000 registers** is a syntax error.
4. **`Script.MeasureMemory` and the memory limit** count 252 bytes less for each chunk and 36 less for each function.

What stays as it is after this branch: `DebuggerAction.ActionType.ByteCodeStepIn`, `-Over` and `-Out` are steps by statement;
`IDebugger.SetByteCode` and `GetAction` have the text of register code; `Closure.EntryPointByteCodeLocation` and `WatchItem.Address` are the number of a
function in its chunk; `InterpreterException.InstructionPtr` is -1.

## 6. Order

1. This page, the nine shapes, the checks of a dump, group A, group D, the dump: **done.**
2. A phone runs this branch ([engines on a phone](2026-12-25-engines-on-a-phone.md)).
3. When the lead says so and not before, in a batch of its own: `delete.py`, the tests and tools of part 3, `RegisterVm` obsolete, MIGRATING with part 5.

Decided on the way: `function(..., a)` stays accepted in Lua 5.2, because refusing it would stop scripts that run, and
nesting goes as deep as the parser takes it. `IDebugger.SetByteCode` lists register code: a debugger that shows it goes on working.
