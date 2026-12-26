// packages-hostile cases:               what a package.json, a file of a package or JSX can do that is hard to bear, one for each line
// packages-hostile packages SEED COUNT: random folders node_modules whose package.json are cut, doubled and mixed, and scripts that import and require from them
// packages-hostile jsx SEED COUNT:      random texts of JSX, whole and broken
// All with limits for time and memory. What comes out is a value or a JsException, soon.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using JsEngine;

static partial class Program
{
	const int TimeLimit = 200;
	const long MemoryLimit = 24 << 20;

	static string Repeat(string s, int n) { return string.Concat(Enumerable.Repeat(s, n)); }

	// What the import of main.js from these files gives, on a thread with as much stack as the main one of an iPhone.
	static string Import(Dictionary<string, string> files, int times = 1, Action<EngineOptions> change = null)
	{
		var results = new List<string>();
		var thread = new Thread(() =>
		{
			var options = new EngineOptions { TimeLimitMs = TimeLimit, MemoryLimit = MemoryLimit, UnhandledError = e => { }, Libraries = { JsJsx.Library, new JsPackages(files.ContainsKey, path => files[path]).Library } };
			change?.Invoke(options);
			using var engine = new Engine(options);

			for (int k = 0; k < times; k++)
			{
				long start = Stopwatch.GetTimestamp(), bytes = GC.GetAllocatedBytesForCurrentThread();
				string result;

				try
				{
					JsValue main = engine.Import("./main.js");
					engine.Tick();
					result = main.TryGetResult(out JsValue v) ? "" + (v.Type == JsType.Object ? v.Get("default") : v) : "waits";
				}
				catch (JsException e) { result = e.ErrorText; }
				catch (System.IO.IOException e) { result = "the host's own: " + e.Message; } // as with every function of the host
				catch (Exception e) { result = e.ToString(); }

				double ms = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
				bytes = GC.GetAllocatedBytesForCurrentThread() - bytes >> 20;
				results.Add(result + (ms > 5 * TimeLimit ? " in " + ms.ToString("F0") + " ms" : "") + (bytes > 400 ? " with " + bytes + " MB of garbage" : ""));
			}
		}, 1 << 20);
		thread.Start();
		thread.Join();
		return string.Join(" | ", results);
	}

	static Dictionary<string, string> Files(string script, string config, string more = "a", string text = "export default 'here'")
	{
		return new Dictionary<string, string> { ["main.js"] = script, ["node_modules/a/package.json"] = config, ["node_modules/a/" + more] = text };
	}

	static int s_Bad, s_Count;

	static void Is(string name, string got, string expected)
	{
		s_Count++;

		if (got == expected || expected.EndsWith("*") && got.StartsWith(expected.TrimEnd('*')) && !got.EndsWith(" ms") && !got.EndsWith(" MB of garbage"))
			return;

		s_Bad++;
		Console.WriteLine("WRONG " + name + ":\n  expected " + expected + "\n  got      " + got.Substring(0, Math.Min(got.Length, 700)));
	}

