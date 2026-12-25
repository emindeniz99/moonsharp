# Debugging register code itself

2026-12-24. What does it take to stop, step and look at variables in register code, so that no debugger needs the stack
engine? Base: batch 2026-12-24-y (45cdabe2) with `perf/debugger-idle` (f9549bcd). [C] confirmed by a test or the code named,
[S] from [debugger-traps](2026-12-24-debugger-traps.md), whose step 2 this text replaces for the register engine, [U] not confirmed.

## What is there today

- [C] A debugger that looks (a breakpoint, a step, a pause) makes register code leave at the next statement:
  `RegisterCheckpoint` (`Processor_Registers.cs:194`) turns the frame into a stack frame, which it stays until it returns. All
  stops happen in `ListenDebugger` (`Processor_Debugger.cs:104`), per stack instruction.
- [C] The views already read a register frame, because errors and `debug.getlocal` need it: `CompleteFrame` (`:92`) gives
  it its symbols, `IsDeclared` (`:183`) asks `RScope` whether a local has a value, `StackAddress` (`:73`) gives its place
  from `RegisterProto.Stack`. A local has the same slot in both engines, upvalues are the same objects.
- [C] `Stack[pc]` names the stack instruction that does the same, which has the `SourceRef`; `Statements` the pc of each statement.

## What the two servers read from the processor

| | VS Code (DAP) server | Remote debugger (browser) |
|---|---|---|
| Call stack, coroutines | `IDebugger.Update`, only `CallStack` and `Threads` (`AsyncDebugger.cs:322`) | `Update`, all six lists (`DebugServer.cs:126`) |
| Locals, upvalues | `DebugService.GetLocals`, `GetUpvalues` on request (`ScriptDebugSession.cs:575`) | lists `Locals`, `Closure` at every stop |
| Value stack | not read | list `VStack`: the first 32 slots (`Processor_Debugger.cs:520`) |
| Expressions | `CreateDynamicExpression(..).Evaluate` in a frame: watch, hover, conditions, logpoints (`AsyncDebugger.cs:156`) | `GetWatchItems` at every stop |
| Writes | `DebugService.SetVariable` | none |
| Breakpoints | `ResetBreakPoints(source, lines)`, `BreakpointFilter`, `GetBreakpointLines` | actions `ToggleBreakpoint`, `SetBreakpoint`, `ClearBreakpoint`, `ResetBreakpoints` |
| Control | actions `Run`, `StepIn`, `StepOver`, `StepOut`; `IsPauseRequested` and `DebugService.Look`; `IsErrorCaught` | the same, and stops per `SourceRef`, not per line |

[C] Neither sets `CanDebugByteCode`, so the `ByteCodeStep*` actions have no user. All of it goes through frames, `SourceRef`s and
symbols: nothing in a server knows which engine runs.

## The proof (branch `research/debugger-registers`)

`ROp.Trap` and `RegisterProto.Run`: the loop runs `Run`, which is `Code`, or a copy of it with `Trap` at the first
instruction of each statement that has a breakpoint (`SetRegisterTraps`, `Processor_Registers.cs:268`). `Trap` asks the
condition, stops in the debugger (`RegisterTrap`, `:242`), then runs the instruction from `Code`. Everything else reads `Code`
(26 places read `Op`), so no other reader sees a trap. Behind the internal switch `DebugContext.RegisterTraps`: stack code does not see these breakpoints.

- [C] `Debugger_ABreakpointInRegisterCode_IsHitWhileTheDebuggerRests`: a breakpoint in a loop of 100,000 rounds is hit, the call
  stack and the locals by name are right at each stop (`n sum i twice`), `SetVariable` changes one and the loop goes on with
  it, the breakpoint is taken away from a stop, the result is right, and `IsPauseRequested` was asked fewer than 100 times.
- [C] `Debugger_AStepFromABreakpointInRegisterCode_StopsWhereStackCodeDoes`: steps from that stop work through the existing change to
  stack code. Lines `7,7,2,8,9,7,8,9,7` against `7,7,2,7,8,9,7,8,9`: after a return, stack code stops once more in the rest of the calling line.
- [C] `cost.py` with `TRAPS=1`, Mono 6.8, geometric mean of three workloads against no debug server: a breakpoint in another file
  0.99 (7.9 by looking), one in the hot file on a line that does not run 1.01 (7.7), a condition in each hot loop that is never
  true 16.9 (26.4): that is the price of the condition. A script that hits no trap pays one more case in the switch: A/B, 11 rounds,
  .NET 10, Fib20 0.999, SumLoop100K 0.846 (interquartile 0.79 to 1.16). Size +512 bytes. Unit suite .NET 10 2,519 of 2,520, NativeAOT
  2,498 of 2,499: the failure is the base's (`Error_LevelsStepOverTailCalls`). Not run: the suite on Mono, IL2CPP, the corpus.
