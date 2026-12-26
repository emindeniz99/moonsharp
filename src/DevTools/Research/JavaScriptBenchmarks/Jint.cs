using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using Jint;

// Jint for the programs: LIST. The same output as Programs.cs of our host and quickjs.c.
static class App
{
	static int Main(string[] args)
	{
		CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
		if (args.Length == 0)
			return 0; // the build script starts what it built

		// It calls itself for each expression in another.
		int result = 0;
		var thread = new Thread(() => result = Run(args[0]), 200 << 20);
		thread.Start();
		thread.Join();
		return result;
	}

	static int Run(string list)
	{
		var engine = new Engine();
		engine.SetValue("print", new Action<string>(Console.WriteLine));
		engine.SetValue("clock", new Func<double>(() => Stopwatch.GetTimestamp() * 1e3 / Stopwatch.Frequency));
		engine.SetValue("readText", new Func<string, string>(File.ReadAllText));
#if ENABLE_IL2CPP
		engine.SetValue("allocated", new Func<double>(() => 0));
#else
		engine.SetValue("allocated", new Func<double>(() => GC.GetAllocatedBytesForCurrentThread()));
#endif
		string[] files = File.ReadAllLines(list);
		long began = Stopwatch.GetTimestamp();

		try
		{
			for (int k = 0; k < files.Length; k++)
			{
				string text = File.ReadAllText(files[k]);

				if (k == files.Length - 1)
					Console.WriteLine("LOAD " + ((Stopwatch.GetTimestamp() - began) * 1e3 / Stopwatch.Frequency).ToString("F3"));

				engine.Execute(text, Path.GetFileName(files[k]));
			}

			engine.Advanced.ProcessTasks();
		}
		catch (Exception e)
		{
			Console.WriteLine("FAILED " + e.GetType().Name + ": " + e.Message);
			return 1;
		}

		foreach (string line in File.ReadAllLines("/proc/self/status"))
			if (line.StartsWith("VmHWM", StringComparison.Ordinal))
				Console.WriteLine("PEAK " + (long.Parse(line.Substring(6).Replace("kB", "").Trim()) >> 10));

		return 0;
	}
}
