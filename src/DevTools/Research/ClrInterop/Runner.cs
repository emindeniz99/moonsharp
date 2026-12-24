using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

namespace Rnd {
	public enum EI { A, B, C = 5 } public enum EB : byte { X, Y } [Flags] public enum EF : long { None, P = 1, Q = 2, Big = 1L << 40 }
	public struct SV { public int N; public SV(int n) { N = n; } public override string ToString() { return "SV" + N; } }
	public interface IK { string Who(); }
	public class KA { public virtual string Who() { return "KA"; } public override string ToString() { return Who(); } }
	public class KB : KA, IK { public override string Who() { return "KB"; } }
	public static class G {
		public static bool T = true; public static SV sv = new SV(9); public static KA ka = new KA(); public static KB kb = new KB();
		public static List<string> L = new List<string>();
		public static void Log(string tag, params object[] a) { L.Add(tag + "(" + string.Join(",", (a ?? new object[] { "NULLARR" }).Select(S).ToArray()) + ")"); }
		public static string S(object o) {
			if (o == null) return "null";
			if (o is DynValue) return "dyn:" + Program.F((DynValue)o);
			if (o is Table) return "Table"; if (o is Closure) return "Closure";
			if (o is Delegate) { var f = o as Func<int, int>; if (f != null) return "fn" + f(3); var g = o as Func<string>; if (g != null) return "fs" + g(); ((Action<string>)o)("z"); return "act"; }
			if (o is string) return "\"" + o + "\"";
			var d = o as IDictionary; if (d != null) return "{" + string.Join(";", d.Keys.Cast<object>().Select(k => S(k) + ":" + S(d[k])).ToArray()) + "}";
			if (o is StringBuilder) return "sb:" + o;
			var e = o as IEnumerable; if (e != null) return o.GetType().Name + "[" + string.Join(";", e.Cast<object>().Select(S).ToArray()) + "]";
			return o.GetType().Name + ":" + Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture);
		}
	}
	static partial class Table1 { }
}
/// <summary>
/// Runner.exe &lt;Reflection|LazyOptimized|Preoptimized|gen|hw&gt; probes.lua prints what each line gives, twice when the second run
/// differs; "oracle" instead of probes.lua compares with C#; "dump file.cs" writes hardwired descriptors.
/// CONV=1 registers custom converters, I64=1 sets ExactInt64Interop.
/// </summary>
static class Program {
	static readonly Type[] Base = { typeof(Rnd.EI), typeof(Rnd.EB), typeof(Rnd.EF), typeof(Rnd.SV), typeof(Rnd.KA), typeof(Rnd.KB) };
	class Log : MoonSharp.Hardwire.ICodeGenerationLogger { public void LogError(string m) { Console.Error.WriteLine("E " + m); } public void LogWarning(string m) { } public void LogMinor(string m) { } }
	static int Main(string[] a) {
		System.Threading.Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
		if (Environment.GetEnvironmentVariable("CONV") == "1") {
			var c = Script.GlobalOptions.CustomConverters;
			c.SetScriptToClrCustomConversion(DataType.String, typeof(Rnd.EI), v => v.String == "x" ? (object)Rnd.EI.C : null);
			c.SetScriptToClrCustomConversion(DataType.Table, typeof(Rnd.SV), v => new Rnd.SV((int)v.Table.Length));
			c.SetScriptToClrCustomConversion(DataType.Number, typeof(string), v => "num" + v.Number);
			c.SetScriptToClrCustomConversion(DataType.Number, typeof(int), v => v.Number == 7 ? (object)70 : null);
			c.SetClrToScriptCustomConversion<Rnd.SV>((sc, v) => DynValue.NewString("conv" + v.N));
			c.SetClrToScriptCustomConversion<int>((sc, v) => DynValue.NewString("i" + v));
			c.SetClrToScriptCustomConversion<List<int>>((sc, v) => DynValue.NewNumber(v.Count));
		}
		string mode = a[0]; Type[] types = Rnd.Table1.Types;
		foreach (Type t in Base) UserData.RegisterType(t);
		UserData.RegisterType<List<int>>(); UserData.RegisterType<StringBuilder>();
		if (mode == "gen") MoonSharp.Generated.GeneratedUserData.RegisterAll();
#if HW
		else if (mode == "hw") HwNs.HwClass.Initialize();
#endif
		else foreach (Type t in types) UserData.RegisterType(t, mode == "dump" ? InteropAccessMode.Reflection : (InteropAccessMode)Enum.Parse(typeof(InteropAccessMode), mode));
		if (mode == "dump") {
			foreach (Type t in Base) UserData.UnregisterType(t); UserData.UnregisterType<List<int>>(); UserData.UnregisterType<StringBuilder>();
			MoonSharp.Hardwire.HardwireGeneratorRegistry.RegisterPredefined(); var hw = new MoonSharp.Hardwire.HardwireGenerator("HwNs", "HwClass", new Log(), MoonSharp.Hardwire.Languages.HardwireCodeGenerationLanguage.CSharp);
			hw.AllowInternals = true; hw.BuildCodeModel(UserData.GetDescriptionOfRegisteredTypes()); File.WriteAllText(a[1], hw.GenerateSourceCode()); return 0;
		}
		foreach (Type t in types) if (!UserData.IsTypeRegistered(t)) Console.WriteLine("NOT REGISTERED " + t);
		if (a[1] == "oracle") { Rnd.Oracle.New = () => New(types); Rnd.Oracle.Run(); return 0; }
		foreach (string p in File.ReadAllLines(a[1])) {
			Script s = New(types); string one = Run(s, p), two = Run(s, p);
			Console.WriteLine(p + "\n    => " + one + (two != one ? "\n    2> " + two : ""));
		}
		return 0;
	}
	static Script New(Type[] types) {
		var s = new Script(CoreModules.Preset_Complete); if (Environment.GetEnvironmentVariable("I64") == "1") s.Options.ExactInt64Interop = true; var g = s.Globals;
		foreach (Type t in types) {
			g[t.Name] = t; g["o" + t.Name] = UserData.Create(Activator.CreateInstance(t));
			foreach (var f in t.GetFields(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)) if (!f.IsLiteral && !f.IsInitOnly) { object v; if (!Init.TryGetValue(f, out v)) Init[f] = f.GetValue(null); else f.SetValue(null, v); }
		}
		foreach (Type t in Base) g[t.Name] = t;
		g["ka"] = Rnd.G.ka; g["kb"] = Rnd.G.kb; g["sv"] = Rnd.G.sv;
		s.DoString("function fn(x) return x and 2 end function fs() return 'r' end");
		return s;
	}
	static readonly Dictionary<System.Reflection.FieldInfo, object> Init = new Dictionary<System.Reflection.FieldInfo, object>();
	static string Run(Script s, string code) {
		Rnd.G.L.Clear(); string r;
		try { r = F(s.DoString(code[0] == '!' ? code.Substring(1) : "return " + code)); }
		catch (Exception e) { r = "ERR " + e.GetType().Name + ": " + e.Message.Replace("\n", "\\n").Replace("\r", ""); }
		return r + (Rnd.G.L.Count > 0 ? " log[" + string.Join(";", Rnd.G.L.ToArray()) + "]" : "");
	}
	public static string F(DynValue v) {
		switch (v.Type) {
			case DataType.Tuple: return "(" + string.Join(", ", v.Tuple.Select(F).ToArray()) + ")";
			case DataType.UserData: return v.UserData.Object == null ? "static " + v.UserData.Descriptor.Type.Name : "ud:" + v.UserData.Object.GetType().Name + ":" + v.UserData.Object;
			case DataType.Table: return "{" + string.Join(",", v.Table.Pairs.Select(p => F(p.Key) + "=" + F(p.Value)).ToArray()) + "}";
			case DataType.Function: case DataType.ClrFunction: return v.Type.ToString();
			default: return v.Type + ":" + v.ToPrintString();
		}
	}
}
