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

## The proof (this branch)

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

## Steps to a debugger without the stack engine

1. **Traps for good** (3 to 4 days). The same trap in stack code (the fused opcode, step 1 of the earlier note [S]), so that a
   breakpoint never makes the debugger look and the switch can go. Traps for code loaded after the breakpoint was set
   (`AddRegisterCode`), removal on detach. Conditions, hit counts and logpoints already run in `BreakpointFilter` at the stop.
2. **Steps and pause in register code** (4 to 6 days). While a step or a pause is under way the countdown is 0 and
   `RegisterCheckpoint` calls a `ListenDebugger` for registers at each statement start instead of leaving: the step rule only needs
   the frame depth, the coroutine and "a new line", which `Statements` and `Stack` give. A flag per instruction ("starts a
   statement") replaces the search through `Statements`. Step out and step over need no instruction at all: a mark on the
   frame that the return sees. A debugger that attaches in the middle of a run then changes nothing: the next checkpoint asks.
3. **The first stop and stack frames** (1 to 2 days). Today the chunk that runs when the debugger comes stays stack code. With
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
