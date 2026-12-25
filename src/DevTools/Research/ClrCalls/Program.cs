using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using MoonSharp.Interpreter;

// calls time <calls.lua> <mode> <filter> <repetitions> <scale>   times every case and counts the bytes it allocates
// calls count <calls.lua> <mode> <filter> <scale>                under callgrind (count.sh) or stepped through (steps.sh)
// The mode is LazyOptimized, Preoptimized, Reflection or Generated.
static class Program
{
	struct TimeSpec { public long Seconds, Nanoseconds; }

#if ENABLE_IL2CPP
	[DllImport("__Internal")] static extern void il2cpp_gc_disable();
	[DllImport("__Internal")] static extern void il2cpp_gc_enable();
	[DllImport("__Internal")] static extern long il2cpp_gc_get_used_size();
#endif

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

	// The CPU time of this thread: other programs on the machine disturb it less than the wall clock.
	static double Now()
	{
		TimeSpec t;
		clock_gettime(s_ThreadClock, out t);
		return t.Seconds + t.Nanoseconds * 1e-9;
	}

	static void Main(string[] args)
	{
		// REGISTER_VM=1 or 0: with register code or without, on builds that have it.
		if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("REGISTER_VM")))
			(typeof(ScriptOptions).GetProperty("RegisterVm") ?? throw new Exception("this build has no register code")).SetValue(Script.DefaultOptions, Environment.GetEnvironmentVariable("REGISTER_VM") == "1", null);

		string mode = args[2], filter = args[3];
		// As Lua 5.2 unless LUA_VERSION=5.5, so that the numbers of two builds compare (as ../VmLoops).
		var version = typeof(ScriptOptions).GetProperty("LanguageVersion");

		if (version != null)
			version.SetValue(Script.DefaultOptions, Enum.ToObject(version.PropertyType, Environment.GetEnvironmentVariable("LUA_VERSION") == "5.5" ? 55 : 52), null);

		// REGISTER_VM=1 or 0: with register code or without, on builds that have it.
		if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("REGISTER_VM")))
			typeof(ScriptOptions).GetProperty("RegisterVm")?.SetValue(Script.DefaultOptions, Environment.GetEnvironmentVariable("REGISTER_VM") == "1", null);

		if (mode == "Generated")
			MoonSharp.Generated.GeneratedUserData.RegisterAll();
		else
			foreach (Type t in new[] { typeof(Kind), typeof(Vec), typeof(Item), typeof(Obj), typeof(Host), typeof(List<double>), typeof(Dictionary<string, double>) })
				UserData.RegisterType(t, (InteropAccessMode)Enum.Parse(typeof(InteropAccessMode), mode));

		UserData.RegisterType<double[]>(mode == "Reflection" ? InteropAccessMode.Reflection : InteropAccessMode.LazyOptimized);
		UserData.RegisterExtensionType(typeof(ObjExtensions), mode == "Reflection" ? InteropAccessMode.Reflection : InteropAccessMode.LazyOptimized);

#if NETCOREAPP
		// NativeAOT cannot make the generic method for a delegate of numbers at run time, IL2CPP can.
		if (mode == "Reflection" && !s_Tiers)
		{
			UserData.RegisterDelegateType<Func<double, double, double>>(f => (a, b) => f.Call<double, double, double>(a, b));
			UserData.RegisterDelegateType<Action<float>>(f => a => f.Call<float, DynValue>(a));
			UserData.RegisterDelegateType<Action<Table, float>>(f => (a, b) => f.Call<Table, float, DynValue>(a, b));
			UserData.RegisterDelegateType<Action<int, float, string>>(f => (a, b, c) => f.Call<int, float, string, DynValue>(a, b, c));
			UserData.RegisterDelegateType<OnHit>(f => (a, b, c) => f.Call<int, float, string, int>(a, b, c));
			UserData.RegisterDelegateType<TwoInts>(f => (a, b) => f.Call<int, int, int>(a, b));
			UserData.RegisterDelegateType<OneObject>(f => a => f.Call<Obj, int>(a));
		}
