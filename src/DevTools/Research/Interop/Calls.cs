// Members that run scripts, keep or change their arguments, or throw, and arrays of many types. calls.py writes lines that use them.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Fz;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

[assembly: MoonSharpUserDataTypes(typeof(Calls.Ix), typeof(Calls.Iy), typeof(Calls.Iz), typeof(Calls.Is), typeof(Calls.Box), typeof(Calls.Mut), typeof(Calls.Thrower), typeof(Calls.BadStatic),
	typeof(Calls.OpA), typeof(Calls.OpB), typeof(Calls.OpC), typeof(Calls.OpS), typeof(Calls.CmpA), typeof(Calls.CmpB), typeof(Calls.CmpM), typeof(Calls.Str), typeof(Calls.Num), typeof(Calls.Host))]

namespace Calls
{
	public static class Hooks
	{
		[ThreadStatic] public static Closure Hook;
		[ThreadStatic] public static int Depth, Runs;

		/// <summary>Runs the script's hook(tag, ...), a few levels deep.</summary>
		public static DynValue Run(string tag, params object[] args)
		{
			G.Log(tag, args);
			if (Hook == null || Depth >= 4 || Runs++ > 60) return DynValue.Nil;
			Depth++;
			try { return Hook.Call(new object[] { tag }.Concat(args).ToArray()).ToScalar(); }
			finally { Depth--; G.Log("/" + tag, args); }
		}
	}

	/// <summary>Its conversion to a string runs the hook: in the middle of the conversion of the arguments of a call.</summary>
	public class Str { public int N; public Str(int n) { N = n; } public override string ToString() { DynValue r = Hooks.Run("str", N); return "str" + N + (r.IsNil() ? "" : r.ToPrintString()); } }

	/// <summary>One indexer.</summary>
	public class Ix
	{
		public double F; public string Name = "ix"; public Ix Next; public int[] Arr = { 1, 2, 3 };
		public double this[double k] { get { DynValue r = Hooks.Run("get", k); return r.Type == DataType.Number ? r.Number + k : F + k; } set { Hooks.Run("set", k, value); F = value + k; } }
	}
	/// <summary>Overloaded indexers, with several indices.</summary>
	public class Iy : Ix
	{
		public string Last;
		static string Cut(string s) { return s.Length > 40 ? s.Substring(0, 40) : s; }
		public string this[string a, string b] { get { Hooks.Run("get2", a, b); return a + b + Last; } set { Hooks.Run("set2", a, b, value); Last = Cut(a + b + value); } }
		public string this[string a] { get { Hooks.Run("gets", a); return a + Last; } set { Hooks.Run("sets", a, value); Last = Cut(a + value); } }
		public object this[bool b, params object[] rest] { get { Hooks.Run("getv", b, rest.Length); return rest.Length > 0 ? rest[rest.Length - 1] : b; } }
		public Iy this[Iy o] { get { Hooks.Run("geto", 1); return o; } }
	}
	/// <summary>Indexers that take what only a call has.</summary>
	public class Iz
	{
		public CallbackArguments Kept; public ScriptExecutionContext Context;
		public string this[ScriptExecutionContext c, CallbackArguments a, string k]
		{
			get { Kept = Kept ?? a; Context = Context ?? c; Hooks.Run("getz", k); return Show(a) + k + (c.GetScript() != null) + c.IsDynamicExecution; }
			set { Kept = a; Hooks.Run("setz", k, value); G.Log("a", Show(a), value); }
		}
		public string Keeps() { return Kept == null ? "none" : Show(Kept); }
		public DynValue Eval(string f, DynValue x) { return Context.Call(Context.GetScript().Globals.Get(f), x); }
		static string Show(CallbackArguments a) { return a.Count + ":" + string.Join(",", a.GetArray().Select(x => G.F(x)).ToArray()) + ";"; }
	}
	/// <summary>A struct with an indexer. Its getters do not change it: the optimized modes read a copy (docs/source-generator.md).</summary>
	public struct Is
	{
		public int N; public double D;
		public int this[int k] { get { return N + k; } set { Hooks.Run("sets", k, value); N = value - k; } }
		public int P { get { return N; } set { N = value; } }
		public double Q { get { return D + 1; } set { D = value * 2; } }
		public string R { get { return "r" + N; } set { N = value.Length; } }
	}

