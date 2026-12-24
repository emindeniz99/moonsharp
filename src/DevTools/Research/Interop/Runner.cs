using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Fz;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

/// <summary>
/// Interop.exe &lt;mode&gt; snippets.txt out.txt runs every form of every snippet under one binding mode and writes one
/// line per operation, with the forms that gave something else below it. "dump file.cs" writes hardwired descriptors.
/// </summary>
static class Program
{
	class Quiet : MoonSharp.Hardwire.ICodeGenerationLogger { public void LogError(string m) { } public void LogWarning(string m) { } public void LogMinor(string m) { } }

	static readonly Type[] Fixed = { typeof(EI), typeof(EB), typeof(EF), typeof(SV), typeof(SP), typeof(KA), typeof(KB), typeof(IK), typeof(CMP), typeof(List<SV>), typeof(List<string>) };
	static readonly Dictionary<string, Type> Named = new Dictionary<string, Type>();
	static readonly Dictionary<FieldInfo, object> Statics = new Dictionary<FieldInfo, object>();
	[ThreadStatic] static List<string> s_Results;
	[ThreadStatic] static List<DynValue> s_Watched;
	static bool s_Exact;

	static int Main(string[] a)
	{
		CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
		string mode = a[0];
		s_Exact = Environment.GetEnvironmentVariable("I64") == "1";
#if NET8_0_OR_GREATER
		if (a[1] == "shapes.lua") return RunShapes(mode, a[1], a[2]);
#endif
		if (a.Length == 4) return Convert(mode, int.Parse(a[1]), int.Parse(a[2]));
		Type[] all = Fixed.Concat(Gen.Types).ToArray();
		foreach (Type t in all) Named[t.Name] = t;

		if (mode == "gen") MoonSharp.Generated.GeneratedUserData.RegisterAll();
#if HW
		else if (mode == "hw") HwNs.HwClass.Initialize();
#endif
		else foreach (Type t in all) UserData.RegisterType(t, mode == "dump" ? InteropAccessMode.Reflection : (InteropAccessMode)Enum.Parse(typeof(InteropAccessMode), mode));

		if (mode == "dump")
		{
			MoonSharp.Hardwire.HardwireGeneratorRegistry.RegisterPredefined();
			var hw = new MoonSharp.Hardwire.HardwireGenerator("HwNs", "HwClass", new Quiet(), MoonSharp.Hardwire.Languages.HardwireCodeGenerationLanguage.CSharp);
			hw.AllowInternals = true;
			hw.BuildCodeModel(UserData.GetDescriptionOfRegisteredTypes(true));
			File.WriteAllText(a[1], hw.GenerateSourceCode());
			return 0;
		}

		UserData.RegisterType(typeof(Ext), InteropAccessMode.Reflection);
		UserData.RegisterExtensionType(typeof(Ext), mode == "gen" || mode == "hw" ? InteropAccessMode.Reflection : (InteropAccessMode)Enum.Parse(typeof(InteropAccessMode), mode));

		foreach (Type t in Gen.Types.Where(t => !t.IsInterface))
			foreach (FieldInfo f in t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
				if (!f.IsLiteral && !f.IsInitOnly) Statics[f] = f.GetValue(null);

		// The caches of a method are filled in another order, or by several threads at once, without changing a result.
		int threads = int.Parse(Environment.GetEnvironmentVariable("THREADS") ?? "1");
		string shuffle = Environment.GetEnvironmentVariable("SHUFFLE");
		string[][] snippets = File.ReadAllText(a[1]).Split(new[] { "\n@@" }, StringSplitOptions.RemoveEmptyEntries)
			.Select(b => b.TrimStart('@', '\n')).GroupBy(b => b.Substring(0, b.IndexOf(' '))).Select(g => g.ToArray()).ToArray();
		var output = new string[snippets.Length];
		var random = new Random(int.Parse(shuffle ?? "0"));
		int half = snippets.Length / 2, ops = 0, chunks = 0;
		// The second half runs with more extension methods, which calls of the first half may have cached a choice without.
		foreach (bool second in new[] { false, true })
		{
			if (second) UserData.RegisterExtensionType(typeof(LateExt), mode == "gen" || mode == "hw" ? InteropAccessMode.Reflection : (InteropAccessMode)Enum.Parse(typeof(InteropAccessMode), mode));
			int[] order = (second ? Enumerable.Range(half, snippets.Length - half) : Enumerable.Range(0, half)).OrderBy(x => shuffle == null ? x : random.Next()).ToArray();
			int next = -1;
			// The stack of a new thread is small on some platforms.
			Thread[] workers = Enumerable.Range(0, threads).Select(_ => new Thread(() =>
			{
				CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
				G.Trace = new StringBuilder();
				for (int i; (i = Interlocked.Increment(ref next)) < order.Length;)
					output[order[i]] = RunForms(snippets[order[i]], ref ops, ref chunks);
			}, 16 << 20)).ToArray();
			foreach (Thread t in workers) t.Start();
			foreach (Thread t in workers) t.Join();
		}
		File.WriteAllText(a[2], string.Concat(output));
		Console.WriteLine(mode + ": " + snippets.Length + " snippets, " + chunks + " chunks, " + ops + " operations");
		return 0;
	}

	static int Convert(string mode, int seed, int numbers)
	{
		if (mode == "gen") MoonSharp.Generated.GeneratedUserData.RegisterAll();
		else
			foreach (Type t in typeof(Program).Assembly.GetCustomAttributesData().Where(x => x.AttributeType == typeof(MoonSharpUserDataTypesAttribute))
				.SelectMany(x => (IEnumerable<CustomAttributeTypedArgument>)x.ConstructorArguments[0].Value).Select(x => (Type)x.Value))
				if (!typeof(Delegate).IsAssignableFrom(t)) UserData.RegisterType(t, (InteropAccessMode)Enum.Parse(typeof(InteropAccessMode), mode));
		Conversions.Run(seed, numbers, s_Exact);
#if NET8_0_OR_GREATER
		CheckOverloads(mode);
#endif
		return 0;
	}

#if NET8_0_OR_GREATER
	/// <summary>
	/// Overloaded calls whose choice MoonSharp and C# should agree on: the arguments fit without a conversion, and no overload has
	/// an optional or params parameter, or one that is a base type of another's.
	/// </summary>
	static void CheckOverloads(string mode)
	{
		object[] values = { 1.5, 1e300, "s", true, new KA(), new SV(2), EI.B };
		int n = 0, bad = 0;
		foreach (Type t in Gen.Overloads)
		{
			if (mode == "gen") UserData.RegisterType(MoonSharp.Generated.GeneratedUserData.CreateDescriptor(t));
			else UserData.RegisterType(t, (InteropAccessMode)Enum.Parse(typeof(InteropAccessMode), mode));
			dynamic o = Activator.CreateInstance(t);
			var s = new Script();
			s.Globals["o"] = UserData.Create((object)o);
			Closure f = s.DoString("return function(...) return o:F(...) end").Function;
			foreach (object[] args in new[] { new object[0] }.Concat(values.SelectMany(a => new[] { new[] { a } }.Concat(values.Select(b => new[] { a, b })))))
			{
				string right;
				try { right = args.Length == 0 ? o.F() : args.Length == 1 ? o.F((dynamic)args[0]) : o.F((dynamic)args[0], (dynamic)args[1]); }
				catch (Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { continue; }
				string got;
				try { got = f.Call(args).String; } catch (Exception e) { got = e.Message; }
				n++;
				if (got != right && bad++ < 10) Console.WriteLine("  " + t.Name + ".F(" + string.Join(", ", args.Select(x => G.S(x))) + "): C# " + right + ", script " + got);
			}
		}
		Console.WriteLine("overloads: " + n + " calls as in C#, " + bad + " differ");
	}

	/// <summary>The lines of shapes.lua, each run twice in one script, and the members that each type has.</summary>
	static int RunShapes(string mode, string lua, string output)
	{
		if (mode == "gen") MoonSharp.Generated.GeneratedUserData.RegisterAll();
		else foreach (Type t in Shapes.All.Types) UserData.RegisterType(t, (InteropAccessMode)Enum.Parse(typeof(InteropAccessMode), mode));
		UserData.RegisterType<Shapes.EU>();
		UserData.RegisterType<Shapes.EN>();
		var s = new Script();
		s.Globals["EU"] = typeof(Shapes.EU);
		s.Globals["abs"] = Shapes.Abs.Make();
		s.Globals["idef"] = UserData.Create(new Shapes.Impl(), UserData.GetDescriptorForType(typeof(Shapes.IDef), false));
		using (var w = new StreamWriter(output))
		{
			foreach (Type t in Shapes.All.Types)
			{
				string name = t.Name.Split('`')[0];
				s.Globals[name] = t;
				if (t == typeof(Shapes.Rec)) s.Globals["o" + name] = new Shapes.Rec(4);
				else if (!t.IsAbstract) s.Globals["o" + name] = Activator.CreateInstance(t);
				var d = (MoonSharp.Interpreter.Interop.BasicDescriptors.DispatchingUserDataDescriptor)UserData.GetDescriptorForType(t, false);
				w.WriteLine("member " + name + ": " + string.Join(" ", d.Members.Select(m => m.Key).OrderBy(x => x, StringComparer.Ordinal)));
			}
			int line = 0;
			foreach (string code in File.ReadAllLines(lua))
			{
				line++;
				for (int k = 0; k < 2; k++)
				{
					string r;
					try { r = s.DoString(code).ToDebugPrintString(); } catch (Exception e) { r = e.GetType().Name + ": " + e.Message.Split('\n')[0]; }
					w.WriteLine(line + "." + k + " " + Printable(Address.Replace(r, "$1")) + "   <- " + code);
				}
			}
		}
		return 0;
	}
#endif

	static string RunForms(string[] blocks, ref int ops, ref int chunks)
	{
		var w = new StringBuilder();
		List<string> basis = null;
		foreach (string block in blocks)
		{
			int nl = block.IndexOf('\n');
			string[] head = block.Substring(0, nl).Split(' ');
			List<string> r = Run(block.Substring(nl + 1));
			Interlocked.Increment(ref chunks);
			Interlocked.Add(ref ops, r.Count);
			if (basis == null)
			{
				basis = r;
				for (int i = 0; i < r.Count; i++) w.Append(head[0] + "." + (i + 1) + " " + r[i] + "\n");
				continue;
			}
			for (int i = 0; i < Math.Max(r.Count, basis.Count); i++)
			{
				string x = i < basis.Count ? basis[i] : "MISSING", y = i < r.Count ? r[i] : "MISSING";
				if (x != y && Mismatch.Replace(x, "E:mismatch") != Mismatch.Replace(y, "E:mismatch")) { w.Append(head[0] + "." + (i + 1) + "!" + head[1] + " " + y + "\n"); break; }
			}
		}
		return w.ToString();
	}

	static object New(string type)
	{
		Type t = Named[type];
		if (t == typeof(SV)) return new SV(3);
		if (t == typeof(SP)) return new SP(3);
		if (t == typeof(CMP)) return new CMP(3);
		return Activator.CreateInstance(t);
	}

	static List<string> Run(string code)
	{
		foreach (var kv in Statics) kv.Key.SetValue(null, kv.Value);
		G.Trace.Length = 0;
		s_Results = new List<string>();
		s_Watched = new List<DynValue>();
		var s = new Script(CoreModules.Preset_Complete | CoreModules.Int64);
		s.Options.ExactInt64Interop = s_Exact;
		foreach (var kv in Named) if (!kv.Value.IsInterface && !kv.Value.IsGenericType) s.Globals[kv.Key] = kv.Value;
		s.Globals["new"] = (Func<string, DynValue>)(t => { DynValue v = UserData.Create(New(t)); s_Watched.Add(v); return v; });
		s.Globals["noise"] = (Func<string, DynValue>)(t => UserData.Create(New(t)));
		s.Globals["other"] = (Func<string, object>)(t => t == "KC" ? (object)new KC { K = 7 } : new KI());
		s.Globals["Ext"] = typeof(Ext);
		s.Globals["log"] = DynValue.NewCallback((c, a) => { G.Trace.Append("log" + string.Join(",", a.GetArray().Select(x => G.F(x)).ToArray()) + ";"); return DynValue.Void; });
		s.Globals["mute"] = DynValue.NewCallback((c, a) =>
		{
			int length = G.Trace.Length;
			Try(a[0]);
			G.Trace.Length = length;
			return DynValue.Void;
		});
		s.Globals["rec"] = DynValue.NewCallback((c, a) =>
		{
			G.Trace.Length = 0;
			string r = Try(a[0]);
			s_Results.Add(r + " | " + Printable(G.Trace.ToString()) + " | " + Printable(string.Join(" ", s_Watched.Select(x => G.S(x.UserData.Object)).ToArray())));
			return DynValue.Void;
		});
		s.DoString(@"
			function pack(...) return { n = select('#', ...), ... } end
			function get(ok, ...) if ok then return ... end error((...), 0) end
			local mt = { __index = function(t, k) return function(self, ...) return 'any', k, select('#', ...) end end }
			TX = setmetatable({}, mt)
			TM = { Alpha = function(self, x) return 'T', x end, count = function(...) return select('#', ...) end, Gamma = 5 }
			TN = { Alpha = TM.Alpha, count = TM.count, Gamma = 5 }
			TI = setmetatable({}, { __index = TM })
			NZ = { TX, TM, TI, 'str', 5, nil, true }");
		try { s.DoString(code, null, "s"); }
		catch (Exception e) { s_Results.Add("CHUNK " + e.GetType().Name + " " + ((e as InterpreterException)?.DecoratedMessage ?? e.Message)); }
		return s_Results;
	}

	static readonly Regex Position = new Regex(@"^(s|chunk_\d+):\([^)]*\): "), Address = new Regex(@"(userdata|table|function|builtin|Function|Table|UserData)(: )[0-9A-Fa-f]+");
	static readonly Regex Name = new Regex(@"(local|upvalue|global|field|method|constant) '[^']*' \(a (\w+) value\)");
	// As LOOSE in compare.py.
	static readonly Regex Mismatch = new Regex(@"^E:(function call doesn't match any overload|cannot convert a \w+ to a clr type [^|]*?|cannot access field \S+ of [^|]*?|userdata member \S+ cannot be assigned to\.|attempt to access instance member \S+ from a static userdata)(?= \|)");

	static string Printable(string s) { return new string(s.Select(c => c < ' ' ? (char)(c + 0x2400) : c).ToArray()); }

	static string Try(DynValue f)
	{
		string r;
		try { DynValue v = f.Function.Call(); r = v.Type == DataType.Void ? "()" : G.F(v); }
		catch (InterpreterException e) { r = "E:" + Name.Replace(Position.Replace(e.Message, ""), "a $2 value").Trim(); }
		catch (Exception e) { r = "X:" + e.GetType().Name + ":" + e.Message.Split('\n')[0].Split(new[] { " (Parameter" }, StringSplitOptions.None)[0].TrimEnd('.'); }
		return Printable(Address.Replace(r, "$1"));
	}
}
