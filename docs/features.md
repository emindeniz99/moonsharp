# Features

The list of the original project, brought up to date for this fork.

* Lua 5.5, or Lua 5.2 by choice for each script ([lua-5.2-to-5.5.md](lua-5.2-to-5.5.md)), without weak tables and finalizers; the known differences are in [lua-differences.md](lua-differences.md)
* Support for metalua style anonymous functions (lambda-style), in Lua 5.2
* **Debugger** support via Debug Adapter Protocol e.g. Visual Studio Code ([docs/debugging.md](debugging.md))
* One library for `netstandard2.0` and `net45`: tested on .NET, Mono and NativeAOT, in browsers (WebAssembly), and as IL2CPP code
  of Unity 2021.3, 2022.3 and 6000.0 on Linux ([where it runs](ROADMAP.md#where-it-runs)); no Unity editor and no iPhone has run this fork yet
* No external dependencies, implemented in as few targets as possible
* Interop with CLR objects, with code generated at run time where the platform allows it, and at compile time by the [source generator](source-generator.md)
* Interop with methods, extension methods, overloads, fields, properties and indexers supported
* Support for the complete Lua standard library with very few exceptions (mostly located on the 'debug' module) and a few extensions (in the string library, mostly)
* A script waits for C# work without blocking: a call of a method that returns a `Task`, a `ValueTask`, Unity's `Awaitable` or anything else with `GetAwaiter` stops the script until the result is there, and `DoStringAsync` and `CallAsync` run such a script ([await.md](await.md))
* Functions of a script that run over many frames (`wait(2)`, `wait_until(condition)`), without garbage in a frame: a scheduler in Lua in a sample of the Unity package ([frames.md](frames.md))
* Scripts run as register code; `ScriptOptions.RegisterVm = false` runs them on the stack engine ([register-code.md](register-code.md))
* Supports dumping/loading bytecode for obfuscation and quicker parsing at runtime
* An embedded JSON parser (with no dependencies) to convert between JSON and Lua tables
* `Script.CreateSandboxed()` for scripts you do not trust: few modules, no bytecode, read-only libraries, limits on time and memory ([safe-scripts.md](safe-scripts.md))
* Opt-out of Lua standard library modules to choose what other scripts can access
* Script errors are exceptions; `DecoratedMessage` starts with `script:(3,5-9):`, or with Lua's `script:3:` when `script.Options.UseLuaErrorLocations` is true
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