	static int Cases()
	{
		const string main = "import x from 'a'; export default x;";
		// The registers of a script that waits are not where the engine reads a package.json.
		Is("import() in a script that waits", Import(Files("const x = await import('a'); export default x.default", "{}", "index.js")), "here");
		Is("many stars", Import(Files("import x from 'a/" + new string('y', 100000) + "'", "{\"exports\":{\"./*\":\"./" + new string('*', 100000) + "\"}}")), "Error: *");
		Is("many patterns", Import(Files("import x from 'a/yyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyy'", "{\"exports\":{" + string.Join(",", Enumerable.Range(0, 20000).Select(k => "\"./" + new string('y', 20) + "*" + k + "\":\"./x\"")) + "}}")), "Error: *");
		Is("a specifier with many parts", Import(Files("import x from 'a/" + Repeat("b/../", 1000) + "x.js'; export default x", "{}", "x.js")), "here");
		Is("a config that is no JSON, twice", Import(Files("export default await import('a').catch(e => e.message) === await import('a').catch(e => e.message)", "{", "index.js")), "true");
		Is("a config that is no object, twice", Import(Files("export default await import('a').catch(e => e.message) === await import('a').catch(e => e.message)", "5", "index.js")), "true");
		Is("imports of itself", Import(Files("import x from 'a'", "{\"name\":\"a\",\"exports\":\"./x.js\",\"imports\":{\"#b\":\"a\",\"#c\":\"#c\",\"#d/*\":\"./*\"}}", "x.js", "import b from '#b'; import c from '#c'")), "Error: *");

		var circle = Files("import x from 'a'; export default x.n", "{}", "index.js", "exports.n = 1; const b = require('b'); exports.n = b.n + 1;");
		circle["node_modules/b/index.js"] = "exports.n = require('a').n + 1;";
		Is("a circle of require", Import(circle), "3");
		var chain = new Dictionary<string, string> { ["main.js"] = "import x from './0.cjs'; export default x;" };

		for (int k = 0; k < 20000; k++)
			chain[k + ".cjs"] = "module.exports = require('./" + (k + 1) + ".cjs') + 1;";

		chain["20000.cjs"] = "module.exports = 0;";
		Is("a long chain of require", Import(chain), "RangeError: *");
		var imports = new Dictionary<string, string> { ["main.js"] = "import x from './0.js'; export default x;" };

		for (int k = 0; k < 20000; k++)
			imports[k + ".js"] = "import x from './" + (k + 1) + ".js'; export default x;";

		imports["20000.js"] = "export default 0;";
		Is("a long chain of import", Import(imports), "*");

		// A limit that comes while a package.json is read is no mistake of that file: the next call has a new one.
		string large = "{\"exports\":{\"import\":\"./x.js\"},\"y\":[" + string.Join(",", Enumerable.Repeat("[1,2,3]", 400000)) + "]}";
		Is("a config beyond the memory", Import(Files(main, large, "x.js"), 2), "RangeError: out of memory | RangeError: out of memory");
		var slow = Files(main, "{\"exports\":\"./x.js\"}", "x.js");
		int fails = 1;
		Is("a host whose disk fails once", Import(slow, 2, o =>
		{
			o.Libraries.RemoveAt(1);
			o.Libraries.Add(new JsPackages(slow.ContainsKey, path => path.EndsWith("package.json") && fails-- > 0 ? throw new System.IO.IOException("no disk") : slow[path]).Library);
		}), "the host's own: no disk | here");

		// ---- the collector, for the editor and builds ----

		foreach (var (name, text) in new[] { ("comments", "import" + Repeat("/**/", 60) + "x"), ("blanks", "import" + new string(' ', 100000) + "x"), ("many blanks", Repeat("import     ", 30000)), ("quotes", "import('" + new string('a', 100000)), ("comments that stay open", Repeat("import/*", 20000)) })
		{
			var files = new Dictionary<string, string> { ["main.js"] = "/*\n" + text.Replace("*/", "* /") + "*/ export default 1; `" + text + "`" };
			var packages = new JsPackages(files.ContainsKey, path => files[path]);
			var mistakes = new List<string>();
			var watch = Stopwatch.StartNew();
			var thread = new Thread(() =>
			{
				using var engine = new Engine(new EngineOptions { Libraries = { packages.Library } });
				packages.Collect(engine, new[] { "./main.js" }, mistakes);
			}) { IsBackground = true };
			thread.Start();
			Is("the collector: " + name, thread.Join(5000) ? "soon" : "never", "soon");
		}

		// ---- JSX ----

		string Jsx(string text) { return Import(new Dictionary<string, string> { ["main.js"] = "import x from './a.jsx'; export default x;", ["a.jsx"] = text, ["react/jsx-runtime"] = "" , ["node_modules/react/jsx-runtime.js"] = "export const jsx = (t, p) => t, jsxs = jsx, Fragment = 'f';" }); }
		Is("an element", Jsx("export default <a b='c'>x</a>"), "a");

		foreach (int deep in new[] { 50, 100000 })
		{
			string expected = deep < 1000 ? "a" : "*";
			Is("elements " + deep + " deep", Jsx("export default " + Repeat("<a>", deep) + Repeat("</a>", deep)), expected);
			Is("open elements " + deep + " deep", Jsx("export default " + Repeat("<a>", deep)), deep < 1000 ? "SyntaxError: *" : "*");
			Is("fragments " + deep + " deep", Jsx("export default " + Repeat("<>", deep) + Repeat("</>", deep)), deep < 1000 ? "f" : "*");
			Is("elements in attributes " + deep + " deep", Jsx("export default " + Repeat("<a b=", deep) + "'x'" + Repeat("/>", deep)), expected);
			Is("elements in braces " + deep + " deep", Jsx("export default " + Repeat("<a>{", deep / 2) + "1" + Repeat("}</a>", deep / 2)), expected);
			Is("a name with " + deep + " parts", Jsx("const a = {}; a.a = a; a.toString = () => 'a'; export default <a" + Repeat(".a", deep) + "/>"), "*");
		}

		Is("a long text", Jsx("export default <a>" + Repeat("x &amp; y\n  z ", 5000) + "</a>"), "a");
		Is("many attributes", Jsx("export default <a " + string.Join(" ", Enumerable.Range(0, 20000).Select(k => "b" + k + "='1'")) + "/>"), "*");
		Is("many entities that are none", Jsx("export default <a>" + Repeat("&", 200000) + "</a>"), "a");
		Is("an entity that does not end", Jsx("export default <a>&" + new string('a', 200000) + "</a>"), "a");
		Is("numbers of characters", Jsx("export default <a>&#0;&#x110000;&#xD800;&#99999999999999999999;&#x;&#;&#-1;</a>"), "a");
		Is("a name of the prototype", Jsx("export default <__proto__ __proto__={null} constructor='1' />"), "*");
		// The last ones, since the end of the stack ends the process.
		foreach (int deep in new[] { 100, 1000, 5000, 100000 })
			Is("conditions " + deep + " deep", Import(Files(main, "{\"exports\":" + Repeat("{\"import\":", deep) + "\"./x.js\"" + new string('}', deep) + "}", "x.js")), deep <= 100 ? "here" : "*");

		foreach (int deep in new[] { 1000, 100000 })
			Is("lists " + deep + " deep", Import(Files(main, "{\"exports\":" + new string('[', deep) + "\"./x.js\"" + new string(']', deep) + "}", "x.js")), "*");

		Console.WriteLine(s_Count + " cases, " + s_Bad + " wrong");
		return s_Bad == 0 ? 0 : 1;
	}

