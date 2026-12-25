using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using MoonSharp.Interpreter;

// ops time <ops.lua> <filter> <repetitions> <scale>   times every case
// ops count <ops.lua> <filter> <scale>                under callgrind: one dump of counts per case
// ops collect <ops.lua> <copies>                      a full collection while a Script holds that many loaded copies
// ops profiler <ops.lua> <filter>                     what a ScriptProfiler costs: on and off by turns in one process
// ops load <ops.lua> <repetitions>                    the time to load the file from source and from bytecode
// BALLAST=n: n more objects live in the heap (48 bytes each on IL2CPP), as the objects of a game do.
static class Program
{
	struct TimeSpec { public long Seconds, Nanoseconds; }

	[DllImport("libc")] static extern int clock_gettime(int clock, out TimeSpec time);
	[DllImport("cg")] static extern void cg_zero();
	[DllImport("cg")] static extern void cg_dump(string label);

	// CLOCK_THREAD_CPUTIME_ID
	static readonly int s_ThreadClock = RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? 16 : 3;

#if NETCOREAPP
	static readonly bool s_Tiers = System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeCompiled;
#else
	static readonly bool s_Tiers = false;
#endif

	static object[] s_Ballast;

	static double Now()
	{
		TimeSpec t;
		clock_gettime(s_ThreadClock, out t);
		return t.Seconds + t.Nanoseconds * 1e-9;
	}

	static void Collect(string text, int copies)
	{
		Script script = new Script(CoreModules.Preset_Complete);
		DynValue[] chunks = new DynValue[copies];

		for (int i = 0; i < copies; i++)
			chunks[i] = script.LoadString(text);

		double best = double.MaxValue;

		for (int i = 0; i < 40; i++)
		{
			double start = Now();
			GC.Collect();
			best = Math.Min(best, Now() - start);
		}

		Console.WriteLine("collection\t{0:F2} ms\t{1} KB live", best * 1e3, GC.GetTotalMemory(false) / 1024);
		GC.KeepAlive(chunks);
	}

	static void Load(string text, int repetitions)
	{
		MemoryStream dump = new MemoryStream();
		Script first = new Script(CoreModules.Preset_Complete);
		first.Dump(first.LoadString(text), dump);
		double source = double.MaxValue, bytecode = double.MaxValue;

		for (int i = 0; i < repetitions; i++)
		{
			Script script = new Script(CoreModules.Preset_Complete);
			double start = Now();
			script.LoadString(text);
			source = Math.Min(source, Now() - start);

			script = new Script(CoreModules.Preset_Complete);
			dump.Position = 0;
			start = Now();
			script.LoadStream(dump);
			bytecode = Math.Min(bytecode, Now() - start);
		}

		Console.WriteLine("source\t{0:F3} ms\nbytecode\t{1:F3} ms", source * 1e3, bytecode * 1e3);
	}

	// Off, on and off again by turns, with the same machine code: between two processes the tiers of .NET differ by more.
	static void Profiler(Script script, string text)
	{
		Type type = typeof(Script).Assembly.GetType("MoonSharp.Interpreter.Diagnostics.ScriptProfiler", true);
		object profiler = Activator.CreateInstance(type, script);
		var turn = (Action<bool>)Delegate.CreateDelegate(typeof(Action<bool>), profiler, type.GetProperty("Enabled").GetSetMethod());

		void Measure(string name, Action run)
		{
			const int rounds = 121;
			double[][] times = { new double[rounds], new double[rounds], new double[rounds] };
			double end = Now() + 0.6;

			for (int i = 0; Now() < end; i++)
			{
				turn(i % 2 == 1);
				run();

				if (s_Tiers && i < 200 && i % 20 == 0)
					Thread.Sleep(20);
			}

			for (int i = 0; i < 3 * rounds; i++)
			{
				int which = (i + i / 3) % 3;
				turn(which == 1);
				double start = Now();
				run();
				times[which][i / 3] = Now() - start;
			}

			turn(false);

			foreach (double[] t in times)
				Array.Sort(t);

			double off = times[0][rounds / 2];
			Console.WriteLine("{0,-16} off {1,8:F1} us  on/off {2:F3}  off/off {3:F3}", name, off * 1e6, times[1][rounds / 2] / off, times[2][rounds / 2] / off);
		}

		script.Globals["CASE"] = (Action<string, Closure, double>)((name, f, n) => Measure(name, () => f.Call(Math.Max(1, Math.Floor(n / 5)))));
		script.DoString(text);
		DynValue function = script.LoadString("local x = 0 for i = 1, 30 do x = x + i end");
		Measure("1000 host calls", () => { for (int i = 0; i < 1000; i++) script.Call(function); });
	}

