// package-tests run FILE.js [NAME=TEXT.js[+TEXT.js..]]...: runs a script with these packages as globals, or as modules when the name begins with a small letter, and prints its last value.
// package-tests late ..: the same with every function compiled at its first call. package-tests host: Host.cs. package-tests parts [SEEDS]: Parts.cs. package-tests bench TEMPORAL.js: how long the C# module and this text take.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JsEngine;

static class PackageTests
{
	public static JsLibrary Library(string argument)
	{
		int at = argument.IndexOf('=');
		string name = argument.Substring(0, at);
		string[] files = argument.Substring(at + 1).Split('+');
		Func<string> text = () => string.Join("\n", files.Select(File.ReadAllText));
		return char.IsLower(name[0]) ? JsPackage.Module(name, text) : JsPackage.Global(name, text);
	}

	static int Main(string[] args)
	{
		if (args.Length > 0 && args[0] == "late")
		{
			JsEngine.Parsing.ParserOptions.ShortestLate = JsEngine.Parsing.ParserOptions.ShortestLateText = 0;
			args = args.Skip(1).ToArray();
		}

		if (args.Length == 1 && args[0] == "host")
			return Host.Run();

		if (args.Length > 0 && args[0] == "parts")
			return PartsTests.Run(args.Length > 1 ? int.Parse(args[1]) : 1000);

		if (args.Length == 2 && args[0] == "bench")
		{
			Host.Bench(args[1]);
			return 0;
		}

		if (args.Length < 2 || args[0] != "run")
		{
			Console.WriteLine("usage: package-tests run FILE.js [NAME=TEXT.js]...");
			return 64;
		}

		var options = new EngineOptions { Libraries = { JsLibrary.TypedArrays, JsLibrary.BigIntegers }, Console = (level, text) => Console.WriteLine(text), TimeLimitMs = 120000 };

		foreach (string argument in args.Skip(2))
			options.Libraries.Add(Library(argument));

		using var engine = new Engine(options);

		try
		{
			JsValue v = engine.Run(File.ReadAllText(args[1]), Path.GetFileName(args[1]));
			JsValue result;

			for (int k = 0; k < 100 && !v.TryGetResult(out result); k++)
				engine.Tick(0.01);

			Console.WriteLine(v.TryGetResult(out result) ? result.ToString() : "it waits");
			return 0;
		}
		catch (JsException e)
		{
			Console.WriteLine(e.Message);
			return 1;
		}
	}
}
