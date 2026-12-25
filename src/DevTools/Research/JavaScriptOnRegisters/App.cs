// games.js of VmLoops with this trial's engine. The commands, the timing and the output are those of Rivals/src/Jint.cs.
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using JsOnRegisters;

static class App
{
	static int Main(string[] args)
	{
		CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
		if (args.Length == 0)
			return 0; // the build script starts what it built

		var runtime = new Runtime();
		runtime.Define("print", (r, at, n) => { Console.WriteLine(r.ToText(ref r.Stack[at + 1])); return default(Value); });

		if (args[0] == "run")
		{
			try
			{
				Value v = runtime.Evaluate(File.ReadAllText(args[1]));
				Console.WriteLine(runtime.ToText(ref v));
				return 0;
			}
			catch (JsError e)
			{
				Console.WriteLine(e.Message);
				return 1;
			}
		}

		if (args[0] == "load") // the parser alone, and with the compiler: the first time and the best of many, in ms
		{
			string source = File.ReadAllText(args[1]);
			double firstParse = 0, parse = double.MaxValue, first = 0, best = double.MaxValue;

			for (int r = 0; r < 200; r++)
			{
				long start = Stopwatch.GetTimestamp();
				new Acornima.Parser().ParseScript(source);
				double t = (Stopwatch.GetTimestamp() - start) * 1e3 / Stopwatch.Frequency;
				start = Stopwatch.GetTimestamp();
				Compiler.Compile(source);
				double all = (Stopwatch.GetTimestamp() - start) * 1e3 / Stopwatch.Frequency;
				if (r == 0) { firstParse = t; first = all; }
				parse = Math.Min(parse, t);
				best = Math.Min(best, all);
			}

			Console.WriteLine("parse " + parse.ToString("F3") + " (first " + firstParse.ToString("F1") + "), with the compiler " + best.ToString("F3") + " (first " + first.ToString("F1") + ")");
			return 0;
		}

		bool check = args[0] == "check";
		int repetitions = check ? 1 : int.Parse(args[2]);
		double scale = check ? 0.05 : double.Parse(args[3], CultureInfo.InvariantCulture);
		var games = (JsObject)runtime.Evaluate(File.ReadAllText(args[1])).Object;

		foreach (string name in games.Shape.Keys)
		{
			var f = (JsFunction)games.Slots[games.Shape.Find(name)].Object;
			JsObject properties = runtime.PropertiesOf(f);
			double n = Math.Max(1, Math.Floor(properties.Slots[properties.Shape.Find("steps")].Number * scale));
			Value result = runtime.Call(f, Value.Undefined, Value.Of(n));

			if (check)
			{
				Console.WriteLine(name + "\t" + (result.Type == Tag.Undefined ? "nil" : result.Number.ToString("G10")));
				continue;
			}

			var times = new double[repetitions];
			for (int r = 0; r < repetitions; r++)
			{
				long start = Stopwatch.GetTimestamp();
				runtime.Call(f, Value.Undefined, Value.Of(n));
				times[r] = (Stopwatch.GetTimestamp() - start) * 1e9 / Stopwatch.Frequency / n;
			}
			Array.Sort(times);
			Console.WriteLine(name + "\t" + times[0].ToString("F1") + "\t" + times[repetitions / 2].ToString("F1"));
		}
		return 0;
	}
}