	/// <summary>Keeps and compares what it was given.</summary>
	public class Box
	{
		public object Kept; public IComparable Cmp; public IMut Mu; public List<object> All = new List<object>(); public DynValue Dyn; public ValueType Vt;
		public object Keep(object o) { object old = Kept; Kept = o; All.Add(o); return old; }
		public int KeepAll(params object[] o) { All.AddRange(o); return All.Count; }
		public string Types(object a, IComparable b = null, ValueType c = null, IConvertible d = null) { return G.S(a) + G.S(b) + G.S(c) + G.S(d); }
		public bool Eq(object a, object b) { return Equals(a, b); }
		public void RefObj(ref object o) { G.Log("ro", o); o = Kept; Kept = 9; }
		public void RefInt(ref int i, ref bool b, ref double d) { i++; b = !b; d++; }
		public void RefOpt(ref int i, int j = 5, bool b = true) { i += j; j++; b = !b; }
		public void OutInt(int x, out int i, out bool b) { i = x; b = false; i++; b = true; }
		public int ByVal(int i, bool b) { int r = b ? i : -i; i = 1000; b = !b; return r; }
		public int Opt(int i = 7, bool b = true, int j = 300) { int r = i + j + (b ? 1 : 0); i = j = 0; b = false; return r; }
		public int Sum(params int[] a) { int s = 0; for (int i = 0; i < a.Length; i++) { s += a[i]; a[i] = -1; } return s; }
		public int SumB(params bool[] a) { int s = 0; for (int i = 0; i < a.Length; i++) { s += a[i] ? 1 : 0; a[i] = !a[i]; } return s; }
		public int? Nul(int? a, bool? b) { int? r = b == true ? a : -a; a = 3; return r; }
		public void Many(int i, ref int j, int k, ref bool a, bool b) { j += i + k; a = a && b; }
	}
	public interface IMut { int Bump(); }
	public struct Mut : IMut
	{
		public int N; public Mut(int n) { N = n; } public int Bump() { return ++N; }
		public static int ByIface(IMut m) { m.Bump(); return m.Bump(); }
		public static int ByObj(object m) { return ((IMut)m).Bump(); }
		public static int ByVal(Mut m) { m.Bump(); return m.N; }
		public static int ByRef(ref Mut m) { return m.Bump(); }
		public static int ByDef(Mut m = default(Mut)) { return m.Bump(); }
		public static int ByNul(Mut? m) { return m.HasValue ? m.Value.Bump() : -1; }
	}

	/// <summary>Members that throw the n-th exception.</summary>
	public class Thrower
	{
		public Thrower() { }
		public Thrower(int n) { Throw(n); }
		public Thrower(int n, int m) { Throw(n + m); }
		static int Throw(int n)
		{
			switch (n)
			{
				case 0: throw new InvalidOperationException("inv");
				case 1: throw new ArgumentException("arg");
				case 2: throw new InvalidCastException("cast");
				case 3: throw new ScriptRuntimeException("script {0}", 3);
				case 4: throw new System.Reflection.TargetInvocationException("tie", new ScriptRuntimeException("in tie"));
				case 5: throw new ArgumentNullException("an");
				case 6: object o = null; return o.GetHashCode();
				case 7: int z = 0; return 1 / z;
				case 8: int[] one = { 1 }; return one[n];
				case 9: throw new FieldAccessException("fa");
				case 10: throw new System.Reflection.TargetException("te");
				case 11: throw new System.Reflection.TargetParameterCountException("tpc");
				case 12: throw new MethodAccessException("ma");
				case 13: throw new ScriptRuntimeException(new InvalidOperationException("wrapped"));
				case 14: return (int)Hooks.Run("throw", n).Number;
				case 15: throw new NullReferenceException("nre");
				case 16: throw new SyntaxErrorException2();
				case 17: throw new InvalidOperationException("outer", new ArgumentException("inner"));
				default: return n;
			}
		}
		class SyntaxErrorException2 : ScriptRuntimeException { public SyntaxErrorException2() : base("sub") { } }
		public int M(int n) { return Throw(n); }
		public void V(int n) { Throw(n); }
		public object O(object n) { return Throw(Convert.ToInt32(n)); }
		public static string S(int n, string s = "d") { return s + Throw(n); }
		public int Ov(int n) { return Throw(n); }
		public int Ov(string s, int n) { return Throw(n); }
		public int Re(ref int n) { return Throw(n); }
		public int Pa(params int[] n) { return Throw(n[0]); }
		public int Get; public static int SGet;
		public int PInt { get { return Throw(Get); } set { Throw(value); } }
		public string PStr { get { return "" + Throw(Get); } set { Throw(value.Length); } }
		public bool PBool { get { return Throw(Get) > 0; } set { Throw(value ? 1 : 3); } }
		public static double PSt { get { return Throw(SGet); } set { Throw((int)value); } }
		public static object PSo { get { return Throw(SGet); } set { Throw(Convert.ToInt32(value)); } }
		public int this[int n] { get { return Throw(n); } set { Throw(n + value); } }
		public int Length { get { return Throw(Get); } }
		public static int operator +(Thrower a, int n) { return Throw(n); }
		public static int operator +(int n, Thrower a) { return Throw(n); }
		public static Thrower operator -(Thrower a) { Throw(a.Get); return a; }
		public override bool Equals(object o) { Throw(Get); return true; }
		public override int GetHashCode() { return 1; }
		public override string ToString() { return "T" + Throw(Get); }
		public static explicit operator double(Thrower a) { return Throw(a.Get); }
		public event Action Ev { add { Throw(Get); } remove { Throw(Get); } }
		public IEnumerable<int> Items() { yield return 1; Throw(Get); yield return 2; }
	}
	public class BadStatic { static BadStatic() { throw new FormatException("x"); } public int Y; public static int F() { return 1; } public int M() { return Y; } }

