# What an attached debugger costs, and a stop that does not freeze the game

2026-12-24, at `78c509a4` (`next`, the stack engine) and `545bd522` (`feat/register-vm-lua55`, the register engine).
Two things that Lua-CSharp's debugger does and this one does not
([2026-12-24-unity-scripting-scan.md](2026-12-24-unity-scripting-scan.md), "Lua-CSharp: a debugger that is free until it
stops", ideas 2 and 8): a script runs at full speed until it stops, and a stop does not have to block the game. This note
measures the first, says what each would take here, and recommends an order. Marks: [C] read in this repository or
measured here, [S] from another note, [U] an estimate.

## The answer

- **An attached debugger makes a script 6 to 12 times slower, with or without a client and with or without a
  breakpoint** [C]. The register engine loses the most, because a debugged script runs in stack code.
- **A third to two thirds of that is one array that the loop allocates for every instruction** [C]. A local variable in
  its place halves the cost: 9.5 times becomes 4.6 as NativeAOT code. Done on branch `perf/debugger-no-copy`.
- **Nothing has to look at each instruction while there is no breakpoint, no step and no pause.** Half a day to a day,
  and the script then runs as without a debugger, on both engines [C for the speed, U for the time].
- **Breakpoints as traps in the code fit the stack engine well**: the fused opcode of an instruction is already a second
  opcode beside the real one, so no private copy is needed. Two to three days. They help when a breakpoint is set and
  not reached; a conditional breakpoint in a hot line stays slow, because the condition is what costs there [U].
- **A stop that does not freeze the game is possible for scripts that can wait**, with the mechanism of `await`. It is a
  project of two to three weeks, most of it in the debug server, and it cannot cover a function that C# called
  directly. Not now.

## 1. What it costs today

Three workloads in one file: a numeric loop with arithmetic (3,000,000 passes), calls (`fib(27)`) and tables (300,000
tables written, then read). The script takes its own time with `os.clock`. The VS Code debug server of the repository,
a client of the Debug Adapter Protocol over TCP, one process per row, the best of three runs (two on Mono).
`src/DevTools/Research/Debugger/cost.py`; machine: Xeon 2.1 GHz, 4 cores, linux-x64; NativeAOT of .NET 10.0.402, Mono 6.8.

Seconds for loop, calls, tables, and how many times the row without a debug server (geometric mean of the three):

| | stack, NativeAOT | stack, Mono | register, NativeAOT | register, Mono |
|---|---|---|---|---|
| no debug server | 0.084 0.036 0.187 | 0.171 0.053 0.326 | 0.050 0.025 0.172 | 0.059 0.031 0.282 |
| attached, no client | 1.045 0.272 1.117, **8.3** | 2.153 0.417 0.717, **6.0** | 1.299 0.266 0.993, **11.7** | 1.951 0.374 0.786, **10.4** |
| client, no breakpoint | 1.318 0.324 1.101, 9.5 | 2.226 0.485 0.830, 6.7 | 1.167 0.323 1.032, 12.2 | 2.042 0.486 0.839, 11.7 |
| breakpoint in another file | 1.056 0.318 1.091, 8.7 | 2.061 0.518 0.864, 6.8 | 1.148 0.345 1.054, 12.4 | 1.772 0.510 0.864, 11.5 |
| breakpoint in the hot file, in a function that is not called | 1.310 0.262 1.155, 8.9 | 2.100 0.438 0.875, 6.5 | 1.301 0.280 1.071, 12.2 | 2.272 0.437 0.797, 11.5 |
| a conditional breakpoint in each hot loop, never true | 3.894 0.586 1.463, **18.2** | 6.927 1.131 1.345, **15.3** | 4.164 0.577 1.458, **25.3** | 6.810 0.989 1.270, **25.5** |
| step over the call that does the work | 1.364 0.325 1.174, 9.8 | 2.032 0.424 0.855, 6.3 | 1.355 0.325 1.084, 13.0 | 2.106 0.460 0.832, 11.6 |
| client, `Script.DebuggerEnabled = false` | 0.088 0.029 0.192, 0.95 | 0.122 0.046 0.355, 1.2 | 0.042 0.021 0.144, 0.93 | 0.069 0.025 0.297, 1.0 |

How to read it [C]:

- **Noise.** Rows 2 to 5 run the same code: the debugger looks at every instruction and finds nothing. They spread from
  8.3 to 9.5 on NativeAOT, so differences under 15% mean nothing. A second run of row 2 gave 8.65. The row without a
  server moved more on Mono: its loop took 0.171 s here and 0.096 to 0.112 s in three later runs, so the loop on Mono is
  nearer 20 times slower than 12.6.
- **A client, a breakpoint elsewhere and a step change nothing.** The cost is there from `AttachToScript` on. A game that
  leaves the debug server in its development build pays it in every frame, also when nobody ever connects.
- **The last row is what a run between two stops could cost.** The debugger stays attached and the loop does not ask
  it. That is the speed of no debugger, on both engines.
- **The register engine keeps nothing of its gain.** With a debugger its functions leave register code at the next
  statement and go on in stack code (`Processor_Registers.cs:188-230` at `545bd522`). The seconds are those of the stack
  engine; only the row to compare with is faster.
- **A condition costs about 0.9 µs per pass** on NativeAOT (3.894 s against 1.318 s for 3,000,000 passes), 1.6 µs on
  Mono. It is a parsed expression that is evaluated against the frame (`Processor_Debugger.cs:111-127`).

### Where the time goes

Per instruction, with a debugger attached (`Processor_InstructionLoop.cs:88-100`, `:1271-1305`,
`Processor_Debugger.cs:60-104`) [C]:

1. the countdown is 1, so every instruction takes the slow path: `ExecutionCheckpoint`;
2. `ListenDebugger`: the source position of the instruction, the trace of the frame, `IsPauseRequested` of the debugger
   through its interface, the breakpoint flag, the step rule;
3. `Unfused`: **a new array of one instruction, 32 bytes and a header, for every instruction**, so that the loop can run
   the plain opcode in place of the fused one;
4. the plain instructions themselves, several where one fused instruction ran, and the calls and returns without the
   short ways that the loop takes otherwise (`:2376`, `:3227`, `:3461`).

Measured by taking them out, "client, no breakpoint", seconds for loop, calls, tables:

| | NativeAOT | Mono |
|---|---|---|
| today | 1.318 0.324 1.101 | 2.226 0.485 0.830 |
| without the array: one per run of the loop | 0.902 0.241 0.355 | 1.313 0.334 0.593 |
| without the array: a local variable (branch `perf/debugger-no-copy`) | 0.725 0.231 0.339 | 1.173 0.285 0.529 |
| and without `ListenDebugger` (no debugger would work so; it only shows the share) | 0.467 0.133 0.259 | 0.695 0.249 0.411 |
| no debug server | 0.084 0.036 0.187 | about 0.10 0.04 0.29 |

The array is 26 to 68% of the time, and all of the garbage: 3,000,000 passes of the loop allocate more than a gigabyte [U: about nine instructions a pass, 56 bytes each]. Under
il2cpp's collector, which stops the game for each collection, it will weigh more than here [U: Unity was not run].
`ListenDebugger` is a third. What is left, 4 to 6 times no debugger, is the slow path itself and the plain instructions.

## 2. What Lua-CSharp does, and what fits here

Lua-CSharp gives each debugged function a private copy of its code and writes break instructions into the copy only
while a breakpoint, a step or a pause needs them; a copy without them is the original, so its loop checks nothing [S: the
scan, from its `LuaDebugCode.cs` and pull request 400; not read again for this note].

Here the same end needs less, in four steps. Each stands alone.

**Step 0: no array per instruction.** The copy with the plain opcode is a local variable of the loop. A nested run of
the loop (a C# function that calls Lua) has its own, so an instruction that is still being worked on is never
overwritten. Done: branch `perf/debugger-no-copy`, numbers above; the conditional breakpoint goes from 18.2 to 13.8
times as NativeAOT code. The unit suite with a debugger on every `Script` (`attached.sh`, four modes) fails in the same
tests as before less 10 to 57, the budgets for garbage that now hold with a debugger too.

**Step 1: do not look while there is nothing to look for.** The debugger has to see every instruction only while a step
is under way, a pause was asked for, or the first statement after attaching has not come. `Script.DebuggerEnabled`
already switches the looking off and on, and `ForgetTraces` already repairs what the debugger knew about the frames
when it comes back (`Processor_Debugger.cs:44-57`). Step 1 makes that switch by itself:

- looking is off when the last answer of the debugger was "run" and the script has no breakpoint
  (`DebugContext.BreakPoints` is empty);
- a breakpoint that the client sets while the script runs sets the countdown to zero, as attaching does today, and the
  next instruction looks again;
- a pause is asked for from another thread. The loop asks `IsPauseRequested` at its ordinary checkpoint, every 10,000
  instructions, which is under a millisecond; no new member in `IDebugger`;
- errors go to the debugger as today: that path does not depend on the looking.

For the user: a development build with the server in it, or VS Code attached and no breakpoint set, runs as fast as
without. With any breakpoint anywhere it is as slow as today (after step 0: 4.6 times, not 9.5). The register engine: the
same condition in `RegisterCheckpoint`, and its code keeps running as register code. Half a day to a day with the tests
(the attached unit suite of `attached.sh` in its four modes, `fuzz.py`, a new test for a breakpoint and a pause that
arrive in a running loop) [U].

**Step 2: breakpoints as traps.** Then a breakpoint costs only where it is.

- *Where the trap goes.* Every instruction has two opcodes: its own, and the fused one that the loop dispatches on
  (`InstructionFusion.cs:4-12`). A trap is a third value of the second: `FusedOpCode = Trap` on the instructions of a
  statement that has a breakpoint, and on the first instruction of the function around it, where the trace of a frame
  starts. Its case in the loop calls `ListenDebugger` as today and then runs the instruction's own opcode. No private
  copy and no second array: the real opcode is never touched, and the fused one comes back from a list of what was
  replaced. Running one plain instruction and going on fused is what a jump into the middle of a fused sequence does
  already.
- *Dumps.* A dump holds only the real opcodes (`InstructionFusion.cs:11`), so a dump taken with breakpoints set is the
  same dump.
- *Code that is added.* The code of a `Script` is one array that only grows, and a `load` can move it to a larger one
  (`ByteCode.cs:117-124`). So traps are written by the script's own thread, never by the debugger's: the client's request
  marks them stale and sets the countdown to zero, and the loop writes them at its next checkpoint and after each
  compile. A breakpoint in a file that is not loaded yet works as today, through the source's flags.
- *Code that is let go, and code shared between Scripts.* Neither exists on `next`: one `ByteCode` per `Script`, kept as
  long as the `Script` (`Script.cs:144`). If chunks get their own arrays (ROADMAP, `perf/chunk-code`), a trap lives
  and dies with its array, and the list of replaced opcodes must not keep the array alive: keep it in the chunk. If one
  array ever serves several Scripts, a trap is seen by all of them; its case must run the plain instruction at once for
  a Script without that debugger. That costs the other Scripts something only in the trapped statements. A private copy
  per debugged Script, as Lua-CSharp has it, would be the other way; it needs every address of a frame to be valid in
  both arrays, which holds only while they are the same length [U: no design for shared code was read].
- *The register engine.* Register code has no second opcode to overlay, and it has the way out already: a table from
  the start of each statement to its address in stack code. A function with a breakpoint in it is marked; a marked
  function starts in stack code and a running one leaves at its next statement. The open point is a frame of a marked
  function that is waiting for a call to return when the breakpoint is set: it goes on in register code until its next
  checkpoint and can run past the line. Either the stacks are walked once when traps change, or a return into a marked
  function looks. One to two days more, after the switch [U].
- *What it does not help.* A conditional breakpoint in a hot line: 0.9 µs per pass is the condition, and it stays. A
  step over a long call: steps keep the looking of today. Traps on the range of the stepping function would end that
  too (step 3, not planned: a step over a call that takes long is rare, and the wait is 5 times, not forever).

Two to three days for the stack engine with the tests of step 1 plus: a breakpoint set and removed while its line
runs, in code loaded later, two files, detach while trapped, a dump with traps [U].

## 3. A stop that does not freeze the game

Today a stop blocks the thread that called the script: `BreakInDebugger` waits in `IDebugger.GetAction`
(`Processor_Debugger.cs:166-172`), and the VS Code server does the client's requests on that waiting thread
(`AsyncDebugger.cs:15-17`). In Unity it is the main thread: the editor does not draw, and play mode cannot be left until
the script goes on ([debugging.md](../debugging.md), line 30).

### What is there already

A script can leave the C# stack between two instructions, and the host gets it back later: that is a wait
([await.md](../await.md)). The loop returns a forced yield with the work it waits for; `coroutine.resume` of a script
passes the request on to whoever resumed it; `CallAsync`, `ResumeAsync` or the host's own loop with `Coroutine.Awaited`
continue it when the work is done (`Processor_Coroutines.cs:137-160`, `Coroutine.cs:155-185`). `CanWait` says whether it
is possible here: no C# function between the script and its host, and a host that drives the call as one that can wait.
`ExecutionCheckpoint` already ends a run of the loop at a statement for `AutoYieldCounter`
(`Processor_InstructionLoop.cs:1304-1308`).

So a stop can be a wait for the user: where `CanWait` is true, `ListenDebugger` does not call `BreakInDebugger`; the
checkpoint returns a forced yield whose work is "the debugger says go on".

### What it would take

1. **The interpreter** (3 to 5 days). A second way to stop beside `GetAction`, which blocks by contract: an optional
   interface of the debugger that hands out the work to wait for and later the action. The call stack and the variables
   of a coroutine that is not running, for the client (`RefreshDebugger` reads the running one). A step that goes on in
   the same coroutine. Both engines: a debugged function is in stack code at a statement, so nothing new there.
2. **The debug server** (about a week). No thread waits any more, so the client's requests (variables, evaluate, set a
   value) need the game's thread from somewhere: the `SynchronizationContext` that was current at `AttachToScript`
   (Unity's main thread has one), posted to from the server's thread; without one, freeze as today. More than one
   stopped script at a time: the protocol has threads for that, the server shows one today. Events when a stopped
   script is ended by its owner.
3. **Schedulers written in Lua** (2 to 3 days). Most game scripts wait for frames, not for tasks, in coroutines that a
   Lua scheduler resumes from a plain call in each frame ([frames.md](../frames.md)). There nothing can wait: a task is
   an error in that place. A stop needs another rule: the stopped coroutine's `coroutine.resume` returns `true` and no
   values and runs nothing until the user goes on. For `routines.lua` that is `wait()`: it asks again in the next
   frame, which is right. A scheduler that gives its yields another meaning, or resumes again in the same frame, would
   spin or drop the script, so the game has to ask for this rule (an option of the server), and `routines.lua` gets
   a line that knows it.
4. **Unity and the docs** (2 days, and an editor to try it in, which this machine does not have).

Two to three weeks.

### What happens to the rest

- **The other scripts go on**, also other coroutines of the same `Script`. First version: while one stop is shown,
  code that runs is not debugged, as code that a stopped script's C# objects run is not debugged today.
- **Time goes on.** `wait(2)` of the others ends; the world moves; the stopped function stands in the middle of its
  work, with the door unlocked and not yet green. A stop no longer shows the game at one moment: a value that another
  script changes is seen changed. That is wanted for looking around in a running editor and wrong for finding out what
  happened in one frame. It has to be a choice in `launch.json`, and freezing stays the default.
- **C# that calls into the stopped script.** Another function of the same `Script`: it runs. A resume of the stopped
  coroutine: runs nothing, as a resume before a task is done. The owner is destroyed and its token cancelled: the
  coroutine is dead, no Lua code runs, the client is told that the stop is over. A time limit in `InterruptHandler`: a
  wait runs no instruction, a limit by the clock must not count it, as for any wait.
- **A function that C# called directly** (a button's handler, `script.Call`, a callback inside `table.sort`): it cannot
  leave the stack. It freezes as today, and the stop should say so in its text ("the game waits: called by C#").

### What a user of Unity would see

Today: the editor stands still at a breakpoint; to leave play mode one continues in VS Code first. With all four parts:
at a breakpoint in a script that `routines.start` or `CallAsync` runs, the game goes on without that function, the
inspector and the scene view work, VS Code shows the stack and the variables as they are now, and play mode can be left.
At a breakpoint in a handler that C# called, nothing changes.

## Recommendation

1. Step 0 now: it is a few lines and halves every debugged run.
2. Step 1 after the register engine is the default, since both touch the checkpoint: a day, and the common cases
   (server left in the build, client attached to watch for errors) cost nothing on either engine.
3. Step 2 when somebody debugs a game whose frame does not fit in 5 times its time with a breakpoint set. Until then
   step 1 covers most sessions, and step 2 costs a new opcode and a rule between two threads.
4. The stop that does not freeze: its own project, after a release, started from the hosts that wait already
   (`CallAsync`, `Coroutine.Awaited`), with freezing as the default. Before it, one line in debugging.md would help more
   than code: that play mode cannot be left while a script is stopped.

## How to run it again

```sh
export DBG_OUT=/tmp/debugger; d=src/DevTools/Research/Debugger
mise exec -- dotnet build -c Release -f net45 $d -o $DBG_OUT/mono
mise exec -- dotnet publish -c Release -r linux-x64 src/DevTools/Research/DebuggerAot -o $DBG_OUT/aot
DBG_HOST=$DBG_OUT/aot/DebuggedHost python3 $d/cost.py 3     # NativeAOT; REGVM=1 for the register engine
MONO=1 python3 $d/cost.py 2                                  # Mono
python3 $d/cost.py 3 "no breakpoint"                         # only the rows with that in their name, and the first
```

## Not done

Unity and IL2CPP were not run: the collector's share of the array is an estimate there. Lua-CSharp's source was not read
again. No code of steps 1 and 2 exists; their times are estimates. The remote debugger was not measured: it uses the
same path in the interpreter.
