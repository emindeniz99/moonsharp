using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using JsEngine;
using JsEngine.Parsing;

// ways KIND SEED FILE...   FILE: from ../fuzz.py mixed or parts. Its functions, a few at a time, stand in the text of a script or module and run in every way that there is.
//   same:   from the text, from a file of each kind and from the cache, as a script, a module, a package and a file of npm, after a reload, with a debugger, a profiler, RecordHeap, limits: all say the same
//   cut:    a limit ends them somewhere. Nothing of the script runs after it, no exception but JsException, what was cut answers alike in all ways, and the next run is as in a new engine
//   each:   each function alone, ended after 1 step, after 2, and so on to its end
//   modules: programs of several modules from ../fuzz_modules.py, each module from another source; SHOW: also the files for Node
//   write:  the texts and what they say here into folders of the folder SHOW, which node.mjs compares with Node
//   late first, or whole: every function that can be is compiled at its first call, or all at once
// ONE=K runs the case K only, WAY=TEXT the ways with TEXT in their name, SHOW=1 writes the texts of a wrong case to a folder.
static class Program
{
	static int s_Bad, s_Cases, s_Runs, s_Refused;
	static readonly object s_Lock = new object();
	static readonly string s_Way = Environment.GetEnvironmentVariable("WAY"), s_Show = Environment.GetEnvironmentVariable("SHOW");

	static int Main(string[] args)
	{
		if (args[0] == "late")
			ParserOptions.ShortestLate = ParserOptions.ShortestLateText = 0;

		if (args[0] == "late" || args[0] == "whole")
			Case.IsWhole = args[0] == "whole";

		if (args[0] == "late" || args[0] == "whole")
			args = args.Skip(1).ToArray();

		JsEngine.CodeCache.Shortest = 0;
		int seed = int.Parse(args[1]), next = 0, only = int.Parse(Environment.GetEnvironmentVariable("ONE") ?? "-1");
		if (args[0] == "modules")
			return Graph.RunAll(seed, args[2]);

		List<Case> cases = args.Skip(2).SelectMany(f => Case.From(f, seed)).ToList();
		var threads = new List<Thread>();
		var since = new Stopwatch[4];
		var running = new string[4];

		for (int w = 0; w < 4; w++)
		{
			int me = w;
			since[me] = Stopwatch.StartNew();
			var thread = new Thread(() =>
			{
				for (int n; (n = Interlocked.Increment(ref next) - 1) < cases.Count;)
				{
					if (only >= 0 && n != only)
						continue;

					Case one = cases[n];
					s_Cases++;

					if (!one.HasEnd())
					{
						Console.WriteLine("no end: case " + n);
						continue;
					}


					if (args[0] == "write")
					{
						one.Write(Path.Combine(s_Show, seed + "-" + n));
						continue;
					}

					foreach (string line in args[0] == "cut" ? new Cuts(one, seed * 1000 + n).Run(way => Begin(n, way)) : args[0] == "each" ? new Cuts(one, seed * 1000 + n).RunEach(way => Begin(n, way)) : one.Run(way => Begin(n, way)))
						lock (s_Lock)
						{
							s_Bad++;
							Console.WriteLine("WRONG " + args[0] + " " + seed + " case " + n + " (" + one.Name + ") " + line);

							if (s_Show != null)
								one.Write(Path.Combine(s_Show, seed + "-" + n));
						}

					running[me] = null;
				}
			}, 1 << 22) { IsBackground = true };

			bool Begin(int n, string way)
			{
				if (s_Way != null && !way.Contains(s_Way) && !way.EndsWith("text"))
					return false;

				Interlocked.Increment(ref s_Runs);
				running[me] = n + " " + way;
				since[me].Restart();
				return true;
			}

			threads.Add(thread);
			thread.Start();
		}

		while (threads.Exists(t => t.IsAlive))
		{
			Thread.Sleep(20);

			for (int w = 0; w < 4; w++)
				if (running[w] != null && since[w].ElapsedMilliseconds > 60000)
				{
					Console.WriteLine("WRONG " + args[0] + " " + seed + " case " + running[w] + " does not end");
					return 1;
				}
		}

		Console.WriteLine((s_Bad == 0 ? "WAYS_PASS " : "WAYS_FAIL ") + string.Join(" ", args.Take(2)) + ": " + s_Cases + " programs, " + s_Runs + " runs, " + Case.Refused + " not possible that way, " + Cuts.Cut + " cut, " + s_Bad + " wrong");
		return s_Bad == 0 ? 0 : 1;
	}
}
