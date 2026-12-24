using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using MoonSharp.Interpreter;

// load [off] <file.lua>...: what a load costs. For each file the time of LoadString in a Script that has loaded it
// before (the best of 400), the memory that 100 loaded copies keep, per copy, and the time in ms of a full garbage
// collection with 200 copies loaded, the middle of 21, less that of the program without them; last the memory that one copy alone keeps. "off" turns
// ScriptOptions.RegisterVm off, which older builds do not have.
static class Program
{
	static void Main(string[] args)
	{
		bool off = args[0] == "off";
		var option = typeof(ScriptOptions).GetProperty("RegisterVm");

		foreach (string file in args.Skip(off ? 1 : 0))
		{
			string source = File.ReadAllText(file);

			if (source.StartsWith("#"))
				source = "--" + source;

			double best = double.MaxValue;

			for (int round = 0; round < 8; round++)
			{
				Script s = NewScript(option, off);

				for (int k = 0; k < 50; k++)
				{
					long t = Stopwatch.GetTimestamp();
					s.LoadString(source, null, "chunk");
					best = Math.Min(best, (Stopwatch.GetTimestamp() - t) * 1e6 / Stopwatch.Frequency);
				}
			}

			Script keep = NewScript(option, off);
			keep.LoadString("return 1", null, "chunk");
			long before = GC.GetTotalMemory(true);
			keep.LoadString(source, null, "chunk");
			long first = GC.GetTotalMemory(true) - before;
			before = GC.GetTotalMemory(true);

			for (int k = 0; k < 100; k++)
				keep.LoadString(source, null, "chunk");

			long bytes = (GC.GetTotalMemory(true) - before) / 100;

			for (int k = 0; k < 100; k++)
				keep.LoadString(source, null, "chunk");

			double collect = Collect();
			GC.KeepAlive(keep);
			keep = null;
			collect -= Collect();
			int functions = source.Split(new[] { "function" }, StringSplitOptions.None).Length;
			Console.WriteLine("{0}\t{1:0.0}\t{2}\t{3}\t{4:0.00}\t{5}", Path.GetFileName(file), best, bytes, functions, collect, first);
		}
	}

	static double Collect()
	{
		double[] times = new double[21];
		GC.Collect();

		for (int k = 0; k < times.Length; k++)
		{
			long t = Stopwatch.GetTimestamp();
			GC.Collect();
			times[k] = (Stopwatch.GetTimestamp() - t) * 1e3 / Stopwatch.Frequency;
		}

		Array.Sort(times);
		return times[times.Length / 2];
	}

	static Script NewScript(System.Reflection.PropertyInfo option, bool off)
	{
		Script s = new Script(CoreModules.Preset_Complete);

		if (off && option != null)
			option.SetValue(s.Options, false, null);

		return s;
	}
}
