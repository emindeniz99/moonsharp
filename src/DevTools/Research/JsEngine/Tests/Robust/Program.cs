using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

// robust KIND SEED COUNT [FILE]      cases SEED .. SEED + COUNT - 1; each can be run again alone with its number
//   broken: texts of the tests that are cut, doubled and mixed; an engine may refuse one with a SyntaxError or run it
//   host:   an engine used wrongly by C#: from callbacks, after Dispose, from a second thread, with scripts that throw in every getter
//   reload: a module that gets new texts while its objects live, against an engine that begins with the newest
//   FILE: for broken, the texts and whether the engine took them, which node-takes.cjs compares with Node
static class Program
{
	const int Slow = 5000; // ms of one case, which has limits far below that

	static int s_Bad;
	static readonly object s_Lock = new object();

	static int Main(string[] args)
	{
		int seed = int.Parse(args[1]), count = int.Parse(args[2]), next = seed, workers = Math.Min(4, Environment.ProcessorCount);
		var texts = args[0] == "broken" ? new Broken() : null;
		StreamWriter list = args.Length > 3 ? new StreamWriter(args[3]) : null;
		var running = new int[workers];
		var since = new Stopwatch[workers];
		var threads = new List<Thread>();
		var counts = new SortedDictionary<string, int>();
		string at = Path.Combine(Path.GetTempPath(), "robust-" + Environment.ProcessId); // which cases ran when the program ended by itself

		for (int w = 0; w < workers; w++)
		{
			int me = w;
			since[w] = Stopwatch.StartNew();
			var thread = new Thread(() =>
			{
				using var mark = new FileStream(at + "-" + me, FileMode.Create, FileAccess.Write, FileShare.Read, 1);

				for (int n; (n = Interlocked.Increment(ref next) - 1) < seed + count;)
				{
					mark.Position = 0;
					mark.Write(System.Text.Encoding.ASCII.GetBytes(n.ToString().PadRight(12)));
					running[me] = n;
					since[me].Restart();
					string how;

					try { how = texts != null ? texts.Run(n, list) : args[0] == "reload" ? new Reloads(n).Run() : new Host(n).Run(); }
					catch (Exception e)
					{
						how = "WRONG";
						Wrong(args[0], n, e.ToString(), count);
					}

					running[me] = -1;

					lock (counts)
						counts[how] = counts.TryGetValue(how, out int before) ? before + 1 : 1;
				}

				running[me] = -1;
			}, 1 << 20) { IsBackground = true }; // as much stack as the main thread of an iPhone has
			threads.Add(thread);
			running[w] = -1;
			thread.Start();
		}

		while (threads.Exists(t => t.IsAlive))
		{
			Thread.Sleep(20);

			for (int w = 0; w < workers; w++)
				if (running[w] >= 0 && since[w].ElapsedMilliseconds > Slow)
				{
					Wrong(args[0], running[w], "does not end");
					return 1;
				}
		}

		list?.Dispose();

		for (int w = 0; w < workers; w++)
			File.Delete(at + "-" + w);

		foreach (KeyValuePair<string, int> one in counts)
			Console.WriteLine(one.Value + " " + one.Key);

		Console.WriteLine((s_Bad == 0 ? "ROBUST_PASS " : "ROBUST_FAIL ") + args[0] + ": " + count + " cases from " + seed + ", " + s_Bad + " wrong, at most " + (Process.GetCurrentProcess().PeakWorkingSet64 >> 20) + " MB");
		return s_Bad == 0 ? 0 : 1;
	}

	static void Wrong(string kind, int n, string what, int count = 0)
	{
		lock (s_Lock)
		{
			s_Bad++;
			string[] lines = what.Split('\n');
			Console.WriteLine("WRONG " + kind + " " + n + ": " + string.Join("\n", lines, 0, Math.Min(lines.Length, count == 1 ? 60 : 8)));
		}
	}
}
