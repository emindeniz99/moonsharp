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

			// REGISTER_VM=1 or 0 runs everything with register code or without (ScriptOptions.RegisterVm).
			string registerVm = System.Environment.GetEnvironmentVariable("REGISTER_VM");

			if (!string.IsNullOrEmpty(registerVm))
				Script.DefaultOptions.RegisterVm = registerVm == "1";

			var scripts = new Dictionary<string, string>();
			foreach (string dir in new[] { "TestMore", "Lua52Differential" })
				foreach (string file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, dir), "*", SearchOption.AllDirectories))
					scripts.Add(Path.GetFileName(file), File.ReadAllText(file));

			using (TextWriter results = args.Length > 0 ? new StreamWriter(args[0]) : TextWriter.Null)
				return SuiteReport.Run(scripts, results, Console.WriteLine);
		}
	}
}
