using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using JsEngine;

// Some functions of a file of random ones, and the texts around them.
sealed class Case
{
	const int Together = 12;
	public static bool IsWhole;
	public static int Refused;

	public string Name { get; private set; }
	readonly Random m_Random;
	string m_Head, m_Drive;
	readonly List<string> m_Functions = new List<string>();
	bool m_IsMixed, m_IsTop, m_HasEval; // m_HasEval: some call eval by its name, which reads the variables around it: a file needs the text for that

	Case(int seed) { m_Random = new Random(seed); }

	// The same for both kinds of files: the names that functions use, and what calls them.
	public static IEnumerable<Case> From(string file, int seed)
	{
		string[] lines = File.ReadAllLines(file);
		int first = Array.FindIndex(lines, l => l.StartsWith("add(")), last = Array.FindLastIndex(lines, l => l.StartsWith("add("));
		bool isMixed = !lines[first - 1].Contains("let H");
		string head = string.Join("\n", lines.Skip(1).Take(first - 1).Where(l => !l.StartsWith("const tests") && !l.StartsWith("function add") && !l.StartsWith("const add")));
		string tail = string.Join("\n", lines.Skip(last + 1));
		string loop = tail.Substring(tail.IndexOf("for (let k = 0; k < tests"));
		loop = loop.Substring(0, loop.LastIndexOf("})();\nreturn () =>"));
		string lists = tail.Substring(0, tail.IndexOf("(async () =>"));

		if (isMixed)
			head = head.Replace("function p(x) {", "function p(x) { HIT();");
		else
			head = "const NAMES = 0;\n" + head.Replace("const L = (...a) => {", "const L = (...a) => { HIT();");

		head += "\nFunction.prototype.toString = () => 'text of a function';"; // a file can leave the texts out
		// drive: all of them, as often as somebody wants, from the same beginning. held: what a limit left.
		string drive = lists + "const held = [];\nasync function drive(tests) {\n" + (isMixed ? "out.length = 0; Base.made = 0; restore();" : "text.length = 0; delete G.o; delete G.l; G.h = null;") +
			"\n" + loop.Replace("try { let v = tests[k](L, it, G, call, forms, H);", "try { let v = tests[k](L, it, G, call, forms, H); if (held.length < 40) held.push(v);") +
			"\nheld.length = 0; return " + (isMixed ? "out" : "text") + ".join('\\n');\n}\n" +
			"async function after() { " + (isMixed ? "out.length = 0; line = ''; steps = said = fews = 0; restore(); return ''" :
			"line = []; left = 60; for (const v of held.splice(0)) { try { L('held', v && typeof v.next === 'function' ? v.next(1) : 0); } catch (e) { L('!' + e.name); } } return line.join(' ')") + "; }\n";
		var functions = new List<(string Kind, string Text)>();

		foreach (string line in lines.Skip(first).Take(last - first + 1))
		{
			int comma = line.IndexOf('"') - (isMixed ? 0 : 2);
			string text = JsonSerializer.Deserialize<string>(line.Substring(line.IndexOf('"', isMixed ? 0 : comma), line.LastIndexOf(");") - line.IndexOf('"', isMixed ? 0 : comma)).Trim());

			if (!isMixed && line.StartsWith("add('top'"))
			{
				text = JsonSerializer.Deserialize<string>(line.Substring("add('top', ".Length, line.Length - "add('top', ".Length - 2));
				functions.Add(("top", text));
			}
			else
				functions.Add(("", isMixed ? text : "function (L, it, G, call, forms, H) { " + text + " }"));
		}

		int number = 0;
		string name = Path.GetFileNameWithoutExtension(file);

		foreach (bool hasEval in new[] { false, true })
		{
			List<string> all = functions.Where(f => f.Kind == "" && HasEval(f.Text) == hasEval).Select(f => f.Text).ToList();

			for (int k = 0; k < all.Count; k += Together, number++)
			{
				var c = new Case(seed * 7919 + number) { Name = name + (hasEval ? " with eval from " : " from ") + k, m_Head = head, m_Drive = drive, m_IsMixed = isMixed, m_HasEval = hasEval };
				c.m_Functions.AddRange(all.Skip(k).Take(Together));
				yield return c;
			}
		}

		foreach ((string kind, string text) in functions.Where(f => f.Kind == "top" && !HasEval(f.Text)))
			yield return new Case(seed * 7919 + ++number) { Name = name + " top " + number, m_Head = head.Replace("turn = 0, left = 0;", "turn = " + number % 23 + ", left = 60;") + "\nH = forms[" + number % 22 + "]; G.step = " + number % 2 + ";",
				m_Drive = "globalThis.LINE = () => line.join(' ');\n" + text, m_IsTop = true };
	}

	// ---- texts ----

