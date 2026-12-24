// One program for every engine: the engine is chosen at compile time by the file that defines Host (Host.*.cs).
//
//   app games FILE FILTER REPETITIONS SCALE   the loops of VmLoops/ops.lua: name, best and median ns per operation
//   app check FILE FILTER                     what each loop returns, to compare the engines with Lua 5.2
//   app calls REPETITIONS                     calls between C# and Lua: name, best and median ns per call
//   app create COUNT                          a state with its standard library: ms for the first, us and bytes for the next
//   app run FILE ARGUMENTS...                 runs a script
//
// Environment: LUA=52|53|54|55 the language, for engines with more than one. BYTES=1 adds the bytes per operation. WARM=1
// runs each loop for a while before it is timed, in PIECES (20) of 0.1 s with pauses, so that .NET's background compiler finishes.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
#if ENABLE_IL2CPP
using System.Runtime.InteropServices;
#endif

static class App
{
#if ENABLE_IL2CPP
	[DllImport("__Internal")] static extern void il2cpp_gc_disable();
	[DllImport("__Internal")] static extern void il2cpp_gc_enable();
	static void GcOff() { GC.Collect(); il2cpp_gc_disable(); }
	static void GcOn() { il2cpp_gc_enable(); }
	static double Bytes() { return GC.GetTotalMemory(false); }
#else
	static void GcOff() { }
	static void GcOn() { }
	static double Bytes() { return GC.GetAllocatedBytesForCurrentThread(); }
#endif

	// Nanoseconds for the timed loops. .NET: the time that this thread had a processor (Linux), so that another program on the
	// core does not count; run with DOTNET_gcConcurrent=0, the collector then works on this thread. IL2CPP: the clock.
#if ENABLE_IL2CPP
	static double Now() { return Stopwatch.GetTimestamp() * 1e9 / Stopwatch.Frequency; }
#else
	struct TimeSpec { public long Seconds, Nanoseconds; }
	[System.Runtime.InteropServices.DllImport("libc")] static extern int clock_gettime(int clock, out TimeSpec time);
	static double Now() { clock_gettime(3, out TimeSpec t); return t.Seconds * 1e9 + t.Nanoseconds; }
#endif

	static double Clock() { return Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency; }
	static bool Has(string name) { return Environment.GetEnvironmentVariable(name) == "1"; }

