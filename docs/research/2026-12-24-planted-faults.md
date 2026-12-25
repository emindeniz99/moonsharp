# Planted faults: do the tests notice when the engine is broken?

Date: 2026-12-24. Branch: `test/planted-faults`, based on `batch/2026-12-24` b6a9fc7a. Standing controls that came
out of it: [tools/controls](../../tools/controls/README.md).

Marks: [S] ran, [C] read in the code, [U] an estimate or an assumption.

545 faults were planted one at a time in a scratch copy. The suites noticed 405 of them (74%). Of the 140 that
survived, 78 were holes in the tests, and each now has a test that fails with the fault and passes without it [S].
58 change nothing that a script or a host can see, and 4 are caught outside the suites that judged. The search also
found three bugs, which are fixed.

## How

- **Mechanical faults**, 289 made by a script at random places of the files under test, of which 283 compiled: a
  comparison turned round or moved by one, a constant changed by one, `&&` for `||`, one operand of a condition
  dropped, a statement removed, a condition negated.
- **Hand-made faults**, 262: what a programmer could plausibly do to a guard. A count that is not added, a check that is
  gone, a cache that is not cleared, a boundary off by one. Five of them were controls that should make no
  difference, and did not.
- **Judging.** Each fault was compiled into one assembly and put next to the built test programs. The unit suite ran
  first and stopped at the first failure, then the corpus from source and from bytecode, then for interop files the
  embedded runner. 40 seconds without a line counted as a hang, and a hang or a crash as noticed. Four runs without a
  fault passed, so none of the verdicts comes from an unstable test.
- **Survivors** were read one by one. A fault is a hole when a script or a host can tell the difference and no test did.

| Area | Planted | Noticed | Holes | No difference | Elsewhere |
|---|---:|---:|---:|---:|---:|
| Instruction, time and memory limits, nesting | 111 | 92 | 13 | 6 | |
| Instruction loop, calls, builtins | 59 | 50 | 3 | 6 | |
| C# interop | 51 | 28 | 17 | 4 | 2 |
| Tables and field caches | 36 | 24 | 5 | 7 | |
| Debugger and debug servers | 36 | 24 | 10 | 2 | |
| JSON hosts | 34 | 22 | 8 | 4 | |
| Dump format and its reader | 33 | 21 | 7 | 5 | |
| Fused instructions, constant folding | 38 | 31 | 1 | 6 | |
| Number and string conversions, int64 | 33 | 23 | 2 | 8 | |
| Coroutines, pending calls, `pcall` | 22 | 14 | 3 | 5 | |
| Sandbox | 19 | 16 | 1 | | 2 |
| Other: `Script`, `load`, JSON module, metamethods, compiler, library, contexts | 73 | 60 | 8 | 5 | |
| **All** | **545** | **405** | **78** | **58** | **4** |

"Elsewhere": two faults in what Hardwire is told are caught by `HardwireCheck`, which did not judge. Two faults in the
module presets are caught by `NewScript_GlobalsMatchTheRecordedSnapshot` once everything is compiled again: the
compiler copies the constants into the test assembly, so swapping one assembly proves nothing about them [S].

## The holes, worst first