	static void Main(string[] args)
	{
		// The loops run as Lua 5.2 unless LUA_VERSION=5.5, also in a build whose default is Lua 5.5, so that the
		// numbers of two builds compare. A build before ScriptOptions.LanguageVersion runs Lua 5.2 anyway.
		var version = typeof(ScriptOptions).GetProperty("LanguageVersion");

		if (version != null)
			version.SetValue(Script.DefaultOptions, Enum.ToObject(version.PropertyType, Environment.GetEnvironmentVariable("LUA_VERSION") == "5.5" ? 55 : 52));
		// REGISTER_VM=1 or 0: with register code or without, on builds that have it.
		if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("REGISTER_VM")))
			(typeof(ScriptOptions).GetProperty("RegisterVm") ?? throw new Exception("this build has no register code")).SetValue(Script.DefaultOptions, Environment.GetEnvironmentVariable("REGISTER_VM") == "1", null);

		for (int i = int.Parse(Environment.GetEnvironmentVariable("BALLAST") ?? "0"); i > 0; i--)
			s_Ballast = new object[] { s_Ballast, s_Ballast };

		if (args[0] == "collect") { Collect(File.ReadAllText(args[1]), int.Parse(args[2])); return; }
		if (args[0] == "load") { Load(File.ReadAllText(args[1]), int.Parse(args[2])); return; }

		Script script = new Script(CoreModules.Preset_Complete);
		Table arg = new Table(script);
		script.Globals["arg"] = arg;
		arg[1] = args[2];

		if (args[0] == "profiler") { Profiler(script, File.ReadAllText(args[1])); return; }

		if (args[0] == "count")
		{
			double scale = double.Parse(args[3]);

			// Compiles the two calls, so the first case does not count that.
			cg_zero();
			cg_dump("start 1");

			script.Globals["CASE"] = (Action<string, Closure, double>)((name, f, n) =>
			{
				n = Math.Max(1, Math.Floor(n * scale));
				f.Call(Math.Max(1, Math.Floor(n / 4)));
				f.Call(n);
				cg_zero();
				f.Call(n);
				cg_dump(name + " " + n);
			});
		}
		else
		{
			arg[2] = args[3];
			arg[3] = args[4];

			// The CPU time of this thread: other programs on the machine disturb it less than the wall clock.
			((Table)script.Globals["os"])["clock"] = (Func<double>)Now;

			script.Globals["WARM"] = (Action<Closure, double>)((f, n) =>
			{
				// 30 calls and a pause bring a method to the next compilation tier of .NET. Fewer calls leave the
				// methods around the instruction loop, which a host enters all the time, in the first tier.
				for (int round = 0; round < (s_Tiers ? 3 : 1); round++)
				{
					for (int i = 0; i < 40; i++)
						f.Call(Math.Max(1, Math.Floor(n / 10)));

					if (s_Tiers)
						Thread.Sleep(120);
				}

				f.Call(n);
			});

			script.Globals["BYTES"] = (Func<Closure, double, double>)((f, n) =>
			{
#if NETCOREAPP
				f.Call(n);
				long before = GC.GetAllocatedBytesForCurrentThread();
				f.Call(n);
				return GC.GetAllocatedBytesForCurrentThread() - before;
#else
				return 0;
#endif
			});
		}

		script.DoString(File.ReadAllText(args[1]));
	}
}
