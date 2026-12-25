// The border between C# and scripts: MoonSharp and this engine in one program, with the same class, as IL2CPP code (bench.sh). The rows are those
// of WhichOne/Bench.cs. Output: name, ns and bytes of MoonSharp, ns and bytes of JavaScript, the quotient of the times.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using JsEngine;
using MoonSharp.Interpreter;

[assembly: MoonSharpUserDataTypes(typeof(AddFunction), typeof(UnitFunction), typeof(TextFunction), typeof(LoopFunction))]

[MoonSharpUserData, JsExport]
public struct Vec
{
	public float x, y, z;
	public Vec(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
}

[MoonSharpUserData, JsExport]
public partial class Unit
{
	public int Hp { get; set; }
	public int Add(int a, int b) { return a + b; }
	public string Say(string text) { return text; }
	public List<int> Numbers { get; } = new List<int> { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };
	public int Sum(int[] all) { int sum = 0; foreach (int n in all) sum += n; return sum; }
	public Vec Move(Vec by) { return new Vec(by.x + 1, by.y, by.z); }
}

// The same without partial: the script's object is found in a table.
[JsExport]
public class Plain { public int Hp { get; set; } }

[JsExport] public delegate int AddFunction(int a, int b);
[JsExport] public delegate int UnitFunction(Unit unit);
[JsExport] public delegate int PlainFunction(Plain unit);
[JsExport] public delegate string TextFunction(string text);
[JsExport] public delegate void LoopFunction(int count);

static class Game
{
	const int Count = 20000, Rounds = 25;

	[DllImport("__Internal")] static extern void il2cpp_gc_disable();
	[DllImport("__Internal")] static extern void il2cpp_gc_enable();

	const string Lua = @"
		function add(a, b) return a + b end
		function hp(unit) return 5 end
		function text(s) return s end
		function empty_loop(n) for i = 1, n do end end
		function call_method(n) local u = u for i = 1, n do u:Add(i, 2) end end
		function read_property(n) local u, s = u for i = 1, n do s = u.Hp end end
		function write_property(n) local u = u for i = 1, n do u.Hp = i end end
		function call_string(n) local u = u for i = 1, n do u:Say('hello world') end end
		function call_struct(n) local u, v = u, v for i = 1, n do u:Move(v) end end
		function read_list(n) local u, s = u for i = 1, n do s = u.Numbers end end
		function pass_list(n) local u, l = u, {1, 2, 3, 4, 5, 6, 7, 8, 9, 10} for i = 1, n do u:Sum(l) end end
		function read_struct_field(n) local v, s = v for i = 1, n do s = v.x end end";

	const string JavaScript = @"
		add = function(a, b) { return a + b; };
		hp = function(unit) { return 5; };
		text = function(s) { return s; };
		empty_loop = function(n) { for (let i = 1; i <= n; i++) ; };
		call_method = function(n) { const t = u; for (let i = 1; i <= n; i++) t.add(i, 2); };
		read_property = function(n) { const t = u; let s; for (let i = 1; i <= n; i++) s = t.hp; };
		write_property = function(n) { const t = u; for (let i = 1; i <= n; i++) t.hp = i; };
		call_string = function(n) { const t = u; for (let i = 1; i <= n; i++) t.say('hello world'); };
		call_struct = function(n) { const t = u, v = new Vec(1, 2, 3); for (let i = 1; i <= n; i++) t.move(v); };
		call_struct_into = function(n) { const t = u, v = new Vec(1, 2, 3), o = new Vec(); for (let i = 1; i <= n; i++) t.move(v, o); };
		read_list = function(n) { const t = u; let s; for (let i = 1; i <= n; i++) s = t.numbers; };
		pass_list = function(n) { const t = u, l = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10]; for (let i = 1; i <= n; i++) t.sum(l); };
		read_struct_field = function(n) { const v = new Vec(1, 2, 3); let s; for (let i = 1; i <= n; i++) s = v.x; };";

	static void Main()
	{
		MoonSharp.Generated.GeneratedUserData.RegisterAll();
		var unit = new Unit();
		var plain = new Plain();
		var lua = new Script(CoreModules.Preset_Complete);
		lua.Globals["u"] = unit;
		lua.Globals["v"] = new Vec(1, 2, 3);
		lua.DoString(Lua);
		var js = new Engine();
		JsExports.AddTo(js);
		js.Global.Set("u", js.Export(unit));
		js.Run(JavaScript);

		Func<string, LoopFunction> ofLua = name => lua.Globals.Get(name).Function.ToDelegate<LoopFunction>();
		Func<string, LoopFunction> ofJs = name => js.Global.Get(name).To<LoopFunction>();

		foreach (string name in new[] { "empty_loop", "call_method", "read_property", "write_property", "call_string", "call_struct", "read_struct_field", "read_list", "pass_list" })
			Row(name, ofLua(name), ofJs(name));

		Row("call_struct_into", ofLua("call_struct"), ofJs("call_struct_into"));

		var add = lua.Globals.Get("add").Function.ToDelegate<AddFunction>();
		var hp = lua.Globals.Get("hp").Function.ToDelegate<UnitFunction>();
		var text = lua.Globals.Get("text").Function.ToDelegate<TextFunction>();
		var jsAdd = js.Global.Get("add").To<AddFunction>();
		var jsHp = js.Global.Get("hp").To<UnitFunction>();
		var jsPlain = js.Global.Get("hp").To<PlainFunction>();
		var jsText = js.Global.Get("text").To<TextFunction>();
		Row("csharp_calls_numbers", n => { for (int i = 0; i < n; i++) add(i, 2); }, n => { for (int i = 0; i < n; i++) jsAdd(i, 2); });
		Row("csharp_calls_object", n => { for (int i = 0; i < n; i++) hp(unit); }, n => { for (int i = 0; i < n; i++) jsHp(unit); });
		Row("csharp_calls_object_not_partial", n => { for (int i = 0; i < n; i++) hp(unit); }, n => { for (int i = 0; i < n; i++) jsPlain(plain); });
		Row("csharp_calls_string", n => { for (int i = 0; i < n; i++) text("hello world"); }, n => { for (int i = 0; i < n; i++) jsText("hello world"); });
	}

	// The best round counts; the two take turns.
	static void Row(string name, LoopFunction lua, LoopFunction js)
	{
		double l = double.MaxValue, j = double.MaxValue;

		for (int r = 0; r <= Rounds; r++)
		{
			double a = Time(lua), b = Time(js);

			if (r > 0)
			{
				l = Math.Min(l, a);
				j = Math.Min(j, b);
			}
		}

		Console.WriteLine(name + "\t" + l.ToString("F1") + "\t" + Bytes(lua).ToString("F0") + "\t" + j.ToString("F1") + "\t" + Bytes(js).ToString("F0") + "\t" + (j / l).ToString("F2"));
	}

	static double Time(LoopFunction f)
	{
		long start = Stopwatch.GetTimestamp();
		f(Count);
		return (Stopwatch.GetTimestamp() - start) * 1e9 / Stopwatch.Frequency / Count;
	}

	static double Bytes(LoopFunction f)
	{
		var bytes = new double[5];
		GC.Collect();
		il2cpp_gc_disable();

		for (int k = 0; k < bytes.Length; k++)
		{
			long before = GC.GetTotalMemory(false);
			f(Count);
			bytes[k] = (GC.GetTotalMemory(false) - before) / (double)Count;
		}

		il2cpp_gc_enable();
		Array.Sort(bytes);
		return bytes[bytes.Length / 2];
	}
}
