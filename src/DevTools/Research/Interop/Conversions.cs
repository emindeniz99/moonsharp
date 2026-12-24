using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Fz;
using MoonSharp.Interpreter;

[assembly: MoonSharpUserDataTypes(typeof(CS<sbyte>), typeof(CS<byte>), typeof(CS<short>), typeof(CS<ushort>), typeof(CS<int>), typeof(CS<uint>), typeof(CS<long>), typeof(CS<ulong>),
	typeof(CS<float>), typeof(CS<double>), typeof(CS<decimal>), typeof(CS<bool>), typeof(CS<char>), typeof(CS<EI>), typeof(CS<EB>), typeof(CS<EF>), typeof(CS<SV>), typeof(CS<SP>),
	typeof(CV<string>), typeof(CV<object>), typeof(CV<StringBuilder>), typeof(CV<KA>), typeof(CV<IK>), typeof(CV<int[]>), typeof(CV<List<EB>>), typeof(CV<Table>), typeof(CV<Closure>), typeof(CV<DynValue>), typeof(CV<Dictionary<string, int>>),
	typeof(CV<sbyte>), typeof(CV<byte>), typeof(CV<short>), typeof(CV<ushort>), typeof(CV<int>), typeof(CV<uint>), typeof(CV<long>), typeof(CV<ulong>),
	typeof(CV<float>), typeof(CV<double>), typeof(CV<decimal>), typeof(CV<bool>), typeof(CV<char>), typeof(CV<EI>), typeof(CV<EB>), typeof(CV<EF>), typeof(CV<SV>), typeof(CV<SP>))]

namespace Fz
{
	/// <summary>One value taken and given back in every way a member can take and give one.</summary>
	public class CV<T>
	{
		public static T Got;
		public T F; T p;
		public T P { get { return p; } set { p = value; } }
		public static T SF; public static T SQ { get; set; }
		public CV(T x, T y) { Got = x; }
		public CV(T x) { Got = x; F = x; }
		public T M(T x) { Got = x; return x; }
		public static T St(T x) { Got = x; return x; }
		public virtual T Opt(int a, T x = default(T)) { Got = x; return x; }
		public T Ov(T x) { Got = x; return x; }
		public T Ov(T x, T y) { Got = x; return y; }
		public T Ov(Script s, T x, T y, T z) { Got = x; return z; }
		public T this[T k] { get { Got = k; return k; } set { Got = value; F = k; } }
		public void Ref(ref T x) { Got = x; }
		public void Out(T x, out T y) { Got = x; y = x; }
		public T[] Va(params T[] x) { Got = x[0]; return x; }
		public T[] Ar(T[] x) { Got = x[0]; return x; }
		public List<T> Li(List<T> x) { Got = x[0]; return x; }
		public IEnumerable<T> En(IEnumerable<T> x) { foreach (T y in x) { Got = y; yield return y; } }
		public Dictionary<string, T> Di(Dictionary<string, T> x) { Got = x["k"]; return x; }
		public T Fu(Func<T, T> f, T x) { Got = f(x); return Got; }
		public T Get() { return F; }
	}

	/// <summary>The same for a value type and its nullable form.</summary>
	public class CS<T> where T : struct
	{
		public T? F; public T? P { get; set; }
		public T? M(T? x) { CV<T>.Got = x ?? default(T); return x; }
		public T? Opt(T? x = null) { CV<T>.Got = x ?? default(T); return x; }
		public T?[] Va(params T?[] x) { CV<T>.Got = x[0] ?? default(T); return x; }
		public T? Fu(Func<T?, T?> f, T? x) { CV<T>.Got = f(x) ?? default(T); return f(x); }
	}

	/// <summary>Whether every way gives the same value, and for numbers whether it is the right one.</summary>
	static class Conversions
	{
		static readonly string[] Ways = {
			"M o:M(x)", "St C.St(x)", "Opt o:Opt(1, x)", "Ov o:Ov(x)", "Ov2 o:Ov(x, x)", "Ov3 o:Ov(x, x, x)", "Ref select(2, o:Ref(x))", "Out select(2, o:Out(x))",
			"New C.__new(x).F", "Va o:Va(x)[1]", "Ar o:Ar({ x })[1]", "Li first(o:Li({ x }))", "Di o:Di({ k = x }).k", "En en(o:En({ x }))", "Fu o:Fu(id, x)",
			"F set(function() o.F = x end, function() return o.F end)", "P set(function() o.P = x end, function() return o.P end)", "SF set(function() C.SF = x end, function() return C.SF end)",
			"SQ set(function() C.SQ = x end, function() return o.SQ end)", "Ix o[x]", "Get set(function() o.F = x end, function() return o:Get() end)",
			"Site call(o, x)", "Pcall select(2, assert(pcall(o.M, x)))" };
		static readonly string[] NullableWays = { "N.M n:M(x)", "N.Opt n:Opt(x)", "N.Va n:Va(x)[1]", "N.Fu n:Fu(id, x)", "N.F set(function() n.F = x end, function() return n.F end)", "N.P set(function() n.P = x end, function() return n.P end)" };
		static readonly string[] Values = { "true", "false", "'x'", "''", "'12'", "'long'", "{}", "{1,2}", "{a=1}", "EI.B", "EB.Y", "EF.Q", "SV.__new(4)", "SP.__new(5)", "KA.__new()", "KB.__new()", "EI", "KA", "print", "id", "nil",
			"int64('9223372036854775807')", "int64(-1)", "int64(5)", "uint64('18446744073709551615')", "uint64(5)", "coroutine.create(id)", "0", "1", "5" };

