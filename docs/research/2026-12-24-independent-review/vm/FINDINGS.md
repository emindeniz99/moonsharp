# VM review: findings

Area: `src/MoonSharp.Interpreter/Execution/VM/`. Reference: Lua 5.2.4.
Every repro was run on this fork (net8 build of the branch) and on `lua5.2`.

## 1. Confirmed bugs

### 1.1 `pcall`/`xpcall` miss an error: tail call request for a value that cannot be called (medium-high)

Repro: `02-pcall-misses-tail-call-to-non-function.cs`

A C# callback that returns `DynValue.NewTailCallReq(f, ...)` or
`ScriptExecutionContext.GetMetamethodTailCall(...)`, called directly by `pcall` or `xpcall`, with a
target that is nil, a number, a string or a table without `__call`.

| Chunk | Expected | Actual |
|---|---|---|
| `pcall(tailto, nil)` | `false, attempt to call a nil value` | `ScriptRuntimeException` leaves `pcall` and reaches the host |
| `xpcall(tailto, handler, 'str')` | `false, H:attempt to call a string value` | exception reaches the host, handler not run |
| `pcall(pcall, tailto, nil)` | `true, false, attempt to call a nil value` | `false, ...` (the outer `pcall` got it) |
| `pcall(function() return tailto(nil) end)` | `false, ...` | `false, ...` (correct: the call comes from Lua code) |
| `pcall(describe, setmetatable({}, {__describe = 5}))` | `false, attempt to call a number value` | exception reaches the host |

Inside a coroutine the error kills the coroutine instead of being returned by its `pcall`.
A script that protects a host function with `pcall` is not protected. This is the documented pattern
for host functions that call back into Lua.

Cause: `CoreLib/ErrorHandlingModule.cs:65-76` turns the callback's request into a new request that
carries pcall's handlers. `Processor_InstructionLoop.cs:2317-2334` (`Internal_CheckForTailRequests`)
passes the handlers to `Internal_ExecCall`. For a target that cannot be called,
`Processor_InstructionLoop.cs:1822-1826` throws at once. No frame was pushed yet, so the handlers it
was given are dropped and the exception unwinds to the next outer handler.

Smallest fix: in the non-callable branch of `Internal_ExecCall`, when `handler != null`, do not
throw past it. Either push the pending C# frame that holds the handlers first and then raise, or
check the target in `ErrorHandlingModule.cs:65` and return `ErrorResult(...)` for a value that is
not a function and has no `__call`. Add a test with nil, number, string and table targets, for
`pcall` and `xpcall`, on the main thread and in a coroutine.

### 1.2 `xpcall` with a Lua message handler loses the error on stack overflow (medium)

Repro: `01-xpcall-handler-lost-on-stack-overflow.lua`

| | Expected (Lua 5.2.4) | Actual |
|---|---|---|
| runaway recursion, Lua handler | `false  handled: f.lua:15: stack overflow` | `false  error in error handling` |
| runaway recursion with growing varargs, Lua handler | `false  handled: f.lua:18: stack overflow` | `false  error in error handling` |
| same, `tostring` as handler | `false  f.lua:15: stack overflow` | `false  f.lua:(15,21-37): stack overflow` (correct) |

The handler never runs. The script cannot tell a stack overflow from a broken handler, and a
traceback handler (the usual use of `xpcall`) gives nothing for exactly the error where a traceback
helps most.

Cause: `Processor_InstructionLoop.cs:772-783` calls the handler through
`PerformMessageDecorationBeforeUnwind` (`:954-985`) before the failing frames are removed. Both
stacks are still full (`Processor.cs:17`, `STACK_SIZE = 131072`; `CallStack.Grow` and
`ValueStack.Grow` have no reserve). The handler's own frame overflows again and the catch in
`PerformMessageDecorationBeforeUnwind` turns that into "error in error handling". A C# handler
needs no Lua frame, so it works.

Smallest fix: keep a reserve in both stacks (Lua keeps `EXTRA_STACK` and 200 extra call levels for
this) that only a running message handler may use. Raise "stack overflow" at `STACK_SIZE - reserve`
in normal code.

