using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using MoonSharp.Interpreter;

// What the defaults of Script.CreateSandboxed cost, and what they let through. See README.md.
static class Program
{
	// What a script of a stranger does to take time or memory. Each keeps what it can.
	static readonly (string Name, string Code)[] Attacks =
	{
		("empty loop", "while true do end"),
		("pattern", "return (('a'):rep(40)):find(('a*'):rep(20) .. 'b')"),
		("string.rep", "while true do local s = ('x'):rep(1e6) end"),
		("sort", "local t = {} for i = 1, 2e5 do t[i] = i * 7919 % 100003 end while true do table.sort(t) table.sort(t, function(a, b) return a > b end) end"),
		("small tables", "local t = {} while true do t[#t + 1] = {} end"),
		("doubled string", "local s = 'x' while true do s = s .. s end"),
		("many strings", "local t = {} while true do t[#t + 1] = ('x'):rep(100) .. #t end"),
		("concat", "local t, s = {}, ('x'):rep(1e5) for i = 1, 1e4 do t[i] = s end return table.concat(t)"),
		("caught", "local t = {} while true do pcall(function() while true do t[#t + 1] = {} end end) end"),
	};

	static int Main(string[] args)
	{
		switch (args.Length > 0 ? args[0] : "")
		{
			case "cost": Cost(double.Parse(args[1])); return 0;
			case "stop": Stop(int.Parse(args[1]), long.Parse(args[2])); return 0;
			case "text": Text(long.Parse(args[1])); return 0;
			case "peak": Peak(args.Skip(1).Select(long.Parse).ToArray()); return 0;
			case "attack": Attack(int.Parse(args[1]), long.Parse(args[2])); return 0;
		}

		Console.WriteLine("Sandbox cost SECONDS | stop MS BYTES | text BYTES | peak BYTES...");
		return 2;
	}

	static Script Create(int ms, long bytes) { return Script.CreateSandboxed(CoreModules.Preset_SoftSandbox, ms, bytes); }

	// Nanoseconds and bytes of garbage of one turn: the median of nine runs.
	static (double, double) Time(double seconds, Action action)
	{
		action();
		var watch = Stopwatch.StartNew();
		long turns = 0;
		while (watch.Elapsed.TotalSeconds < seconds / 10) { action(); turns++; }

		var times = new List<double>();
		long before = GC.GetAllocatedBytesForCurrentThread();
		for (int run = 0; run < 9; run++)
		{
			watch.Restart();
			for (long i = 0; i < turns; i++) action();
			times.Add(watch.Elapsed.TotalMilliseconds * 1e6 / turns);
		}
		times.Sort();
		return (times[4], (GC.GetAllocatedBytesForCurrentThread() - before) / (9.0 * turns));
	}

	static void Row(string name, params (double Ns, double Bytes)[] cells)
	{
		Console.WriteLine("| " + name + " | " + string.Join(" | ", cells.Select(c => FormattableString.Invariant($"{c.Ns:N0} ns, {c.Bytes:N0} B"))) + " |");
	}

	static void Cost(double seconds)
	{
		Script.WarmUp();
		Console.WriteLine("| | new Script(modules) | CreateSandboxed |\n|---|---:|---:|");
		foreach (CoreModules modules in new[] { CoreModules.Preset_HardSandbox, CoreModules.Preset_SoftSandbox })
			Row("create, " + modules, Time(seconds, () => new Script(modules)), Time(seconds, () => Script.CreateSandboxed(modules)));

		// Loops of the same script, first alone, then with each limit.
		Func<Script>[] kinds = { () => new Script(CoreModules.Preset_SoftSandbox), () => new Script(CoreModules.Preset_SoftSandbox),
			() => Create(100000, 0), () => Create(0, 16 << 20), () => Create(100000, 16 << 20) };
		Console.WriteLine("\n| | no limit | the same again | time | memory | both |\n|---|---:|---:|---:|---:|---:|");
		var work = new[]
		{
			("a call from C#", "return function() end"),
			("10,000 additions", "return function() local s = 0 for i = 1, 10000 do s = s + i end end"),
			("1,000 tables", "return function() local t = {} for i = 1, 1000 do t[i] = { x = i } end end"),
			("1,000 strings", "return function() for i = 1, 1000 do local s = 'n' .. i end end"),
			("1,000 tables, 5 MB held", "held = {} for i = 1, 5e4 do held[i] = { i } end return function() local t = {} for i = 1, 1000 do t[i] = { x = i } end end"),
		};
		foreach (var (name, code) in work)
			Row(name, kinds.Select(kind =>
			{
				Script s = kind();
				DynValue f = s.DoString(code);
				return Time(seconds, () => s.Call(f));
			}).ToArray());
	}