	// ops.lua gives its loops to CASE when there is one. C# then calls each loop, as a game calls a script every frame: on
	// .NET the interpreter's main method is entered often and gets its final code.
	const string Prelude = @"
		os = os or {}
		os.clock = host_clock
		arg = { '' }
		local list, f = {}, nil
		function CASE(name, g, n) list[#list + 1] = g host_case(n) end
		function bench_pick(i) f = list[i] end
		function bench_loop(n) f(n) end
		function bench_show(n)
			local function show(v) if type(v) == 'number' then return string.format('%.10g', v) elseif type(v) == 'table' then return 'table' end return tostring(v) end
			local ok, a = pcall(f, n)
			print(tostring(ok) .. '\t' .. show(a))
		end";

	static int Main(string[] args)
	{
		CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
		if (args.Length == 0)
			return 0; // the build script starts what it built

		if (args[0] == "create")
			return Create(int.Parse(args[1]));

		var host = new Host(Environment.GetEnvironmentVariable("LUA"));
		var sizes = new List<double>();
		host.Function("host_clock", x => Clock());
		host.Function("host_case", n => { sizes.Add(n); return 0; });
		if (args[0] == "calls")
			return Calls(host, int.Parse(args[1]));
		if (args[0] == "run")
		{
			string list = "arg = { ";
			for (int i = 2; i < args.Length; i++)
				list += "[==[" + args[i] + "]==], ";
			host.Run(list + "}", "arg");
			host.Run(File.ReadAllText(args[1]), "script");
			return 0;
		}

		string ops = File.ReadAllText(args[1]);
		var names = Regex.Matches(ops, "case\\(\"([a-z0-9_]+)\"");
		host.Run(Prelude, "prelude");
		host.Run(ops, "ops");
		if (names.Count != sizes.Count)
			throw new InvalidOperationException(names.Count + " names, " + sizes.Count + " loops");
		var pick = host.Loop("bench_pick");
		var loop = host.Loop(args[0] == "check" ? "bench_show" : "bench_loop");
		for (int i = 0; i < names.Count; i++)
		{
			string name = names[i].Groups[1].Value;
			if (!Wanted(name, args[2]))
				continue;
			pick(i + 1);
			if (args[0] == "check")
			{
				Console.Write(name + "\t");
				Console.Out.Flush();
				loop(Math.Max(1, (int)(sizes[i] / 20)));
				continue;
			}
			int count = Math.Max(1, (int)(sizes[i] * double.Parse(args[4], CultureInfo.InvariantCulture)));
			Time(name, loop, count, int.Parse(args[3]));
		}
		return 0;
	}

	// A comma between the parts of the filter; a part names a loop, or with a _ at its end all loops that begin so.
	static bool Wanted(string name, string filter)
	{
		if (filter == "")
			return true;
		foreach (string part in filter.Split(','))
			if (name == part || part.EndsWith("_") && name.StartsWith(part, StringComparison.Ordinal))
				return true;
		return false;
	}

	// ---- calls -----------------------------------------------------------------------------------------------------

	const int Count = 20000;

	// The same Lua code for every engine: u is an object of class Unit, v a struct (or what stands for it).
	const string Setup = @"
		t = { x = 7 }
		function add(a, b) return a + b end
		function hp(unit) return 5 end
		function text(s) return s end
		function call_method(n) local u = u for i = 1, n do u:Add(i, 2) end end
		function read_property(n) local u, s = u for i = 1, n do s = u.Hp end end
		function write_property(n) local u = u for i = 1, n do u.Hp = i end end
		function call_string(n) local u = u for i = 1, n do u:Say('hello world') end end
		function call_struct(n) local u, v = u, v for i = 1, n do u:Move(v) end end";

	static int Calls(Host host, int rounds)
	{
		host.SetupObjects();
		host.Run(Setup, "setup");
		host.FindFunctions();
		foreach (string name in new[] { "call_method", "read_property", "write_property", "call_string", "call_struct" })
		{
			Action<int> loop = host.Loop(name);
			Time(name, loop, Count, rounds);
		}
		Time("csharp_calls_numbers", host.CallNumbers, Count, rounds);
		Time("csharp_calls_object", host.CallObject, Count, rounds);
		Time("csharp_calls_string", host.CallString, Count, rounds);
		Time("csharp_reads_field", host.ReadField, Count, rounds);
		host.MoreCalls((name, f) => Time(name, f, Count, rounds));
		return 0;
	}

	// Prints the name, the best time per operation in ns, the median, and with BYTES=1 the bytes per operation.
	static void Time(string name, Action<int> f, int count, int rounds)
	{
		f(count);
		if (Has("WARM"))
			for (int k = 0; k < int.Parse(Environment.GetEnvironmentVariable("PIECES") ?? "20"); k++)
			{
				double t = Clock();
				do f(count); while (Clock() - t < 0.1);
				Thread.Sleep(50);
			}
		var times = new double[rounds];
		for (int i = 0; i < rounds; i++)
		{
			double start = Now();
			f(count);
			times[i] = (Now() - start) / count;
		}
		Array.Sort(times);
		string line = name + "\t" + times[0].ToString("F1") + "\t" + times[rounds / 2].ToString("F1");
		if (Has("BYTES"))
		{
			var bytes = new double[7];
			GcOff();
			for (int i = 0; i < bytes.Length; i++)
			{
				double before = Bytes();
				f(count);
				bytes[i] = (Bytes() - before) / count;
			}
			GcOn();
			Array.Sort(bytes);
			line += "\t" + bytes[bytes.Length / 2].ToString("F1");
		}
		Console.WriteLine(line);
	}

	// ---- creation --------------------------------------------------------------------------------------------------

	static object s_Keep;

	static int Create(int count)
	{
		string lua = Environment.GetEnvironmentVariable("LUA");
		double t = Clock();
		var first = new Host(lua);
		first.Run("return 1", "first");
		Console.WriteLine("first_state_ms\t" + ((Clock() - t) * 1e3).ToString("F2"));
		double best = double.MaxValue;
		for (int r = 0; r < 12; r++)
		{
			t = Clock();
			for (int i = 0; i < count; i++)
				s_Keep = new Host(lua);
			best = Math.Min(best, (Clock() - t) / count);
			if (Has("WARM"))
				Thread.Sleep(100);
		}
		GcOff();
		double b = Bytes();
		for (int i = 0; i < count; i++)
			s_Keep = new Host(lua);
		b = (Bytes() - b) / count;
		GcOn();
		Console.WriteLine("next_state_us\t" + (best * 1e6).ToString("F1"));
		Console.WriteLine("state_bytes\t" + b.ToString("F0"));
		return 0;
	}
}