| What could break unseen | Test |
|---|---|
| **Limits.** The interrupt handler, which carries a host's time and instruction limits, was not told of: the arguments of a call and the results of a `pcall` (50,000 values were one step), the text `%b` goes over (200 million steps, two looks at the clock), a loop limit that is a long string, a loop over removed keys that is not fused, the tokens of one long `load`, the levels a traceback walks, a prepared dynamic expression | `InterruptTests`: `CountsTheValuesACallPassesAndGetsBack`, `CountsTheTextThatABalancedMatchGoesOver`, `CountsTheLengthOfWhatACallGoesOver`, `CountsComparisonsAndNextOverRemovedKeys`, `StopsLongLibraryCalls`, `CountsTheLevelsATracebackPasses` |
| It got a stale instruction count from library functions | `Interrupt_ALibraryCallReportsTheInstructionsRunSoFar` |
| **Dump reader.** A symbol out of range as null, a constant of an unknown type as nil, a wrong string number as an empty string, location marks that no writer makes, and code left behind by a damaged dump | `BinDump_EachCheckOfTheReaderRefusesItsDamage`, `BinDump_ADamagedDumpLeavesNoCode` |
| A dump lost the marks that keep a debugger from stopping inside a statement | `Debugger_ADumpHasThePlacesForBreakpointsOfItsSource` |
| **Memory limit.** What a type's metatable, a table's metatable or the registry holds, and the tables that `json.parse` is still filling | `MeasureMemory_FindsWhatOneObjectAloneHolds`, `MemoryLimit_Json` |
| **Isolation.** A key, or a value under a fractional key, of another script; `os.execute` for scripts of the JSON hosts | `Table_EveryKindOfKeyRefusesAValueOfAnotherScript`, corpus `host` |
| **Quadratic tables**, in steps that no limit counts: one hash for all fractions of an integer, a sparse array counted again for each key | `FractionalKeysCloseToEachOtherAreFoundFast`, `KeysOverASparseArrayDoLinearWork` |
| **Wrong values.** Closures of a call that a C# exception ended, or of a coroutine that was recycled after one; a C# iterator taken for the one of `ipairs`; two metatables taken for one; more values than a coroutine yielded before; more results than the stack holds; `next` after a cleared key; a chain of `__call` tables | `ClosuresOfACallThatFailedKeepTheirUpvalues`, `Aliasing_RecycledCoroutine...`, `Loops_AnIteratorOfTheHostIsCalled`, `FieldCache_MetatablesWithTheSameHistoryLength...`, `Coroutine_AYieldOfMoreValues...`, `CallPath_AFunctionReturnsMoreValues...`, `NextGoesOnAfter...`, `Metatable_CallThroughAChainOfTables` |
| **Hosts.** The old version of a module that was loaded again, the printed output of the call before, an error on line 10 without its position, a chunk name without its first letter, arguments that are no array | Corpus `host`, `errors`, `json` |
| **Interop.** Writes under another spelling, each fuzzy flag, an event hidden on the base type, a table copied into a list although an overload takes it as it is, an overload chosen for 1.5 used for 1, caches of a descriptor that grow with every new name | `Interop_Members_*`, `Interop_Overloads_*`, `Interop_OverloadCache_*` |
| **Debuggers.** A source the debugger is not told of, breakpoints set at a line and column or replaced, a frame that is not there, threads, watches that fail, commands meant for an earlier stop, a second client whose breakpoints a starting script does not wait for | `DebuggerTests`, `DebugAdapterTests`, `RemoteDebuggerTests` |
| **JSON module.** The depth limit off by one, keys from 2^53 on | `NativeStack_ModerateNestingStillWorks`, `JsonSerialization_KeysThatAreNoExactIntegersAreLeftOut` |

The corpus gained the `load` operation, `expectOutput` and `expectError.chunk`, in all three runners. It had no way to
say any of this before.

## Bugs found on the way

1. `"\z"` dropped blanks twice: right after itself, as it should, and again after the next escape, so `"a\z \n  b"` lost
   the two blanks before `b`. Two faults in the second pass survived because the pass had no use
   (`src/MoonSharp.Interpreter/Tree/Lexer/LexerUtils.cs`). It is gone.
2. `string.find` looks at every character of the pattern for special ones, and did not count that: `("b"):find(s)` with
   a long `s` ran 10,000 such looks between two checks of a time limit.
3. `UserData.RegisterDelegateType` cleared the table of call signatures, but not the cache behind it, so an overload
   chosen before the factory came stayed.

## The code that came after

The same day, on `batch/2026-12-24-e` 59fcf6d3: 76 hand-made faults in what was new since the survey, the integer keys
that share one entry of a table, `pcall` of C# functions in its own frame and `...` read where it is. The unit suite
noticed 42. Of the other 34, 10 were holes with tests now [S], and 24 make no difference that a test could show.

