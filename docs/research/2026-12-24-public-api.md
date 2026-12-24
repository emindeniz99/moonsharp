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

## What stays although it looks odd

- `CoreLib` classes with a public static method for each Lua function: the modules are found by reflection, as in 2.0.0.
- `FunctionMemberDescriptorBase.ExecuteKeepsNoContext`, `HardwiredMemberDescriptor.GetValueImpl` with a context and
  `GeneratedUserDataDescriptor`: generated code in the game's assembly uses them.
- `Closure.GetDelegate` beside `ToDelegate`: the first is of 2.0.0 and gives a delegate that takes an `object[]`.
- `DebugService.GetLocals`, `GetUpvalues`, `SetVariable`, `BreakpointFilter`, `IsErrorCaught`: the debuggers are other assemblies.
- `OverloadedMethodMemberDescriptor.Overloads`: the LuaCATS generator reads it.

## Open

In [ROADMAP.md](../ROADMAP.md), "Public API".
