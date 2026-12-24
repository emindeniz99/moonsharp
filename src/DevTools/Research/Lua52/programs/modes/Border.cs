using System;
using System.Collections.Generic;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

/// <summary>
/// The C# side of the programs of border.py: members, operators, indexers, events and delegates whose results go to the
/// stack of the VM, and that call Lua first, now and then, so that the stack moves meanwhile.
/// </summary>
public sealed class Border
{
	/// <summary>What the C# functions of one program share: how often they were called, and the Lua function to call.</summary>
	public sealed class State
	{
		public DynValue Hook;
		public int Calls, Every = 3;

		public void Call(string name)
		{
			if (Hook != null && ++Calls % Every == 0)
				Hook.Function.Call(name, Calls);
		}
	}

	[MoonSharpHidden] public readonly State Shared;
	int m_N;
	string m_S = "s";
	DynValue m_V = DynValue.Nil;
	readonly List<int> m_List = new List<int> { 4, 5, 6 };

	[MoonSharpHidden] public Border(State shared, int n) { Shared = shared; m_N = n; }

	public int Field = 11;
	public event Action<int, string> Said;
	public event Func<double, double> Asked;

	public int N { get { Shared.Call("get N"); return m_N; } set { Shared.Call("set N"); m_N = value; } }
	public double D { get { Shared.Call("get D"); return m_N + .5; } }
	public bool Odd { get { Shared.Call("get Odd"); return (m_N & 1) != 0; } }
	public string S { get { Shared.Call("get S"); return m_S; } set { Shared.Call("set S"); m_S = value; } }
	public object O { get { Shared.Call("get O"); return (m_N & 3) == 0 ? null : (m_N & 3) == 1 ? (object)m_N : m_S; } }
	public DynValue V { get { Shared.Call("get V"); return m_V; } set { Shared.Call("set V"); m_V = value; } }
	public Border Next { get { Shared.Call("get Next"); return new Border(Shared, m_N + 1); } }
	public Border None { get { Shared.Call("get None"); return null; } }
	public List<int> List { get { Shared.Call("get List"); return m_List; } }
	public int Bad { get { Shared.Call("get Bad"); throw new ScriptRuntimeException("bad " + m_N); } }
	public int this[int k] { get { Shared.Call("get []"); return m_N * 10 + k; } set { Shared.Call("set []"); m_N = value + k; } }
	public int Length { get { Shared.Call("#"); return m_N; } }

	public int Add(int a, int b) { Shared.Call("Add"); return a + b + m_N; }
	public double Half(double a) { Shared.Call("Half"); return a / 2; }
	public string Text(string a, int times = 2) { Shared.Call("Text"); return a + times + m_S; }
	public void Do(DynValue f) { Shared.Call("Do"); if (f.Type == DataType.Function) f.Function.Call(m_N); }
	public DynValue Call(DynValue f, params DynValue[] args) { Shared.Call("Call"); if (f.Type != DataType.Function) return f; return f.Function.Call(args); }
	public DynValue Many(int n) { Shared.Call("Many"); var r = new DynValue[Math.Max(0, Math.Min(n, 300))]; for (int k = 0; k < r.Length; k++) r[k] = DynValue.NewNumber(k + 1); return DynValue.NewTuple(r); }
	public string Over(int a) { Shared.Call("Over i"); return "int " + a; }
	public string Over(string a) { Shared.Call("Over s"); return "string " + a; }
	public string Over(params object[] a) { Shared.Call("Over p"); return "params " + a.Length; }
	public bool Try(int a, out int half, ref string text) { Shared.Call("Try"); half = a / 2; text += a; return a % 2 == 0; }
	public long Long(long a) { Shared.Call("Long"); return a + 1; }
	public int Say(int n) { Shared.Call("Say"); if (Said != null) Said(n, "said"); return n; }
	public double Ask(double x) { Shared.Call("Ask"); return Asked != null ? Asked(x) : -1; }
	public int Each(Func<int, int> f, int n) { if (f == null) return 0; int sum = 0; for (int k = 0; k < Math.Min(n, 20); k++) sum += f(k); return sum; }
	public Border Self() { Shared.Call("Self"); return this; }

