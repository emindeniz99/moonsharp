using System;
using System.Collections.Generic;
using System.IO;
using JsEngine;

// Packages of npm from a folder: Modules/Packages/Tests.
static class Packages
{
	static JsPackages From(string folder, string conditions)
	{
		var packages = new JsPackages(path => File.Exists(Path.Combine(folder, path)), path => File.ReadAllText(Path.Combine(folder, path)));

		foreach (string one in conditions.Split(',', StringSplitOptions.RemoveEmptyEntries))
			packages.Conditions.Add(one);

		packages.NodeEnv = Environment.GetEnvironmentVariable("NODE_ENV") ?? "production";
		return packages;
	}

	// packages FOLDER ENTRY [CONDITIONS]: runs a module with what it imports, and timers.
	public static int Run(Runtime runtime, string[] args)
	{
		var options = new EngineOptions
		{
			Console = (level, text) => Console.WriteLine(text), UnhandledError = e => Console.WriteLine("unhandled " + e.Message), TimeLimitMs = 60000, MemoryLimit = 1L << 31,
			Libraries = { JsLibrary.TypedArrays, JsLibrary.BigIntegers, JsJsx.From(Environment.GetEnvironmentVariable("JS_JSX") ?? "react"), From(args[1], args.Length > 3 ? args[3] : "").Library },
		};
		using var engine = new Engine(options);

		try
		{
			JsValue main = engine.Import(args[2]), result;

			for (int k = 0; k < 1000; k++)
				engine.Tick(0.01);

			if (main.Type == JsType.Object && !main.TryGetResult(out result))
				Console.WriteLine("it still waits");
		}
		catch (JsException e)
		{
			Console.WriteLine(e.ErrorText + "\n" + e.ScriptStack);
			return 1;
		}

		return 0;
	}

	// resolve FILE: lines of FOLDER, import or require, CONDITIONS, IMPORTER and SPECIFIER with tabs between them; for each the path, or ! and the mistake.
	public static int Resolve(string file)
	{
		foreach (string line in File.ReadLines(file))
		{
			string[] ask = line.Split('\t');
			var files = From(ask[0], ask[2]).NewFiles(new Runtime());
			string found = files.Find(ask[4], ask[3], ask[1] == "require");
			Console.WriteLine(found ?? "!" + (files.Mistake ?? "Cannot find module '" + ask[4] + "'"));
		}

		return 0;
	}
}