	public class OpA
	{
		public int V; public OpA(int v) { V = v; }
		public static string operator +(OpA a, OpA b) { return "AA" + a.V + b.V + Hooks.Run("op", a.V, b.V).ToPrintString(); }
		public static string operator +(OpA a, OpC b) { return "AC" + a.V + b.V; }
		public static string operator +(OpA a, double b) { return "Ad" + a.V + b; }
		public static string operator -(double a, OpA b) { return "dA" + a + b.V; }
		public static OpA operator -(OpA a) { Hooks.Run("neg", a.V); return new OpA(-a.V); }
		public static bool operator *(OpA a, bool b) { return !b; }
		public static object operator %(object a, OpA b) { return b; }
		public override string ToString() { return GetType().Name + V; }
		public int Count { get { Hooks.Run("len", V); return V; } }
	}
	public class OpB : OpA, IComparable
	{
		public OpB(int v) : base(v) { }
		public static string operator +(OpB a, OpA b) { return "BA" + a.V + b.V; }
		public static string operator /(OpB a, OpC b) { return "BC" + a.V + b.V; }
		public int CompareTo(object o) { DynValue r = Hooks.Run("cmp", V); if (r.Type == DataType.Number) return (int)r.Number; return o is OpA ? V.CompareTo(((OpA)o).V) : o is OpC ? 1 : -1; }
		public override bool Equals(object o) { Hooks.Run("eq", V); return o is OpA && ((OpA)o).V == V || o is double && V == (double)o; }
		public override int GetHashCode() { return V; }
	}
	public class OpC
	{
		public int V; public OpC(int v) { V = v; }
		public static string operator +(OpC a, OpA b) { return "CA" + a.V + b.V; }
		public static string operator /(OpC a, OpB b) { throw new ScriptRuntimeException("no div"); }
		public static string operator *(OpC a, string b) { return "Cs" + b; }
		[MoonSharpUserDataMetamethod("__concat")] public static string Cat(object a, object b) { return "cat" + (a is OpC) + (b is OpC); }
		[MoonSharpUserDataMetamethod("__call")] public string Call(DynValue self, int x = 1) { return "call" + V + x; }
		[MoonSharpUserDataMetamethod("__eq")] public static bool Eq(OpC a, OpC b) { return (a.V - b.V) % 10 == 0; }
		[MoonSharpUserDataMetamethod("__lt")] public bool Lt(object a, object b) { G.Log("lt", V, a, b); return a is OpC && b is OpC && ((OpC)a).V < ((OpC)b).V; }
	}
	public struct OpS : IComparable<OpS>, IComparable
	{
		public int V; public OpS(int v) { V = v; }
		public static OpS operator +(OpS a, OpS b) { a.V += b.V; return a; }
		public static OpS operator +(OpS a, int b) { a.V += b; return a; }
		public static OpS operator -(OpS a) { a.V = -a.V; return a; }
		public int CompareTo(OpS o) { return V - o.V; }
		public int CompareTo(object o) { return o is OpS ? V - ((OpS)o).V : throw new ArgumentException("not OpS"); }
	}
	public class CmpA : IComparable { public int V; public CmpA(int v) { V = v; } public virtual int CompareTo(object o) { if (V == 3) throw new ScriptRuntimeException("cmp3"); if (V == 4) throw new ArgumentException("cmp4"); return o is CmpA ? V - ((CmpA)o).V : o is double ? V.CompareTo((int)(double)o) : 1; } public int Length = 6; }
	public class CmpB : CmpA { public CmpB(int v) : base(v) { } public override int CompareTo(object o) { return -base.CompareTo(o); } public string Count { get { return "c"; } } }
	/// <summary>Instance metamethods find their object among the operands.</summary>
	public class CmpM
	{
		public int V; public CmpM(int v) { V = v; }
		[MoonSharpUserDataMetamethod("__add")] public string Add(DynValue a, DynValue b) { return V + G.F(a) + G.F(b); }
		[MoonSharpUserDataMetamethod("__unm")] public string Unm(DynValue a) { return "unm" + V; }
		[MoonSharpUserDataMetamethod("__len")] public int Len(DynValue a) { return V * 2; }
		[MoonSharpUserDataMetamethod("__le")] public bool Le(DynValue a, DynValue b) { G.Log("le", V); return V > 1; }
		[MoonSharpUserDataMetamethod("__eq")] public bool Eq(DynValue a, DynValue b) { G.Log("eq", V); return V > 1; }
		[MoonSharpUserDataMetamethod("__mod")] public static string Mod(DynValue a, DynValue b) { return "mod" + G.F(a) + G.F(b); }
	}

