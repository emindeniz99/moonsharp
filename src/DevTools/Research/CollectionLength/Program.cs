using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using MoonSharp.Interpreter;

// collectionlength <folder of game.lua> kinds [objects of each kind]    the time of a full collection by kind of object
// collectionlength <folder> heap                                       the same for the parts of a game's heap
// collectionlength <folder> frames [collections]                       frames that write to that heap, and the steps of the collector
// collectionlength <folder> census [part]                              what the heap is made of, by class: .NET only

[MoonSharpUserData]
public class Thing { public float X, Y, Z; }

static partial class CollectionLength
{
#if ENABLE_IL2CPP
	[DllImport("__Internal")] static extern bool il2cpp_gc_is_incremental();
	[DllImport("__Internal")] static extern int il2cpp_gc_collect_a_little();
	[DllImport("__Internal")] static extern void il2cpp_gc_start_incremental_collection();
	[DllImport("__Internal")] static extern void il2cpp_gc_disable();
	[DllImport("__Internal")] static extern void il2cpp_gc_enable();
	static long Used() { return GC.GetTotalMemory(false); }
#else
	static long Used() { return GC.GetTotalMemory(true); }
#endif

	static double Ms(long ticks) { return ticks * 1000.0 / Stopwatch.Frequency; }

	// The first collections still sweep what was built before.
	static double Collect(out double best)
	{
		GC.Collect();
		GC.Collect();
		var times = new double[15];

		for (int i = 0; i < times.Length; i++)
		{
			long t = Stopwatch.GetTimestamp();
			GC.Collect();
			times[i] = Ms(Stopwatch.GetTimestamp() - t);
		}

		Array.Sort(times);
		best = times[0];
		return times[times.Length / 2];
	}

	static readonly Random s_Random = new Random(1);

	static void Shuffle(object[] a)
	{
		for (int i = a.Length - 1; i > 0; i--)
		{
			int k = s_Random.Next(i + 1);
			object o = a[i]; a[i] = a[k]; a[k] = o;
		}
	}

	sealed class Node { public object A; public int B; }

	// A table as it would be if tables with the same names shared them: its own fields, and an array of values.
	struct Value { public object Object; public double Number; public int Type; }
	sealed class Shaped { public object Array, Pending, Owner, MetaTable, Shape; public long A, B, C, D, E; public Value[] Values; }

	static Func<int, object> ShapedTable(int fields)
	{
		object owner = new object(), shape = new object();
		return i =>
		{
			var t = new Shaped { Owner = owner, Shape = shape, Values = new Value[fields] };
			for (int k = 0; k < fields; k++) t.Values[k].Number = k;
			return t;
		};
	}

	static void Kinds(int n)
	{
		Script s = new Script(CoreModules.Preset_SoftSandbox);
		Func<string, Func<int, object>> lua = code =>
		{
			Closure f = s.DoString(code).Function;
			return i => { DynValue v = f.Call(i); return (object)v.Table ?? (object)v.Function ?? (object)v.Coroutine ?? (object)v.UserData ?? v.String; };
		};
		string sum = "local class = {} return function(i) ";
		var kinds = new List<KeyValuePair<string, Func<int, object>>>();
		Action<string, Func<int, object>> add = (name, make) => kinds.Add(new KeyValuePair<string, Func<int, object>>(name, make));
		add("nothing, only the list", i => null);
		add("C#: an object with one null", i => new Node());
		add("C#: a byte[40]", i => new byte[40]);
		add("C#: a double[100]", i => new double[100]);
		add("C#: an object[100] of nulls", i => new object[100]);
		add("C#: 4 values, shared names", ShapedTable(4));
		add("C#: 8 values, shared names", ShapedTable(8));
		add("string of 20 characters", lua("return function(i) return ('%020d'):format(i) end"));
		add("{}", lua("return function(i) return {} end"));
		add("{ x, y }", lua("return function(i) return { x = i, y = 2 } end"));
		add("table with 4 fields", lua("return function(i) return { a = i, b = 2, c = 3, d = 4 } end"));
		add("table with 8 fields", lua("return function(i) return { a = i, b = 2, c = 3, d = 4, e = 5, f = 6, g = 7, h = 8 } end"));
		add("list of 4 numbers", lua("return function(i) return { i, 2, 3, 4 } end"));
		add("list of 100 numbers", lua("return function(i) local t = {} for k = 1, 100 do t[k] = k end return t end"));
		add("closure without upvalues", lua("return function(i) return function() end end"));
		add("closure with one upvalue", lua("return function(i) return function() return i end end"));
		add("coroutine that waits", lua("return function(i) local co = coroutine.create(function() coroutine.yield() end) coroutine.resume(co) return co end"));
		add("userdata", i => UserData.Create(new Thing()).UserData);

		foreach (var kind in kinds)
		{
			int count = kind.Key.StartsWith("coroutine") ? n / 10 : n;
			var held = new object[count];
			double best, empty, emptyBest;
			Collect(out emptyBest);
			empty = emptyBest;
			long before = Used();

			for (int i = 0; i < count; i++)
				held[i] = kind.Value(i);

			GC.Collect();
			long bytes = Used() - before;
			Collect(out best);
			double inOrder = best - empty;
			Shuffle(held);
			Collect(out best);
			double factor = 100000.0 / count;
			Console.WriteLine("{0,-30}\t{1,7:F0} bytes\t{2,7:F2} ms\t{3,7:F2} ms shuffled", kind.Key, (double)bytes / count, inOrder * factor, (best - empty) * factor);
			GC.KeepAlive(held);
			held = null;
		}
	}

