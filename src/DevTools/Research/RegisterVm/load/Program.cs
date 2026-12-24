using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using MoonSharp.Interpreter;

// load [off] <file.lua>...: what a load costs. For each file the time of LoadString in a Script that has loaded it
// before (the best of 400), and the memory that 100 loaded copies keep, per copy. "off" turns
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
			keep.LoadString(source, null, "chunk");
			long before = GC.GetTotalMemory(true);

			for (int k = 0; k < 100; k++)
				keep.LoadString(source, null, "chunk");

			long bytes = (GC.GetTotalMemory(true) - before) / 100;
			GC.KeepAlive(keep);
			int functions = source.Split(new[] { "function" }, StringSplitOptions.None).Length;
			Console.WriteLine("{0}\t{1:0.0}\t{2}\t{3}", Path.GetFileName(file), best, bytes, functions);
		}
	}

	static Script NewScript(System.Reflection.PropertyInfo option, bool off)
	{
		Script s = new Script(CoreModules.Preset_Complete);

		if (off && option != null)
			option.SetValue(s.Options, false, null);

		return s;
	}
}
