using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using MoonSharp.Interpreter;

// ops time <ops.lua> <filter> <repetitions> <scale>   times every case
// ops count <ops.lua> <filter> <scale>                under callgrind: one dump of counts per case
static class Program
{
	struct TimeSpec { public long Seconds, Nanoseconds; }

	[DllImport("libc")] static extern int clock_gettime(int clock, out TimeSpec time);
	[DllImport("cg")] static extern void cg_zero();
	[DllImport("cg")] static extern void cg_dump(string label);

	static readonly bool s_Mono = Type.GetType("Mono.Runtime") != null;

	static void Main(string[] args)
	{
		// LUA_VERSION=5.5 runs the loops as Lua 5.5, in a build that has ScriptOptions.LanguageVersion.
		var version = typeof(ScriptOptions).GetProperty("LanguageVersion");

		if (Environment.GetEnvironmentVariable("LUA_VERSION") == "5.5" && version != null)
			version.SetValue(Script.DefaultOptions, Enum.ToObject(version.PropertyType, 55));

		Script script = new Script(CoreModules.Preset_Complete);
		Table arg = new Table(script);
		script.Globals["arg"] = arg;
		arg[1] = args[2];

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
			((Table)script.Globals["os"])["clock"] = (Func<double>)(() =>
			{
				TimeSpec t;
				clock_gettime(3, out t);
				return t.Seconds + t.Nanoseconds * 1e-9;
			});

			script.Globals["WARM"] = (Action<Closure, double>)((f, n) =>
			{
				// 30 calls and a pause bring a method to the next compilation tier of .NET. Fewer calls leave the
				// methods around the instruction loop, which a host enters all the time, in the first tier.
				for (int round = 0; round < (s_Mono ? 1 : 3); round++)
				{
					for (int i = 0; i < 40; i++)
						f.Call(Math.Max(1, Math.Floor(n / 10)));

					if (!s_Mono)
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
