// intl-tests limits: Limits.cs. intl-tests run FILE.js [LOCALE]: runs a script with Intl and all languages of ../Languages and prints its last value, as the program in ../../../Host does without it.
using System;
using System.IO;
using JsEngine;

static class Program
{
	static int Main(string[] args)
	{
		string[] files = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Languages"));

		for (int k = 0; k < files.Length; k++)
			files[k] = File.ReadAllText(files[k]);

		if (args.Length > 0 && args[0] == "limits")
			return args.Length == 3 ? Limits.Run(files, int.Parse(args[1]), int.Parse(args[2])) : Limits.Run(files, 0, 1);

		if (args.Length < 2 || args[0] != "run")
		{
			Console.WriteLine("usage: intl-tests run FILE.js [LOCALE], or intl-tests limits");
			return 64;
		}

		using var engine = new Engine(new EngineOptions
		{
			Libraries = { JsLibrary.TypedArrays, JsLibrary.BigIntegers, JsIntl.For(args.Length > 2 ? args[2] : "en-US", files) }, Console = (level, text) => Console.WriteLine(text), TimeLimitMs = 120000
		});

		try
		{
			JsValue v = engine.Run(File.ReadAllText(args[1]), Path.GetFileName(args[1]));
			Console.WriteLine(v.Type == JsType.Function ? v.Call().ToString() : v.ToString());
			return 0;
		}
		catch (JsException e)
		{
			Console.WriteLine(e.Message);
			return 1;
		}
	}
}
