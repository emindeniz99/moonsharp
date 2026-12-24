using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

[assembly: MoonSharpUserDataTypes(typeof(Fz.EI), typeof(Fz.EB), typeof(Fz.EF), typeof(Fz.SV), typeof(Fz.SP), typeof(Fz.KA), typeof(Fz.KB),
	typeof(Fz.IK), typeof(Fz.CMP), typeof(List<Fz.SV>), typeof(List<string>), typeof(Func<int, int>), typeof(Action<string>), typeof(Func<string>),
	typeof(Func<double, SPair, string>))]

public struct SPair { public int A, B; public override string ToString() { return A + "/" + B; } }

namespace Fz
{
	public enum EI { A, B, C = 5 }
	public enum EB : byte { X, Y }
	[Flags] public enum EF : long { None, P = 1, Q = 2, R = 4, Big = 1L << 40 }

	/// <summary>A struct the generated descriptor changes through its box.</summary>
	public partial struct SP
	{
		public int N; public SV In; public double D { get; set; }
		public SP(int n) { N = n; In = new SV(n * 2); D = n; }
		public int Bump(int by = 1) { N += by; In.N += by; return N; }
		public SP With(int n) { SP s = this; s.N = n; return s; }
		public void Two(out int a, ref int b) { a = N; b += N; N++; }
		public static SP operator +(SP a, SP b) { return new SP(a.N + b.N); }
		public static SP operator +(SP a, int b) { return new SP(a.N + b); }
		public static SP operator -(SP a) { return new SP(-a.N); }
		public static bool operator ==(SP a, SP b) { return a.N == b.N; }
		public static bool operator !=(SP a, SP b) { return a.N != b.N; }
		public override bool Equals(object o) { return o is SP && ((SP)o).N == N; }
		public override int GetHashCode() { return N; }
		public override string ToString() { return "SP" + N; }
	}

	/// <summary>A struct whose changing members the generated descriptor binds by reflection.</summary>
	public struct SV : IComparable
	{
		public int N;
		public SV(int n) { N = n; }
		public int Twice { get { return N * 2; } set { N = value / 2; } }
		public int Bump(int by = 1) { N += by; return N; }
		public int CompareTo(object o) { if (!(o is SV)) throw new ArgumentException("not an SV"); return N.CompareTo(((SV)o).N); }
		public override string ToString() { return "SV" + N; }
	}

	public class CMP : IComparable, IEnumerable
	{
		public int V; public CMP() { } public CMP(int v) { V = v; }
		public int CompareTo(object o) { if (o == null) return 1; if (o is double) return ((double)V).CompareTo(o); if (!(o is CMP)) throw new ArgumentException("x"); return ((CMP)o).V == -1 ? int.MinValue : V.CompareTo(((CMP)o).V); }
		public override bool Equals(object o) { return o is CMP && ((CMP)o).V == V || o is double && (double)o == V; }
		public override int GetHashCode() { return V; }
		public IEnumerator GetEnumerator() { for (int i = 0; i < V; i++) yield return i % 3 == 1 ? null : (object)i; }
		public static CMP operator +(CMP a, CMP b) { return new CMP(a.V + b.V); }
		public static CMP operator *(double a, CMP b) { return new CMP((int)a * b.V); }
		public static CMP operator /(CMP a, string b) { return new CMP(a.V / b.Length); }
		public static implicit operator double(CMP a) { return a.V; }
		public int Length { get { return V; } }
	}

	public interface IK { string Who(); int Num { get; set; } }
	public class KA { public int K; public virtual string Who() { return "KA" + K; } public static string St(int x) { return "st" + x; } public override string ToString() { return "ka!"; } }
	public class KB : KA, IK { public override string Who() { return "KB" + K; } public int Num { get; set; } public new static string St(int x) { return "stb" + x; } public string Only(string s = "o") { return s + K; } public string Tell(string s) { return "tell" + s; } public string Tell(string s, int n) { return s + n; } }
	/// <summary>Never registered: scripts see it as its registered base class or interface.</summary>
	public class KC : KB { public override string Who() { return "KC" + K; } public string Secret() { return "secret"; } }
	public class KI : IK { int n; string IK.Who() { return "KI" + n; } int IK.Num { get { return n; } set { n = value + 1; } } }

	public static class G
	{
		[ThreadStatic] public static StringBuilder Trace;
		public static void Log(string tag, params object[] a)
		{
			if (Trace.Length < 4000) Trace.Append(tag).Append('(').Append(string.Join(",", a.Select(x => S(x)).ToArray())).Append(')');
		}