- [C] Found on the way: the views take `SavedPc` as in a call, so `RegisterTrap` sets `pc + 1`, or the last local has no value.

## Step 1 as built

Branch `feat/debugger-traps`, 2026-12-25, on batch 2026-12-25-c. The switch and the reflection of the proof are gone.

- [C] **The trap alone was not enough.** A breakpoint is hit where its line begins: where the frame comes from another line, or by a
  jump back (`ListenDebugger`). A trap at the first instruction of a line stops twice at the start of every `while` and `for in`,
  whose condition is reached by a jump from the same line, and 15 times instead of 10 in a loop on one line. Where the frame comes
  from is known only when it runs. So a function with a breakpoint gets a trap wherever a line can begin, and each keeps the
  record of the frame that a looking debugger keeps (`TrapNote`, `Processor_Debugger.cs`; `FrameTrace`). A flag on the frame
  (`CallStackItemFlags.Traced`) says that the record at the frame's depth is this frame's.
- [C] **Stack code:** `OpCode.Trap` as the fused opcode of each instruction that follows one of another statement or that a jump
  comes to (`BreakpointTraps.Function`). The function runs unfused meanwhile, because a fused instruction and a followed jump
  pass instructions. `OpCode` stays, so `string.dump` writes no trap.
- [C] **Register code:** `ROp.Trap` at each statement of `Run`. A breakpoint whose line can begin where no statement starts
  (`elseif`, `else`, `end`, a `for in` that goes round) cannot be stopped at: `BreakpointTraps` sees it when it sets the traps
  and lets the function leave register code at its next statement, so it runs as stack code while it has that breakpoint.
- [C] **Two statements at one instruction**, when the first has no code of its own (`x = x`): the frame leaves register code
  there. `RScope` now has the stack addresses of the statements that open and close it, so the locals of a block that ends at
  that instruction are still there for the first statement; a debugger that attached there lost them before.
- [C] **When traps are set:** by the script's thread only, since the loop writes fused opcodes: at the next checkpoint (the
  countdown is set to 0), when a call of the host begins, after a stop, when a chunk has been loaded, on attach and detach.
  A frame of register code reads `Run` again at each checkpoint, call and return.
- [C] **Equal to the looking debugger:** `Debugger_ABreakpoint_StopsAsOftenAsItsLineBegins` runs a program with every kind of
  statement under a debugger that asks for a pause all the time, then sets a breakpoint on each of its 39 lines in turn: the
  same number of stops, on both engines, by line and by statement. The planted fault `debugger-trap-line` is noticed.
- [C] **Cost** (`cost.py`, 5 to 15 rounds, ratio to no debug server, geometric mean of loop, calls and tables; rows without a
  debugger differ by 0.2 on this machine): a breakpoint in another file 0.97, 1.03 and 1.16 as NativeAOT code and 1.04 on Mono
  6.8; one in the hot file, in a function that does not run, 0.79, 0.86 and 1.23, and 1.02. Both were 7.8 by looking. A loop of
  three statements with a breakpoint on a line that is not reached: 4.6 times its time as register code (36 ns per statement),
  6.0 as stack code, 5.7 as register code on Mono: what every function paid before. A condition that is never true in each hot
  loop: 18 and 23, where looking gave 26: that is the evaluation of the condition, about a microsecond.
- [C] **A script without a debugger** pays for the shape of the trap in the loop of register code. As a case of its own that
  jumps back into the switch to run the instruction of `Code`: `SumLoop` 1.05 to 1.07 and `Fib20` 1.03 to 1.07 on .NET 10 (41
  rounds of 40 calls, old against new, several runs; old against old 0.99 to 1.01). As a case without the jump back: 1.02 to
  1.04. In the `default` case, without a jump back: `SumLoop` 1.020 and 1.025, `Fib20` 1.005 and 1.037, where old against old
  gave 0.998 and 1.007, 0.991 and 1.026; the stack engine 1.013 and 1.012, 1.019 and 1.017 (0.999 and 1.060, 1.000 and 0.994).
  So the trap is in `default`, sets the loop's code to `Code` for one instruction, and the countdown brings the checkpoint
  after it, which reads `Run` again (`DebugContext.PassTrap`).
- [C] **Not charged:** `Run` and the table of what the traps replaced are the debugger's; `Script.MeasureMemory` is the same
  with and without a breakpoint (`Debugger_ABreakpoint_IsSeenByNothingButTheLoop`).