	/// <summary>Every numeric type after another argument, so that an error comes in the middle.</summary>
	public class Num
	{
		public static string I(string s, int i, float f, bool b, double d) { return s + "/" + G.S(i) + "/" + G.S(f) + "/" + b + "/" + G.S(d); }
		public static string L(long a, ulong b, uint c) { return a + "/" + b + "/" + c; }
		public static string S(short a, ushort b, sbyte c, byte d) { return a + "/" + b + "/" + c + "/" + d; }
		public static string M(decimal a, char c, EI e) { return G.S(a) + "/" + (int)c + "/" + e; }
		public static string N(int? a, bool? b, double? c = 4, float? d = null) { return a + "/" + b + "/" + c + "/" + d; }
		public string D(int a = 3, float b = 1.5f, bool c = true, double d = -1) { return a + "/" + b + "/" + c + "/" + d; }
		public int Fi; public float Ff; public double Fd; public bool Fb; public long Fl; public int? Fn; public byte Fy; public object Fo; public EI Fe; public string Fs; public DynValue Fv; public SV Fsv;
		public int Pi { get; set; } public float Pf { get; set; } public double Pd { get; set; } public bool Pb { get; set; } public long Pl { get; set; } public int? Pn { get; set; } public byte Py { get; set; } public object Po { get; set; } public EI Pe { get; set; } public string Ps { get; set; } public DynValue Pv { get; set; } public SV Psv { get; set; }
		public static int Si; public static bool Sb { get; set; } public readonly int Ro = 1; public const int Co = 2; public int Wo { set { Fi = value; } } public int Ri { get { return 4; } } public int Pp { get; private set; }
	}

	/// <summary>What the VM does with a userdata, done by C# through its descriptor.</summary>
	public static class Host
	{
		public static DynValue Get(Script s, DynValue o, DynValue k, bool direct = false) { return o.UserData.Descriptor.Index(s, o.UserData.Object, k, direct) ?? DynValue.NewString("none"); }
		public static bool Set(Script s, DynValue o, DynValue k, DynValue v, bool direct = false) { return o.UserData.Descriptor.SetIndex(s, o.UserData.Object, k, v, direct); }
		public static DynValue Meta(Script s, string name, DynValue a, DynValue b) { DynValue m = a.UserData.Descriptor.MetaIndex(s, a.UserData.Object, name); return m == null ? DynValue.NewString("none") : s.Call(m, a, b); }
		public static object[] Two(Script s, DynValue o, DynValue k) { DynValue a = Get(s, o, k), b = Get(s, o, DynValue.NewNumber(5)); return new[] { a.ToObject(), b.ToObject() }; }
	}

	public static class All
	{
		public static readonly Type[] Types = typeof(All).Assembly.GetCustomAttributesData().Where(x => x.AttributeType == typeof(MoonSharpUserDataTypesAttribute))
			.SelectMany(x => (IEnumerable<System.Reflection.CustomAttributeTypedArgument>)x.ConstructorArguments[0].Value).Select(x => (Type)x.Value).Where(t => t.Namespace == "Calls").ToArray();