| What could break unseen | Test |
|---|---|
| `{ ... }` stores a value of another script | `VarArgsInAConstructorRefuseAValueOfAnotherScript` |
| The result of a function called by `pcall`, or the entries for keys that leave the ordered prefix, not counted for the memory limit | `MemoryLimit_ResultsOfAProtectedCall`, `MemoryLimit_AKeyThatComesBack` |
| `pcall()` without arguments calls a function that an earlier call left on the stack | `CallPath_ProtectedCallsReadOnlyTheirOwnArguments` |
| A look at removed keys up to the end of a table is not told to the limits | `Interrupt_CountsRemovedKeysOfARun` |
| A context that a host function or method keeps changes with the next `pcall` | `CallPath_AContextThatAHostFunctionKeepsStaysItsOwn`, `CallPath_UserDataMethodsMayKeepTheirContext_*` |
| `next` goes on from a key that is gone | `AKeyThatIsGoneHasNoNextKey` |
| `f(2, ...)` gives a part of `...` for any function that the VM runs itself | `CallPath_OnlySelectTakesAPartOfTheVarArgs` |

A bug turned up while reading: `for k in t do`, Luau's loop, did not count the integer keys that share one entry.
1,000 loops over 100,000 removed keys were one look at the clock, against 1,002 with `pairs` [S]
(`Table.NextInOrder`). They now count alike.

No test can see that the multiplier of the buckets is the same in every process: it would have to compare two. The
second round of the string hash of our own runs on Mono and the .NET Framework only, where these faults were not judged.

## Survivors that are no holes

- **Same result by construction** [C]: values that only have to differ from others or be used alike on both sides (kinds
  in a call signature, dump markers), boundaries that the code before already excludes, `-1` against `-2` where the sign
  counts.
- **Only slower**, or a tolerance: when an array part grows, the order in which cached overloads are tried, a stack two
  frames deeper, a limit checked at the next multiple of 10,000 instructions. `AutoYielding` that stays on after a forced
  yield (`Processor_Coroutines.cs`) keeps the VM on its slow path for good; no test measures that.
- **Dead code** [C], left in place because the instruction loop is measured before it is changed: the case of no results
  in `GiveResults` (`Processor_InstructionLoop.cs`; its callers pass one or more), the values cleared on the reused yield
  request (`Processor_Coroutines.cs`; nothing sets them), the second look at the magic in `Undump`
  (`IsDumpStream` has checked it), the null check in `LuaJson.Write`.
- **Guards for other platforms**: the upper bound of a conversion to `ulong` throws on .NET anyway; it is there for
  IL2CPP.

## What this does not say

- A fault that is noticed says that one test looks at the place, not that every way to break it is covered. The mechanical
  faults are a sample: 289 of some thousands of possible ones [U].
- Judged on .NET 8, x64 Linux only. Mono, NativeAOT, Unity and the browser ran no faults.
- Not planted in: the source generator, Hardwire's generator, LuaCATS, the Unity importer, `io` and `os`, the TypeScript
  and Java code.

## Standing controls

`tools/controls/check.py` plants 19 of these faults (17 of the survey, 2 of the later ones), one or two per guard, and fails when the test named in the patch
does not notice. It took 66 seconds on 4 cores that were busy with the survey, 18 of them for the build [S].
In CI that is about 2 minutes with the SDK's setup [U]. The job `developer-tools` of `ci.yml` runs it.

## Register code

Later the same day register code became the default engine. Three standing faults damage code that only the stack engine runs, and their
tests no longer noticed; they run with `REGISTER_VM=0` now. For the register engine 53 faults were planted by hand, each against the whole
unit suite as Lua 5.5 [S]. 40 were noticed, and 13 were not. 8 of those were holes, and each has a test now:

| What could break unseen | Test |
|---|---|
| A time limit came late in a loop over `{ ... }`, or over `{ f() }` of a C# function, with many values | `Interrupt_CountsTheValuesThatAreNoArguments` |
| The memory limit did not see the value stack grow in a recursion with many locals | `MemoryLimit_Stacks` |
| A measurement of the memory dropped a local that the last instruction of its block still reads | `RegisterVm_AMeasurementInTheLastInstructionOfABlockKeepsItsLocals` |
| A debugger that attached took the variable of an ended block from its closure | `RegisterVm_ADebuggerThatAttachesAtTheEndOfABlock` |
| The code read the array that the value stack has left: at the start of a generic for over a callable table, and in `return f()` of a C# function with more than 250 results | `RegisterVm_TheStackCanGrowInEveryInstruction` |
| An `__index` that goes through another function was not stopped at 200 levels | `NativeStack_MetamethodRecursionIsACStackOverflow` |