	// What the functions are in this text, without those that it cannot have: strict code refuses `with` and more.
	List<string> Fitting(bool isModule, IEnumerable<string> functions)
	{
		using var engine = new Engine(new EngineOptions { Libraries = { JsLibrary.TypedArrays, JsLibrary.BigIntegers } });
		return functions.Where(f =>
		{
			try
			{
				if (isModule)
					engine.CompileModule("(" + f + ")", "a.js");
				else
					engine.Compile("(" + f + ")");

				return true;
			}
			catch (JsException) { return false; }
		}).ToList();
	}

	static bool HasEval(string text) { return System.Text.RegularExpressions.Regex.IsMatch(text, @"\beval\("); }

	string Script(List<string> functions)
	{
		return m_IsTop ? m_Head + "\n" + m_Drive : "(function () {\n" + m_Head + "\n" + m_Drive + "const tests = [\n" + string.Join(",\n", functions) + "\n];\nreturn { drive, after, tests };\n})()";
	}

	string Module(IEnumerable<string> functions)
	{
		return m_IsTop ? m_Head + "\n" + m_Drive : m_Head + "\n" + m_Drive.Replace("async function", "export async function") + string.Concat(functions.Select((f, k) => "export const t" + k + " = " + f + ";\n"));
	}

	// ---- one way to run them ----

	public sealed class Way
	{
		public string Name, Form = "script", From = "text", With = "";
		public bool IsStrict { get { return Form == "module" || Form == "package-module" || Form == "npm"; } }
	}

	public static readonly Way[] Ways = Make().ToArray();

	static IEnumerable<Way> Make()
	{
		foreach (string form in new[] { "script", "module", "package-module", "npm", "package", "commonjs" })
			foreach (string from in form == "script" || form == "module" ? new[] { "text", "source", "places", "code", "cache", "key" } : new[] { "text", "cache" })
				foreach (string with in from == "text" ? new[] { "", "limits", "profile", "debugger", "heap", "ts" } : from == "source" ? new[] { "", "limits", "heap" } : new[] { "", "limits" })
					if (with != "ts" || form == "script" || form == "module")
						yield return new Way { Name = form + (with != "" ? " with " + with : "") + " from " + from, Form = form, From = from, With = with };

		foreach (string from in new[] { "text", "source" }) // with HotReload an engine has no cache
			yield return new Way { Name = "module after a reload from " + from, Form = "module", From = from, With = "reload" };
	}

	public sealed class Live : IDisposable
	{
		public Engine Engine;
		public Func<string, JsValue> Get;
		public JsValue Tests;
		public string Top;
		public bool IsCut; // a limit ended something that nobody waits for
		public JsProfile Profile;
		public bool CountsHeap;

		public void Dispose()
		{
			Profile?.Stop();

			if (CountsHeap)
				Engine.CountHeap();

			Engine?.Dispose();
		}
	}

	static byte[] Save(CompiledScript s, string from)
	{
		var stream = new MemoryStream();
		s.Save(stream, from == "source" ? JsBytecode.Source : from == "places" ? JsBytecode.Places : JsBytecode.Code);
		return stream.ToArray();
	}

	static EngineOptions Options(Way way)
	{
		var o = new EngineOptions { Libraries = { JsLibrary.TypedArrays, JsLibrary.BigIntegers }, HotReload = way.With == "reload" };

		if (way.With == "limits")
			(o.TimeLimitMs, o.MemoryLimit) = (50000, 1L << 30);

		return o;
	}

	public Action<Runtime> Prepare = r => r.Define("HIT", (q, at, n, to) => { q.Stack[to].SetEmpty(Tag.Undefined); return true; });

	public Action<Runtime, Func<JsValue>> CutLoad; // a limit in the loading, before it is done as always

	List<string> m_Sloppy, m_Strict;

	// Some random programs have no end, in Node too.
	public bool HasEnd()
	{
		if (m_IsTop)
			return true;

		bool isLimit = false;
		using var engine = new Engine(new EngineOptions { TimeLimitMs = 5000, UnhandledError = e => { isLimit |= e.IsLimit; }, Libraries = { JsLibrary.TypedArrays, JsLibrary.BigIntegers } });
		Prepare(engine.Used);

		try
		{
			JsValue main = engine.Run(Script(Functions(Ways[0])));
			main.Get("drive").Call(main.Get("tests"));
			engine.Tick();
			return !isLimit;
		}
		catch (JsException e) { return !e.IsLimit; }
	}

	List<string> Functions(Way way) { return way.IsStrict ? m_Strict ??= Fitting(true, m_Functions) : m_Sloppy ??= Fitting(false, m_Functions); }

