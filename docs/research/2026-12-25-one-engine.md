# One engine: what the stack engine is still needed for

Date: 2026-12-25. Commit: `batch/2026-12-25-h` at `10add8ab`. Found by reading the source; nothing was measured for this
page, and the numbers of other pages are marked [S] with their page. [C] is read in the code at that commit, [U] is an
estimate. Paths are below `src/MoonSharp.Interpreter`.

The owner's decision: the stack engine is deleted once everything runs on register code and a phone has run it. This
page says what "everything" still lacks, in what order to do it, and what can go at the end. It continues
[the list of the readers of stack code](2026-12-25-stack-code-readers.md), whose groups A to E are used below.

## Summary

- **Every function has register code** since 2026-12-25, but one with more than 16,000 registers. Nine shapes had none.
- **The debugger** needs stack code for nothing since `feat/debugger-no-way-out` [C].
- **A dump** holds stack code and, beside it, register code; the load takes the names, positions, field keys and inner
  functions of the register code from the stack code of the same dump (`AddWhatStackCodeHas`,
  `Execution/VM/Processor/Processor_RegisterDump.cs`) [C]. A dump without stack code is a new format, not a smaller one.
- **The register compiler runs after the stack compiler** and reads what that left in the tree: addresses, symbol
  lists, the length of a function (group D) [C]. This is the largest piece, and nothing can be deleted before it.
- Until the delete, every step is a change that both engines pass, so each can go in alone.

## 1. The nine shapes

All of them have register code now. `RegisterVm_TheFunctionsThatStayStackCode` listed them, and went with the last one: a
construct that the register compiler does not know ends the load, and one way back to stack code is left, for a function
with too many registers [C]. For each: where the compiler gives up, why, and what moves it. Days are [U].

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

**What is left:** a function with more than 16,000 registers, one for each local in all its blocks and one for each value
that waits, such as the arguments of a call. An instruction names a register with 16 bits, of which the sign says
"constant". Lua stops at 200 locals and 255 registers. Two tests hold that MoonSharp loads such a program:
`Load_ManyUpvalues` (60,000 locals, and as many upvalues) and `RegisterVm_MoreRegistersThanAnInstructionCanName`. When
the stack engine goes, it becomes a syntax error in Lua's words, "function or expression needs too many registers", and
the two tests change; that is a decision (below).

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

## 2. Everything else that needs stack code

