using System;
using System.Diagnostics;
using System.IO;
using MoonSharp.Interpreter;

// The loops of VmLoops/ops.lua in a program that UnityLocal/unity-il2cpp.sh builds: only what IL2CPP can do.
// app FILE FILTER REPETITIONS SCALE prints one line per loop: name, tab, ns per operation (the best repetition).
static class Il2Cpp
{
	static int Main(string[] args)
	{
		if (args.Length < 4)
			return 0; // unity-il2cpp.sh starts what it built

		// REGISTER_VM=1 or 0: with register code or without, on builds that have it.
		if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("REGISTER_VM")))
			typeof(ScriptOptions).GetProperty("RegisterVm")?.SetValue(Script.DefaultOptions, Environment.GetEnvironmentVariable("REGISTER_VM") == "1", null);

		Script script = new Script(CoreModules.Preset_Complete);
		script.Options.DebugPrint = Console.WriteLine;
		Table arg = new Table(script);

		for (int i = 1; i < args.Length; i++)
			arg[i] = args[i];

		script.Globals["arg"] = arg;
		script.Globals.Get("os").Table["clock"] = DynValue.NewCallback((context, arguments) =>
			DynValue.NewNumber(Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency), "clock");
		script.DoString(File.ReadAllText(args[0]), null, "ops");
		return 0;
	}
}