	public static Border operator +(Border a, int b) { Check(a); a.Shared.Call("+"); return new Border(a.Shared, a.m_N + b); }
	public static Border operator +(Border a, Border b) { Check(a); Check(b); a.Shared.Call("+ +"); return new Border(a.Shared, a.m_N + b.m_N); }
	public static int operator *(Border a, int b) { Check(a); a.Shared.Call("*"); return a.m_N * b; }
	public static Border operator -(Border a) { Check(a); a.Shared.Call("-"); return new Border(a.Shared, -a.m_N); }
	[MoonSharpUserDataMetamethod("__concat")] public static string Concat(object a, object b) { Border x = a as Border ?? b as Border; Check(x); return x.Joined(a, b); }
	[MoonSharpUserDataMetamethod("__lt")] public static bool Less(Border a, Border b) { Check(a); Check(b); a.Shared.Call("<"); return a.m_N < b.m_N; }
	[MoonSharpUserDataMetamethod("__le")] public static bool LessEqual(Border a, Border b) { Check(a); Check(b); a.Shared.Call("<="); return a.m_N <= b.m_N; }
	[MoonSharpUserDataMetamethod("__call")] public static int Called(Border a, int b) { Check(a); a.Shared.Call("()"); return a.m_N + b; }
	static void Check(Border a) { if (a is null) throw new ScriptRuntimeException("no object"); }
	string Joined(object a, object b) { Shared.Call(".."); return (a is Border ? "T" + m_N : a) + "|" + (b is Border ? "T" + m_N : b); }
	public override bool Equals(object o) { return o is Border b && b.m_N == m_N; }
	public override int GetHashCode() { return m_N; }
	public override string ToString() { return "T" + m_N; }

	/// <summary>Gives a program these names: obj, hook, and functions of each kind of delegate.</summary>
	[MoonSharpHidden] public static void AddTo(Table env)
	{
		Script script = env.OwnerScript;
		var state = new State();
		env["obj"] = (Func<int, Border>)(n => new Border(state, n));
		env["hook"] = DynValue.NewCallback((c, a) => { state.Hook = a[0].Type == DataType.Function ? a[0] : null; state.Every = Math.Max(1, a.AsInt(1, "hook")); state.Calls = 0; return DynValue.Void; });
		env["fi"] = (Func<int, int>)(x => { state.Call("fi"); return x + 1; });
		env["fd"] = (Func<double, double, double>)((x, y) => { state.Call("fd"); return x * y; });
		env["fs"] = (Func<string, string>)(x => { state.Call("fs"); return x + "!"; });
		env["fb"] = (Func<bool, bool>)(x => { state.Call("fb"); return !x; });
		env["fv"] = (Action<int>)(x => state.Call("fv"));
		env["nothing"] = DynValue.NewCallback((c, a) => { state.Call("nothing"); return DynValue.Void; });
		env["same"] = DynValue.NewCallback((c, a) => { state.Call("same"); return DynValue.NewTuple(a.GetArray()); });
		env["count"] = DynValue.NewCallback((c, a) => { state.Call("count"); return DynValue.NewNumber(a.Count); });
		env["last"] = DynValue.NewCallback((c, a) => { state.Call("last"); return a.Count == 0 ? DynValue.Nil : a[a.Count - 1]; });
		env["tail"] = DynValue.NewCallback((c, a) => { state.Call("tail"); if (a.Count == 0) return DynValue.Nil; return DynValue.NewTailCallReq(a[0], a.GetArray(1)); });
		env["fail"] = DynValue.NewCallback((c, a) => { state.Call("fail"); throw new ScriptRuntimeException(a.Count > 0 ? a[0].ToPrintString() : "failed"); });
	}
}
