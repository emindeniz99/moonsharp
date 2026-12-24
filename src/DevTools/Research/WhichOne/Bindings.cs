// What a type costs that has no generated bindings: the same members, once generated and once by reflection, in both
// libraries as IL2CPP code. Built as Bench.cs is (README.md).
using System;
using System.Diagnostics;
#if UNITY_64
using XLua;
#else
using MoonSharp.Interpreter;

[assembly: MoonSharpUserDataTypes(typeof(LoopFunction))]
#endif

#if UNITY_64
[LuaCallCSharp]
#else
[MoonSharpUserData]
#endif
public class Generated
{
	public int Hp { get; set; }
	public static int Zero() { return 0; }
	public int Add(int a, int b) { return a + b; }
	public string Say(string text) { return text; }
}

public class Plain
{
	public int Hp { get; set; }
	public static int Zero() { return 0; }
	public int Add(int a, int b) { return a + b; }
	public string Say(string text) { return text; }
}

#if UNITY_64
[CSharpCallLua]
#endif
public delegate void LoopFunction(int count);

static class Game
{
	const int Count = 20000, Rounds = 15;

	const string Loops = @"
		function empty(n) for i = 1, n do end end
		function static_method(n) local c = class for i = 1, n do c.Zero() end end
		function two_ints(n) local o = object for i = 1, n do o:Add(i, 2) end end
		function string_method(n) local o = object for i = 1, n do o:Say('hello world') end end
		function read_property(n) local o, x = object for i = 1, n do x = o.Hp end end
		function write_property(n) local o = object for i = 1, n do o.Hp = i end end";

	public static void Run()
	{
#if UNITY_64
		var env = new LuaEnv();
		Func<string, LoopFunction> loop = name => env.Global.Get<LoopFunction>(name);
		env.DoString("Generated, Plain = CS.Generated, CS.Plain");
		Action<string> run = code => env.DoString(code);
		env.Global.Set("generated", new Generated());
		env.Global.Set("plain", new Plain());
#else
		MoonSharp.Generated.GeneratedUserData.RegisterAll();
		UserData.RegisterType<Plain>();
		var env = new Script();
		Func<string, LoopFunction> loop = name => env.Globals.Get(name).Function.ToDelegate<LoopFunction>();
		env.Globals["Generated"] = typeof(Generated);
		env.Globals["Plain"] = typeof(Plain);
		env.Globals["generated"] = new Generated();
		env.Globals["plain"] = new Plain();
		Action<string> run = code => env.DoString(code);
#endif
		run(Loops);
		foreach (string kind in new[] { "Generated", "Plain" })
		{
			run("class, object = " + kind + ", " + kind.ToLowerInvariant());
			foreach (string name in new[] { "empty", "static_method", "two_ints", "string_method", "read_property", "write_property" })
				Console.WriteLine(name + "\t" + kind + "\t" + Best(loop(name)).ToString("F1"));
		}
	}

	// The best time per step, the loop and the collector's work included.
	static double Best(LoopFunction f)
	{
		double best = double.MaxValue;
		for (int i = 0; i <= Rounds; i++)
		{
			long start = Stopwatch.GetTimestamp();
			f(Count);
			best = Math.Min(best, (Stopwatch.GetTimestamp() - start) * 1e9 / Stopwatch.Frequency / Count);
		}
		return best;
	}

#if !UNITY_64
	static void Main() { Run(); }
#endif
}
