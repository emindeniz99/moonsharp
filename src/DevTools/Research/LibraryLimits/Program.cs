using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using MoonSharp.Interpreter;

// Library calls of a hostile script under a memory limit of 16 MB: how long the interrupt handler waits for its turn, and how much one
// call allocates. See README.md.
static class Program
{
	const int Limit = 16 << 20, LoopMs = 400, MostMs = 500, MostMegabytes = 200, NoEndMs = 20000;

	sealed class Result
	{
		public double Gap, Megabytes;
		public string End, Bad;
	}

	static int Main(string[] args)
	{
		string[][] cases = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "cases.txt")).Where(l => l.Length > 0 && l[0] != '#')
			.Select(l => l.Split("||").Select(f => f.Trim()).ToArray()).Where(c => args.Length == 0 || args.Any(a => c[0].Contains(a))).ToArray();

		string engine = Environment.GetEnvironmentVariable("REGISTER_VM");
		var runs = (from c in cases
					from version in new[] { "5.5", "5.2" }
					where c.Length < 4 || c[3].Length == 0 || c[3] == version
					from registers in new[] { true, false }
					where string.IsNullOrEmpty(engine) || registers == (engine == "1")
					select (Case: c, Version: version, Registers: registers)).ToArray();

		int next = -1, bad = 0;
		double longest = 0;
		var threads = Enumerable.Range(0, Math.Clamp(Environment.ProcessorCount - 1, 1, 3)).Select(_ => new Thread(() =>
		{
			int i;
			while ((i = Interlocked.Increment(ref next)) < runs.Length)
			{
				var run = runs[i];
				Result r = Measure(run.Case, run.Version, run.Registers);

				// Once more: another process can take the processor for as long.
				if (r.Bad != null)
					r = Measure(run.Case, run.Version, run.Registers);

				lock (runs)
				{
					longest = Math.Max(longest, r.Gap);
					bad += r.Bad != null ? 1 : 0;
					if (r.Bad != null || args.Length > 0)
						Console.WriteLine(FormattableString.Invariant($"{(r.Bad == null ? "ok    " : "FAILED")} {run.Case[0]}, Lua {run.Version}, {(run.Registers ? "register" : "stack")} code: {r.Bad ?? "ok"}. Longest wait {r.Gap:N0} ms, {r.Megabytes:N0} MB, {r.End}"));
				}
			}
		})).ToList();
		threads.ForEach(t => t.Start());
		threads.ForEach(t => t.Join());

		Console.WriteLine(FormattableString.Invariant($"{(bad == 0 && runs.Length > 0 ? "LIBRARY_LIMITS_PASS" : "LIBRARY_LIMITS_FAIL")}: {runs.Length} runs, {bad} over a limit, longest wait {longest:N0} ms"));
		return bad == 0 && runs.Length > 0 ? 0 : 1;
	}

	static Result Measure(string[] c, string version, bool registers)
	{
		var result = new Result { Bad = "no end in 20 s", End = "", Gap = NoEndMs };
		Exception failure = null;
		var thread = new Thread(() =>
		{
			try { result = Run(c, version, registers); }
			catch (Exception e) { failure = e; }
		}, 16 << 20) { IsBackground = true };
		thread.Start();
		bool ended = thread.Join(NoEndMs);

		if (failure != null)
			throw new InvalidOperationException("the case " + c[0] + " does not run", failure);

		return ended ? result : new Result { Bad = "no end in 20 s", End = "", Gap = NoEndMs };
	}

	static Result Run(string[] c, string version, bool registers)
	{
		// Not Script.CreateSandboxed: the program also runs with a library that does not have it.
		var s = new Script(CoreModules.Preset_SoftSandbox | CoreModules.LoadMethods, version == "5.2" ? LuaVersion.Lua52 : LuaVersion.Lua55);
		s.Options.RegisterVm = registers;
		s.Options.DebugPrint = text => { };
		s.Options.ScriptLoader = new MoonSharp.Interpreter.Loaders.UnityAssetsScriptLoader(new Dictionary<string, string>());
		s.MemoryLimit = Limit;
		s.DoString(c[1]);

		DynValue once = s.LoadString(c[2]), loop = s.LoadString("while true do pcall(function() " + c[2] + " end) end");
		var watch = Stopwatch.StartNew();
		double last = 0, gap = 0;
		int most = LoopMs * 4;
		s.Options.InterruptHandler = n =>
		{
			double now = watch.Elapsed.TotalMilliseconds;
			gap = Math.Max(gap, now - last);
			last = now;
			return now > most;
		};

		var r = new Result();
		long before = GC.GetAllocatedBytesForCurrentThread();
		r.End = Call(s, once, r);
		r.Megabytes = (GC.GetAllocatedBytesForCurrentThread() - before) / 1048576.0;
		gap = Math.Max(gap, watch.Elapsed.TotalMilliseconds - last);

		if (r.Bad == null)
		{
			watch.Restart();
			last = 0;
			most = LoopMs;
			Call(s, loop, r);
			gap = Math.Max(gap, watch.Elapsed.TotalMilliseconds - last);
		}

		int megabytes = c.Length > 4 ? int.Parse(c[4]) : MostMegabytes;
		r.Gap = gap;
		r.Bad = r.Bad ?? (gap > MostMs ? "the interrupt handler waited too long" : r.Megabytes > megabytes && r.End != "stopped" ? "one call took too much memory" : null);
		return r;
	}

	static string Call(Script s, DynValue f, Result r)
	{
		try { s.Call(f); return "ended"; }
		catch (ScriptInterruptedException) { return "stopped"; }
		catch (InterpreterException e) { return e.Message.Length > 60 ? e.Message.Substring(0, 60).Replace('\n', ' ') : e.Message; }
		catch (Exception e) { r.Bad = "an exception of .NET reached the host"; return e.GetType().Name; }
	}
}