The other 5 make no difference that matters [C]: the arguments of a call, the results of a C# function (250 at most on that way) and those
of `pcall` are counted at their source too; the `...` of a call of a table is unpacked one step later; and the variables that a `break`
closes are closed at the end of the loop around it or at the return, because no two locals of a function share a register.

29 of the faults stand in `tools/controls`, `register-*.patch`, each noticed in Lua 5.5 and in 5.2. The search also found that the *stack*
engine never counted the first row: such a loop over 50,000 values ran for 1 to 2 seconds between two checks [S].

That was not only a matter of bytecode. One `{ f(), x = g() }` keeps a function on stack code, so with a time limit of 100 ms and no memory
limit a script from source ran for 1.6 seconds over 50,000 values and for 5.2 over 200,000 [S]. 130 forms of code with a list of 50,000 values,
on both engines and in both Lua versions, then showed three more places where nothing was counted: an indexer of C# with `object[...]` in stack
code, `...` of a function with a named list, whose length the script sets, in stack code, and `math.max(...)` in register code. They are
repaired; `Interrupt_CountsTheValuesThatAreNoArguments` runs one line of each kind on both engines.

## The code of batch 26

The same search in what came new with loops that start in place, mixed comparisons, the parser's arrays and scopes, and errors as data
(`perf/mixed-numbers`, `perf/load-speed`, `feat/errors-as-data`): 34 faults, each against the whole unit suite as Lua 5.5 [S]. 26 were noticed,
among them all 11 of the loops and the arithmetic. Of the other 8, six were holes and have a test now:

| What could break unseen | Test |
|---|---|
| The load of an expression with an operand of more than 256 operators ended with a `NullReferenceException` | `Load_AnOperandIsALongChain` |
| `global x` did not hide a local `x` in a block of more than 16 locals, and an earlier `local x` came back behind a later one | `Lua55_GlobalDeclarations` |
| `ScriptStack` stayed empty when a host function read it before it threw the exception | `ErrorData_StackIsReadBeforeTheErrorLeavesItsFunction` |
| A copy of a syntax error had no place in its `ScriptStack` | `ErrorData_ACopyKeepsIt` |
| The library's own Lua code stood in the calls of an error in a module | `ErrorData_StackHasNoCodeOfTheLibrary` |

Two make no difference that a script or a host was seen to notice: a parameter that a later one of its name hides has that name and not `a@0` in
the list of locals, and an interrupt gets its place from the message's position already [S], in the eight kinds of loop that were tried.

## The code of the last batch of 2026-12-25

The same search in what came new with calls of C# functions from register code, arguments read in place, lists that lose their last value,
hidden accessors and old bindings, and the list of weak tables: 83 faults by hand, each against the test fixtures of its area as Lua 5.5, not
against the whole suite [S]. 53 were noticed, among them 16 of the 18 in the lists. Of the other 30, 12 were holes. A test for one,
a result that the VM kept until the next call, came with another branch meanwhile; the other 11 have one now:

| What could break unseen | Test |
|---|---|
| `c.Return(1, 2); return c.Return("x", "y")` gave the script 1 and 2 | `ClrCall_TheLastOfTwoReturnsCounts` |
| `local x = table.insert(t, f())` gave `x` a value that is not nil | `ClrCall_NoResultOfTheLibraryIsNil` |
| A method that a script got from another script worked for the wrong one of the two | `ClrCall_AFunctionOfAnotherScriptKeepsItsOwn` |
| Several long strings as results did not count as work for the limits; several results stayed on the value stack and in memory | `ClrCall_LongResultsAreWork`, `ClrCall_LetsGoOfSeveralResults` |
| An old binding was not refused for the accessors of a hidden event, for a member that a base class hides by name, or when a private method has the name too; it was refused for a member that `[MoonSharpShowMember]` shows, or for the visible one of two overloads | `SandboxBindings_AnOldBindingThatShowsAHiddenMethodIsRefused` |
| A weak table was lost from the list when it moved into the place of another, so its entries stayed for good | `Weak_TheListStaysInProportion` |

The other 18 make no difference that was seen [S]: a flag of a frame that nothing reads, work that is counted at its source too, values that are
adjusted before they come there, and checks that the caller has made already. Six faults stand in `tools/controls`.