	// Null: this way does not exist for this text.
	public Live Start(Way way)
	{
		if (m_IsMixed && (way.Form == "package" || way.Form == "package-module")) // it changes the library, which a package does not see
			return null;

		if (m_IsTop && (way.Form == "package" || way.Form == "commonjs" || way.With == "reload"))
			return null;

		if (m_HasEval && (way.From == "places" || way.From == "code"))
			return null;

		List<string> functions = Functions(way);
		string text = way.IsStrict ? Module(functions) : Script(functions), name = way.With == "ts" ? "m.ts" : way.Form == "npm" || way.Form == "commonjs" ? "node_modules/m/index.js" : "m.js";
		string now = text;
		EngineOptions options = Options(way);
		var files = new ConcurrentDictionary<string, byte[]>();
		JsCache cache = way.From != "cache" && way.From != "key" ? null : new JsCache("1", n => files.TryGetValue(n, out byte[] b) ? b : null, (n, b) => files[n] = b);
		cache = way.From == "key" ? cache.WithKey(new byte[32]) : cache;

		if (way.Form == "commonjs")
			text = now = "module.exports = " + text;
		else if (way.Form == "package")
			text = now = "var T = " + text;

		if (way.With == "reload")
		{
			// Some functions were others, or as in the text after.
			List<string> old = functions.Select(f => m_Random.Next(2) == 0 ? functions[m_Random.Next(functions.Count)] : f).ToList();

			if (m_Random.Next(3) == 0 && old.Count > 1)
				old.RemoveAt(old.Count - 1);

			now = Module(old);
		}

		byte[] Bytes(string code, bool isModule)
		{
			using var maker = new Engine(Options(new Way()));
			maker.Used.WantsAll = way.From != "source";
			Prepare(maker.Used);
			return Save(isModule ? maker.CompileModule(code, name) : maker.Compile(code, name), way.From);
		}

		bool isFile = way.From == "source" || way.From == "places" || way.From == "code";
		byte[] bytes = isFile && way.With != "reload" ? Bytes(text, way.IsStrict) : null;

		JsSource Load(string specifier, string from) { return specifier != name ? null : bytes != null ? new JsSource(name, bytes) : isFile ? new JsSource(name, Bytes(now, true)) : new JsSource(name, now); }

		if (way.Form == "package-module")
			options.Libraries.Add(JsPackage.Module("m", () => text));
		else if (way.Form == "package")
			options.Libraries.Add(JsPackage.Global("T", () => text));
		else if (way.Form == "npm" || way.Form == "commonjs")
			options.Libraries.Add(new JsPackages(p => p == name || p == "node_modules/m/package.json", p => p == name ? text : "{ \"name\": \"m\", \"main\": \"index.js\"" + (way.Form == "npm" ? ", \"type\": \"module\"" : "") + " }").Library);
		else
			options.ModuleLoader = Load;

		Live Open()
		{
			var live = new Live();
			options.UnhandledError = e => { if (e.InnerException != null) throw new Exception("unhandled", e); live.IsCut |= e.IsLimit; };
			live.Engine = new Engine(options);
			Prepare(live.Engine.Used);
			live.Engine.Used.WantsAll = IsWhole;

			if (way.With == "profile")
				live.Profile = live.Engine.StartProfiling();
			else if (way.With == "heap")
			{
				live.Engine.RecordHeap();
				live.CountsHeap = true;
			}
			else if (way.With == "debugger")
			{
				var debugger = new Runtime.ScriptDebugger(live.Engine.Used) { IsOn = true, StopsAtAll = true };
				debugger.Stopped = (reason, error) => StepKind.Into;
				debugger.Pause();
			}

			JsValue main;
			JsValue load()
			{
				if (way.Form == "script")
					return bytes != null ? live.Engine.Load(bytes).Run() : live.Engine.Run(text, name);

				return way.Form == "package" ? live.Engine.Run("T") : way.Form == "commonjs" ? live.Engine.Import("m").Get("default") : live.Engine.Import(way.Form == "module" ? name : "m");
			}

			try
			{
				if (CutLoad != null)
					CutLoad(live.Engine.Used, load);

				main = load();
			}
			catch (JsException e) when (m_IsTop && e.InnerException == null)
			{
				Settle(live, () => default(JsValue), out _); // what waits in promises runs all the same
				live.Top = "ends with " + e.ErrorText.Split(':', '\n')[0];
				return live;
			}

			if (m_IsTop)
			{
				Settle(live, () => main, out string end);
				live.Top = "ends " + end;
				return live;
			}

			live.Get = key => main.Get(key);
			live.Tests = way.IsStrict ? live.Engine.NewArray() : main.Get("tests");

			for (int k = 0; way.IsStrict && k < functions.Count; k++)
				live.Tests.Set(k, main.Get("t" + k));

			return live;
		}

		if (cache != null)
		{
			options.Cache = cache;

			using (Live first = Open()) // the first start of a game
			{
				if (!m_IsTop && m_Random.Next(2) == 0)
					Drive(first);

				first.Engine.Used.Cache = null;
				cache.Write();
				SpinWait.SpinUntil(() => files.Count > 0 || cache.LastError != null, 20000); // Tick can have begun it on another thread

				if (cache.LastError != null)
					throw new Exception("the cache", cache.LastError);
			}
		}

		int loaded = cache?.Loaded ?? 0;
		Live second = Open();

		if (cache != null && cache.Loaded == loaded && way.With != "debugger" && !m_HasEval)
			throw new Exception("nothing came from the cache");

		if (way.With == "reload")
		{
			Drive(second);
			now = text;
			second.Engine.Reload(name);
			JsValue main = second.Engine.Import(name);
			second.Get = key => main.Get(key);
			second.Tests = second.Engine.NewArray();

			for (int k = 0; k < functions.Count; k++)
				second.Tests.Set(k, main.Get("t" + k));
		}

		return second;
	}

