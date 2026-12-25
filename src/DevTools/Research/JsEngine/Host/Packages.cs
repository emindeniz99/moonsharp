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

	// packages FOLDER ENTRY [CONDITIONS]: runs a module with what it imports, and timers. With JS_BUNDLE=1 only the files that JsPackages.Collect finds are there.
	public static int Run(Runtime runtime, string[] args)
	{
		JsPackages packages = From(args[1], args.Length > 3 ? args[3] : "");
		var options = new EngineOptions
		{
			Console = (level, text) => Console.WriteLine(text), UnhandledError = e => Console.WriteLine("unhandled " + e.Message), TimeLimitMs = 60000, MemoryLimit = 1L << 31,
			Libraries = { JsLibrary.TypedArrays, JsLibrary.BigIntegers, JsJsx.From(Environment.GetEnvironmentVariable("JS_JSX") ?? "react"), packages.Library },
		};

#if !UNITY_5_3_OR_NEWER // Collect is for who builds a game
		if (Environment.GetEnvironmentVariable("JS_BUNDLE") != null)
		{
			var mistakes = new List<string>();
			IDictionary<string, string> files;

			using (var first = new Engine(options))
				files = packages.Collect(first, new[] { args[2] }, mistakes);

			foreach (string mistake in mistakes)
				Console.WriteLine("bundle: " + mistake);

			if (Environment.GetEnvironmentVariable("JS_BUNDLE") == "list")
				foreach (KeyValuePair<string, string> file in files)
					Console.Error.WriteLine(file.Value.Length + " " + file.Key);

			var bundle = new JsPackages(files.ContainsKey, path => files[path]) { NodeEnv = packages.NodeEnv };

			foreach (string one in packages.Conditions)
				bundle.Conditions.Add(one);

			options.Libraries[options.Libraries.Count - 1] = bundle.Library;
		}
#endif

		// JS_BYTECODE=cache: what the start before this one has kept.
		options.Cache = ThroughBytecode.Cache;
		ThroughBytecode.Use(runtime);

		if (options.Cache != null)
		{
			Action<ConsoleLevel, string> console = options.Console;
			options.Console = (level, text) => { };

			using (var before = new Engine(options))
				try { before.Import(args[2]); }
				catch (JsException) { }

			options.Cache.Write();
			options.Console = console;

			if (options.Cache.Compiled == 0 || options.Cache.LastError != null)
				Console.WriteLine("NOTHING IS KEPT: " + options.Cache.LastError);
		}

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