		/// <summary>Converters for the types that calls pass without a box, which run the hook between the arguments, and for others.</summary>
		public static void Convert(CustomConvertersCollection c)
		{
			c.SetScriptToClrCustomConversion(DataType.Number, typeof(int), v => { DynValue r = Hooks.Run("cint", v.Number); return v.Number == 2 ? null : (object)(Math.Abs(v.Number) < 1000 ? (int)v.Number + 100 : -1); });
			c.SetScriptToClrCustomConversion(DataType.Number, typeof(double), v => { Hooks.Run("cdouble", v.Number); return v.Number * 2; });
			c.SetScriptToClrCustomConversion(DataType.Number, typeof(long), v => 7L);
			c.SetScriptToClrCustomConversion(DataType.Boolean, typeof(bool), v => !v.Boolean);
			c.SetScriptToClrCustomConversion(DataType.String, typeof(string), v => v.String == "x" ? null : "c" + v.String);
			c.SetScriptToClrCustomConversion(DataType.Table, typeof(KA), v => new KA { K = 3 });
			c.SetScriptToClrCustomConversion(DataType.Table, typeof(object), v => v.Table.Length == 2 ? (object)"two" : null);
			c.SetClrToScriptCustomConversion<int>((s, v) => DynValue.NewString("i" + v));
			c.SetClrToScriptCustomConversion<bool>((s, v) => v ? DynValue.NewNumber(1) : null);
			c.SetClrToScriptCustomConversion<EI>((s, v) => DynValue.NewTuple(DynValue.NewNumber((int)v), DynValue.True));
		}

		static Array Shifted() { Array a = Array.CreateInstance(typeof(int), new[] { 3 }, new[] { 2 }); a.SetValue(5, 2); return a; }
		static Array Shifted2() { Array a = Array.CreateInstance(typeof(string), new[] { 2, 2 }, new[] { -1, 1 }); a.SetValue("x", -1, 2); return a; }

		/// <summary>name, a new array.</summary>
		public static readonly Dictionary<string, Func<Array>> Arrays = new Dictionary<string, Func<Array>>
		{
			{ "aint", () => new[] { 1, 2, 3 } }, { "along", () => new[] { 1L, long.MaxValue, long.MinValue } }, { "aulong", () => new[] { 1UL, ulong.MaxValue, 0UL } }, { "auint", () => new[] { 1u, uint.MaxValue, 0u } },
			{ "abyte", () => new byte[] { 1, 255, 0 } }, { "asbyte", () => new sbyte[] { 1, -128, 0 } }, { "ashort", () => new short[] { 1, -5, 0 } }, { "adouble", () => new[] { 1.5, double.NaN, -0.0 } }, { "afloat", () => new[] { 1.5f, 0.1f, float.PositiveInfinity } },
			{ "adecimal", () => new[] { 1.5m, decimal.MaxValue, 0 } }, { "abool", () => new[] { true, false, true } }, { "achar", () => new[] { 'a', 'b', '\0' } }, { "astring", () => new[] { "a", null, "c" } }, { "aei", () => new[] { EI.A, EI.C, (EI)77 } }, { "aeb", () => new[] { EB.X, EB.Y, EB.X } },
			{ "anint", () => new int?[] { 1, null, 3 } }, { "anbool", () => new bool?[] { true, null, false } }, { "asv", () => new[] { new SV(1), new SV(2), new SV(3) } }, { "ansv", () => new SV?[] { new SV(1), null, new SV(3) } }, { "aobject", () => new object[] { 1, "s", null } }, { "aobjstr", () => (object[])new[] { "a", null, "c" } },
			{ "aobjka", () => (object[])new KA[] { new KA(), new KB(), null } }, { "akakb", () => (KA[])new KB[] { new KB(), null, new KB() } }, { "aka", () => new[] { new KA(), new KB(), null } }, { "aik", () => new IK[] { new KB(), new KI(), null } },
			{ "adyn", () => new[] { DynValue.NewNumber(1), null, DynValue.Nil } }, { "atable", () => new Table[] { null, new Table(null), null } }, { "aclosure", () => new Closure[3] }, { "adel", () => new Func<int, int>[] { x => x + 1, null, null } }, { "atype", () => new Type[] { typeof(int), null, typeof(KA) } },
			{ "aint2", () => new[,] { { 1, 2 }, { 3, 4 } } }, { "astring2", () => new[,] { { "a", null }, { "c", "d" } } }, { "aint3", () => new int[2, 1, 2] }, { "ajag", () => new[] { new[] { 1, 2 }, null, new[] { 3 } } }, { "aempty", () => new int[0] }, { "aenum", () => new Enum[] { EI.A, EB.Y, null } },
			{ "acmp", () => new IComparable[] { 1, "s", null } }, { "ashift", Shifted }, { "ashift2", Shifted2 }, { "aint_as_uint", () => (Array)(object)new[] { 1, -1, 3 } },
		};
	}
}
