# Twenty promised names that we would regret

An AI agent wrote this on 2026-12-24 for the owner. It read the 952 names behind [promised.txt](../../src/TestRunners/ApiCheck/Lists/promised.txt)
([which API stays](../features.md#which-api-stays)) as a developer who has to keep them for a major version. Whether MoonSharp 2.0.0 had a name
is from `ApiCheck/Lists/original` [C]; the reasons are judgement [U] where no place in the code or the docs is named.

Two answers are possible without breaking anybody. A name that 2.0.0 had stays public and is taken out of the promise, with a line
`may change Type.Member` in `promised.txt`, so old DLLs run on. A name that is new since 2.0.0 can still change or go before the first release,
and never as cheaply again.

## Done on 2026-12-24

| Name | What was done |
|---|---|
| `ScriptHost.PortableModules`, `ScriptHost.ContractVersion` | No `const` any more: the compiler copied them into the host, which then had old values beside a new library |
| `ScriptOptions.RegisterVm` | May change: the stack engine is to go one day |
| `CallbackFunction.UsesArgumentsOnlyDuringCall` | May change. The author of a callback swears something that nobody checks; arguments that are kept show another call's values, without an error |
| `ScriptOptions.InterruptHandler`, `ScriptInterruptedException.Instructions` | Stay promised, the number of instructions is not: register code runs fewer than stack code for the same script |

## For the owner, by what a release makes dearer

**New since 2.0.0. Done on 2026-12-25:** 1 and 2 are `[Obsolete]`, work as before and are out of the promise. 3 was hidden from completion already, and the
comment of 4 says that it does nothing in Lua 5.5. 3 and 4 stay promised.

| # | Name | Why we would regret it | Advice |
|---|---|---|---|
| 1 | `Script.RecycleCoroutine` | Reuses the buffers of a dead coroutine "to skip slower buffer creation in Mono", so it promises that there are such buffers | May change, or remove |
| 2 | `Coroutine.CoroutineType.Recycled` | A state that exists only for 1. A value of an enum cannot go later: hosts have a `case` for it | With 1 |
| 3 | `CallbackArguments.MayHaveIntegers`, `TryGetIntegral`, `ToObject(int, Type, string)` | Only code of the source generator calls them. DLLs with such code need them, people do not, and they stand in the completion list next to `AsType` | Keep, hidden from completion (`EditorBrowsable`) |
| 4 | `ScriptOptions.ExactInt64Interop` | Has no effect in Lua 5.5, the default. It serves Lua 5.2 scripts with the `int64` module | Keep, and say that it belongs to Lua 5.2 |

**From 2.0.0. Public for good; the question is only the promise. First those that new hosts will begin to use, because our own pages lead
there or no better way is named; last those that hardly anyone finds.**

| # | Name | Why we would regret it | Advice |
|---|---|---|---|
| 5 | `InterpreterException.CallStack` | A list of `WatchItem`, an object of the debugger. `ScriptStack` says the same without it. Each host that starts with `CallStack` is one more that needs both | May change; its comment names `ScriptStack` |
| 6 | `DynValue.Assign`, `CloneAsWritable` and the public constructor | A value that can change under its reader. It stands in the way of sharing values and of making `DynValue` a struct one day. The values of the engine are read-only, so `Assign` throws on most of them | May change |
| 7 | `InterpreterException.InstructionPtr` | An address in the code of the stack engine. [features.md](../features.md#which-api-stays) says already that its meaning may change | May change |
| 8 | `WatchItem.BasePtr`, `RetAddress`, `Address`, `LValue` | Places on the value stack and in the code. `Address >= 0` is how one tells Lua from C# today | May change; keep `Name`, `Location` and `Value` |
| 9 | `Closure.EntryPointByteCodeLocation` | An address too, and a function in register code has a second one. One of our debuggers shows it, nothing else outside the engine | May change |
| 10 | `ScriptExecutionContext.EvaluateSymbol`, `FindSymbolByName`, `DynamicExpression.FindSymbol` | Show the compiler's symbols. `EvaluateSymbolByName` does what a host wants, with text | May change; keep `EvaluateSymbolByName` |
| 11 | `TailCallData.ErrorHandler`, `ErrorHandlerBeforeUnwind` | How `pcall` is built. `Function`, `Args` and `Continuation` are what a host uses | May change |
| 12 | `Table.CollectDeadKeys` | Speaks about how a table stores its keys, and "invalidates pending iterators" | May change |
| 13 | `ScriptExecutionContext.EmulateClassicCall` | Hands out a `LuaState`, for code that was ported from C line by line. It holds a second model of the stack in the library | May change |
| 14 | `ScriptExecutionContext.PerformMessageDecorationBeforeUnwind` | One step of `xpcall`, public because the library was written that way | May change |

## What I would keep although it hurts

`Script.DefaultOptions`, `Script.GlobalOptions` and the static register of types in `UserData` are state of the whole process. They stand in the
way of a register per script ([#181](https://github.com/moonsharp-devs/moonsharp/issues/181)) and of tests that run beside each other. But
every host of 2.0.0 uses them on its first page, so a better way can only come beside them.