| What | State | What it takes |
|---|---|---|
| **A debugger** | Nothing left [C]. `ByteCodeStepIn`, `-Over`, `-Out` are steps by statement in register code | When no function is stack code: `OpCode.Trap`, `ByteCode.Traps`, `ListenDebugger` for stack code and the stack half of `BreakpointTraps.cs` go |
| **The statement checks of a dump** | **Done.** `CheckHandOver` asked that each statement of register code starts with the values of the stack code at its address, for the debugger's way out, which is gone [C] | Two parts of it stay, in `CheckStatement` and `m_LiveTo` (`DumpCheck_Registers.cs`): a local in scope has a value, because a debugger that stops there shows it, and a register above `RStatement.Temporaries` is not read again, because a checkpoint clears it (`ForgetDeadTemporaries`). So `Temporaries` stays (`CheckedRegisters_AStatementStartsWithTheRegistersThatItSays`) |
| **Chunks from bytecode without register code** | Run as stack code [C] | The lead's decision: refused, "make this bytecode again with this version". A dump of MoonSharp 2.0.0 is refused today: one format number, `DUMP_CHUNK_VERSION`, and every other is "the chunk was made by another version of MoonSharp: compile it again" (`Processor_BinaryDump.cs:238`) [C] |
| **A dump with register code** | The register block leaves out what the stack code beside it has [C] | The block holds them itself: symbol lists, positions, keys of the cache sites, the records of the inner functions, names. Then the stack code leaves the format and the format gets a new number. `DumpCheck.cs` (the check of stack code, 1,156 lines) goes; the rules of `DumpCheck_Registers.cs` that compare with stack code go or change. 2 to 3 days [U], the dump session's ground |
| **`RegisterVm = false`** | Compiles stack code only | Ignored: the property stays, is marked obsolete, and MIGRATING says so. A dump load with it off (`Processor_RegisterDump.cs:307`) reads the register code all the same |
| **Group A**, register code that reads a stack instruction as data | Partly done (the list's "Done") | `ExecIndex` and `ExecIndexSet` with the key and the cache as arguments; the opcode bits of a call (`ThisCall`, written with brackets); `<close>` and `global` by name from `K` |
| **Group B and C**, errors, `debug`, the identity of a function | Positions and names done; the entry address is a number that nothing reads for register code [S] | `Closure.EntryPointByteCodeLocation`, `WatchItem.Address`, `InterpreterException.InstructionPtr`: see the public names |
| **Group D**, the register compiler behind the stack compiler | Not begun [C] | The register compiler fills `SymbolLists` itself and takes positions from the nodes. `RegisterProto.Stack` and `RStatement.Address` become numbers of source references, which `Sources` already is. The largest piece: 3 to 5 days [U] |
| **The loop around register code** | A call from C#, a coroutine and a return go through `Processing_Loop` and the six shared return addresses at the start of a chunk [S] | Stays in a small form: what is left of `Processor_InstructionLoop.cs` is the entry, the exits and the functions that both engines call (`ExecIndex`, the calls of C#, metamethods) |

## 3. Tests and tools

Counted at the commit [C]:

- 36 test files name the option or `REGISTER_VM`; 17 lines set `RegisterVm = false`. Tests that compare the two engines
  (`RegisterVm_*` with both, `Compare_*`, the await engines, `tracebacks.py` side by side) lose their second side; what
  they compared is then held by the differential cases against real Lua and by the corpus. Before the delete each of
  them needs a look: is its expectation written down, or is it "the same as the other engine"?
- The four runs of the unit suite (`REGISTER_VM` 1 and 0, Lua 5.5 and 5.2) become two. Three workflows name the
  variable.
- 42 files of `tools/controls/faults` name it, 7 with `REGISTER_VM=0`: faults planted in stack code go with it, the
  others lose the variable.
- `src/DevTools/Research`: `VmLoops`, `RegisterVm`, `CheckedBytecode`, `AwaitHarness`, `Rivals` switch engines to
  compare. They keep working while the option is ignored; their numbers for the stack engine end with the last commit
  that has it, which the page of each should name.
- `src/Unity/PhoneTest` measures both engines on a phone. The last run with both is the record to keep
  ([engines on a phone](2026-12-25-engines-on-a-phone.md)).

## 4. What can be deleted then

Lines are of the files at the commit [C]; how much of a shared file goes is [U].

| What | Lines | Goes |
|---|---:|---|
| `Execution/VM/Processor/Processor_InstructionLoop.cs` | 5,285 | The loop and the `Exec` functions of opcodes that only it runs: about half [U] |
| `Execution/VM/InstructionFusion.cs` | 732 | All |
| `Execution/VM/DumpCheck.cs` | 1,156 | All, with the stack code in a dump |
| `Execution/VM/ByteCode.cs`, 51 uses of `Emit_` | 1,009 | The emitters and the tables of stack code: most [U] |
| 16 `Compile(ByteCode)` methods of the tree, `Tree/Statements`, `Tree/Expressions` | | The bodies; the nodes stay |
| `Execution/VM/OpCode.cs`, `Instruction.cs` | 405 | All but what the six shared addresses need |
| `Processor_BinaryDump.cs`, the stack half of `Processor_Debugger.cs` and `BreakpointTraps.cs`, `Processor_VariableNames.cs` for stack instructions | | Parts |
| `RegisterProto.Stack`, `RStatement.Address`, the copies for fusion | | Fields |

Together about 7,000 to 9,000 of the interpreter's 82,159 lines [U].

- **DLL:** not measured. The DLL has 907,264 bytes on the step 3 branch [C]. A count by method in the built DLL is the
  first thing to do in the batch that deletes; a guess from the lines is 60 to 90 KB [U].
- **Memory of a loaded function** [S, [kept by a load](2026-12-25-kept-by-a-load.md)]: stack code is 9,299 of the
  22,556 bytes that a script keeps for each KB of source on .NET, and 10,197 of 24,690 in the model of IL2CPP. Without
  it, and with the 0.3 KB that register code then has to know itself, a script keeps about 10 KB less for each KB of
  source: 43%.
- **Time of a load** [S, [the list of readers](2026-12-25-stack-code-readers.md)]: making stack code is 21% of the
  instructions of a load on Mono, 17% on .NET 8, and 35% of the bytes that a load allocates.
- **Speed of scripts:** none expected. The loop of register code does not change.

## 5. Public names

| Name | Proposal |
|---|---|
| `ScriptOptions.RegisterVm` | Stays, does nothing, `[Obsolete]` with the reason. It is on the list "may change" of `ApiCheck` [C]. MIGRATING: a host that turned it off gets register code |
| `DebuggerAction.ActionType.ByteCodeStepIn`, `-Over`, `-Out` | Stay; steps by statement (decided on 2026-12-25) |
| `DebuggerCaps.CanDebugByteCode`, `IDebugger.SetByteCode(string[])` | Stay, so that a debugger of a host compiles. `SetByteCode` is no longer called, or gets a listing of register code: a decision, the first is less work |
| `Closure.EntryPointByteCodeLocation`, `WatchItem.Address`, `InterpreterException.InstructionPtr` | Stay as numbers. Proposal of the list of readers: -1, or a position in register code; a host can only have used them as an identity or in a log |
| `Script.Dump`, `LoadVerifiedDump`, `CanLoadDump` | Stay. `CanLoadDump` answers false for a dump of the old format |
| `IDebugger.GetAction(int ip, SourceRef)` | Stays; `ip` is the number of the statement's position, no address |

Nothing public has to be removed for one engine.

## 6. Order

1. This page.
2. The eight small shapes, then nesting, then the long function: each a commit with its tests. **Done.**
3. `CheckHandOver` out of the check of a dump. **Done.**
4. Group A, what is left of it.
5. Group D: the register compiler without the stack compiler. From here a load can leave the stack code out, behind a
   switch that only tests set, and the unit suite runs both ways.
6. The dump: the register block complete, the new format number, a dump without it refused.
7. `RegisterVm = false` ignored; the tests and tools of section 3.
8. A full run and a phone test. Then, when the lead says so and not before, the delete, in a batch of its own, with the
   size of the DLL, the memory of a load and the time of a load measured before and after.

Steps 2 to 4 change nothing that a host can observe except the shapes that get faster. Step 6 breaks every dump on
disk once, which a new format number does anyway.

## Needs a decision

- A function with more than 16,000 registers, when the stack engine goes: the syntax error of Lua, as proposed in part 1,
  or instructions that reach further. Nobody writes one by hand; a generated file can be one long list of locals.
- `IDebugger.SetByteCode`: no longer called, or a listing of register code.

Decided on the way: `function(..., a)` stays accepted in Lua 5.2, because refusing it would stop scripts that run, and
nesting goes as deep as the parser takes it.
