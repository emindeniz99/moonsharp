// temporal-tests run FILE.js: runs a script with Temporal and prints its last value, as the program in ../../../Host does without it.
using System;
using System.IO;
using JsEngine;

static class Program
{
	static int Main(string[] args)
	{
		if (args.Length != 2 || args[0] != "run")
		{
			Console.WriteLine("usage: temporal-tests run FILE.js");
			return 64;
		}

		using var engine = new Engine(new EngineOptions { Libraries = { JsLibrary.TypedArrays, JsTemporal.Library }, Console = (level, text) => Console.WriteLine(text), TimeLimitMs = 120000 });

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
