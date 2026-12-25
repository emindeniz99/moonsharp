// intl-tests limits: Limits.cs. intl-tests files: Files.cs. intl-tests run FILE.js [LOCALE]: runs a script with Intl and all languages of ../Languages and prints its last value, as the program in ../../../Host does without it.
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

	static int Main(string[] args)
	{
		string[] files = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Languages"));

		for (int k = 0; k < files.Length; k++)
			files[k] = File.ReadAllText(files[k]);

		// --script FILE.ts..: with these parts in TypeScript in place of those in C#.
		int script = Array.IndexOf(args, "--script");

		if (script >= 0)
		{
			int count = files.Length;
			Array.Resize(ref files, count + args.Length - script - 1);

			for (int k = script + 1; k < args.Length; k++)
				files[count++] = File.ReadAllText(args[k]);

			Array.Resize(ref args, script);
		}

		if (args.Length > 0 && args[0] == "limits")
			return args.Length == 3 ? Limits.Run(files, int.Parse(args[1]), int.Parse(args[2])) : Limits.Run(files, 0, 1);

		if (args.Length > 0 && args[0] == "files")
			return Files.Run(Zones());

		if (args.Length > 0 && args[0] == "bench")
		{
			var scripts = new string[args.Length - 1];
			Array.Copy(args, 1, scripts, 0, scripts.Length);
			return Bench.Run(files, scripts);
		}

		if (args.Length < 2 || args[0] != "run")
		{
			Console.WriteLine("usage: intl-tests run FILE.js [LOCALE] [--script FILE.ts..], or intl-tests limits [FIRST COUNT] [--script FILE.ts..]");
			return 64;
		}

		JsZones zones = Zones();
		using var engine = new Engine(new EngineOptions
		{
			Libraries = { JsLibrary.TypedArrays, JsLibrary.BigIntegers, JsTemporal.With(zones), JsIntl.For(args.Length > 2 ? args[2] : "en-US", zones, null, files) }, Console = (level, text) => Console.WriteLine(text), TimeLimitMs = 120000
		});

		try
		{
			// The parts in TypeScript come at the first touch of Intl, and a script can call toLocaleUpperCase without one.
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
