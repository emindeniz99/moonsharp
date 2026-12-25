using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using JsEngine;

// How long the collector stops a game: ../../JavaScriptBenchmarks/pauses.py builds and reads this. FILE is pauses.js.
//   pauses FILE frames MB WRITES GARBAGE [off]   frames with MB of living objects: the time that each took more than most; off: without the collector, for what the machine does
//   pauses FILE kind NAME [mixed]                what 100,000 of one kind add to a full collection; mixed: not in the order of the memory
static class Pauses
{
#if ENABLE_IL2CPP
	[DllImport("__Internal")] static extern bool il2cpp_gc_is_incremental();
	[DllImport("__Internal")] static extern int il2cpp_gc_collect_a_little();
	[DllImport("__Internal")] static extern void il2cpp_gc_disable();
#else
	static bool il2cpp_gc_is_incremental() { return false; }
	static int il2cpp_gc_collect_a_little() { return 0; }
	static void il2cpp_gc_disable() { }
#endif
	const double Slice = 3; // ms in a frame, as in a new Unity project
	const int FrameCount = 3000;

	static double Ms(long ticks) { return ticks * 1e3 / Stopwatch.Frequency; }

	static double Collect()
	{
		var times = new double[9];
		GC.Collect();
		GC.Collect();

		for (int k = 0; k < times.Length; k++)
		{
			long t = Stopwatch.GetTimestamp();
			GC.Collect();
			times[k] = Ms(Stopwatch.GetTimestamp() - t);
		}

		Array.Sort(times);
		return times[0];
	}

	public static int Run(Runtime r, string[] args)
	{
		Value game = r.Evaluate(File.ReadAllText(args[1]), false, "pauses.js");
		Func<string, Value[], Value> call = (name, with) =>
		{
			r.Stack[0] = Value.Undefined;

			for (int k = 0; k < with.Length; k++)
				r.Stack[1 + k] = with[k];

			var f = (JsFunction)((PlainObject)game.Object).At(((PlainObject)game.Object).Shape.Find(r.NameOf(name, true))).Object;

			if (!r.Call(f, 0, with.Length, 0))
				throw new Exception(name);

			return r.Stack[0];
		};

		if (args[2] == "kind")
			Kind(call, args[3], args.Length > 4);
		else
			Frames(call, int.Parse(args[3]), int.Parse(args[4]), int.Parse(args[5]), args.Length > 6);

		return 0;
	}

	static void Kind(Func<string, Value[], Value> call, string name, bool mixed)
	{
		const int Count = 100000;
		double before = Collect();
		long used = GC.GetTotalMemory(false);
		object held = call("make", new[] { Value.Of(name), Value.Of((double)Count), Value.Of(mixed ? 1.0 : 0.0) }).Object;
		double with = Collect();
		Console.WriteLine("KIND\t" + (with - before).ToString("F3") + "\t" + (GC.GetTotalMemory(false) - used) / Count);
		GC.KeepAlive(held);
	}

	static void Frames(Func<string, Value[], Value> call, int megabytes, int writes, int garbage, bool off)
	{
		var some = new[] { Value.Of(500.0) };
		double things = 0;

		for (GC.Collect(); GC.GetTotalMemory(false) < (long)megabytes << 20; GC.Collect())
			things = call("grow", some).Number;

		var with = new[] { Value.Of((double)writes), Value.Of((double)garbage) };

		for (int k = 0; k < 50; k++)
			call("frame", with);

		double full = Collect();
		long living = GC.GetTotalMemory(false);
		bool steps = il2cpp_gc_is_incremental();

		if (off)
			il2cpp_gc_disable();

		var script = new double[FrameCount];
		var all = new double[FrameCount];
		int before = GC.CollectionCount(0);

		for (int k = 0; k < FrameCount; k++)
		{
			long t = Stopwatch.GetTimestamp();
			call("frame", with);
			script[k] = Ms(Stopwatch.GetTimestamp() - t);

			// As the player does it in each frame.
			if (steps && !off)
			{
				bool more = true;
				double used = 0;

				while (more && used < Slice)
				{
					long s = Stopwatch.GetTimestamp();
					more = il2cpp_gc_collect_a_little() != 0;
					used += Ms(Stopwatch.GetTimestamp() - s);
				}
			}

			all[k] = Ms(Stopwatch.GetTimestamp() - t);
		}

		int collections = GC.CollectionCount(0) - before;
		var sorted = (double[])script.Clone();
		Array.Sort(sorted);
		double usual = sorted[FrameCount / 2];
		Array.Sort(script);
		Array.Sort(all);
		int over = 0;

		foreach (double one in all)
			if (one - usual > 1)
				over++;

		Console.WriteLine("FRAMES\t" + string.Join("\t", steps, (living / 1048576.0).ToString("F1"), things, full.ToString("F2"), collections, usual.ToString("F3"), (script[FrameCount - 1] - usual).ToString("F2"),
			(all[FrameCount - 1] - usual).ToString("F2"), (all[FrameCount * 99 / 100] - usual).ToString("F2"), over, (GC.GetTotalMemory(false) / 1048576.0).ToString("F1")));
	}
}