	static JsValue Settle(Live live, Func<JsValue> begin, out string how)
	{
		JsValue result = default(JsValue);
		how = "waits";

		try
		{
			JsValue promise = begin();

			for (int k = 0; k < 6; k++)
			{
				live.Engine.Tick();

				if (promise.Type != JsType.Object || promise.TryGetResult(out result))
				{
					how = "ended";
					break;
				}
			}
		}
		catch (JsException e) when (e.InnerException == null) { how = "! " + e.ErrorText.Split('\n')[0]; }

		return result;
	}

	public string Drive(Live live)
	{
		if (m_IsTop)
			return live.Top + "\n" + (live.Engine.Global.Get("LINE").Type == JsType.Function ? live.Engine.Global.Get("LINE").Call().ToString() : "");

		JsValue result = Settle(live, () => live.Get("drive").Call(live.Tests), out string how);
		return how == "ended" ? result.ToString() : how;
	}

	public string After(Live live)
	{
		JsValue result = Settle(live, () => live.Get("after").Call(), out string how);
		return how == "ended" ? result.ToString() : how;
	}

	public bool IsTop { get { return m_IsTop; } }

	public IEnumerable<string> Run(Func<string, bool> begin)
	{
		var wanted = new Dictionary<bool, string>();
		var wrong = new List<string>();

		foreach (Way way in Ways)
		{
			if (!begin(way.Name))
				continue;

			string said;

			try
			{
				using Live live = Start(way);

				if (live == null)
					continue;

				said = Drive(live);

				if (!m_IsTop && Drive(live) is string again && again != said)
					said = "the second time is another: " + Difference(said, again);
			}
			catch (NotSupportedException) { Interlocked.Increment(ref Refused); continue; }
			catch (Exception e) { said = "exception " + e; }

			if (!wanted.ContainsKey(way.IsStrict))
			{
				wanted[way.IsStrict] = said;

				if (said.StartsWith("exception") || said.StartsWith("the second") || said == "waits")
				{
					wrong.Add(way.Name + ": " + Short(said));
					break;
				}
			}
			else if (said != wanted[way.IsStrict])
				wrong.Add(way.Name + ": " + Difference(wanted[way.IsStrict], said));
		}

		return wrong;
	}

	static string Short(string s) { return s.Length > 1200 ? s.Substring(0, 1200) : s; }

	public static string Difference(string a, string b)
	{
		if (b.StartsWith("exception"))
			return Short(b);

		string[] x = a.Split('\n'), y = b.Split('\n');

		for (int k = 0; k < Math.Max(x.Length, y.Length); k++)
		{
			string p = k < x.Length ? x[k] : "", q = k < y.Length ? y[k] : "";

			if (p == q)
				continue;

			int at = 0;

			while (at < p.Length && at < q.Length && p[at] == q[at])
				at++;

			int from = Math.Max(0, at - 60);
			return "line " + k + "\n   wanted " + p.Substring(from, Math.Min(200, p.Length - from)) + "\n   and is " + q.Substring(from, Math.Min(200, q.Length - from));
		}

		return "";
	}

	// The texts for Node (node.mjs), and what they say here.
	public void Write(string folder)
	{
		Directory.CreateDirectory(folder);

		foreach (Way way in new[] { Ways.First(w => w.Form == "script"), Ways.First(w => w.Form == "module") })
		{
			string name = Path.Combine(folder, way.IsStrict ? "module" : "script");
			File.WriteAllText(name + (way.IsStrict ? ".mjs" : ".js"), way.IsStrict ? Module(Functions(way)) : Script(Functions(way)));
			using Live live = Start(way);
			File.WriteAllBytes(name + ".said", System.Runtime.InteropServices.MemoryMarshal.AsBytes(Drive(live).AsSpan()).ToArray()); // it can have halves of a character
		}
	}
}