		/// <summary>Everything of a CLR value that a wrong conversion or a lost write would change.</summary>
		public static string S(object o, int depth = 0)
		{
			if (o == null) return "null";
			if (depth > 3) return "..";
			if (o is string) return "\"" + o + "\"";
			if (o is char) return "'" + (int)(char)o + "'";
			if (o is double) return "f64:" + D((double)o);
			if (o is float) return "f32:" + D((double)(float)o);
			if (o is Type) return "type " + ((Type)o).Name;
			if (o is DynValue) return "dyn:" + F((DynValue)o, depth);
			if (o is Table) return "Table" + F(DynValue.NewTable((Table)o), depth);
			if (o is Closure || o is Delegate || o is CallbackFunction || o is ScriptFunctionDelegate) return "fn";
			if (o is StringBuilder) return "sb:" + o;
			if (o is LuaInt64 || o is LuaUInt64) return o.GetType().Name + ":" + o;
			Type t = o.GetType();
			if (t.IsEnum) return t.Name + "." + Convert.ToString(o, CultureInfo.InvariantCulture);
			if (t.IsPrimitive || o is decimal) return t.Name + ":" + Convert.ToString(o, CultureInfo.InvariantCulture);
			var d = o as IDictionary;
			if (d != null) return "{" + string.Join(";", d.Keys.Cast<object>().Select(k => S(k, depth + 1) + ":" + S(d[k], depth + 1)).OrderBy(x => x, StringComparer.Ordinal).ToArray()) + "}";
			var l = o as IList;
			if (l != null) return N(t) + "[" + string.Join(";", l.Cast<object>().Select(x => S(x, depth + 1)).ToArray()) + "]";
			if (t.Namespace != "Fz" && t.Namespace != "Calls" && t != typeof(SPair)) return "<" + N(t) + ">";
			var sb = new StringBuilder(t.Name).Append('{');
			for (Type b = t; b != null && b != typeof(object) && b != typeof(ValueType); b = b.BaseType)
				foreach (FieldInfo f in b.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).OrderBy(x => x.Name, StringComparer.Ordinal))
					sb.Append(f.Name.Replace("k__BackingField", "")).Append('=').Append(S(f.GetValue(o), depth + 1)).Append(' ');
			return sb.Append('}').ToString();
		}

		static string N(Type t) { return t.IsGenericType ? t.Name + "<" + string.Join(",", t.GetGenericArguments().Select(N).ToArray()) + ">" : t.Name; }

		static string D(double d)
		{
			// The same digits on every runtime.
			if (double.IsNaN(d) || double.IsInfinity(d) || d == 0 && 1 / d < 0) return double.IsNaN(d) ? "nan" : d == 0 ? "-0" : d > 0 ? "inf" : "-inf";
			string s = null;
			foreach (string f in new[] { "G15", "G16", "G17" })
			{
				double back; // Mono fails for a rounded double.MaxValue
				if (double.TryParse(s = d.ToString(f, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out back) && back == d) break;
			}
			return s;
		}

		/// <summary>A script value, with the state of the object in a userdata.</summary>
		public static string F(DynValue v, int depth = 0)
		{
			if (depth > 3) return "..";
			switch (v.Type)
			{
				case DataType.Tuple: return "(" + string.Join(", ", v.Tuple.Select(x => F(x, depth)).ToArray()) + ")";
				case DataType.UserData: return v.UserData.Object == null ? "static " + v.UserData.Descriptor.Type.Name : "ud:" + S(v.UserData.Object, depth);
				case DataType.Table: return "{" + string.Join(",", v.Table.Pairs.Select(p => F(p.Key, depth + 1) + "=" + F(p.Value, depth + 1)).ToArray()) + "}";
				case DataType.Number: return D(v.Number);
				case DataType.String: return "'" + v.String + "'";
				case DataType.Boolean: return v.Boolean ? "true" : "false";
				case DataType.Function: case DataType.ClrFunction: return "function";
				default: return v.Type.ToString().ToLowerInvariant();
			}
		}
	}

	/// <summary>Extension methods, some with the name of an instance method of the classes in Gen.cs.</summary>
	public static class Ext
	{
		public static string XWho(this KA k, int n = 3) { return "ext" + k.K + n; }
		public static string Who(this KA k, string s) { return "extwho" + k.K + s; }
		public static string XIk(this IK k) { return "xik" + k.Num; }
		public static T XGen<T>(this List<T> l, int i) { return l[i]; }
		public static int XSv(this SV s, params int[] a) { int n = s.N; foreach (int x in a) n += x; return n; }
		public static string XSp(this SP s, SP o) { return s + "~" + o; }
		public static string XSp(this SP s, string o) { return s + "~~" + o; }
		public static string XObj(this object o, object p) { return "xobj" + G.S(p); }
	}

	/// <summary>Registered in the middle of a run: better overloads for calls with userdata arguments.</summary>
	public static class LateExt
	{
		public static string Alpha(this object o, KB k) { return "late Alpha"; }
		public static string Beta(this object o, SP a, SP b) { return "late Beta"; }
		public static string Zeta(this object o, KA k) { return "late Zeta"; }
		public static string count(this object o, SV s) { return "late count"; }
		public static string Gamma(this object o, EI e) { return "late Gamma"; }
		public static string Who(this KA o, SP s) { return "late Who"; }
		public static string Tell(this KB o, KA k) { return "late Tell KA"; }
		public static string Tell(this KB o, SP s) { return "late Tell SP"; }
		public static string Tell(this KB o, SV s) { return "late Tell SV"; }
		public static string Bump(this object o, KA k, int n = 2) { return "late Bump" + n; }
	}
}
