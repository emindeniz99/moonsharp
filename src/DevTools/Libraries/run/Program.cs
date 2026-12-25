using System;
using System.IO;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Loaders;

// run VERSION MODULES FILE [ARGS]: VERSION is 5.2 or 5.5, MODULES is complete, soft or hard. Modules come from
// LUA_PATH, as with lua. In a sandbox there is no require in the library, so the host gives one that only reads
// those paths, knows the libraries that are loaded ("string", "math") and keeps package.loaded: what a game does
// that ships a library with its scripts.
static class Program
{
	static int Main(string[] args)
	{
		LuaVersion version = args[0] == "5.2" ? LuaVersion.Lua52 : LuaVersion.Lua55;
		CoreModules modules = args[1] == "hard" ? CoreModules.Preset_HardSandbox
			: args[1] == "soft" ? CoreModules.Preset_SoftSandbox : CoreModules.Preset_Complete;
		string[] paths = (Environment.GetEnvironmentVariable("LUA_PATH") ?? "?.lua").Split(';');

		Script.DefaultOptions.ScriptLoader = new FileSystemScriptLoader { ModulePaths = paths };
		// REGISTER_VM=0 or 1 runs the library on the stack engine or with register code; unset, the default.
		string registerVm = Environment.GetEnvironmentVariable("REGISTER_VM");

		if (!string.IsNullOrEmpty(registerVm))
			Script.DefaultOptions.RegisterVm = registerVm == "1";

		Script script = new Script(modules, version);
		script.Options.UseLuaErrorLocations = true;

		// MS_DUMPS=1 lets load take what string.dump gave, as the stock lua does (run.py, DUMPS).
		if (Environment.GetEnvironmentVariable("MS_DUMPS") == "1")
			script.Options.BinaryChunks = BinaryChunks.Allowed;

		Table arg = new Table(script);
		for (int i = 2; i < args.Length; i++)
			arg[i - 2] = args[i];
		script.Globals["arg"] = arg;

		if (args[1] != "complete")
		{
			// As package.loaded in Lua: a module that asks for the one that is loading it gets what is there.
			Table loaded = new Table(script);
			Table package = new Table(script);
			package["loaded"] = loaded;
			package["config"] = "/\n;\n?\n!\n-\n";
			script.Globals["package"] = package;

			script.Globals["require"] = (Func<string, DynValue>)(name =>
			{
				DynValue module = loaded.Get(name);

				if (module.IsNotNil())
					return module;

				// require 'string' gives the library in Lua, where package.loaded holds it.
				if (name.IndexOf('.') < 0 && name != "_G" && script.Globals.Get(name).Type == DataType.Table)
					return script.Globals.Get(name);

				foreach (string path in paths)
				{
					string file = path.Replace("?", name.Replace('.', '/'));

					if (!File.Exists(file))
						continue;

					module = script.Call(script.LoadString(File.ReadAllText(file), null, "@" + file), name);

					if (loaded.Get(name).IsNil())
						loaded[name] = module.IsNil() ? DynValue.True : module;

					return loaded.Get(name);
				}

				throw new ScriptRuntimeException("module '" + name + "' not found");
			});
		}

		try
		{
			script.DoString(File.ReadAllText(args[2]), null, "@" + args[2]);
			Console.Out.Flush();
			return 0;
		}
		catch (InterpreterException e)
		{
			Console.Out.Flush();
			Console.WriteLine("ERROR " + (e.DecoratedMessage ?? e.Message));
			return 1;
		}
	}
}