		static int s_Checks, s_Bad;

		internal static void Run(int seed, int numbers, bool exact)
		{
			var r = new Random(seed);
			var doubles = new List<double> { 0, -0.0, double.NaN, double.PositiveInfinity, double.NegativeInfinity, 1e300, -1e300, double.Epsilon, double.MaxValue, float.MaxValue, 3.4028235677973366e38, 7.9228162514264338e28, 7.92e28, -1, 0.5, 1.5, 2.5, -0.5, -0.50000001, -1.5 };
			for (int i = 0; i < numbers; i++)
			{
				double edge = Math.Pow(2, r.Next(0, 66)) * (r.Next(2) == 0 ? 1 : -1) * (r.Next(4) == 0 ? 0 : 1);
				doubles.Add(edge + r.Next(-3, 4) * 0.5);
				if (i % 4 == 0) doubles.Add(BitConverter.Int64BitsToDouble(BitConverter.ToInt64(Enumerable.Range(0, 8).Select(_ => (byte)r.Next(256)).ToArray(), 0)));
			}
			doubles = doubles.Distinct().ToList();

			Check<sbyte>(doubles, exact); Check<byte>(doubles, exact); Check<short>(doubles, exact); Check<ushort>(doubles, exact); Check<int>(doubles, exact); Check<uint>(doubles, exact);
			Check<long>(doubles, exact); Check<ulong>(doubles, exact); Check<float>(doubles, exact); Check<double>(doubles, exact); Check<decimal>(doubles, exact);
			Check<bool>(doubles, exact); Check<char>(doubles, exact); Check<EI>(doubles, exact); Check<EB>(doubles, exact); Check<EF>(doubles, exact); Check<SV>(doubles, exact); Check<SP>(doubles, exact);
			CheckWays<string>(doubles, exact, Ways); CheckWays<object>(doubles, exact, Ways); CheckWays<StringBuilder>(doubles, exact, Ways); CheckWays<KA>(doubles, exact, Ways); CheckWays<IK>(doubles, exact, Ways);
			CheckWays<int[]>(doubles, exact, Ways); CheckWays<List<EB>>(doubles, exact, Ways); CheckWays<Table>(doubles, exact, Ways); CheckWays<Closure>(doubles, exact, Ways); CheckWays<DynValue>(doubles, exact, Ways); CheckWays<Dictionary<string, int>>(doubles, exact, Ways);
			Console.WriteLine("conversions: " + s_Checks + " checked, " + s_Bad + " differ");
		}

		static void Check<T>(List<double> doubles, bool exact) where T : struct
		{
			CheckWays<T>(doubles, exact, Ways.Concat(NullableWays).ToArray(), () => UserData.Create(new CS<T>()));
		}