	static Script s_Script;

	// 200 scripts as a game has them: a module with functions, a table of settings and strings.
	static string Module(int i)
	{
		var b = new StringBuilder("local M = { name = 'module" + i + "', count = " + i + " }\nlocal speed, limit = " + i + ", 100\n");

		for (int f = 0; f < 6; f++)
			b.Append("function M.step" + f + "(self, dt)\n\tlocal x = self.x + dt * speed\n\tif x > limit then\n\t\tself.state = 'done" + f + "'\n\t\tx = limit\n\tend\n\tself.x = x\n"
				+ "\tfor i, v in ipairs(self.list) do\n\t\tself.sum = (self.sum or 0) + v\n\tend\n\treturn self.x, self.state\nend\n\n");

		return b + "return M\n";
	}

	static readonly List<string> s_Parts = new List<string>();

	static IEnumerable<string> Build(string folder)
	{
		s_Script = new Script(CoreModules.Preset_SoftSandbox);
		s_Script.Globals["new_thing"] = (Func<Thing>)(() => new Thing());
		yield return "new Script";
		var modules = new Table(s_Script);

		for (int i = 0; i < 200; i++)
			modules[i + 1] = s_Script.DoString(Module(i), null, "module" + i);

		s_Script.Globals["modules"] = modules;
		yield return "200 scripts, " + Enumerable.Range(0, 200).Sum(i => Module(i).Length) / 1024 + " KB";

		foreach (DynValue part in s_Script.DoString(File.ReadAllText(Path.Combine(folder, "game.lua"))).Table.Values.ToList())
		{
			s_Script.Call(part.Table[2]);
			yield return part.Table.Get(1).String;
		}
	}

	static void Heap(string folder)
	{
		double last, best;
		Collect(out last);
		long bytes = Used();
		Console.WriteLine("{0,-26}\t{1,8:F2} ms\t{2,8} KB", "before", last, bytes / 1024);

		foreach (string part in Build(folder))
		{
			Collect(out best);
			long now = Used();
			Console.WriteLine("{0,-26}\t{1,8:F2} ms\t{2,8} KB", part, best - last, (now - bytes) / 1024);
			last = best;
			bytes = now;
		}

		Console.WriteLine("{0,-26}\t{1,8:F2} ms\t{2,8} KB", "all", last, bytes / 1024);
	}

#if ENABLE_IL2CPP
	// The collector's steps while the game writes to its heap: as Unity does, a frame asks for steps until its slice is used up.
	// The frame of Lua allocates nothing, so all the work of the collector is in the steps.
	static void Frames(string folder, int collections)
	{
		foreach (string part in Build(folder)) { }
		Closure frame = s_Script.DoString(@"
			local items, objects = held.items, held.objects
			local at = 0
			return function(writes)
				for i = 1, writes do
					at = at % #items + 1
					local item = items[at]
					item.name = item.kind
					item.level = item.level + 1
					objects[at % #objects + 1].x = at
				end
			end").Function;
		const double Slice = 3;

		foreach (int writes in new[] { 0, 100, 1000, 5000 })
		{
			frame.Call(writes);
			GC.Collect();
			GC.Collect();
			// Most collections of the incremental mode look only at what is new or was written to. One that starts from
			// the roots again takes much longer: those are counted here, from 1 ms.
			List<double> steps = new List<double>(), last = new List<double>(), totals = new List<double>(), small = new List<double>();
			double longest = 0;

			for (int c = 0; c < collections; c++)
			{
				il2cpp_gc_start_incremental_collection();
				var own = new List<double>();
				bool more = true;

				while (more)
				{
					frame.Call(writes);
					double used = 0;

					while (more && used < Slice)
					{
						long t = Stopwatch.GetTimestamp();
						more = il2cpp_gc_collect_a_little() != 0;
						own.Add(Ms(Stopwatch.GetTimestamp() - t));
						used += own[own.Count - 1];
					}

					longest = Math.Max(longest, used);
				}

				double total = own.Sum();
				if (total < 1) { small.Add(total); continue; }
				totals.Add(total);
				last.Add(own[own.Count - 1]);
				own.RemoveAt(own.Count - 1);
				steps.Add(own.Max());
			}

			Console.WriteLine("writes to {0,4} items\tincremental {1}\tsmall collections {2}, {3:F2} ms\tfull {4}, {5:F2} ms\tlast step of a full one: median {6:F2}, longest {7:F2} ms\tlongest other step {8:F2} ms\tlongest in a frame {9:F2} ms",
				writes, il2cpp_gc_is_incremental(), small.Count, small.Count == 0 ? 0 : Median(small), totals.Count, totals.Count == 0 ? 0 : Median(totals),
				last.Count == 0 ? 0 : Median(last), last.Count == 0 ? 0 : last.Max(), steps.Count == 0 ? 0 : steps.Max(), longest);
		}
	}

	static double Median(List<double> list) { list.Sort(); return list[list.Count / 2]; }
#endif

	static int Main(string[] args)
	{
		MoonSharp.Generated.GeneratedUserData.RegisterAll();
		string mode = args[1];

		if (mode == "kinds") Kinds(args.Length > 2 ? int.Parse(args[2]) : 100000);
		else if (mode == "heap") Heap(args[0]);
#if ENABLE_IL2CPP
		else if (mode == "frames") Frames(args[0], args.Length > 2 ? int.Parse(args[2]) : 600);
#else
		else if (mode == "census") Census(args[0], args.Length > 2 ? args[2] : null);
#endif
		else return 1;

		return 0;
	}
}
