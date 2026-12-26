// intl-tests limits: Limits.cs. intl-tests files: Files.cs. intl-tests run FILE.js: runs a script with Intl and all languages of ../Languages and prints its last value, as the program in ../../../Host does without it.
using System;
using System.IO;
using JsEngine;

static class IntlTests
{
	// ZONES: the path of zones.txt, which ../../Zones/Tool/zones.sh prints. Without it there are no zones with names.
	static JsZones Zones()
	{
		string path = Environment.GetEnvironmentVariable("ZONES");
		return string.IsNullOrEmpty(path) ? null : JsZones.Read(File.ReadAllText(path));
	}

	static JsLibrary New(JsZones zones, string[] files, string text) { return text == null ? JsIntl.For("en-US", zones, null, files) : JsPackage.Global("Intl", () => text); }

	static int Main(string[] args)
	{
		string[] files = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Languages"));

		for (int k = 0; k < files.Length; k++)
			files[k] = File.ReadAllText(files[k]);

		// --text FILE: the other kind, the text that ../Script/build.mjs made of all languages and zones.
		int at = Array.IndexOf(args, "--text");
		string text = at >= 0 ? File.ReadAllText(args[at + 1]) : null;

		if (at >= 0)
			Array.Resize(ref args, at);

		if (args.Length > 0 && args[0] == "limits")
			return args.Length == 3 ? Limits.Run(New(null, files, text), int.Parse(args[1]), int.Parse(args[2])) : Limits.Run(New(null, files, text), 0, 1);

		if (args.Length > 0 && args[0] == "files")
			return Files.Run(Zones(), text);

		if (args.Length > 0 && args[0] == "bench")
			return Bench.Run(New(null, files, null), text == null ? null : New(null, files, text));

		if (args.Length < 2 || args[0] != "run")
		{
			Console.WriteLine("usage: intl-tests run FILE.js [--text FILE], intl-tests limits [FIRST COUNT] [--text FILE], intl-tests files, or intl-tests bench --text FILE");
			return 64;
		}

		JsZones zones = Zones();
		using var engine = new Engine(new EngineOptions
		{
			Libraries = { JsLibrary.TypedArrays, JsLibrary.BigIntegers, JsTemporal.With(zones), New(zones, files, text) }, Console = (level, text) => Console.WriteLine(text), TimeLimitMs = 120000
		});

		try
		{
			// The text runs at the first touch of Intl, and a script can call toLocaleUpperCase without one.
			engine.Run("Intl");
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
