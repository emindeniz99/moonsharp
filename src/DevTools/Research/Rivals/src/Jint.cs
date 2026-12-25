// games.js with Jint, a JavaScript interpreter in C#. The commands are those of Host.C.c, the timing that of Main.cs.
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using Jint;
using Jint.Native;

static class App
{
	static int Main(string[] args)
	{
		CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
		if (args.Length == 0)
			return 0; // the build script starts what it built

		bool check = args[0] == "check";
		int repetitions = check ? 1 : int.Parse(args[2]);
		double scale = check ? 0.05 : double.Parse(args[3], CultureInfo.InvariantCulture);
		var engine = new Engine();
		var games = engine.Evaluate(File.ReadAllText(args[1])).AsObject();

		foreach (JsValue key in games.GetOwnPropertyKeys())
		{
			string name = key.AsString();
			JsValue f = games.Get(key);
			double n = Math.Max(1, Math.Floor(f.AsObject().Get("steps").AsNumber() * scale));
			JsValue result = engine.Invoke(f, n);

			if (check)
			{
				Console.WriteLine(name + "\t" + (result.IsUndefined() ? "nil" : result.AsNumber().ToString("G10")));
				continue;
			}

			var times = new double[repetitions];
			for (int r = 0; r < repetitions; r++)
			{
				long start = Stopwatch.GetTimestamp();
				engine.Invoke(f, n);
				times[r] = (Stopwatch.GetTimestamp() - start) * 1e9 / Stopwatch.Frequency / n;
			}
			Array.Sort(times);
			Console.WriteLine(name + "\t" + times[0].ToString("F1") + "\t" + times[repetitions / 2].ToString("F1"));
		}
		return 0;
	}
}
