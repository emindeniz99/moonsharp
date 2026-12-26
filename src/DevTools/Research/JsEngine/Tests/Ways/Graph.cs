using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using JsEngine;

// A program of several modules that import one another: each module from the text, a file of one of the three kinds or the cache, in any mixture, must do what all do from their texts.
static class Graph
{
	static readonly string[] s_From = { "text", "source", "places", "code", "cache" };

	public static int RunAll(int seed, string file)
	{
		string[] lines = File.ReadAllLines(file);
		string head = JsonSerializer.Deserialize<string>(lines[0]), show = Environment.GetEnvironmentVariable("SHOW"), only = Environment.GetEnvironmentVariable("ONE");
		int bad = 0, runs = 0;

		for (int n = 1; n < lines.Length; n++)
		{
			if (only != null && n != int.Parse(only))
				continue;

			var texts = JsonSerializer.Deserialize<Dictionary<string, string>>(lines[n]);
			var random = new Random(seed * 7919 + n);
			string wanted = Run(head, texts, m => "text");

			if (show != null)
			{
				string folder = Path.Combine(show, n.ToString());
				Directory.CreateDirectory(folder);

				foreach (KeyValuePair<string, string> one in texts)
					File.WriteAllText(Path.Combine(folder, one.Key), one.Value);

				File.WriteAllText(Path.Combine(show, "head.js"), head);
				File.WriteAllText(Path.Combine(folder, "said"), wanted);
			}

			for (int k = 0; k < 8; k++)
			{
				int cut = k == 6 ? random.Next(1, 40) : 0;
				var from = texts.Keys.ToDictionary(m => m, m => k < 4 ? s_From[k + 1] : s_From[random.Next(5)]);
				string said = k == 7 ? Run(head, texts, null) : Run(head, texts, m => from[m], cut);
				string should = cut > 0 ? Run(head, texts, m => "text", cut) : wanted;
				runs++;

				if (said == should && !said.StartsWith("exception"))
					continue;

				bad++;
				Console.WriteLine("WRONG modules " + seed + " line " + n + ", " + (k == 7 ? "as a package" : string.Join(" ", from.Select(f => f.Key + ":" + f.Value))) + ": " + (cut > 0 ? "cut at " + cut + ", " : "") + Case.Difference(should, said));
			}
		}

		Console.WriteLine((bad == 0 ? "WAYS_PASS " : "WAYS_FAIL ") + "modules " + seed + ": " + (lines.Length - 1) + " programs, " + runs + " runs, " + bad + " wrong");
		return bad == 0 ? 0 : 1;
	}

	// cut: a limit ends the import when something is said for that time, or never; then it is asked for again.
	static string Run(string head, Dictionary<string, string> texts, Func<string, string> from, int cut = 0)
	{
		var made = new Dictionary<string, byte[]>();
		var kept = new Dictionary<string, byte[]>();
		var cache = new JsCache("1", n => kept.TryGetValue(n, out byte[] b) ? b : null, (n, b) => kept[n] = b);

		byte[] Bytes(string name, string kind)
		{
			if (made.TryGetValue(name, out byte[] bytes))
				return bytes;

			var stream = new MemoryStream();
			using var maker = new Engine();
			maker.CompileModule(texts[name], name).Save(stream, kind == "source" ? JsBytecode.Source : kind == "places" ? JsBytecode.Places : JsBytecode.Code);
			return made[name] = stream.ToArray();
		}

		string Once(bool isFirst)
		{
			var options = new EngineOptions { UnhandledError = e => { }, TimeLimitMs = 20000 };

			if (from == null) // of npm
			{
				options.Libraries.Add(new JsPackages(p => p.StartsWith("node_modules/m/") && texts.ContainsKey(p.Substring(15)), p => texts[p.Substring(15)]).Library);
			}
			else
			{
				options.ModuleLoader = (specifier, importer) =>
				{
					string name = specifier.Replace("./", "");
					return !texts.ContainsKey(name) ? null : from(name) == "text" || from(name) == "cache" ? new JsSource(name, texts[name]) : new JsSource(name, Bytes(name, from(name)));
				};

				if (texts.Keys.Any(m => from(m) == "cache")) // and then of those from a text too
					options.Cache = cache;
			}

			using var engine = new Engine(options);
			engine.Run(head);
			string end = "";
			int hits = 0;

			if (cut > 0 && !isFirst)
			{
				engine.Used.Define("HIT", (r, at, n, to) =>
				{
					if (++hits == cut)
						return r.Rethrow(r.NewError("cut"), true);

					r.Stack[to].SetEmpty(Tag.Undefined);
					return true;
				});

				try { engine.Import(from == null ? "m/m0.mjs" : "./m0.mjs"); }
				catch (JsException e) when (e.InnerException == null) { end = "! " + e.ErrorText.Split(':')[0] + " "; }
			}

			try
			{
				JsValue main = engine.Import(from == null ? "m/m0.mjs" : "./m0.mjs");

				for (int k = 0; k < 5; k++)
					engine.Tick();

				end += main.Type != JsType.Object || main.TryGetResult(out _) ? "ended" : "waits";
			}
			catch (JsException e) when (e.InnerException == null) { end += "! " + e.ErrorText.Split(':')[0]; }

			for (int k = 0; k < 5; k++)
				engine.Tick();

			return engine.Run("LOG.join('\\n') + '\\n' + LOG.last").AsString() + "\n" + end;
		}

		try
		{
			if (from != null && texts.Keys.Any(m => from(m) == "cache"))
			{
				Once(true);
				cache.Write();
				System.Threading.SpinWait.SpinUntil(() => kept.Count > 0, 1000);
			}

			return Once(false);
		}
		catch (Exception e) { return "exception " + e; }
	}
}
