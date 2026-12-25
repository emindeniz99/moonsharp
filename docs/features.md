# Features

The list of the original project, brought up to date for this fork.

* Lua 5.5, or Lua 5.2 by choice for each script ([lua-5.2-to-5.5.md](lua-5.2-to-5.5.md)), without finalizers, and with weak tables that let go when asked; the known differences are in [lua-differences.md](lua-differences.md)
* Strings are text in UTF-16, for good: `#"é"` is 1 and `#"😀"` is 2 ([why and what else](lua-differences.md#strings-are-text-in-utf-16-for-good))
* Support for metalua style anonymous functions (lambda-style), in Lua 5.2
* **Debugger** support via Debug Adapter Protocol e.g. Visual Studio Code ([docs/debugging.md](debugging.md))
* One library for `netstandard2.0` and `net45`: tested on .NET, Mono and NativeAOT, in browsers (WebAssembly), and as IL2CPP code
  of Unity 2021.3, 2022.3 and 6000.0 on Linux ([where it runs](ROADMAP.md#where-it-runs)); in a Unity editor and on a phone only the [reload of scripts](script-reload.md) was tried so far
* No external dependencies, implemented in as few targets as possible
* Interop with CLR objects, with code generated at run time where the platform allows it, and at compile time by the [source generator](source-generator.md)
* Interop with methods, extension methods, overloads, fields, properties and indexers supported
* Support for the complete Lua standard library with very few exceptions (mostly located on the 'debug' module) and a few extensions (in the string library, mostly)
* A script waits for C# work without blocking: a call of a method that returns a `Task`, a `ValueTask`, Unity's `Awaitable` or anything else with `GetAwaiter` stops the script until the result is there, and `DoStringAsync` and `CallAsync` run such a script ([await.md](await.md))
* Functions of a script that run over many frames (`wait(2)`, `wait_until(condition)`), without garbage in a frame: a scheduler in Lua in a sample of the Unity package ([frames.md](frames.md))
* Scripts run as register code ([register-code.md](register-code.md))
* Supports dumping/loading bytecode for obfuscation and quicker parsing at runtime
* An embedded JSON parser (with no dependencies) to convert between JSON and Lua tables
* `Script.CreateSandboxed()` for scripts you do not trust: no files, no `load`, no bytecode, read-only libraries, limits on time and memory ([safe-scripts.md](safe-scripts.md))
* Opt-out of Lua standard library modules to choose what other scripts can access
* Script errors are exceptions; `DecoratedMessage` starts with `script:(3,5-9):`, or with Lua's `script:3:` when `script.Options.UseLuaErrorLocations` is true. A program reads fields instead: [errors as data](#errors-as-data)
* Support for coroutines, including invocation of coroutines as C# iterators
* REPL interpreter, plus classes to write your own
* XML help for the API; http://www.moonsharp.org has the walkthroughs of the original

## The shortest program

```C#
double MoonSharpFactorial()
{
	string script = @"    
		-- defines a factorial function
		function fact (n)
			if (n == 0) then
				return 1
			else
				return n*fact(n - 1)
			end
		end

	return fact(5)";

	DynValue res = Script.RunString(script);
	return res.Number;
}
```

The [getting started pages](http://www.moonsharp.org/getting_started.html) of the original go on from here. For how to get this
fork into a project, see [README.md](../README.md).

## Which API stays

About 100 types are the promise: `Script` and its options, `DynValue`, `Table`, `Closure`, `Coroutine`, `UserData` and the attributes,
the exceptions, callbacks and modules, the script loaders, JSON, the base classes of generated bindings, and `MoonSharp.Hosting`. The list is
[promised.txt](../src/TestRunners/ApiCheck/Lists/promised.txt). Their public members do not change and do not go within a major version; new
ones may come. **Every other public type is public because another assembly needs it, and may change in any version**: the classes of the
standard library (`MoonSharp.Interpreter.CoreLib`: a script calls them, C# does not), symbols, platform accessors, the descriptors of single
members, performance counters, and `IDebugger`, which follows the instruction loop. So may four members: `ScriptOptions.RegisterVm`, which chooses
nothing any more, `CallbackFunction.UsesArgumentsOnlyDuringCall`, and `Script.RecycleCoroutine` with `CoroutineType.Recycled`, which are obsolete. Nothing that MoonSharp 2.0.0 had was hidden for this.

`InterpreterException.InstructionPtr`, and the instruction address that `IDebugger.GetAction` gets, are numbers for the library itself: what
they mean may change in any version. So is the number of instructions that `InterruptHandler` gets: promised is that the handler is called and
that it can stop the script.

## Errors as data

**The text of a message, and the form `main.lua:(3,5-9):` in front of it, may change in any version. The fields below may not.** A tool,
a test or an AI agent reads the fields:

```csharp
try
{
	new Script().DoString("local hero = {}\nhero.pet.name = 'Rex'", null, "main.lua");
}
catch (InterpreterException e)
{
	Console.WriteLine(e.Kind);                                              // Runtime
	Console.WriteLine($"{e.ChunkName} {e.Line}:{e.Column}-{e.EndColumn}");  // main.lua 2:1-22
	Console.WriteLine(e.VariableKind + " " + e.VariableName);               // field pet
	foreach (ScriptStackFrame call in e.ScriptStack)
		Console.WriteLine((call.FunctionName ?? "main chunk") + " " + call.Line);  // main chunk 2
}
```

| Field of `InterpreterException` | What it is |
|---|---|
| `Kind` | `Syntax`, `Runtime`, `Host` (an exception of C# is the `InnerException`), `Interrupted`, `Memory`: the words of the [JSON contract](hosting.md#the-contract-version-1). A later version can add one |
| `ChunkName`, `Line`, `Column`, `EndLine`, `EndColumn` | the code with the error. Lines and columns count from 1, as in an editor, and the end is behind the last character; the columns in the text count from 0. `null` and 0 for what is not known: an error with level 0, and the columns of an operator with `UseLuaErrorLocations` |
| `VariableKind`, `VariableName` | what "attempt to index a nil value (field 'x')" blames: `global`, `local`, `upvalue`, `field`, `method` or `constant`, and the name; both `null` in other errors |
| `ErrorValue` | what the script gave to `error`: a table too |
| `ScriptStack` | the calls, the innermost first. A function of C# has no `ChunkName`, the main chunk no `FunctionName`. Of more than 200 calls the first 100 and the last 100; the item between them says in `Omitted` how many are left out |

They are the same from `DoString`, `Call`, a coroutine, `DoStringAsync` and `CallAsync`, in a debugger's `SignalRuntimeException`, and in the
JSON of the [hosts](hosting.md). An exception that a C# function throws reaches the host as it is, so it is no `InterpreterException`: its kind
is host, and the calls of the script are in `e.Data[InterpreterException.ScriptStackKey]`. What a script catches with `pcall` is the value
alone; when it raises the text again, the error is a new one of the kind `Runtime`.
