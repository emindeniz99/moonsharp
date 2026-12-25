using System;
using System.Collections.Generic;
using System.IO;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Platforms;
using MoonSharp.Interpreter.Tests;

namespace EmbeddedTestRunner
{
	static class Program
	{
		// Usage: EmbeddedTestRunner [results.tsv]
		static int Main(string[] args)
		{
			// What MoonSharp picks on Unity: no io or os.execute, no environment.
			Script.GlobalOptions.Platform = new LimitedPlatformAccessor();

			// Not silence for a job that still asks for the stack engine. This can go with ScriptOptions.RegisterVm.
			if (System.Environment.GetEnvironmentVariable("REGISTER_VM") == "0")
			{
				Console.Error.WriteLine("REGISTER_VM=0 chose the stack engine, which is gone: everything runs as register code. Take the variable out.");
				return 2;
			}

			var scripts = new Dictionary<string, string>();
			foreach (string dir in new[] { "TestMore", "Lua52Differential" })
				foreach (string file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, dir), "*", SearchOption.AllDirectories))
					scripts.Add(Path.GetFileName(file), File.ReadAllText(file));

			using (TextWriter results = args.Length > 0 ? new StreamWriter(args[0]) : TextWriter.Null)
				return SuiteReport.Run(scripts, results, Console.WriteLine);
		}
	}
}
