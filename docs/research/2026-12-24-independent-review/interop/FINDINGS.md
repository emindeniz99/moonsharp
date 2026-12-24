# Review: C# interop, threads and re-entrancy, limits

Reviewed the branch `batch/2026-12-24` against the prebuilt `netstandard2.0` Release DLL, on .NET 8, Linux x64.
Every repro is a single C# file. `./run.sh NN-name` builds and runs it with the shared `Harness.csproj`
(`-p:Repro=NN-name` picks the file). The outputs below are what the runs printed.
Not run: Mono, NativeAOT, IL2CPP, Unity, the source generator, Hardwire.

## 1. Confirmed bugs, by severity

### 1. A function or table of another Script runs the wrong code, or throws in the host

Repro: `01-foreign-closure.cs`

| Case | Expected | Actual |
|---|---|---|
| A's `greet` returned to B by a C# callback, called in B | "resources owned by different scripts", or `hello from A` | `B.wipe ran` (B runs its own function `wipe`) |
| The same with more code in A than in B | the same error | `IndexOutOfRangeException` from `ExecuteInstructions`, in the host |
| A's table with an `__index` function, indexed in B | the same error | `B.f1` (B runs its own `f1` as the metamethod) |

Cause: a `Closure` is an entry address in the bytecode of its own script
(`src/MoonSharp.Interpreter/DataTypes/Closure.cs:38`). The VM of B uses that address in B's bytecode
(`src/MoonSharp.Interpreter/Execution/VM/Processor/Processor_InstructionLoop.cs:1777-1795` and `:1910-1918`,
`src/MoonSharp.Interpreter/Execution/VM/Processor/Processor.cs:141-160`). `Script.Call`, `Table.Set` and the
`Globals` setter check ownership. The result of a C# callback, a userdata member, and what a foreign table holds
are not checked. Two scripts with the same source have the same addresses, so a host that shares a helper function
between scripts gets no error at all: the function runs B's code with A's upvalues.

Smallest fix: in the two places that build a frame for a Lua function, compare `closure.OwnerScript` with
`m_Script` (one reference compare) and raise the ownership error. A check at the C#-to-Lua conversion would
miss functions inside foreign tables.

### 2. A failed resume of a coroutine that is not suspended marks it dead

Repros: `02-resume-running-coroutine.lua` (pure Lua, compared with Lua 5.2.4), `02-resume-running-coroutine.cs`

| Step | Lua 5.2.4 | This fork |
|---|---|---|
| `coroutine.running()` in the main chunk, before | `true running` | `true running` |
| `coroutine.resume(main)` | `false cannot resume non-suspended coroutine` | the same |
| `coroutine.running()` after | `true running` | `false dead` |
| `pcall(coroutine.yield)` in main after | `attempt to yield from outside a coroutine` | `attempt to yield across a CLR-call boundary` |
| status of `a`, read in `b` after `b` tried to resume `a` | `normal` | `dead` |
| `a` resumes itself a second time | `cannot resume non-suspended coroutine` | `cannot resume dead coroutine` |
| C#: `Coroutine.Resume()` on the running coroutine, then `Script.RecycleCoroutine` on it | refused | accepted; the next instruction throws `IndexOutOfRangeException` in the host |

Cause: `Coroutine_ResumeValue` throws the state error inside the `try` whose `finally` sets `m_State = Dead`
for every exit that did not complete (`src/MoonSharp.Interpreter/Execution/VM/Processor/Processor_Coroutines.cs:137-138`
and `:217-221`). The main processor never gets `Main` back. A running coroutine gets a right state only at its next
yield. `Script.RecycleCoroutine` trusts `State == Dead` (`src/MoonSharp.Interpreter/Script.cs:731`) and clears
the stacks of a coroutine that is running.

Smallest fix: do the two state checks before `EnterNative`/`EnterProcessor` and before the `try`, so a refused
resume changes nothing.

### 3. The guard against two threads in one Script is switched off by any nested call

Repro: `03-thread-guard.cs`, part (a)

