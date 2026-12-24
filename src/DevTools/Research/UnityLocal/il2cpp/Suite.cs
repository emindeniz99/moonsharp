// Runs the test suite in an IL2CPP program: app <folder of the test scripts> <results.tsv>
using System;
using System.Collections.Generic;
using System.IO;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Tests;

static class Program
{
	static int Main(string[] args)
	{
		// REGISTER_VM=0 runs everything without register code (ScriptOptions.RegisterVm).
		Script.DefaultOptions.RegisterVm = Environment.GetEnvironmentVariable("REGISTER_VM") != "0";
		Console.WriteLine("Platform: " + Script.GlobalOptions.Platform.GetPlatformName());
		var scripts = new Dictionary<string, string>();

		foreach (string file in Directory.GetFiles(args[0]))
			scripts.Add(Path.GetFileName(file), File.ReadAllText(file));

		using (var results = new StreamWriter(args[1]) { AutoFlush = true })
			return SuiteReport.Run(scripts, results, Console.WriteLine);
	}
}