- [C] **Accepted:** a step out of a function stops at the caller's next statement when the caller is register code, as Lua's
  line hook does. Three tests of the Debug Adapter Protocol say so now.
- [U] Not run: Unity, IL2CPP.

## Step 2 as built

Branch `feat/debugger-register-steps`, 2026-12-25, on step 1.

- [C] **Register code from a dump** (merged with `batch/2026-12-25-g`) is debugged in the same way. A dump holds no trap: a loaded
  function runs its `Code` until a breakpoint is set (`ReadRegisterFunction`). The two addresses that a scope has for a debugger at a
  statement without code (`RScope.FromAddress`, `ToAddress`) are not in the dump; a load takes them from the statements
  (`LastStatements` in `Processor_RegisterDump.cs`). `RegisterVm_ADumpChangesNoInstruction` compares them with those of the compiler
  over the corpus and TestMore, in both language versions: all equal. Measured apart, 3 of 40,002 scopes that end would differ, all
  in tests of this branch: the last statement of a block has no code, as a label.

- [C] **Register code listens where it is.** While a debugger looks the countdown is 0, and `RegisterCheckpoint` shows it each
  statement that starts at the instruction (`AtStatement`, `ListenDebugger` with the statement's address in stack code). The
  step rule is the one of stack code: frame depth, coroutine, "a new line". A frame is no longer moved to stack code for a
  step, a pause, or a debugger that comes in the middle of a run; calls enter register code while one looks. No mark on the
  frame was needed for step out and step over: the frames of both kinds are on one stack, and the rule counts them.
- [C] **Where it stops** is where the compiler marks a statement (`RegisterCompiler.Mark`): each statement, the `end` of a loop
  in each round, the `end` of a function, and new with this step an `elseif` and the round of a `for in`. Not: the rest of a
  line after a call, `repeat`, `else`, the `end` of an `if` or `do`, the second stop on a `for in` line when its loop ends,
  the parts of one statement that have a `SourceRef` of their own. Twelve tests had the old places: nine say the new ones,
  `Debugger_ADumpHasThePlacesForBreakpointsOfItsSource` runs on stack code (a dump has no other),
  `Debugger_ABreakpoint_StopsAsOftenAsItsLineBegins` lists the lines that only stack code has, and
  `RegisterVm_ADebuggerThatAttachesShowsTheLocals` asks that register code stops only where stack code does and shows the same.
- [C] **Statements without code.** `x = x` and a label have no instruction: they start where the next statement does. All
  that start at one instruction are shown in their order. A jump that lands there went past them, so the compiler gives
  them an instruction of their own (a jump to the next one) when a jump is patched to land where one is marked (`Patch`,
  `Label`; `Debugger_StepIn_AStatementWithoutCodeIsAPlaceOnlyWhereItRuns`). The views take the statement that the debugger
  is shown, not the instruction, for the line and for the locals in scope (`m_Statement`, `IsDeclared`, `StackAddress`).
- [C] **What still leaves register code:** a function with a breakpoint on a line where none of its statements is marked
  (`RegisterProto.StackOnly`; step 1 took every line that begins elsewhere, now `while`, `for in` and `elseif` lines stay),
  and every function while a debugger steps by instructions of stack code (`ByteCodeStepIn`, `-Over`, `-Out`; neither
  server sends them). `RegisterVm_ADebuggerThatAttachesAtTheEndOfABlock` now also steps by instructions from each of its
  attach points, 1,000 programs: that found the round of a `for in` marked with the address of its call, where stack
  code cannot go on; it has the address of the loop's start.
- [C] **Cost.** `cost.py`, 5 rounds, "step over the call", ratio to no debug server (loop, calls, tables, geometric mean):
  NativeAOT 28.97, 10.48, 2.93, 9.62 before and 7.48, 4.03, 1.29, 3.39 now; Mono 6.8 15.89, 10.67, 2.22, 7.22 and 6.06,
  3.82, 1.53, 3.29. A script without a debugger, .NET 10, 81 rounds of 40 calls, three runs, against the commit before the
  traps: `SumLoop` 0.995, 0.998, 0.997, `Fib20` 0.990, 1.013, 1.006; that commit against itself 1.004, 0.952, 0.951 and
  1.008, 1.013, 1.048. Size +1,024 bytes.
- [U] Not run: Unity, IL2CPP, `attached.sh`.

## Step 3 as built

Branch `feat/debugger-no-way-out`, 2026-12-25, on step 2.

- [C] **One set of places for both kinds of code.** The `SourceRef` of an `else`, of `repeat` and of the `end` of an `if` or
  `do` has `CannotBreakpoint` from the parser on (`IfStatement`, `RepeatStatement`, `ScopeBlockStatement`): stack code does not
  stop there either, and no client is offered the line. Stack code ends a step where a statement starts (`IsStepDone` asks
  for a new statement in every case), not in the rest of a line after a return. So a dump debugs as its source does
  (`Debugger_ADumpHasThePlacesForBreakpointsOfItsSource` runs on the default engine again), and
  `Debugger_ABreakpoint_StopsAsOftenAsItsLineBegins` has one expectation for both engines, by line and by statement.
- [C] **Stack code is not the same in every step yet.** The unit suite with stack code as the default (`REGISTER_VM=0`) and
  without the line in `ScriptWith` and `DebuggedHost` that makes the debugger tests run register code fails 8 of them: one stop
  more on the `end` line of a `for` loop that is left from its first line, a step out or over that lands on the line of the call
  and not on the next one (`main:11` for `main:12`), by statement one stop more on the line where a function is made, and a pause
  that lands one statement apart. The debugger tests therefore name the stops of register code and run it.
- [C] **Deleted:** `LeaveRegisters`, `RegisterProto.StackOnly`, the question on every call whether a debugger looks, and the
  planted fault `register-debugger-locals`, whose code is gone. A breakpoint at a place without a marked statement is not
  hit in register code; by line there is none left (`Dap_BreakpointOnALineWhereNoStatementStartsMovesToTheNextStatement`),
  by place it is the part of a statement where a function is made, which is hit when that function is called.
- [C] **Steps by instruction** (`ByteCodeStepIn`, `-Over`, `-Out`) are steps by statement when the stop is in register code
  (`WaitForAction`; `Debugger_AStepByInstruction_IsAStepByStatementInRegisterCode`).
- [C] What a debugger still needs of the stack engine: nothing but what runs there anyway, chunks from bytecode and the
  functions without register code.

## Steps to a debugger without the stack engine

1. **Traps for good** (3 to 4 days; done, see above). The same trap in stack code (the fused opcode, step 1 of the earlier note [S]), so that a
   breakpoint never makes the debugger look and the switch can go. Traps for code loaded after the breakpoint was set
   (`AddRegisterCode`), removal on detach. Conditions, hit counts and logpoints already run in `BreakpointFilter` at the stop.
2. **Steps and pause in register code** (4 to 6 days; done, see above). While a step or a pause is under way the countdown is 0 and
   `RegisterCheckpoint` calls a `ListenDebugger` for registers at each statement start instead of leaving: the step rule only needs
   the frame depth, the coroutine and "a new line", which `Statements` and `Stack` give. A flag per instruction ("starts a
   statement") replaces the search through `Statements`. Step out and step over need no instruction at all: a mark on the
   frame that the return sees. A debugger that attaches in the middle of a run then changes nothing: the next checkpoint asks.
3. **The first stop and stack frames** (1 to 2 days; done, see above). Today the chunk that runs when the debugger comes stays stack code. With
   step 2 nothing leaves register code for a debugger any more; delete `RegisterCheckpoint`'s way out and the `Watcher` tests on calls.
4. **Views** (2 to 3 days). `VStack` for register frames (registers above the locals are temporaries: show the frame's
   `Temporaries` of the statement, or drop the list, which only the browser debugger shows). Check every list in a coroutine,
   in a frame under a C# function, at an error stop and after a forced yield, in both servers.
5. **The oracle** (2 days, parallel). `attached.sh` in four modes and `fuzz.py` (the earlier note) run every test and the corpus with
   a debugger on every script; compare the stops line by line between the engines, with the known difference above listed.

About three weeks for one person; steps 1 and 2 give most of it. Then no debugger needs the stack engine; chunks from bytecode and the functions in [register-code.md](../register-code.md#what-still-runs-as-stack-code) still do.

## Risks

- **Coarser stops.** A statement is the only place to stop. Line-based clients (VS Code) lose the stop in the rest of a line
  after a return. The browser debugger stops per `SourceRef` inside an expression today and would stop per statement. [C], [U] who needs it.
- **A running frame holds its code array.** A trap set from another thread, or while a frame deep in the stack runs, is seen
  at that frame's next checkpoint, call or return (the proof reloads `Run` there), so within 10,000 instructions unless
  `DebugService.Look` is called. `Run` is swapped as a whole array, never written in place. The copy, 8 bytes per instruction of
  each function with a breakpoint, is not counted by the memory limit yet. [C]
- **Not in the proof.** [U] A trap in a coroutine that auto-yields, a stop while an open list of values waits (`frame.Results`),
  `SetVariable` at an error stop (inside a statement), and the cost of one more case in the largest switch on IL2CPP.