	static int Main(string[] args)
	{
		if (args[0] == "cases")
			return Cases();

		int seed = int.Parse(args[1]), count = int.Parse(args[2]), next = seed, bad = 0;
		long most = 0;
		var kinds = new HashSet<string>();
		var results = new SortedDictionary<string, int>();
		var threads = new List<Thread>();

		for (int w = 0; w < Math.Min(4, Environment.ProcessorCount); w++)
		{
			var thread = new Thread(() =>
			{
				for (int n; (n = Interlocked.Increment(ref next) - 1) < seed + count;)
				{
					var r = new Random(n);
					Dictionary<string, string> files = args[0] == "jsx" ? RandomJsx(r) : RandomPackages(r);
					long start = Stopwatch.GetTimestamp();
					string result = Import(files, 2);
					long ms = (Stopwatch.GetTimestamp() - start) * 1000 / Stopwatch.Frequency;
					bool isWrong = result.Contains("Exception") || result.Contains(" ms") || result.Contains(" MB of garbage");
					string kind = isWrong ? string.Join("\n", result.Split('\n').Take(4)) : result.Split('|')[0];

					lock (kinds)
					{
						most = Math.Max(most, ms);
						kind = kind.Substring(0, Math.Min(kind.Length, isWrong ? 2000 : 60));
						results[isWrong ? "WRONG" : kind] = (results.TryGetValue(isWrong ? "WRONG" : kind, out int before) ? before : 0) + 1;

						if (isWrong)
							bad++;

						if (isWrong && kinds.Add(kind) || count == 1)
							Console.WriteLine((isWrong ? "WRONG " : "") + n + ": " + result.Substring(0, Math.Min(result.Length, 1500)) + (count == 1 ? "\n" + string.Join("\n", files.Select(f => "== " + f.Key + "\n" + f.Value)) : ""));
					}
				}
			});
			threads.Add(thread);
			thread.Start();
		}

		threads.ForEach(t => t.Join());
		Console.WriteLine(string.Join(", ", results.OrderByDescending(p => p.Value).Take(12).Select(p => p.Value + " " + p.Key.Replace("\n", " "))));
		Console.WriteLine($"{count} cases, {bad} wrong, the longest {most} ms");
		return bad == 0 ? 0 : 1;
	}
}
