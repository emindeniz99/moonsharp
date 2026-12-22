using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using MoonSharp.Interpreter;

// The cost and gain of ScriptOptions.UserDataCache, all modes in one process and one build.
//   udcache <case> [rounds]     time per operation, interleaved rounds; off runs twice (A and A/A)
//   udcache count <case> <mode> bytes and collections of 2,000,000 operations
//   udcache retained <mode> [n] memory held by n live objects converted once, and the time of a collection
static class Program
{
	public sealed class Item
	{
		public Item Child { get; set; }
		public Item Self() { return this; }
		public Item Make() { return new Item(); }
	}

	public struct Point { public float X, Y, Z; }

	static readonly UserDataCacheMode[] s_Modes = { UserDataCacheMode.None, UserDataCacheMode.None, UserDataCacheMode.WeakTable, UserDataCacheMode.Recent };
	static readonly string[] s_Names = { "off", "off (A/A)", "weak", "recent" };

	// Not in net45's surface. Null where the runtime lacks it, and on Unity's Mono, where it always answers 0.
	static readonly Func<long> s_Allocated = FindAllocated();

	static Func<long> FindAllocated()
	{
		MethodInfo mi = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
		if (mi == null) return null;
		var counter = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), mi);
		long before = counter();
		GC.KeepAlive(new byte[1 << 20]);
		return counter() == before ? null : counter;
	}

	static Item[] Items(int n)
	{
		return Enumerable.Range(0, n).Select(_ => new Item()).ToArray();
	}

	static Script NewScript(UserDataCacheMode mode)
	{
		Script s = new Script();
		s.Options.UserDataCache = mode;
		return s;
	}

	static Action<long> Prepare(string name, UserDataCacheMode mode)
	{
		Script s = NewScript(mode);
		DynValue f = s.DoString("return function(x) return true end");
		Closure typed = f.Function;
		Item same = new Item();
		same.Child = same;

		switch (name)
		{
			// C# to Lua: Script.Call(fn, object) and the typed call
			case "call_same": return n => { for (long i = 0; i < n; i++) s.Call(f, same); };
			// what a host can do without a cache: keep the DynValue it made once
			case "typed_kept": { DynValue kept = DynValue.FromObject(s, same); return n => { for (long i = 0; i < n; i++) typed.Call<DynValue, bool>(kept); }; }
			case "typed_same": return n => { for (long i = 0; i < n; i++) typed.Call<Item, bool>(same); };
			case "typed_100": { Item[] o = Items(100); return n => { for (long i = 0; i < n; i++) typed.Call<Item, bool>(o[i % 100]); }; }
			case "typed_1000": { Item[] o = Items(1000); return n => { for (long i = 0; i < n; i++) typed.Call<Item, bool>(o[i % 1000]); }; }
			case "typed_new": return n => { for (long i = 0; i < n; i++) typed.Call<Item, bool>(new Item()); };
			// the option costs a struct argument one test
			case "typed_struct": { Point p = new Point { X = 1 }; return n => { for (long i = 0; i < n; i++) typed.Call<Point, bool>(p); }; }
			// Lua to C#
			case "property_same": return Loop(s, same, "local c = x.Child");
			case "method_this": return Loop(s, same, "x = x:Self()");
			case "method_new": return Loop(s, same, "local c = x:Make()");
			default: throw new ArgumentException(name);
		}
	}

	static Action<long> Loop(Script s, Item x, string body)
	{
		DynValue f = s.DoString("return function(x, n) for i = 1, n do " + body + " end end");
		return n => s.Call(f, x, n);
	}

	static void Clean()
	{
		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();
	}

	static double Time(Action<long> run, long n)
	{
		Clean();
		var sw = Stopwatch.StartNew();
		run(n);
		return sw.Elapsed.TotalMilliseconds * 1e6 / n;
	}

	static double Median(IEnumerable<double> v)
	{
		double[] s = v.OrderBy(x => x).ToArray();
		return s.Length % 2 == 1 ? s[s.Length / 2] : (s[s.Length / 2 - 1] + s[s.Length / 2]) / 2;
	}

	static void Case(string name, int rounds)
	{
		int k = s_Modes.Length;
		Action<long>[] runs = s_Modes.Select(m => Prepare(name, m)).ToArray();
		var times = runs.Select(_ => new List<double>()).ToArray();

		foreach (var run in runs) Time(run, 200000); // JIT and tiering
		long n = Math.Max(10000, (long)(100e6 / Time(runs[0], 200000))); // about 100 ms per run
		foreach (var run in runs) Time(run, n);

		for (int r = 0; r < rounds; r++)
			for (int j = 0; j < k; j++)
				times[(r + j) % k].Add(Time(runs[(r + j) % k], n));

		for (int m = 0; m < k; m++)
		{
			double[] ratios = times[m].Select((t, r) => t / times[0][r]).ToArray();
			Console.WriteLine("| {0} | {1} | {2:0.0} ({3:0.0} to {4:0.0}) | {5:0.00} ({6:0.00} to {7:0.00}) |",
				name, s_Names[m], Median(times[m]), times[m].Min(), times[m].Max(), Median(ratios), ratios.Min(), ratios.Max());
		}
	}

	// One mode in a process of its own: the garbage and the heap of one mode change when the others collect.
	static void Count(string name, UserDataCacheMode mode)
	{
		const long ops = 2000000;
		Action<long> run = Prepare(name, mode);
		run(200000);
		Clean();
		int g0 = GC.CollectionCount(0), g1 = GC.CollectionCount(1), g2 = GC.CollectionCount(2);
		long a = s_Allocated == null ? 0 : s_Allocated();
		run(ops);
		long bytes = s_Allocated == null ? 0 : s_Allocated() - a;
		g0 = GC.CollectionCount(0) - g0; g1 = GC.CollectionCount(1) - g1; g2 = GC.CollectionCount(2) - g2;
		double[] times = Enumerable.Range(0, 5).Select(_ => Time(run, ops)).ToArray();

		Console.WriteLine("| {0} | {1} | {2} | {3}/{4}/{5} | {6:0.0} ({7:0.0} to {8:0.0}) |", name, mode,
			s_Allocated == null ? "-" : (bytes / (double)ops).ToString("0.0"),
			g0, g1, g2, Median(times), times.Min(), times.Max());
	}

	static long Rss()
	{
		string line = System.IO.File.ReadAllLines("/proc/self/status").First(l => l.StartsWith("RssAnon"));
		return long.Parse(new string(line.Where(char.IsDigit).ToArray())) * 1024;
	}

	static void Retained(UserDataCacheMode mode, int n)
	{
		Script s = NewScript(mode);
		DynValue.FromObject(s, new Item());
		Item[] items = Items(n);
		Clean();
		long before = GC.GetTotalMemory(true), rss = Rss();
		foreach (Item o in items) DynValue.FromObject(s, o);
		Clean();
		long after = GC.GetTotalMemory(true);

		var full = new List<double>();
		var young = new List<double>();
		for (int i = 0; i < 21; i++)
		{
			var sw = Stopwatch.StartNew();
			GC.Collect(0);
			young.Add(sw.Elapsed.TotalMilliseconds);
			sw = Stopwatch.StartNew();
			GC.Collect();
			full.Add(sw.Elapsed.TotalMilliseconds);
		}

		Console.WriteLine("| {0} | {1} | {2:0.0} | {3:0.0} | {4:0.00} ({5:0.00} to {6:0.00}) | {7:0.00} ({8:0.00} to {9:0.00}) |", mode, n,
			(after - before) / (double)n, (Rss() - rss) / (double)n, Median(young), young.Min(), young.Max(), Median(full), full.Min(), full.Max());
		GC.KeepAlive(items);
		GC.KeepAlive(s);
	}

	static int Main(string[] args)
	{
		UserData.RegisterType<Item>();
		UserData.RegisterType<Point>();

		if (args[0] == "retained")
			Retained((UserDataCacheMode)Enum.Parse(typeof(UserDataCacheMode), args[1]), args.Length > 2 ? int.Parse(args[2]) : 100000);
		else if (args[0] == "count")
			Count(args[1], (UserDataCacheMode)Enum.Parse(typeof(UserDataCacheMode), args[2]));
		else
			Case(args[0], args.Length > 1 ? int.Parse(args[1]) : 15);
		return 0;
	}
}
