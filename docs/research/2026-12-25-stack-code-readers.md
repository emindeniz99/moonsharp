# Who reads stack code when every function has register code

Date: 2026-12-25. Commit: `batch/2026-12-25-b` at `33c3fb1b` with `perf/load-speed` (`0c38901b`) merged. Found by
reading the source; every row is [C] unless it says otherwise. Paths are below `src/MoonSharp.Interpreter`; `P_` stands
for `Execution/VM/Processor/Processor_`.

## The question

A load compiles each function twice: to stack code, then to register code, which runs. For the 1,246 functions of the
load corpus none falls back, and the stack code of none of them is executed, yet making it is 21% of the instructions
of a load on Mono (17% on .NET 8) and 35% of its bytes
([measured](2026-12-24-load-garbage.md#with-register-code)). The goal is that the stack compiler does not run at
load and in the end is deleted. This is the list of what reads a function's stack code, or a table that only the stack
compiler fills, and so has to get its answer elsewhere first.

"Stack code" here: `ByteCode.Code` (`CodeInstruction[]`), the source reference of each address (`SourceOf`), and the
chunk's tables that the instructions index: `Constants`, `Fields` (a key and its inline cache), `Symbols`, `SymbolLists`,
names (`NameOf`).

## A. In normal flow, while register code runs

Read as data through `chunk.Code[p.Stack[pc - 1]]`, not by a jump. These come first: they are in every script.

| Where | What it reads | What register code would need instead |
|---|---|---|
| `P_Registers.cs:440` (`RegisterCache`), `:2357` | `.Ref` of the stack instruction: the `FieldSite` whose cache the two engines share. Once per instruction | A cache made from the name in `K`; nothing to share once stack code does not run |
| `P_Registers.cs:789-791` | The same for `t[k]` with a text key | The same |
| `P_Registers.cs:519`, `:532`, `:560` (`RegisterIndex`, `RegisterIndexSet`, `RegisterMember`) | The whole stack instruction, handed to `ExecIndex` and `ExecIndexSet` (`P_InstructionLoop.cs:4283`, `:4346`, `:4751`, `:4810`), which read `Fields[i.Ref].Key` and `.Cache`, `NumVal` and the opcode. Every access that the fast path does not take: a member of a C# object, `__index`, `__newindex` | `ExecIndex` with the key and the cache as arguments. The largest piece of this group |
| `P_Registers.cs:2336` (`RegisterClosure`), `:745` | `NumVal` (entry address), `Ref` and `SymbolLists[i.Ref]` (the upvalues) of the `Closure` instruction, for each function that is created | A record in the `RegisterProto`: the prototype of the inner function and its upvalue symbols |
| `P_Registers.cs:2427-2434` | The opcode of the stack call, `ThisCall` or `Call`, for each call of a C# function | A bit in the instruction; `ROp` knows it already for script functions |
| `P_Registers.cs:1075` (`RegisterReturn`) | The address of the `Ret`, when stack code or C# called or the call has handlers (`pcall`) | Nothing, once no caller is stack code |
| `P_Registers.cs:1013`, `:1932` | The stack instruction for `ExecDeclaration55` (`global` of Lua 5.5), which takes the name with `NameOf` (`P_Declarations55.cs:14`) | The name in `K` |
| `P_Registers.cs:1910`, `:1920`, `P_InstructionLoop.cs:1988`, `P_ToBeClosed.cs:79` | The stack instruction of a `<close>` variable: its slot and, for the error, its name | Slot in the instruction, name from the scopes |
| `P_Registers.cs:2302` | The stack address after a generic `for`, as the return address of the iterator's preparation | An address in register code |
| `P_InstructionLoop.cs:1214-1218`, `ByteCode.cs:102`, `:120` | A call from C#, a coroutine and `load` enter a function at its stack `Meta`, which was patched to `RegEnter` and holds the index of the `RegisterProto` | See C |
| `P_InstructionLoop.cs:3201`, `:3277`, `:3682` | What the caller does with the results: the instruction at the return address (`Ret` with one value, `TakesResults`) | The same question asked of the `RInstr` at the caller's `SavedPc` |

The six instructions at the start of a chunk (`ByteCode.RegisterReturns`, `ByteCode.cs:78-81`: `RegResume`, `Ret`,
`RegCont`) are stack code too, but they exist once, belong to no function and are the return addresses that all register
frames share. They can stay until the stack loop itself goes.

## B. Only for an error, a traceback or `debug`

All of them go from a register frame to a stack address with `StackAddress` (`P_Registers.cs:73-88`, which reads
`RegisterProto.Stack`) and then read stack code. The texts have to stay the same, character for character.

| Where | What it reads | Instead |
|---|---|---|
| `P_Errors.cs:9-13`, `:24`, `:47`, `:77-88`, `Processor.cs:598`, `P_Registers.cs:104` | The position of an error, of a call and of a suspended coroutine: `SourceOf(address)`. `:85-88` walks forward from a `BeginFn` to the first instruction that has a position | A `SourceRef` per register instruction. `RegisterProto.Stack` (`int[]`, one per instruction) becomes an index into the chunk's source references: no new memory |
| `P_VariableNames.cs:17-22`, `:40-103` (`VariableName`), `:105-128` (`IndexError`, `StringConstant`), `:130` (`FindProducer`) | The name in "attempt to index local 'x'", "field 'y'", "upvalue", "global", "constant": decodes the stack instructions before the address (`Local`, `Upvalue`, `Index` with `Symbols[i.Ref]`, `Fields[i.Ref].Key`, `Constants[i.Ref]`), with the depth of the operand on the stack | From the `RInstr` that failed: the register of the operand names a local through the scopes (`RScope`, `IsInScope`, `P_Registers.cs:186`), a temporary through the instruction that wrote it last (`GetUpval`, `GetField`/`GetGlobal` with a key in `K`). This is how Lua's own `funcnamefromcode` and `varinfo` work on register code |
| `P_CallInfo.cs:77`, `:107-163` (`CalleeName`), `P_InstructionLoop.cs:2583`, `:2737-2739` | The name of the called function for a traceback and for "attempt to call a nil value (global 'f')": the stack instructions before the call, and `NameOf` of the call for the iterator of a `for` | The same walk back from the call's function register |
| `P_CallInfo.cs:165-217` (`MetaAddress` and what follows) | `debug.getinfo`: `linedefined`, `lastlinedefined`, `activelines` from `SourceOf` over the addresses of the function; parameters and upvalues from `SymbolLists` of `BeginFn` and `Args` | The first and last source reference of the `RegisterProto`; `Parameters`, `VarArgs` and `SymbolList` are in it |
| `P_Debugger.cs:619-620`, `:634`, `:652`, `ByteCode.NameOf` | The name of a function in a traceback: `NameOf` of the `Meta` at `Debug_EntryPoint`, and whether the frame was a tail call (the opcode before the return address) | A name, or since `perf/load-speed` the source reference to make it from, in the `RegisterProto` |
| `P_Debugger.cs:519`, `P_Scope.cs:136`, `P_Registers.cs:98` | The locals of a frame by name (`debug.getlocal`, a watch): `SymbolLists[frame.Debug_Symbols - 1]` | Stays: a symbol list is not stack code. Who fills it is the question of D |
| `CoreLib/BasicModule.cs:161-168`, `Errors/ScriptStackTrace.cs:28`, `DynValue.cs:883` | `WatchItem.Address` and `Closure.EntryPointByteCodeLocation` as an identity, a sign ("is Lua") or a text `(Function 0000002A)` | See C; the text of `tostring(f)` for a host changes unless the number is kept as an identity |

## C. A function is known by the address of its stack entry

| Where | What |
|---|---|
| `DataTypes/Closure.cs:38`, `:95`, `:113` | `EntryPointByteCodeLocation`, public, with `Chunk`; `Closure.Register` is found from it (`ByteCode.cs:120`) |
| `Processor.cs:211-217`, `P_HostCall.cs:66-72`, `P_InstructionLoop.cs:2486-2491`, `:2695-2704`, `:2856-2865`, `P_Registers.cs:2488` | Every call sets `frame.Debug_EntryPoint` from it and starts the loop at it |
| `Tree/RegisterCompiler.cs` (`AddRegisterCode(c.Address)`), `ByteCode.cs:102` | Register code is attached to the address of the `Meta` |
| `CallStackItem.ReturnAddress`, `SavedPc` | A return address is a stack address, or one of the six shared ones with the `pc` in the frame |
| `Script.cs:1022-1026` | The entry of a chunk and its value: `FindMeta`, `MetaValue` |

Instead: the closure holds its `RegisterProto` (it does already) and the frame takes it from there. For as long as the
stack engine exists, the address stays as a second way in.

## D. What the register compiler takes from the stack compiler

`Tree/RegisterCompiler.cs` runs after the stack compiler of the chunk and reads from tree nodes what that left there:

- the address of each node's instruction (`Address`, `EndAddress`, `SelfAddress`, `ReadAddress`, `OperatorAddress`,
  `ToCloseAddress`, the `Address` of a table field, `GlobalStatement.Addresses`), for `RegisterProto.Stack` and
  `RStatement.Address`;
- `m_Bc.Code[c.Address + 1].Ref` and `m_Bc.Code[c.Address].NumVal`: the symbol list and the length of the function;
- the symbol lists: names are resolved at parse (`ResolveScope`), but `SymbolLists` is filled by the emitters of the stack compiler
  (`Emit_BeginFn`, `Emit_Args`, `Emit_Closure`).

Instead: the source reference of the node where an address is taken today, and symbol lists added by the register
compiler itself.

## E. Other owners

| What | Where | Who |
|---|---|---|
| A debugger continues in stack code at a statement; breakpoints and steps are addresses | `P_Debugger.cs:60-61`, `:170`, `:213`, `P_Registers.cs:210-229`, `Script.cs:666`, `:829` | The session that puts the debugger on register code |
| A dump is stack code, and a loaded dump has only that | `P_BinaryDump.cs:70-144`, `:294`, `Script.cs:881` | `feat/register-vm-dumps` |
| Functions that get no register code: nesting beyond 100, more than 30,000 registers | `Tree/RegisterCompiler.cs` (`Unsupported`) | The session that owns the shapes: all of them get register code or are refused |
| The stack loop itself and its fusion | `P_InstructionLoop.cs`, `InstructionFusion.cs`, `P_Integers.cs:128`, `:143` | Deleted last |

## Done

- B, names: the operand of an error (`RegisterOperandName`, `RegisterName`, `FindWriter` in `P_VariableNames.cs`) and the called
  function of a traceback (`RegisterCalleeName` in `P_CallInfo.cs`) come from the register instruction, with `RegisterProto.Keys`
  for the key of a cache site. Both ways ran side by side over the unit suite, the corpus, `Lua52/programs/quick.sh` (seeds 42
  and 7) and 3,000 programs of `tracebacks.py` (seeds 3 and 4): no other name anywhere, a name where stack code has none
  126 times, no difference in the name of a called function, and the tracebacks are those of Lua 5.2.4.
- B, positions: `RegisterProto.Sources` has the number of the source reference of each instruction, and
  `RegisterSource` (`P_Registers.cs`) answers for a register frame where `SourceOf(StackAddress(..))` did: the position of
  an error, of a call, of a C# function's caller and of a suspended coroutine. 4 bytes an instruction until `Stack` goes.
- Still stack code in B: `InterpreterException.InstructionPtr` and `WatchItem.Address`, which are public and are stack
  addresses (C decides what they become); `NameOf` of a call for the name of a C# function and `IsMethodCall`
  (`P_InstructionLoop.cs`, the latter reads the `Copy` and `Swap` around a field read); `debug.getinfo`'s lines; the name of
  a function in a traceback.

- C, on `feat/registers-own-frames` (2026-12-25): a `Closure` instruction has its record in the `RegisterProto`
  (`RFunction`: the entry, the register code and the upvalues of the inner function) and no longer reads the stack
  instruction; a call from C#, a coroutine and a loaded chunk enter register code by the function of the frame
  (`Closure.Register`, set where a closure is made), not by the opcode at its entry; a traceback takes a function's own
  name and `debug.getinfo` its lines, its kind and its parameters from the `RegisterProto` (`Name`, `NameSource`,
  `FirstSource`, `LastSource`). Compared side by side with the old answers over the unit suite and 1,500 random
  tracebacks: the same, once a chunk has no name (it is entered at the `Nop` before its `Meta`).
- What C leaves: the entry address stays in the closure and the frame as a number that nothing reads for a function
  with register code, except the stack loop when stack code calls it (`RegEnter`). `Closure.EntryPointByteCodeLocation`,
  `WatchItem.Address` and `InterpreterException.InstructionPtr` are public and are numbers 7 to 9 of
  [the names that may change](2026-12-24-promised-api-regrets.md); they keep their values until D, when a function can be
  without stack code and they become -1 or a position in register code.
- C and dumps: the block of register code in a dump does not hold what C added. The load makes it from the stack code
  of the same dump, where it makes `Keys` and `Sources` (`AddWhatStackCodeHas` in `Processor_RegisterDump.cs`): the
  records of the functions inside from the stack `Closure` at each register `Closure`, numbered in the order of the
  code, which is the compiler's order (B is not read from the file); the name and the two positions by
  `ByteCode.NameAndPlace`, which the register compiler calls too. A register `Closure` whose stack instruction is no
  `Closure`, or names a symbol list or an address that the chunk does not have, refuses the dump, reached or not, checked
  or not. `RegisterVm_ADumpChangesNoInstruction` compares the new fields of source and dump by what they stand for:
  positions as line and column, the name as a traceback shows it (source keeps the position of a function without a
  name, a dump the text made from it), an upvalue by kind, index and name.
- Found on the way, for A: `RegisterReturn` hands the stack `Ret` to `ExecRet` whenever C# or stack code called or the
  call has handlers; `IsMethodCall` and the question "written with brackets?" of the members of C# objects read the
  opcode of the stack instruction (`IndexN`, `IndexSetN`, `ThisCall`), so a site needs that bit beside its key.

- A, on `feat/registers-own-caches` (2026-12-25), so far:
  - A cache of a site is made from `RegisterProto.Keys`. Two things came out of it. The general way (`ExecIndex`,
    `ExecIndexSet`) was still given the stack instruction and made a second cache at its site; now both take the
    kind, the constant key and the place of the cache as arguments, the stack instruction is one caller and register
    code the other (`RegisterVm_ASiteHasOneCache`). And two planted faults that leave the wrong chunk running were
    no longer noticed, because their tests leaned on the cache of the stack code; the tests now ask for the position
    of an error in a function that is made while the wrong chunk would run.
  - "Written as a name" is N = 1 of `GetField`, `GetTabUp`, `SetField` and `SetTabUp`; "called with a colon" is one
    bit for each instruction of a function that has such a call (`RegisterProto.Colon`). `ByteCode.KindOfAccess`
    takes both from the stack opcode, for the compiler and for the load of a dump.
  - What register code assumes of the stack instruction was compared with it at every call of the general way, over
    the unit suite in Lua 5.2 and 5.5, the corpus from source and from bytecode and HostCheck. The first run found
    what the plan had not: `t[1]` and `o[true]` have a constant key in the stack code that is no name, and a
    userdata is asked with that constant, without garbage. Register code now hands over its own constant
    (`RegisterProto.KeyValue`). The second run: no difference.
- Left in A: the return to C# or to stack code (`RegisterReturn` hands the stack `Ret` to `ExecRet`);
  `{ [k] = v }` with a text key, whose cache is the stack site's because the instruction has no operand for a
  number; `global` and `<close>` of Lua 5.5 (`ExecDeclaration55`, `ExecClose`, the mark of `ToClose`); the address
  after the preparation of a generic `for`.
- Time of A, not shown [U]. `ab` of `src/DevTools/Benchmarks`, 11 rounds, .NET 10.0.13 on the x64 virtual machine
  of the table below, 79b0ebc5 against the batch at 1207449f, under the benchmark lock. The same build against itself
  gave medians from 0.95 to 1.13 for the programs that run scripts, and quartiles 10 to 30 percent apart: other work
  ran on the machine. A against the batch gave 0.92 to 1.11 with the same spread, so this run can show no difference
  of 1 percent in either direction. What A changed in a path that runs in every instruction is one read: "written
  as a name" from the register instruction in place of the stack instruction. The run has to be repeated on a
  quiet machine before the branch goes into a batch.

## What C costs at a load

C and A take reads away; they do not make a load shorter or a script smaller. Measured for C on 2026-12-25 [C]:
`batch/2026-12-25-d` at `39478296` against the same commit with step C (`de6093cc`), the 45 sources of
`src/DevTools/Research/Parser` that load (232 KB), x64 Linux, a virtual machine with 4 cores of a Xeon at 2.1 GHz.
`loads kept` and `loads bytes` once, they do not vary; `loads time . sources.txt 40` three times in turn under the
benchmark lock.

| | Batch | With C |
|---|---|---|
| Bytes a script keeps per KB of source, .NET | 20,516 | 20,844 (+1.6%) |
| The same, NativeAOT | 20,490 | 20,818 (+1.6%) |
| The same with `REGISTER_VM=0`, .NET | 15,193 | 15,193 |
| Bytes allocated by a load per KB, .NET | 54,648 | 55,058 (+0.8%) |
| One load of all, NativeAOT, best of 40, three runs | 12.1, 12.1, 12.1 ms | 12.0, 12.1, 11.9 ms |
| The same, .NET 8 with its JIT | 14.4, 12.7, 19.0 ms | 12.3, 12.6, 19.8 ms |

The 328 bytes per KB are about 60 for each function: the record of a function inside another (24 bytes), the name
and three positions (24), two references. The time on NativeAOT is the same within its 0.1 ms; the JIT's runs differ
by more among themselves than the two builds do. A changes nothing that a load makes: a cache is made when its site
first runs, as before. Register code is 5,323 of the 20,516 bytes; what the stack code is of the other 15,193 is not
measured, because nothing can load without it yet. That, and the 17% (.NET) to 21% (Mono) of the instructions and 35%
of the allocated bytes of a load that the stack compiler takes
([measured before](2026-12-24-load-garbage.md#with-register-code)), is what D and the switch are for.

## Plan for A

Written on 2026-12-25 from `Processor_Registers.cs` of `batch/2026-12-25-c` and `Processor_MethodCall.cs` of
`perf/clr-calls-registers` (`570226d1`), before any of it is built [U]. To be made on the batch that has that branch.

| Read of the stack instruction | Instead |
|---|---|
| `RegisterCache`, `InitName`: `.Ref`, the `FieldSite` of the stack code and its cache | `new FieldCache(p.Keys[index])`. The site of the stack code then never gets a cache, so the memory is the same; a debugger that takes a frame over starts with cold caches |
| `t[k]` with a text key that is not a constant (`RegisterIndex` and its store): the cache of the stack site | Such an instruction has no operand left for a number. An array of caches as long as the code, made the first time a function does this, 8 bytes an instruction for those functions only |
| Opcode `ThisCall` (a C# function was called with a colon), `IndexN` and `IndexSetN` (a name written in brackets, which a string indexer of a C# type takes) | A byte for each instruction (`RegisterProto.Flags`): 1 colon, 2 brackets. `Stack` has four |
| `ExecIndex`, `ExecIndexSet`: the instruction, of which they read `Ref` (key and cache of the site), `NumVal` and the opcode | The constant key, the cache and the kind as arguments; the stack loop hands over its own |
| `RegisterReturn`: the `Ret` for `ExecRet`, which reads its `NumVal` (0 or 1) and takes the address for the position of the return; and `errorPtr = ret + 1` for a handler that fails when the frame is gone | The count is known from `ROp`. The position has to be taken before the frame goes, as a `SourceRef` that `FillDebugData` finds: the one place of A where an address is the position of an error after its frame |
| `ExecDeclaration55`, `ExecClose`, `AddPendingClose`: the name and the slot of a `global` or `<close>` variable | The name from `K` or the scopes, the slot from the instruction |
| `RegisterForEachPrep`: the address after the loop's preparation | To be read first: whether it is a return address or a position |


1. B: errors and names from register code, on `feat/errors-from-registers`. Needed whatever else happens, and its proof
   exists: the unit suite, the corpus and the random programs against real Lua compare the texts.
2. C: the frame and the closure by `RegisterProto`.
3. A: `ExecIndex` and `ExecIndexSet` with key and cache as arguments, the closure record, the `ThisCall` bit.
4. D: the register compiler from the tree alone. Only then can a load skip the stack compiler, and E decides when the
   stack compiler can be deleted.