#endif

		Script script = new Script(CoreModules.Preset_Complete);
		Table g = script.Globals;
		g["o"] = new Obj();
		g["item"] = new Item();
		g["host"] = new Host();
		g["v"] = new Vec(1, 2, 3);
		g["w"] = new Vec(4, 5, 6);
		g["list"] = new List<double> { 1, 2, 3 };
		g["dict"] = new Dictionary<string, double> { { "a", 1 } };
		g["array"] = new double[] { 1, 2, 3 };
		g["Obj"] = typeof(Obj);
		g["Vec"] = typeof(Vec);
		g["Kind"] = typeof(Kind);
		g["add"] = (Func<double, double, double>)((a, b) => a + b);
		g["say"] = (Action<string>)(s => { });
		g["native"] = (Func<ScriptExecutionContext, CallbackArguments, DynValue>)((c, a) => DynValue.Nil);

		var cases = new List<KeyValuePair<string, KeyValuePair<double, Action<double>>>>();
		Action<string, double, Action<double>> add = (name, n, f) =>
		{
			bool selected = filter == "";
			foreach (string part in filter.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
				selected |= name.StartsWith(part);
			if (selected || name == "empty_loop")
				cases.Add(new KeyValuePair<string, KeyValuePair<double, Action<double>>>(name, new KeyValuePair<double, Action<double>>(n, f)));
		};
		g["case"] = (Action<string, double, Closure>)((name, n, f) => add(name, n, count => f.Call(count)));
		script.DoString(File.ReadAllText(args[1]));
		HostCalls(script, add);

		if (args[0] == "count")
		{
			double scale = double.Parse(args[4]);

			if (Environment.GetEnvironmentVariable("DOTNET_TieredCompilation") == "1")
				Warm(cases, scale, 3000); // on one core the last tier takes longer

			// The first case twice: what the runtime compiles or sets up once is in the first count.
			cases.Insert(0, new KeyValuePair<string, KeyValuePair<double, Action<double>>>("start", cases[0].Value));

			cg_dump("start 1"); // compiles the call

			foreach (var c in cases)
			{
				double n = Math.Max(1, Math.Floor(c.Value.Key * scale));
				c.Value.Value(Math.Max(1, Math.Floor(n / 4)));
				c.Value.Value(n);
				string label = c.Key + " " + n;
				cg_zero();
				c.Value.Value(n);
				cg_dump(label);
			}

			return;
		}

		int repetitions = int.Parse(args[4]);
		double timeScale = double.Parse(args[5]);

		Warm(cases, timeScale, 200);

		foreach (var c in cases)
		{
			double n = Math.Max(1, Math.Floor(c.Value.Key * timeScale)), best = double.MaxValue;

			for (int i = 0; i < repetitions; i++)
			{
				double start = Now();
				c.Value.Value(n);
				best = Math.Min(best, Now() - start);
			}

			Console.WriteLine(c.Key + "\t" + (best * 1e9 / n).ToString("F1") + "\t" + Bytes(c.Value.Value, n).ToString("F1"));
		}
	}

	// 30 calls and a pause bring a method to the next compilation tier of .NET.
	static void Warm(List<KeyValuePair<string, KeyValuePair<double, Action<double>>>> cases, double scale, int pause)
	{
		for (int round = 0; round < (s_Tiers ? 3 : 1); round++)
		{
			foreach (var c in cases)
				for (int i = 0; i < 40; i++)
					c.Value.Value(Math.Max(1, Math.Floor(c.Value.Key * scale / 20)));

			Thread.Sleep(s_Tiers ? pause : 0);
		}
	}

	// The host's own calls, each the outermost one: Update, OnHit, OnClick.
	static void HostCalls(Script script, Action<string, double, Action<double>> add)
	{
		script.DoString(@"function nothing() end function update(dt) end function step(self, dt) end
			function same(a) return a end function sum(a, b) return a + b end function hit(o) return 5 end
			function shot(damage, distance, weapon) end function damage(damage, distance, weapon) return damage end");
		DynValue nothing = script.Globals.Get("nothing"), same = script.Globals.Get("same"), sum = script.Globals.Get("sum"), hit = script.Globals.Get("hit");
		DynValue one = DynValue.NewNumber(1.5), two = DynValue.NewNumber(2.5);
		Table self = new Table(script);
		Obj o = new Obj();
		Action click = nothing.Function.ToDelegate<Action>();
		Action<float> update = script.Globals.Get("update").Function.ToDelegate<Action<float>>();
		Action<Table, float> step = script.Globals.Get("step").Function.ToDelegate<Action<Table, float>>();
		TwoInts twoInts = sum.Function.ToDelegate<TwoInts>();
		OneObject oneObject = hit.Function.ToDelegate<OneObject>();
		Func<string, string> text = same.Function.ToDelegate<Func<string, string>>();

		Action<int, float, string> shot = script.Globals.Get("shot").Function.ToDelegate<Action<int, float, string>>();
		OnHit damage = script.Globals.Get("damage").Function.ToDelegate<OnHit>();

		add("host_call0", 20000, n => { for (int i = 0; i < n; i++) script.Call(nothing); });
		add("host_call1", 20000, n => { for (int i = 0; i < n; i++) script.Call(same, 1.5); });
		add("host_call2", 20000, n => { for (int i = 0; i < n; i++) script.Call(sum, 1.5, 2.5); });
		add("host_dyn2", 20000, n => { for (int i = 0; i < n; i++) script.Call(sum, one, two); });
		add("host_call_object", 20000, n => { for (int i = 0; i < n; i++) script.Call(hit, o); });
		add("host_typed1", 20000, n => { for (int i = 0; i < n; i++) same.Function.Call<double, double>(1.5); });
		add("host_typed2", 20000, n => { for (int i = 0; i < n; i++) sum.Function.Call<double, double, double>(1.5, 2.5); });
		add("host_action0", 20000, n => { for (int i = 0; i < n; i++) click(); });
		add("host_action1", 20000, n => { for (int i = 0; i < n; i++) update(0.02f); });
		add("host_action_self", 20000, n => { for (int i = 0; i < n; i++) step(self, 0.02f); });
		add("host_func2", 20000, n => { for (int i = 0; i < n; i++) twoInts(i, 2); });
		add("host_action3", 20000, n => { for (int i = 0; i < n; i++) shot(i, 0.5f, "bow"); });
		add("host_func3", 20000, n => { for (int i = 0; i < n; i++) damage(i, 0.5f, "bow"); });
		add("host_func_object", 20000, n => { for (int i = 0; i < n; i++) oneObject(o); });
		add("host_func_string", 20000, n => { for (int i = 0; i < n; i++) text("hello"); });
	}

	static double Bytes(Action<double> f, double n)
	{
#if NETCOREAPP
		long before = GC.GetAllocatedBytesForCurrentThread();
		f(n);
		return (GC.GetAllocatedBytesForCurrentThread() - before) / n;
#elif ENABLE_IL2CPP
		// The collector counts what it hands out, which is a multiple of 16 bytes per object.
		il2cpp_gc_disable();
		long before = il2cpp_gc_get_used_size();
		f(n);
		long used = il2cpp_gc_get_used_size() - before;
		il2cpp_gc_enable();
		return used / n;
#else
		return 0;
#endif
	}
}
