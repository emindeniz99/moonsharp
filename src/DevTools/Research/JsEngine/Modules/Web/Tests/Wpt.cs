using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using JsEngine;

// Runs tests of https://github.com/web-platform-tests/wpt that need no page: each file, and each variant of it, in an engine of its own.
static class Wpt
{
	public static int Run(string wpt, string list, string[] options, Func<Action<string>, JsLibrary[], Engine> make)
	{
		string Option(string name) { int at = Array.IndexOf(options, name); return at < 0 ? null : options[at + 1]; }
		string only = Option("--only") ?? "", expectedFile = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(list)), "expected.txt");
		var got = new List<string>();
		int files = 0, passed = 0, failed = 0;

		foreach (string line in File.ReadAllLines(list))
		{
			string test = line.Split('#')[0].Trim();

			if (test.Length == 0 || !test.Contains(only))
				continue;

			string text = File.ReadAllText(Path.Combine(wpt, test));
			string[] meta = text.Split('\n').Where(l => l.StartsWith("// META:")).Select(l => l.Substring(8).Trim()).ToArray();
			string[] variants = meta.Where(m => m.StartsWith("variant=")).Select(m => m.Substring(8)).DefaultIfEmpty("").ToArray();

			foreach (string variant in variants)
			{
				files++;
				string name = test + variant;
				JsonElement? result = One(wpt, test, variant, text, meta, make, out string wrong);

				if (result == null || result.Value.GetProperty("status").GetInt32() != 0)
				{
					failed++;
					got.Add(name + "\t(the file)\t" + (wrong ?? result.Value.GetProperty("message").ToString()));
				}

				if (result != null)
					foreach (JsonElement t in result.Value.GetProperty("tests").EnumerateArray())
						if (t[1].GetInt32() == 0)
							passed++;
						else
						{
							failed++;
							got.Add(name + "\t" + t[0] + "\t" + t[2]);
						}
			}
		}

		if (Option("--out") != null)
			File.WriteAllLines(Option("--out"), got.Select(l => l.Replace('\n', ' ')));

		string Key(string l) { string[] parts = l.Replace('\n', ' ').Split('\t'); return parts[0] + "\t" + parts[1]; }
		var known = new HashSet<string>(File.Exists(expectedFile) ? File.ReadAllLines(expectedFile).Where(l => l.Length > 0 && l[0] != '#' && l.Contains(only)).Select(Key) : new string[0]);
		var now = new HashSet<string>(got.Select(Key));
		string[] worse = got.Where(l => !known.Contains(Key(l))).ToArray(), better = known.Where(l => !now.Contains(l)).ToArray();

		foreach (string l in worse.Take(40))
			Console.WriteLine("WORSE: " + (l.Length > 330 ? l.Substring(0, 330) : l).Replace('\n', ' '));

		foreach (string l in better.Take(20))
			Console.WriteLine("better: " + l);

		Console.WriteLine(files + " files with their variants, " + (passed + failed) + " tests: " + passed + " pass, " + failed + " do not, " + worse.Length + " worse and " + better.Length + " better than expected.txt");
		return worse.Length > 0 || better.Length > 0 ? 1 : 0;
	}

	static JsonElement? One(string wpt, string test, string variant, string text, string[] meta, Func<Action<string>, JsLibrary[], Engine> make, out string wrong)
	{
		string report = null, folder = Path.GetDirectoryName(test), unhandled = null;
		string Find(string path) { return Path.Combine(wpt, path.StartsWith("/") ? path.Substring(1) : Path.Combine(folder, path)); }
		using Engine engine = make(l => unhandled = unhandled ?? l, new JsLibrary[0]);

		try
		{
			JsValue shell = engine.NewObject();
			shell.Set("test", test);
			shell.Set("variant", variant);
			shell.Set("report", engine.NewFunction("report", a => { report = a[0].AsString(); return default(JsValue); }));
			shell.Set("text", engine.NewFunction("text", a => File.ReadAllText(Find(a[0].AsString()))));
			engine.Global.Set("shell", shell);
			engine.Run(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "harness.js")), "harness.js");
			engine.Run(File.ReadAllText(Path.Combine(wpt, "resources/testharness.js")), "testharness.js");
			engine.Run("shellStart()");

			foreach (string script in meta.Where(m => m.StartsWith("script=")).Select(m => m.Substring(7)))
				engine.Run(File.ReadAllText(Find(script)), script);

			engine.Run(text, test);

			for (int k = 0; k < 2000 && report == null; k++)
			{
				// Those of the clock compare it with setTimeout.
				if (test.StartsWith("hr-time/"))
					System.Threading.Thread.Sleep(10);

				engine.Tick(0.01);
			}
		}
		catch (JsException e)
		{
			wrong = e.Message;
			return null;
		}

		wrong = report == null ? "it does not end" + (unhandled != null ? ": " + unhandled : "") : null;
		return report == null ? (JsonElement?)null : JsonDocument.Parse(report).RootElement;
	}
}
