# The public API before the first release

On 2026-12-24, on `batch/2026-12-24-l` (57dc07b2). A name of a release stays, so each public and protected member that is new since
MoonSharp 2.0.0 was read and judged: does the author of a game need it, does its name fit beside its neighbours, is there a second way to do
the same. Marks: [C] read in the code.

[ApiCheck](../../src/TestRunners/ApiCheck/Program.cs) makes the lists and compares them (`-- compare`). Before the review the interpreter
had 204 members more than 2.0.0, 7 changed and 136 gone; now 177, 8 and 136. The VS Code debugger had 80 more; now 3, because its protocol
classes are not public any more.

## What went, and why

[MIGRATING.md](../MIGRATING.md#the-public-api-before-the-first-release-members-that-go) has the list. All [C]:

- **Public by accident:** the protocol classes of the VS Code debugger, `SourceRef.BreakpointCondition`, `AutoDescribingUserDataDescriptor`.
  No test and no other project of the repository used them, so no `InternalsVisibleTo` was needed.
- **Used by nothing:** `IUserDataMemberDescriptor` and `UserDataMemberType`, left over from before 2.0.
- **Two ways to do the same:** `ParseString` and `Dump` with and without their last parameter, `ToDynValue` beside `NewDynValue`, two methods
  of the debug server that both told its port.
- **A trap:** `ScriptExecutionContext.Return(Type, long)` was for generated code, and won over `Return<T1, T2>` for a callback that
  returns a type and a number.

## With Lua 5.5 and scripts that wait

On `batch/2026-12-24-p` (c48d529f): 47 new members in the interpreter and 3 in the hosting library since the first part. [C]:

- **A trap that failed at run time:** `script.CallAsync(script.Globals["main"], token)` passed the token to Lua. The indexer of `Globals` returns
  an `object`, and only the overloads for a `DynValue` took a token. Two overloads more.
- **A name that says the opposite:** `ScriptAwaitable.Wait` never waits; beside `Task.Wait` it reads as a call that blocks. It is `Return` now,
  hidden from completion, since only generated code needs it.
- **Two ways to do the same:** `YieldRequest.Awaited` beside `Coroutine.Awaited`; four ways to create a `ScriptHost`, three of them with
  `bool`s in a row. `ScriptHostOptions` has a name for each option.
- **Public by accident:** two errors that only the interpreter raises, and the loader and the JSON writer of `ScriptHost`.

Kept: `DynValue.NewInteger(x)` beside `NewNumber(long)`. The first says what it makes, as `IsInteger` and `Integer` do; the second is there so that
`NewNumber(5)` in old code gives an integer. `ToPrintString`, `ToDebugPrintString` and `CastToString` with a `Script`: a value does not know its
script, and a float reads `1.0` in one version and `1` in the other. `CallbackArguments.MayHaveIntegers`, `TryGetIntegral` and `ToObject` with a name
are for generated code and hidden from completion.

## What stays although it looks odd

- `CoreLib` classes with a public static method for each Lua function: the modules are found by reflection, as in 2.0.0.
- `FunctionMemberDescriptorBase.ExecuteKeepsNoContext`, `HardwiredMemberDescriptor.GetValueImpl` with a context and
  `GeneratedUserDataDescriptor`: generated code in the game's assembly uses them.
- `Closure.GetDelegate` beside `ToDelegate`: the first is of 2.0.0 and gives a delegate that takes an `object[]`.
- `DebugService.GetLocals`, `GetUpvalues`, `SetVariable`, `BreakpointFilter`, `IsErrorCaught`: the debuggers are other assemblies.
- `OverloadedMethodMemberDescriptor.Overloads`: the LuaCATS generator reads it.

## Open

In [ROADMAP.md](../ROADMAP.md), "Public API".
