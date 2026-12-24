using System;
using System.Diagnostics;
using MoonSharp.Interpreter;

// sizes: what Script.MeasureMemory counts against the growth of the managed heap, and the time of one measurement.
// cost: the CPU time of a script with Script.MemoryLimit set over the time without it, by the memory the script holds.
class Program
{
	static double CpuMilliseconds()
	{
		return Process.GetCurrentProcess().TotalProcessorTime.TotalMilliseconds;
	}

	static void Main(string[] args)
	{
		if (args[0] == "sizes")
			Sizes();
		else
			Cost(int.Parse(args[1]));
	}

	static void Sizes()
	{
		Script script = new Script(CoreModules.Preset_Complete);
		Console.WriteLine("{0,-30} {1,8} {2,8} {3,6} {4,8}", "held", "heap MB", "measured", "ratio", "ms");

		foreach (string line in new[] {
			"100,000 tables {x,y,name}|for i=1,100000 do keep[i]={x=i,y=2,name='a'} end",
			"array of 1,000,000 numbers|for i=1,1000000 do keep[i]=i+0.5 end",
			"one string 1,000,000 times|for i=1,1000000 do keep[i]='grass' end",
			"200,000 strings|for i=1,200000 do keep[i]='item '..i end",
			"100,000 string keys|for i=1,100000 do keep['k'..i]=i end",
			"100,000 closures|for i=1,100000 do keep[i]=function() return i end end",
			"5,000 suspended coroutines|for i=1,5000 do local c=coroutine.wrap(function(a) local b=a coroutine.yield() return b end) c(i) keep[i]=c end",
			"15,000 frames deep|local function r(n) if n==0 then coroutine.yield() else return 1+r(n-1) end end keep=coroutine.wrap(function() r(15000) end) keep()",
			"100,000 gmatch iterators|for i=1,100000 do keep[i]=string.gmatch('text'..i,'%a') end",
			"2,000 loaded chunks|for i=1,2000 do keep[i]=load('local a,b=1,2 local t={x=a,y=b} return function(n) if n>a then return t.x+n else return t.y*n end end') end",
		})
		{
			string[] parts = line.Split('|');
			script.DoString("keep = {}");
			long heap = GC.GetTotalMemory(true), measured = script.MeasureMemory();
			script.DoString(parts[1]);
			double heapGrowth = GC.GetTotalMemory(true) - heap, growth = script.MeasureMemory() - measured;

			for (int i = 0; i < 30; i++)
				script.MeasureMemory();

			double start = CpuMilliseconds();

			for (int i = 0; i < 20; i++)
				script.MeasureMemory();

			Console.WriteLine("{0,-30} {1,8:0.00} {2,8:0.00} {3,6:0.00} {4,8:0.0}", parts[0], heapGrowth / 1e6, growth / 1e6, growth / heapGrowth, (CpuMilliseconds() - start) / 20);
		}
	}

	const string Workloads = @"
		-- about 420 bytes per record
		function hold(bytes) held = {} for i = 1, bytes / 470 do held[i] = { x = i, y = 2, name = 'item ' .. i } end end
		-- nothing but new tables
		function garbage(n) for i = 1, n * 40 do local t = { x = i, y = 2, z = 3 } end end
		-- a tick of a game: 50 objects move, two of them make a table, one a text
		local objects = {}
		for i = 1, 50 do objects[i] = { x = i, y = i, vx = 1, vy = 0.5, hp = 100 } end
		local function move(o, dt)
			o.x = o.x + o.vx * dt
			o.y = o.y + o.vy * dt
			if o.x > 100 then o.x = 0 o.hp = math.max(0, o.hp - 1) end
		end
		function ticks(n)
			for i = 1, n do
				for j = 1, #objects do move(objects[j], 0.016) end
				local a, b = { x = i, y = 1 }, { x = 1, y = i }
				local s = 'hp ' .. objects[i % 50 + 1].hp
			end
		end";

	static void Cost(int rounds)
	{
		const long limit = 32 << 20;
		Console.WriteLine("time with a limit of 32 MB / time without, median of {0} rounds", rounds);
		Console.WriteLine("{0,-10} {1,10} {2,8} {3,8}", "workload", "held", "ratio", "ms");

		foreach (string workload in new[] { "garbage", "ticks" })
		foreach (double share in new[] { 0.02, 0.1, 0.25, 0.5, 0.75, 0.9 })
		{
			Script script = new Script(CoreModules.Preset_Complete);
			script.DoString(Workloads);
			script.Call(script.Globals["hold"], limit * share);
			object function = script.Globals[workload];
			int n = 50000;
			script.Call(function, n);
			double[] ratios = new double[rounds], times = new double[rounds];

			for (int r = 0; r < rounds; r++)
			{
				double[] t = new double[2];

				for (int k = 0; k < 2; k++)
				{
					int on = (r + k) % 2;
					script.MemoryLimit = on * limit;
					double start = CpuMilliseconds();
					script.Call(function, n);
					t[on] = CpuMilliseconds() - start;
				}

				times[r] = t[0];
				ratios[r] = t[1] / t[0];
			}

			Array.Sort(ratios);
			Array.Sort(times);
			Console.WriteLine("{0,-10} {1,9:0} % {2,8:0.00} {3,8:0}", workload, 100.0 * script.MeasureMemory() / limit, ratios[rounds / 2], times[rounds / 2]);
		}
	}
}
