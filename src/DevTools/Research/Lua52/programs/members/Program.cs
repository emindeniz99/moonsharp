using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MoonSharp.Interpreter;

[MoonSharpUserData]
public struct Vec
{
	public int X, Y;
	public Vec(int x, int y) { X = x; Y = y; }
	public static Vec operator +(Vec a, Vec b) { return new Vec(a.X + b.X, a.Y + b.Y); }
	public static Vec operator -(Vec a) { return new Vec(-a.X, -a.Y); }
	public static Vec operator *(Vec a, int k) { return new Vec(a.X * k, a.Y * k); }
	public int Dot(Vec o) { return X * o.X + Y * o.Y; }
	public override string ToString() { return "<" + X + "," + Y + ">"; }
}

[MoonSharpUserData]
public class Node
{
	readonly int[] m_Items = new int[10];
	public Node(int n) { N = n; S = "n" + n; }
	public int N { get; set; }
	public string S { get; set; }
	public bool B;
	public int Field;
	public Node Next { get; set; }
	public Vec P { get; set; }
	public Closure Hook { get; set; }
	public Func<int, int> Typed { get; set; }
	public event Action<int> Changed;
	public int Count { get { return N; } }
	public int this[int i] { get { return m_Items[Index(i)]; } set { m_Items[Index(i)] = value; } }
	static int Index(int i) { if (i < 0 || i > 9) throw new ScriptRuntimeException("bad index " + i); return i; }

	// Getters and setters that call Lua: functions of the program, which go deep, fail, and use this object again.
	public DynValue Asked { get { return Hook == null ? DynValue.Nil : Hook.Call(this, N).ToScalar(); } set { if (Hook != null) Hook.Call(this, value); } }
	public int Sent { get { return Typed == null ? -1 : Typed(N); } }
	public int Bad { get { throw new ScriptRuntimeException("bad get " + N); } set { throw new ScriptRuntimeException("bad set " + value); } }

	public int Add(int a, int b = 3) { return N + a * b; }
	public Node Self() { return this; }
	public Node With(int n) { N = n; return this; }
	public void Nothing() { }
	public string Over(string s) { return "string " + s; }
	public string Over(int i) { return "int " + i; }
	public string Over(Node n) { return "node " + (n == null ? "nil" : n.S); }
	public string Over(int i, string s) { return "both " + i + s; }
	public int Sum(params int[] all) { return all.Length * 1000 + all.Sum(); }
	public DynValue Many(int n) { return DynValue.NewTuple(Enumerable.Range(N, n).Select(i => DynValue.NewNumber(i)).ToArray()); }
	public bool TryGet(int i, out int value) { value = i + N; return i % 2 == 0; }
	public int Each(int n, Action<int> f) { for (int i = 0; i < n; i++) f(N + i); return n; }
	public int Map(int n, Func<int, int> f) { int s = 0; for (int i = 0; i < n; i++) s += f(i); return s; }
	public string Texts(Func<string, int, string> f) { return f(S, N) + f("z", 0); }
	public DynValue Pass(DynValue f, params object[] a) { return f.Function.Call(a); }
	public void Raise(int n) { if (Changed != null) Changed(n); }
	public int Total(List<int> list) { return list.Sum(); }
	public int Size(Table t) { return t.Length; }
	public Vec Make(int x, int y) { return new Vec(x, y); }
	public int Fail(int n) { throw new ScriptRuntimeException("bad call " + n); }
	public static int Twice(int n) { return 2 * n; }
	public override string ToString() { return "node " + N; }
}

/// <summary>
/// members PROGRAMS OUT [SEED]: runs the programs of members.py, whose objects are C# objects here and tables of members.lua
/// on Lua. OUT gets what they print. Each program runs with each way of access and again after runs that a limit ended, in
/// the same Script: the output has to stay the same. Environment: LUA_VERSION, REGISTER_VM.
/// </summary>
static class Members
{
	static StringBuilder s_Out;
	static int s_Left;

