using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading;
using JsEngine;

static class Check
{
	public static int Good, Bad;

	public static void Run(string name, Action test)
	{
		try
		{
			test();
			Good++;
		}
		catch (Exception e)
		{
			Bad++;
			Console.WriteLine("FAILED " + name + ": " + e);
		}
	}

	public static void Same(object expected, object got)
	{
		if (!Equals(expected, got))
			throw new Exception("expected " + expected + ", got " + got);
	}

	public static void That(bool holds, string what)
	{
		if (!holds)
			throw new Exception(what);
	}

	public static T Throws<T>(Action action) where T : Exception
	{
		try { action(); }
		catch (T e) { return e; }

		throw new Exception("no " + typeof(T).Name);
	}
}

static class Program
{
	static string Here([CallerFilePath] string file = null) { return Path.GetDirectoryName(file); }

	static int Main(string[] args)
	{
		string page = Path.Combine(Here(), "..", "..", "API.md");

		if (args.Length > 0 && args[0] == "update")
		{
			File.WriteAllText(page, s_Surface.Replace(File.ReadAllText(page), m => m.Groups[1].Value + Surface() + "```"));
			return 0;
		}

		if (args.Length > 0 && args[0] == "speed")
		{
			Speed();
			return 0;
		}

		Samples.RunAll();
		Check.Run("the page has the whole surface", () => SurfaceIsOnPage(File.ReadAllText(page)));
		Check.Run("the samples of the page are these", () => SamplesAreOnPage(File.ReadAllText(page)));
		Tests.RunAll();
		Console.WriteLine((Check.Bad == 0 ? "API_PASS: " : "API_FAIL: ") + Check.Good + " good, " + Check.Bad + " bad");
		return Check.Bad == 0 ? 0 : 1;
	}

	// Nanoseconds of each way in, the best of 20 rounds.
	static void Speed()
	{
		using var engine = new Engine(new EngineOptions { TimeLimitMs = 1000 });
		engine.Run("var o = { hp: 5, hit(n) { return n; } }; function f(a) { return a; } function out() { for (let i = 0; i < 1000; i++) host(i); }");
		engine.Global.Set("host", engine.NewFunction("host", a => a[0]));
		JsValue o = engine.Global.Get("o"), f = engine.Global.Get("f"), away = engine.Global.Get("out");

		foreach ((string name, int count, Action once) in new (string, int, Action)[] { ("f.Call(1)", 1, () => f.Call(1)), ("o.Invoke(\"hit\", 1)", 1, () => o.Invoke("hit", 1)), ("o.Get(\"hp\")", 1, () => o.Get("hp")),
			("o.Set(\"hp\", 1)", 1, () => o.Set("hp", 1)), ("Tick() with nothing to do", 1, () => engine.Tick(0)), ("a script calls a function of C#", 1000, () => away.Call()) })
		{
			double best = double.MaxValue;

			for (int round = 0, times = 100000 / count; round < 20; round++)
			{
				long start = System.Diagnostics.Stopwatch.GetTimestamp();

				for (int k = 0; k < times; k++)
					once();

				best = Math.Min(best, (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1e9 / System.Diagnostics.Stopwatch.Frequency / times / count);
			}

			Console.WriteLine(name + "\t" + best.ToString("F0") + " ns");
		}
	}

	static readonly Regex s_Surface = new Regex("(<!-- surface -->\n\n```text\n).*?```", RegexOptions.Singleline);

	static string Surface()
	{
		return string.Concat(MoonSharp.ApiCheck.Surface.Read(typeof(Engine).Assembly.Location).Where(l => !l.Replace("JsEngine.", "").StartsWith("Generated.")).Select(l => l.Replace("JsEngine.", "").Replace("[Obsolete] struct", "ref struct").Replace("JsValue result = null", "JsValue result = default") + "\n"));
	}

	static void SurfaceIsOnPage(string page)
	{
		string[] written = s_Surface.Match(page).Value.Split('\n').Skip(3).ToArray(), is_ = Surface().Split('\n');
		written = written.Take(written.Length - 1).ToArray();
		string more = string.Join("\n", is_.Where(l => l.Length > 0).Except(written)), less = string.Join("\n", written.Except(is_));
		Check.That(more + less == "", "public, but not on the page:\n" + more + "\non the page, but not public:\n" + less);
	}

	static void SamplesAreOnPage(string page)
	{
		Func<string, string> flat = s => string.Join("\n", s.Split('\n').Select(l => Regex.Replace(l.Trim(), @"\s+", " ")).Where(l => l.Length > 0));
		string samples = flat(File.ReadAllText(Path.Combine(Here(), "Samples.cs")));
		MatchCollection blocks = Regex.Matches(page, "```csharp\n(.*?)```", RegexOptions.Singleline);
		Check.That(blocks.Count >= 7, "only " + blocks.Count + " samples found");

		foreach (Match block in blocks)
			Check.That(samples.Contains(flat(block.Groups[1].Value)), "not in Samples.cs:\n" + block.Groups[1].Value);
	}
}