		static void CheckWays<T>(List<double> doubles, bool exact, string[] ways, Func<DynValue> nullable = null)
		{
			var s = new Script(CoreModules.Preset_Complete | CoreModules.Int64, LuaVersion.Lua52);
			s.Options.ExactInt64Interop = exact;
			foreach (Type t in new[] { typeof(EI), typeof(EB), typeof(EF), typeof(SV), typeof(SP), typeof(KA), typeof(KB) }) s.Globals[t.Name] = t;
			s.Globals["C"] = typeof(CV<T>);
			s.Globals["o"] = UserData.Create(new CV<T>(default(T)));
			if (nullable != null) s.Globals["n"] = nullable();
			s.DoString(@"function id(x) return x end
				function first(l) return l[type(l) == 'userdata' and 0 or 1] end
				function set(f, g) f() return g() end
				function en(e) local r for x in e do r = x end return r end
				function call(o, x) for _, y in ipairs(noise) do pcall(self, o, y) end return self(o, x) end
				function self(o, x) return o:M(x) end");
			s.Globals["noise"] = s.DoString("return { 1, 1.5, 'a', true, {}, EI.B }");
			Closure[] f = ways.Select(w => s.DoString("return function(x) return " + w.Substring(w.IndexOf(' ') + 1) + " end").Function).ToArray();
			foreach (DynValue x in doubles.Select(DynValue.NewNumber).Concat(Values.Select(v => s.DoString("return " + v))))
			{
				string reference = null;
				for (int i = 0; i < ways.Length; i++)
				{
					string way = ways[i].Substring(0, ways[i].IndexOf(' '));
					string got = Do<T>(f[i], x, way);
					s_Checks++;
					if (i == 0)
					{
						reference = got;
						string right = x.Type == DataType.Number ? Expected(typeof(T), x.Number, exact) : null;
						if (right != null && right != got) Bad(typeof(T), x, "C#", right, way, got);
					}
					else if (got != null && got != reference && !Known(typeof(T), x, way, exact)) Bad(typeof(T), x, "M", reference, way, got);
				}
			}
		}

		static void Bad(Type t, DynValue x, string a, string ra, string b, string rb)
		{
			if (s_Bad++ < 15) Console.WriteLine("  " + t.Name + " from " + G.F(x) + ": " + a + " " + ra + " but " + b + " " + rb);
		}

		static bool Known(Type t, DynValue x, string way, bool exact)
		{
			// Two ways to say "no value" with more than one meaning: a table cannot hold nil, and an omitted argument is not nil.
			if (x.Type == DataType.Nil) return true;
			// A missing argument weighs as much as a given one here, so an overload that takes more arguments can win: an open question
			// of the overload rules, not of the conversions.
			if (way.StartsWith("Ov") && (t == typeof(string) || t == typeof(object) || t == typeof(DynValue) || t == typeof(StringBuilder))) return true;
			// Through a Lua function a 64-bit integer becomes a number, unless ExactInt64Interop is on, and decimal always does.
			return way.EndsWith("Fu") && x.Type == DataType.UserData && (x.UserData.Object is LuaInt64 || x.UserData.Object is LuaUInt64) && (!exact || t == typeof(decimal));
		}

		static string Do<T>(Closure f, DynValue x, string way)
		{
			CV<T>.Got = default(T);
			CV<T>.SF = default(T);
			try
			{
				return G.F(f.Call(x).ToScalar());
			}
			catch (InterpreterException) { return "error"; }
			catch (Exception e) { return "X:" + e.GetType().Name; }
		}

		/// <summary>What a number is as a T, and as a number again: rounded to even, an error outside the range.</summary>
		static string Expected(Type t, double d, bool exact)
		{
			if (t == typeof(double)) return G.F(DynValue.NewNumber(d));
			if (t == typeof(float)) return G.F(DynValue.NewNumber((float)d));
			if (t == typeof(decimal))
			{
				if (!(Math.Abs(d) < 7.9228162514264337e28)) return "error";
				return G.F(DynValue.NewNumber((double)(decimal)d));
			}
			if (t == typeof(bool)) return "error";
			if (t == typeof(string)) return null;
			bool isEnum = t.IsEnum;
			Type u = isEnum ? Enum.GetUnderlyingType(t) : t;
			double lo, hi;
			if (u == typeof(sbyte)) { lo = sbyte.MinValue; hi = sbyte.MaxValue; }
			else if (u == typeof(byte)) { lo = 0; hi = 255; }
			else if (u == typeof(short)) { lo = short.MinValue; hi = short.MaxValue; }
			else if (u == typeof(ushort)) { lo = 0; hi = ushort.MaxValue; }
			else if (u == typeof(int)) { lo = int.MinValue; hi = int.MaxValue; }
			else if (u == typeof(uint)) { lo = 0; hi = uint.MaxValue; }
			else if (u == typeof(long)) { lo = -9223372036854775808.0; hi = 9223372036854774784.0; }
			else if (u == typeof(ulong)) { lo = 0; hi = 18446744073709549568.0; }
			else return null;
			if (double.IsNaN(d) || double.IsInfinity(d)) return "error";
			double w = Math.Abs(d) < 4503599627370496.0 ? Math.Round(d, MidpointRounding.ToEven) : d;
			if (w < lo || w > hi) return "error";
			w = w + 0.0;
			if (isEnum) return "ud:" + G.S(Enum.ToObject(t, u == typeof(ulong) ? (object)(ulong)w : (long)w));
			if (exact && u == typeof(long)) return "ud:LuaInt64:" + ((long)w).ToString(CultureInfo.InvariantCulture);
			if (exact && u == typeof(ulong)) return "ud:LuaUInt64:" + ((ulong)w).ToString(CultureInfo.InvariantCulture);
			return G.F(DynValue.NewNumber(w));
		}
	}
}