Expected: `InvalidOperationException` "Cannot enter the same MoonSharp processor from two different threads".
Actual: after the first thread made one nested call (a C# callback that calls `script.Call`), a second thread
enters the same Script while the first is still inside: `second thread ran 'b ran'`. Without the nested call the
second thread is refused.

Cause: `LeaveProcessor` sets `m_OwningThreadID = -1` on every exit, also the exit of a nested entry
(`src/MoonSharp.Interpreter/Execution/VM/Processor/Processor.cs:167-170`). `coroutine.resume` and
`coroutine.wrap` go through the same pair, on the coroutine's processor, so a script that uses coroutines has
this guard only on the processor that is not running. `docs/hosting.md` ("Threads and contexts") names this
guard as what rejects the second thread.

Smallest fix: clear the owner only when the entry depth of that processor returns to zero (keep a per-processor
count; `m_Debug.EntryDepth` is per Script and would also do for a guard per Script, which is what the message
promises).

### 4. Each refused entry leaks a level of native nesting; after 200 the thread cannot run any Script

Repro: `03-thread-guard.cs`, part (b)

Expected: 250 refusals, then a new Script on the same thread works.
Actual: `refused 199 times, then "C stack overflow"`, and `new Script().DoString("return 'fine'")` on that thread
also fails with `C stack overflow`, for the life of the thread.

Cause: `EnterNative()` increments the thread-static count, then `EnterProcessor()` throws the thread error, both
before the `try` whose `finally` decrements
(`src/MoonSharp.Interpreter/Execution/VM/Processor/Processor.cs:93-94`,
`Processor_HostCall.cs:25-26`, `Processor_Coroutines.cs:123-124`). A host that retries, or an event handler
that fires on a pool thread while the script is busy, poisons that thread.

Smallest fix: call `EnterProcessor()` first (it throws before it changes anything), or decrement in a `catch`.

### 5. An extension method registered after the first call wins once, then the stale choice returns

Repro: `04-stale-overload-after-extension.cs`

```
registered first : ext F(int) | ext F(int) | ext F(int)
before           : F(string) | F(string)
after            : ext F(int) | F(string) | F(string)      <- expected ext F(int) three times
after, new script: F(string) | F(string)                   <- expected ext F(int)
```

Cause: `OverloadedMethodMemberDescriptor.Resolve` skips the cache on the one call that sees a new extension
version, but keeps the old entries; `Cache` then adds the new choice in another slot, behind the stale one, and
`CheckMatch` finds the stale one first
(`src/MoonSharp.Interpreter/Interop/StandardDescriptors/ReflectionMemberDescriptors/OverloadedMethodMemberDescriptor.cs:210-226`,
`:249-255`, `:391-431`). The descriptor is shared, so every Script is affected. The converter version is handled
right (`:203-208` clears the cache); the extension version is not.

Smallest fix: where the extension list is refreshed (`:249-255`), replace `m_Cache` with a new array and set
`m_Signatures = null`, as for the converter version.

### 6. A coroutine with `AutoYieldCounter` that Lua code resumes leaks the internal yield request

Repro: `07-autoyield-resumed-from-lua.cs`

| Case | Expected | Actual |
|---|---|---|
| `local ok, v = coroutine.resume(co)`; `type(v)` | a Lua value or a Lua error | `v` has the internal type; `Unexpected LuaType YieldRequest` |
| that `v` returned from a coroutine the host drives | the coroutine ends | it becomes `ForceSuspended`; the next `Resume` throws `IndexOutOfRangeException` in the host |
| `pcall(coroutine.resume, co, 2)` on the force-suspended coroutine | `false, message` | `ArgumentException` in the host, past `pcall`; the coroutine is dead |

Cause: `CoroutineModule.resume` and the function of `coroutine.wrap` return what `Coroutine.Resume` gives,
also a forced yield request (`src/MoonSharp.Interpreter/CoreLib/CoroutineModule.cs:76-101`, `:41`;
`Processor_Coroutines.cs:140-141`, `:190-196`). A host reaches it when it sets a budget on a coroutine that a
script made, or when a script keeps the handle of a host-driven coroutine (`coroutine.running()`) and resumes it.

Smallest fix: in `resume` and `wrap`, resume again while the result is a forced request (the Lua caller cannot
yield for it), and pass no arguments to a force-suspended coroutine or raise a `ScriptRuntimeException`.

### 7. A multi-dimensional array given to a script throws `ArgumentException` in the host

Repro: `05-multidim-array.cs`

Expected: a script error ("cannot convert clr type System.Int32[,]"), as for other unsupported types.
Actual: `ArgumentException: Array was not a one-dimensional array.` for a field read inside `pcall` and for
`DynValue.FromObject`.

Cause: every array is an `IList`, so `ClrToScriptConversions` sends it to `ConvertIListToTable`
(`src/MoonSharp.Interpreter/Interop/Converters/ClrToScriptConversions.cs:206-209`), whose `list[i]`
(`TableConversions.cs:35`) only works for rank 1. The other direction checks the rank (`TableConversions.cs:112`).

Smallest fix: treat an array with `GetArrayRank() != 1` as not convertible before the `IList` test.

### 8. A number for a `char` becomes the first digit of its text

Repro: `06-number-to-char.cs`

Expected: an error, as for `bool`, or the character with that code.
Actual: `C(65) = '6' (54) | C(-1) = '-' (45) | C(0.5) = '0' (48) | field = 6`. Same in Reflection,
LazyOptimized and Preoptimized.

Cause: `char` is a "string subtype"; a number is formatted and `ConvertString` takes `str[0]`
(`src/MoonSharp.Interpreter/Interop/Converters/ScriptToClrConversions.cs:167-168`,
`StringConversions.cs:38-40`). The weight is `WEIGHT_NUMBER_TO_STRING`, so an overload `F(char)` also takes numbers.

Smallest fix: no number-to-char conversion (weight 0 and the usual conversion error), or the code point.

## 2. Unproven suspicions

- `Script.GlobalOptions.CustomConverters` is plain dictionaries without a lock
  (`src/MoonSharp.Interpreter/Interop/CustomConvertersCollection.cs:12-20`, `:83-130`). A converter set while
  scripts run on other threads can corrupt a dictionary being read. Not tried: it is a set-up API, but nothing says so.
- `PerformanceStatistics.Enabled = false` on one Script replaces the static stopwatch array that all Scripts
  share (`src/MoonSharp.Interpreter/Diagnostics/PerformanceStatistics.cs:37-40`). Other Scripts keep the old
  global stopwatch objects, so their global counters split. Not measured.
- A callback that keeps the placeholder of `ctx.Return(x)` and then calls back into Lua returns nil, not `x` and
  not the nested value (`nested(function() return num(1) end)` gave nil). The documentation forbids it, so this
  is a trap, not a bug; an exception would be kinder than nil.
- The failed `Resume` with arguments of a force-suspended coroutine from C# (`ArgumentException`) also kills
  the coroutine (same `finally` as bug 2). A host mistake, but the coroutine is lost.

## 3. Design remarks

- **Thread guard.** It is per processor, "best effort", and wrong after a nested call (bug 3). A guard per
  Script at the outermost entry is simpler and is what the error text says.
- **`EnterNative(); EnterProcessor();` before `try`** appears three times
  (`Processor.cs:93`, `Processor_HostCall.cs:25`, `Processor_Coroutines.cs:123`). One helper that pairs them
  would have prevented bug 4. `Call` and `CallFromHost` are also near copies of each other.
- **Two overload caches** (`m_Cache` by argument types and `m_Signatures` by packed kinds,
  `OverloadedMethodMemberDescriptor.cs:19-40`, `:297-389`) with three invalidation rules (converter version,
  extension version, delegate factory version). Bug 5 is the one rule that was missed. One "generation" number
  that all three bump, checked in one place, would be safer.
- **Rounding.** A fraction for an integer parameter rounds half to even without an error: `I(2.5)` is 2,
  `I(3.5)` is 4, an enum parameter takes `1.5` as value 2, an indexer `o[1.5, 2]` uses 2, and `v * 2.5` calls
  `operator *(V2, int)` with 2. Out of range, NaN and infinity raise a script error in all three access modes
  (good). A script author who expects truncation (`math.floor`) gets other values; the docs should say it.
- **Dropped arguments.** `V2.__new(1)` calls the parameterless struct constructor and drops the 1;
  `o[1,2,3]` ignores the 3. Known rule ("an unused argument costs less"), still a trap for constructors.
- **Non-generic `IEnumerable` parameter.** A table passed for `IEnumerable` arrives as
  `Dictionary<object, object>`, also for `{1, 2}` (`TableConversions.cs:118-119`: the first test that matches).
  A list would be the less surprising choice for a sequence.
- **Arrays and lists are copied to tables.** `h.Arr[1] = v` on a C# array field writes to a temporary table and
  is lost without an error. By design, but nothing warns the script author.
- **`Task` results.** README says "Async method support". That is `CallAsync`/`DoStringAsync`, which run the
  call on a pool thread (`src/MoonSharp.Interpreter/AsyncExtensions.cs:16-18`). A C# method that returns `Task`
  is visible to scripts, runs, and then fails with "cannot convert clr type ...AsyncStateMachineBox..."; the task
  goes on unobserved. Either hide such methods or say so.
- **`AsEnumerable<T>()` on a coroutine** yields the final return too. For a body that ends without a value,
  `AsEnumerable<int>()` throws "cannot convert a void to a clr type System.Int32" after the last element
  (`src/MoonSharp.Interpreter/DataTypes/Coroutine.cs:66-104`).
- **Events** with value-type parameters (`Action<int>`) are skipped without a word
  (`EventMemberDescriptor.cs:122-128`); the script gets "cannot access field".
- **Messages.** `Color[1]` on an enum type says "cannot access field  of userdata<Color>" (empty name).
- **Test gaps.** No test found for: a closure of one Script called by another through a callback result; resume
  of a running or main coroutine; the thread guard after a nested call; extension types registered after a
  first call with other argument kinds; a forced yield seen by `coroutine.resume`.

## 4. What is good

- Reflection, LazyOptimized and Preoptimized gave the same result for about 330 expressions of mine (numbers
  at the edges of every integer type, nil and void, optional and `params` parameters, `ref`/`out`, delegates,
  struct mutation, statics, hidden members, indexers, enums and flags), each run twice.
- Eight threads that register the same new generic type at once and call overloads, operators, events,
  indexers, extension methods and delegates: 28,800 runs per access mode, 4 modes, no wrong result and no
  exception. The registries are locked and the shared descriptor data is replaced, not changed.
- 52 scripts that try to outrun a 300 ms time limit (long string keys, `collectgarbage` loops, huge `load`,
  `json`, plain find, `next` over emptied tables, deep `debug.traceback`, `pcall`/coroutine/`xpcall` loops that
  swallow errors): all stopped within 0.31 to 0.64 s, and the Script ran the next call correctly.
- 24 forms of deep or long source through `load`: all end in "chunk has too many syntax levels" or compile; chains
  compile where Lua 5.2 refuses them.
- A C# callback that catches the error of a nested `script.Call` and goes on: locals, upvalues and the stack
  are right afterwards, also inside a coroutine and after a CLR exception through `pcall` and nested frames.
- `ctx.Return(number/string)` gave the right value in about 70 call shapes (metamethods, iterators, `pcall`,
  `coroutine.wrap`, `gsub`, `sort`, tail calls, multiple assignment).
- `script.Call` and `DoString` from a debugger callback work, and errors in them stay there.
- `DynValue.FromObject` of a list, dictionary or array that contains itself, or 100,000 levels deep, raises
  "collection nesting exceeds 200 levels".

## 5. Coverage

Looked at: `OverloadedMethodMemberDescriptor.cs`, `ScriptToClrConversions.cs`, `NumericConversions.cs`,
`TableConversions.cs`, `StringConversions.cs`, `TypeDescriptorRegistry.cs`, parts of `ClrToScriptConversions.cs`,
`EventMemberDescriptor.cs`, `CustomConvertersCollection.cs`; `Processor.cs`, `Processor_Coroutines.cs`,
`Processor_HostCall.cs`, the error path and the checkpoint of `Processor_InstructionLoop.cs`, `DebugContext.cs`,
`CoroutineModule.cs`, `Coroutine.cs`, `ScriptExecutionContext.cs` (Return/Raise), `ModuleRegister.cs`,
`PerformanceStatistics.cs`, `AsyncExtensions.cs`; every static field and every `catch` in the interpreter by grep.

Not reached: the source generator and Hardwire modes; `PropertyTableAssigner`; proxy types
(`RegisterProxyType`); `StandardGenericsUserDataDescriptor` beyond closed generics; `IUserDataType`
descriptors; `UnregisterType` while scripts run; the hosting `instructionLimit`/`timeLimitMs` through the host CLI
and Java (only `ScriptOptions.InterruptHandler` was driven directly); `AsUnityCoroutine` beyond a step count;
binary dumps; Mono, NativeAOT and Unity.

Supporting harnesses kept here: `stress-threads.cs` (args: rounds, access mode) and `limits-time.cs`
(arg: case number; no argument prints the count).
