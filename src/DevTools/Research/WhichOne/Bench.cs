// The numbers of docs/choosing.md: the nine game programs of VmLoops/ops.lua, calls between C# and Lua, and the
// managed memory that each call allocates. One file for both libraries, each built as IL2CPP code by the script of its
// own repository (README.md). xlua-ng's script defines UNITY_64, this repository's does not.
//
// Environment: BENCH_OPS the path of ops.lua, BENCH_LUA Lua code to run first (for example "jit.off()").
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
#if UNITY_64
using XLua;
#else
using MoonSharp.Interpreter;

[assembly: MoonSharpUserDataTypes(typeof(AddFunction), typeof(UnitFunction), typeof(TextFunction), typeof(ClockFunction), typeof(LoopFunction))]
#endif

#if UNITY_64
[GCOptimize]
[LuaCallCSharp]
#else
[MoonSharpUserData]
#endif
public struct Vec
{
	public float x, y, z;
	public Vec(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
}

#if UNITY_64
[LuaCallCSharp]
#else
[MoonSharpUserData]
#endif
public class Unit
{
	public int Hp { get; set; }
	public int Add(int a, int b) { return a + b; }
	public string Say(string text) { return text; }
	public Vec Move(Vec by) { return new Vec(by.x + 1, by.y, by.z); }
}

#if UNITY_64
[CSharpCallLua]
#endif
public delegate int AddFunction(int a, int b);
#if UNITY_64
[CSharpCallLua]
#endif
public delegate int UnitFunction(Unit unit);
#if UNITY_64
[CSharpCallLua]
#endif
public delegate string TextFunction(string text);
#if UNITY_64
[CSharpCallLua]
#endif
public delegate double ClockFunction();
#if UNITY_64
[CSharpCallLua]
#endif
public delegate void LoopFunction(int count);

static class Game
{
	const int Count = 20000, Rounds = 15;

	[DllImport("__Internal")] static extern void il2cpp_gc_disable();
	[DllImport("__Internal")] static extern void il2cpp_gc_enable();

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

	public static void Run()
	{
		var unit = new Unit();
		string before = Environment.GetEnvironmentVariable("BENCH_LUA") ?? "";
		string ops = File.ReadAllText(Environment.GetEnvironmentVariable("BENCH_OPS"));
		ClockFunction clock = () => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

#if UNITY_64
		var env = new LuaEnv();
		env.DoString(before);
		env.Global.Set("u", unit);
		env.Global.Set("v", new Vec(1, 2, 3));
		env.Global.Set("clock", clock);
		env.DoString(Setup);
		var table = env.Global.Get<LuaTable>("t");
		var add = env.Global.Get<AddFunction>("add");
		var hp = env.Global.Get<UnitFunction>("hp");
		var text = env.Global.Get<TextFunction>("text");
		Func<string, LoopFunction> loop = name => env.Global.Get<LoopFunction>(name);
		Func<int> read = () => table.Get<string, int>("x");
		Action<string> run = code => env.DoString(code, "@ops.lua");
#else
		MoonSharp.Generated.GeneratedUserData.RegisterAll();
		Script.DefaultOptions.DebugPrint = Console.WriteLine;
		var env = new Script(CoreModules.Preset_Complete);
		env.DoString(before);
		env.Globals["u"] = unit;
		env.Globals["v"] = new Vec(1, 2, 3);
		env.Globals["clock"] = clock;
		env.DoString(Setup);
		var table = env.Globals.Get("t").Table;
		var add = env.Globals.Get("add").Function.ToDelegate<AddFunction>();
		var hp = env.Globals.Get("hp").Function.ToDelegate<UnitFunction>();
		var text = env.Globals.Get("text").Function.ToDelegate<TextFunction>();
		Func<string, LoopFunction> loop = name => env.Globals.Get(name).Function.ToDelegate<LoopFunction>();
		Func<int> read = () => (int)table.Get("x").Number;
		Action<string> run = code => env.DoString(code, null, "ops.lua");
#endif
		run("os.clock = clock arg = { 'game_', 15, 2 }");
		run(ops);

		foreach (string name in new[] { "call_method", "read_property", "write_property", "call_string", "call_struct" })
			Time(name, loop(name));
		Time("csharp_calls_numbers", n => { for (int i = 0; i < n; i++) add(i, 2); });
		Time("csharp_calls_object", n => { for (int i = 0; i < n; i++) hp(unit); });
		Time("csharp_calls_string", n => { for (int i = 0; i < n; i++) text("hello world"); });
		Time("csharp_reads_field", n => { for (int i = 0; i < n; i++) read(); });
	}

	// The best time per call, the collector's work included, and the bytes per call that the managed heap grows by
	// while the collector is off.
	static void Time(string name, LoopFunction f)
	{
		f(Count);
		double best = double.MaxValue;
		for (int i = 0; i < Rounds; i++)
		{
			long start = Stopwatch.GetTimestamp();
			f(Count);
			best = Math.Min(best, (Stopwatch.GetTimestamp() - start) * 1e9 / Stopwatch.Frequency / Count);
		}
		// No collection between the rounds: after one, new objects fill the holes in old blocks, and the heap does not grow.
		var bytes = new double[Rounds];
		GC.Collect();
		il2cpp_gc_disable();
		for (int i = 0; i < Rounds; i++)
		{
			long before = GC.GetTotalMemory(false);
			f(Count);
			bytes[i] = (GC.GetTotalMemory(false) - before) / (double)Count;
		}
		il2cpp_gc_enable();
		Array.Sort(bytes);
		Console.WriteLine(name + "\t" + best.ToString("F1") + "\t" + bytes[Rounds / 2].ToString("F1"));
	}

#if !UNITY_64
	static void Main() { Run(); }
#endif
}