	static string Run(Script s, string code)
	{
		try { s.DoString(code); return "ended"; }
		catch (ScriptInterruptedException) { return "stopped"; }
		catch (InterpreterException e) { return e.Message; }
	}

	// How long the host waits for each attack.
	static void Stop(int ms, long bytes)
	{
		Console.WriteLine("| attack | end | ms |\n|---|---|---:|");
		foreach (var (name, code) in Attacks)
		{
			Run(Create(ms, bytes), code);
			var watch = Stopwatch.StartNew();
			string end = Run(Create(ms, bytes), code);
			Console.WriteLine(FormattableString.Invariant($"| {name} | {end} | {watch.Elapsed.TotalMilliseconds:N0} |"));
		}
	}

	// The host compiles the text of DoString before the call that the time limit measures: only the memory limit ends it.
	static void Text(long bytes)
	{
		Console.WriteLine("| text | characters | ends as | ms |\n|---|---:|---|---:|");
		foreach (var (name, part) in new[] { ("a = 1", "a = 1 "), ("calls", "f(x.y, 'a', 12) "), ("one long string", "x"), ("nested tables", "t = {{{{{{1}}}}}} "), ("functions", "function f() return 1 end ") })
			foreach (int length in new[] { 10000, 100000, 1000000, 10000000 })
			{
				string text = new StringBuilder().Insert(0, part, length / part.Length).ToString();
				if (part == "x") text = "s = '" + text + "'";
				Script s = Create(100, bytes);
				var watch = Stopwatch.StartNew();
				string end;
				try { s.LoadString(text); end = "compiled"; }
				catch (InterpreterException e) { end = e.Message.Length > 40 ? e.Message.Substring(0, 40) : e.Message; }
				Console.WriteLine(FormattableString.Invariant($"| {name} | {text.Length:N0} | {end} | {watch.Elapsed.TotalMilliseconds:N0} |"));
			}
	}

	// The memory of a process of its own that runs one attack.
	static void Peak(long[] limits)
	{
		Console.WriteLine("| peak of the process, MB |" + string.Concat(limits.Select(l => " " + (l >> 20) + " MB |")) + "\n|---|" + string.Concat(limits.Select(l => "---:|")));
		for (int i = -1; i < Attacks.Length; i++)
		{
			string row = "| " + (i < 0 ? "nothing" : Attacks[i].Name) + " |";
			foreach (long limit in limits)
			{
				var start = new ProcessStartInfo(Environment.ProcessPath) { RedirectStandardOutput = true };
				foreach (string a in new[] { "attack", i.ToString(), limit.ToString() }) start.ArgumentList.Add(a);
				if (Environment.ProcessPath.EndsWith("dotnet")) start.ArgumentList.Insert(0, typeof(Program).Assembly.Location);
				using (Process p = Process.Start(start))
					row += " " + p.StandardOutput.ReadToEnd().Trim() + " |";
			}
			Console.WriteLine(row);
		}
	}

	static void Attack(int index, long bytes)
	{
		// One second of time, so that the memory limit is what ends it.
		Run(Create(1000, bytes), index < 0 ? "return 1" : Attacks[index].Code);
		using (Process p = Process.GetCurrentProcess())
			Console.WriteLine(p.PeakWorkingSet64 >> 20);
	}
}
