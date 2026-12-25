using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JsEngine;

// Runs tests of https://github.com/web-platform-tests/wpt that need no page: each file, and each variant of it, in an engine of its own.
static class Wpt
{
	public static int Run(string wpt, string list, string[] options, Func<Action<string>, Action<JsRequest>, Action<JsSocket>, Engine> make)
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
				if (variant.Contains("wpt_flags=")) // the same with another protocol below
					continue;

				files++;
				string name = test + variant;
				bool isFile = true;

				foreach (string t in One(wpt, test, variant, text, meta, make).Split('\n'))
				{
					if (!t.StartsWith("0\t"))
					{
						failed++;
						got.Add(name + t.Substring(t.IndexOf('\t')));
					}
					else if (!isFile)
						passed++;

					isFile = false;
				}
			}
		}

		if (Option("--out") != null)
			File.WriteAllLines(Option("--out"), got);

		string Key(string l) { string[] parts = l.Split('\t'); return parts[0] + "\t" + parts[1]; }
		// The class library of Unity leaves characters above U+FFFF as they are.
		string unity = "\uD835\uDFD9".Normalize(System.Text.NormalizationForm.FormKC) != "1" ? File.ReadAllText(expectedFile.Replace(".txt", "-unity.txt")) : "";
		var known = new HashSet<string>((File.ReadAllText(expectedFile) + unity).Split('\n').Where(l => l.Length > 0 && l[0] != '#' && l.Contains(only)).Select(Key));
		var now = new HashSet<string>(got.Select(Key));
		string[] worse = got.Where(l => !known.Contains(Key(l))).ToArray(), better = known.Where(l => !now.Contains(l)).ToArray();

		foreach (string l in worse.Take(40))
			Console.WriteLine("WORSE: " + (l.Length > 330 ? l.Substring(0, 330) : l));

		foreach (string l in better.Take(20))
			Console.WriteLine("better: " + l);

		Console.WriteLine(files + " files with their variants, " + (passed + failed) + " tests: " + passed + " pass, " + failed + " do not, " + worse.Length + " worse and " + better.Length + " better than expected.txt");
		return worse.Length > 0 || better.Length > 0 ? 1 : 0;
	}

	// What the server of the tests writes into a file.
	static string Read(string path)
	{
		string text = File.ReadAllText(path);
		return path.Contains(".sub.") ? text.Replace("{{host}}", "web-platform.test").Replace("{{ports[ws][0]}}", "8888").Replace("{{ports[wss][0]}}", "8889").Replace("{{hosts[alt][www]}}", "www.not-web-platform.test") : text;
	}

	// The report of harness.js.
	static string One(string wpt, string test, string variant, string text, string[] meta, Func<Action<string>, Action<JsRequest>, Action<JsSocket>, Engine> make)
	{
		string report = null, folder = Path.GetDirectoryName(test), unhandled = null;
		string Find(string path) { return Path.Combine(wpt, path.StartsWith("/") ? path.Substring(1) : Path.Combine(folder, path)); }
		using Engine engine = make(l => unhandled = unhandled ?? l, request => Network.File(request, Find), Network.Connect);

		try
		{
			JsValue shell = engine.NewObject();
			shell.Set("test", test);
			shell.Set("variant", variant);
			shell.Set("report", engine.NewFunction("report", a => { report = a[0].AsString(); return default(JsValue); }));
			shell.Set("text", engine.NewFunction("text", a => File.ReadAllText(Find(a[0].AsString()))));
			engine.Global.Set("shell", shell);
			engine.Run(WebTests.Text("harness.js")(), "harness.js");
			engine.Run(File.ReadAllText(Path.Combine(wpt, "resources/testharness.js")), "testharness.js");
			engine.Run("shellStart()");

			foreach (string script in meta.Where(m => m.StartsWith("script=")).Select(m => m.Substring(7)))
				engine.Run(Read(Find(script)), script);

			engine.Run(Read(Find("/" + test)), test);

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
			return "9\t(the file)\t" + e.Message.Replace('\n', ' ');
		}

		return report ?? "9\t(the file)\tit does not end" + (unhandled != null ? ": " + unhandled : "").Replace('\n', ' ');
	}
}