### 1.3 A failed `coroutine.resume` marks a live coroutine dead (low-medium)

Repro: `03-failed-resume-marks-live-coroutine-dead.lua`

Resuming a coroutine that is running (itself) or normal (it waits for the caller) fails with the
right message, but the target's state becomes `Dead` while it keeps running.

| | Expected | Actual |
|---|---|---|
| `coroutine.status(co)` inside `co` after `coroutine.resume(co)` | `running` | `dead` |
| `coroutine.status(co)` from a coroutine that `co` resumed | `normal` | `dead` |
| second failed resume | `cannot resume non-suspended coroutine` | `cannot resume dead coroutine` |

The state repairs itself at the next yield. Until then scripts that poll `coroutine.status`
(schedulers do) drop a coroutine that is alive, and a host sees `Coroutine.State == Dead` for a
coroutine in the middle of a call.

Cause: `Processor_Coroutines.cs:137-138` throws "cannot resume" inside the `try` whose `finally`
(`:221-222`) sets `m_State = Dead` whenever `completed` is false. The same call also resets
`m_AutoYields` and `m_AutoYieldExecuted` of the running coroutine (`:126-127`) before the check.

Smallest fix: do the state check before anything else is changed, outside the `try` (keep the
`EnterNative`/`EnterProcessor` pairing), or only mark the coroutine dead when this call set it to
`Running`.

## 2. Unproven suspicions

- **`Script.RecycleCoroutine` on a coroutine wrongly marked dead (1.3).** `Script.cs:731` only
  checks `State == Dead`. After a failed self-resume a host could recycle a processor whose stacks
  are in use. Not run.
- **Void as a non-last argument from the host.** `Script.Call(f, DynValue.Void, x)` and a tuple
  given as a non-last argument reach `...` as Void, not nil. A callback sees
  `args.RawGet(i, false).Type == Void` and the host gets `(void, 1)` back from
  `return ...`. The same happens in pure Lua for `va(nothing(), 1)` when the values are handed to
  the host. Lua code cannot see the difference (`rawequal(v, nil)` is true, `select('#')` is
  right), so I could not turn it into a wrong script result. `PushHostArguments` and the varargs
  path of `ExecArgs` only scalarize tuples.
- **`LuaValue.ToScalar` on an iterator-state tuple.** A Tuple value can hold a `DynValue`, a
  `ValueStack` or a `LuaValue[4]` iterator state. `ToScalar` and `TupleValue` assume one of the
  first two. I found no path that lets an iterator-state tuple escape the generic `for`, but the
  type does not stop it. A miss would be an `InvalidCastException`, not a Lua error.
- **Fused comparisons** (`JLt`/`JLe`/`JEq`) assume the instruction at `q + 2` is the `ToBool`/`CNot`
  they were fused with and do not check it. Correct for everything the compiler emits today,
  including hand-checked cases with metamethods, NaN and mixed types. A loaded dump goes through
  `Fuse` again, so I do not see a way in, but the assumption is not asserted.

## 3. Design remarks

- **Recursion depth is 8 to 9 times lower than Lua 5.2 and depends on locals.** Both stacks stop at
  131072 (`Processor.cs:17`). Measured maximum depth: `return 1 + f(n-1)` 43685 (Lua 400000+),
  a function with two arguments and one local 32763 (Lua 333322), ten locals 10079 (Lua 83330).
  I did not find this in `docs/MIGRATING.md` or the differences notes. Worth one documented line.
- **Tail calls only become real tail calls above depth or stack 65536**
  (`Processor_InstructionLoop.cs:1607-1610`, `:1674-1675`). Below that they push frames. So a
  tail-recursive loop works at any length when started near the top, but fails with "stack
  overflow" when started under 60000 non-tail frames, because the value stack is already past the
  point where the remaining frames fit. `debug.traceback` also changes shape at the threshold.
- **Three encodings under `DataType.Tuple`** (DynValue tuple, `ValueStack` window, iterator state).
  Each consumer must know all three. `Table.InitNextArrayKeys` and `ToScalar` handle two. A small
  enum or separate internal type tags would make a miss a compile error.