	static Script Create(InteropAccessMode mode, LuaVersion version, bool watched)
	{
		UserData.UnregisterType<Node>();
		UserData.UnregisterType<Vec>();
		UserData.RegisterType<Node>(mode);
		UserData.RegisterType<Vec>(mode);
		var script = new Script(CoreModules.Preset_Complete, version);
		script.Options.RegisterVm = Environment.GetEnvironmentVariable("REGISTER_VM") != "0";

		if (watched)
		{
			script.TimeLimitMs = 600000;
			new MoonSharp.Interpreter.Diagnostics.ScriptProfiler(script).Enabled = true;
		}

		Table g = script.Globals;
		g["P"] = DynValue.NewCallback((c, a) => { if (--s_Left < 0) throw new ScriptRuntimeException("bad: much"); s_Out.Append(string.Join(" ", Enumerable.Range(0, a.Count).Select(i => a[i].ToPrintString()))).Append('\n'); return DynValue.Void; });
		g["Node"] = (Func<int, Node>)(n => new Node(n));
		g["Static"] = typeof(Node);
		g["add"] = (Func<int, int, int>)((a, b) => a + b);
		g["join"] = (Func<string, string, string>)((a, b) => a + "+" + b);
		g["apply"] = (Func<Func<int, int>, int, int>)((f, n) => f(f(n)));
		g["same"] = (Func<Node, Node>)(n => n);
		g["nothing"] = (Action)(() => { });
		g["fail"] = (Func<int, int>)(n => { throw new ScriptRuntimeException("bad delegate " + n); });
		g["call"] = DynValue.NewCallback((c, a) => c.Call(a[0], a.GetArray(1)));
		g["tail"] = DynValue.NewCallback((c, a) => DynValue.NewTailCallReq(a[0], a.GetArray(1)));
		return script;
	}

	static string Run(Script script, string program)
	{
		s_Out = new StringBuilder();
		s_Left = 400;

		try
		{
			script.DoString(program, null, "c");
			s_Out.Append("END\n");
		}
		catch (ScriptInterruptedException) { s_Out.Append("STOPPED\n"); }
		catch (InterpreterException e) { s_Out.Append("ERROR ").Append(e.DecoratedMessage).Append('\n'); }
		catch (Exception e) { s_Out.Append("HOST ").Append(e).Append('\n'); }

		return s_Out.ToString();
	}

	static int Main(string[] args)
	{
		string[] programs = File.ReadAllText(args[0]).Split("\n--@@@\n");
		LuaVersion version = Environment.GetEnvironmentVariable("LUA_VERSION") == "5.2" ? LuaVersion.Lua52 : LuaVersion.Lua55;
		Script.DefaultOptions.LanguageVersion = version; // how P writes numbers
		var random = new Random(args.Length > 2 ? int.Parse(args[2]) : 1);
		var output = new StringBuilder();
		int findings = 0, runs = 0, stopped = 0, refused = 0;

		for (int i = 0; i < programs.Length; i++)
		{
			string first = null;

			foreach (InteropAccessMode mode in new[] { InteropAccessMode.Reflection, InteropAccessMode.LazyOptimized, InteropAccessMode.Preoptimized })
			{
				Script script = Create(mode, version, i % 3 == 1);

				for (int turn = 0; turn < 5; turn++)
				{
					long stopAt = random.Next(1, 3000), seen = 0;
					bool stop = turn == 1, memory = turn == 3;
					script.Options.InterruptHandler = stop ? n => ++seen >= stopAt / 1000 : (Func<long, bool>)null;
					script.MemoryLimit = memory ? script.MeasureMemory() + random.Next(1 << random.Next(8, 20)) : 0;
					string text = Run(script, programs[i]);
					script.MemoryLimit = 0;
					runs++;

					if (stop || memory)
					{
						if (text.Contains("STOPPED")) stopped++;
						if (text.Contains("not enough memory")) refused++;
						if (!text.Contains("\nHOST ") && !text.StartsWith("HOST ")) continue;
					}
					else if (first == null)
						output.Append('#').Append(i + 1).Append('\n').Append(first = text);
					else if (text == first)
						continue;
					else
						text = Difference(first, text);

					if (first != text && ++findings <= 5)
						Console.WriteLine("--- program {0}, {1}, turn {2}\n{3}", i + 1, mode, turn, text.Length > 1500 ? text.Substring(0, 1500) : text);
				}
			}
		}

		File.WriteAllText(args[1], output.ToString());
		Console.WriteLine("{0} programs, {1} runs, {2} stopped, {3} out of memory, {4} findings", programs.Length, runs, stopped, refused, findings);
		return findings == 0 ? 0 : 1;
	}

	static string Difference(string a, string b)
	{
		string[] x = a.Split('\n'), y = b.Split('\n');
		int k = 0;
		while (k < x.Length - 1 && k < y.Length - 1 && x[k] == y[k]) k++;
		return "line " + (k + 1) + "\n  first " + x[k] + "\n  now   " + y[k];
	}
}
