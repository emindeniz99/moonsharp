using System;
using System.Diagnostics;
using System.IO;
using JsEngine;

// The programs of ../../JavaScriptBenchmarks: LIST, a file with the names of those that run one after the other. The last has the rounds.
static class Programs
{
	public static int Run(Runtime runtime, string list)
	{
		runtime.Define("clock", (r, at, n, to) => { r.Stack[to] = Value.Of(Stopwatch.GetTimestamp() * 1e3 / Stopwatch.Frequency); return true; });
		runtime.Define("readText", (r, at, n, to) => { r.Stack[to] = Value.Of(File.ReadAllText(r.TextOf(r.Stack[at + 1]))); return true; });
		runtime.Define("allocated", (r, at, n, to) => { r.Stack[to] = Value.Of((double)Allocated()); return true; });
		runtime.Define("used", (r, at, n, to) => { GC.Collect(); GC.Collect(); r.Stack[to] = Value.Of((double)GC.GetTotalMemory(true)); return true; });
		string[] files = File.ReadAllLines(list);
		long began = Stopwatch.GetTimestamp();

		try
		{
			for (int k = 0; k < files.Length; k++)
			{
				string text = File.ReadAllText(files[k]);

				if (k == files.Length - 1)
					Console.WriteLine("LOAD " + ((Stopwatch.GetTimestamp() - began) * 1e3 / Stopwatch.Frequency).ToString("F3"));

				runtime.Evaluate(text, false, Path.GetFileName(files[k]));
			}

			runtime.RunJobs();
		}
		catch (JsError e)
		{
			Console.WriteLine("FAILED " + e.Message + "\n" + e.ScriptStack);
			return 1;
		}

		foreach (string line in File.ReadAllLines("/proc/self/status"))
			if (line.StartsWith("VmHWM", StringComparison.Ordinal))
				Console.WriteLine("PEAK " + (long.Parse(line.Substring(6).Replace("kB", "").Trim()) >> 10));

		return 0;
	}

	// IL2CPP does not count.
	static long Allocated()
	{
#if ENABLE_IL2CPP
		return 0;
#else
		return GC.GetAllocatedBytesForCurrentThread();
#endif
	}
}