- **References into the stack arrays** (`ref LuaValue` from `Peek`) are valid only until the next
  push that grows the array. This is a convention with no check. One push between taking the ref
  and writing through it writes to the old array silently. A debug-build assertion (array identity
  before the write) would catch it.
- **Host contexts are marked `LentByProcessor`** (`Processor_CallObjects.cs:31-32`), so the public
  `ctx.Return`/`ctx.Raise` hand back sentinels that only make sense if the callback returns them at
  once. A callback that stores the value gets a placeholder. Say so on the public members.
- **Handlers of a tail call request are passed as loose arguments** through `Internal_ExecCall`
  until a frame exists. Bug 1.1 is the result. Any early exit in between loses them.
- **`ExecIndexSet` still has the comment "burn extra value ?"**. Either it is needed or not.
- **Test gaps:** no test for stack overflow with a Lua `xpcall` handler, for tail call requests to
  non-callable values under `pcall`, or for `coroutine.status` after a failed resume. The suite is
  not run a second time with fusion switched off; a switch for that would make every existing test
  a fusion test.
- **A comparison trap, not a fork bug:** Lua 5.2.4 itself gives the wrong answer when `__le` yields
  and the first operand has no `__le` (`luaV_finishOp` inverts the result). The fork is right there.
  Differential tools should skip it.

## 4. What is good

- The loop without `try` is consistent. 300000 caught errors, with locals and upvalues checked
  afterwards, leave no stack leak. `goto` and `break` out of nested loops 300000 times leak nothing.
- Fusion falls back cleanly. Metamethods of every kind, NaN, `-0`, float and huge keys, string
  numbers and yields inside metamethods under fused instructions all match Lua.
- Multiple results without tuples hold up: `...` and call results in every expression position,
  `table.unpack` up to 60000 values through returns, `pcall` and coroutines, all match.
- Coroutines crossing `pcall`, `xpcall`, metamethods, iterators, `sort` and `gsub` callbacks match.
- About 1650 generated programs (loops, closures, metamethods, pcall, coroutines, varargs mixed)
  gave no real difference from Lua 5.2.4.
- Forced yields (`AutoYieldCounter` 1, 2, 3, 7, 50) give the same output as a plain run for all my
  hand tests and 81 generated programs. An attached debugger (run and single-step) and a dump and
  reload give the same output as a plain run for 151 generated programs.
- 200000 failing typed host calls and 100000 CLR exceptions through `pcall` leave the script usable.

## 5. Coverage

Read in full: `Processor_InstructionLoop.cs`, `InstructionFusion.cs`, `ValueStack.cs`, `Upvalue.cs`,
`LuaValue.cs`, `CallStack.cs`, `CallStackItem.cs`, `Processor_Coroutines.cs`,
`Processor_CallArguments.cs`, `Processor_Errors.cs`, `Processor_HostCall.cs`,
`Processor_UtilityFunctions.cs`, `Processor_Scope.cs`, `Processor_CallObjects.cs`,
`Processor_Builtins.cs`, parts of `Processor.cs`, `ScriptExecutionContext.cs`, `CallbackFunction.cs`.

Tested by hand: and/or with multi-result calls; fused gets and sets with odd keys; the
`pcall`/`xpcall` matrix; errors and yields in every metamethod; generic and numeric `for` edge
cases; closures over loop variables with `break`, `goto`, `return` and errors; `__newindex` in every
assignment form; 35 library functions used as each of 10 metamethods; deep recursion and tail
calls; host callbacks that return tuples, nothing, void, null, tail calls and yields.

Not reached: `FieldCache.cs` (not read; only exercised through the tests above),
`Processor_Debugger.cs`, `Processor_BinaryDump.cs` (damaged dumps), the builtin fast calls beyond
reading them, multi-threaded use, `Script.Options` variants other than `AutoYieldCounter`.
Only .NET 8 on Linux was used. Mono, NativeAOT, IL2CPP and Unity were not run.
The debugger and dump comparison over my large hand-written tests had not finished when I wrote
this; only the generated programs are covered there.
