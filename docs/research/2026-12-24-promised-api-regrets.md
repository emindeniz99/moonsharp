# Twenty promised names that we would regret

An AI agent wrote this on 2026-12-24 for the owner. It read the 952 names behind [promised.txt](../../src/TestRunners/ApiCheck/Lists/promised.txt)
([which API stays](../features.md#which-api-stays)) as a developer who has to keep them for a major version. **Nothing is changed or removed:
each row is a question.** Whether MoonSharp 2.0.0 had a name is from `ApiCheck/Lists/original` [C]; the reasons are judgement [U] where no
place in the code or the docs is named.

Two answers are possible without breaking anybody. A name that 2.0.0 had stays public and is taken out of the promise ("may change"), so old
DLLs run on. A name that is new since 2.0.0 can still change or go before the first release, and never as cheaply again. `promised.txt`
names whole types today; a line for a single member is about ten lines in `ApiCheck` [U].

## New since 2.0.0: now or never

| # | Name | Why we would regret it | Advice |
|---|---|---|---|
| 1 | `ScriptOptions.RegisterVm` | Its own comment says that it can go in a later version. It keeps the stack engine alive for as long as it is promised | Out of the promise |
| 2 | `ScriptOptions.InterruptHandler`, a `Func<long, bool>` | The number is the instructions of one engine: register code runs fewer than stack code for the same script, so a budget of a game changes its meaning with an update. The signature has no room for a second fact, such as the time | Promise the call, not the number, in one sentence of its comment; or give it an object with fields now |
| 3 | `ScriptInterruptedException.Instructions` | The same number | As 2 |
| 4 | `CallbackFunction.UsesArgumentsOnlyDuringCall` | The author of a callback swears something that nobody checks. Kept arguments then show another call's values, without an error. It exists for the way that the stack engine passes arguments | Out of the promise |
| 5 | `Script.RecycleCoroutine` | Reuses the buffers of a dead coroutine "to skip slower buffer creation in Mono", so it promises that there are such buffers | Out of the promise |
| 6 | `Coroutine.CoroutineType.Recycled` | A state that exists only for 5 | With 5 |
| 7 | `ScriptOptions.ExactInt64Interop` | Has no effect in Lua 5.5, the default. It serves Lua 5.2 scripts with the `int64` module | Keep, and say that it belongs to Lua 5.2 |
| 8 | `ScriptHost.PortableModules`, a `const` | The compiler copies the set of modules into the caller. A module that is added later is missing in a host that was not compiled again, as it was with `Script.VERSION` | `static readonly` now |
| 9 | `ScriptHost.ContractVersion`, a `const` | The same: a host that asks which contract it speaks gets the answer of its own build | `static readonly` now |
| 10 | `CallbackArguments.MayHaveIntegers`, `TryGetIntegral`, `ToObject(int, Type, string)` | Only code of the source generator calls them. DLLs with such code need them, people do not, and they stand in the completion list next to `AsType` | Keep, hidden from completion (`EditorBrowsable`) |

## From 2.0.0: public for good, promised or not

| # | Name | Why we would regret it | Advice |
|---|---|---|---|
| 11 | `InterpreterException.InstructionPtr` | An address in the code of the stack engine. [features.md](../features.md#which-api-stays) says already that its meaning may change | Out of the promise |
| 12 | `Closure.EntryPointByteCodeLocation` | The same, and a function in register code has a second address. One of our debuggers shows it, nothing else outside the engine | Out of the promise |
| 13 | `InterpreterException.CallStack` | A list of `WatchItem`, an object of the debugger. `ScriptStack` says the same without it, but both would have to stay right | Out of the promise; its comment names `ScriptStack` |
| 14 | `WatchItem.BasePtr`, `RetAddress`, `Address`, `LValue` | Places on the value stack and in the code. `Address >= 0` is how one tells Lua from C# today | Out of the promise; keep `Name`, `Location` and `Value` |
| 15 | `ScriptExecutionContext.EmulateClassicCall` | Hands out a `LuaState`, for code that was ported from C line by line. It holds a second model of the stack in the library | Out of the promise |
| 16 | `ScriptExecutionContext.EvaluateSymbol`, `FindSymbolByName`, `DynamicExpression.FindSymbol` | Show the compiler's symbols. `EvaluateSymbolByName` does what a host wants, with text | Out of the promise; keep `EvaluateSymbolByName` |
| 17 | `ScriptExecutionContext.PerformMessageDecorationBeforeUnwind` | One step of `xpcall`, public because the library was written that way | Out of the promise |
| 18 | `TailCallData.ErrorHandler`, `ErrorHandlerBeforeUnwind` | How `pcall` is built. `Function`, `Args` and `Continuation` are what a host uses | Out of the promise |
| 19 | `Table.CollectDeadKeys` | Speaks about how a table stores its keys, and "invalidates pending iterators" | Out of the promise |
| 20 | `DynValue.Assign`, `CloneAsWritable` and the public constructor | A value that can change under its reader. It stands in the way of sharing values and of making `DynValue` a struct one day, and since the values of the engine are read-only, `Assign` throws on most of them | Out of the promise |

## What I would keep although it hurts

`Script.DefaultOptions`, `Script.GlobalOptions` and the static register of types in `UserData` are state of the whole process. They stand in the
way of a register per script ([#181](https://github.com/moonsharp-devs/moonsharp/issues/181)) and of tests that run beside each other. But
every host of 2.0.0 uses them on its first page, so a better way can only come beside them.
