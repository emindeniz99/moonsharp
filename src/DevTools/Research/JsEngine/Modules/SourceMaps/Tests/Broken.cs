// broken SEED COUNT FILE..: maps that are broken in random ways, those of the scripts in FILE.. and some of its own. The error of a script stays the same one, with the place in the map or in the script.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using JsEngine;

static class Broken
{
	static readonly string[] s_Bits =
	{
		"\"", "\\", "\\u", "\\u00", "{", "}", "[", "]", ",", ":", ";", ";;;;", "A", "AAAA", "AAAAA", "D", "gggggggggC", "////////D", "-1", "1e9", "99999999999999999999", "null", "true", "\0", "\ud800", " ", "\n",
		"\"mappings\":", "\"sources\":", "\"names\":", "\"sections\":", "\"map\":", "\"offset\":{\"line\":0,\"column\":0}", "\"sourceRoot\":\"", "\"sourcesContent\":", "webpack://", "file:///", "../", "://", "%", "%u", "/", ")]}'"
	};

	public static int Run(int seed, int count, string[] files)
	{
		var texts = new List<string>
		{
			Host.Json(Host.Mappings(new[] { new[] { 0, 0, 0, 0, 0, 0 }, new[] { 0, 5, 0, 1, 1, 0 } }), more: ",\"sourcesContent\":[\"a\"],\"sourceRoot\":\"x/\""),
			"{\"sections\":[{\"offset\":{\"line\":0,\"column\":0},\"map\":" + Host.Json("AAAAA,CCCC") + "},{\"offset\":{\"line\":0,\"column\":15},\"map\":" + Host.Json("AAAA;AAAAA") + "}]}"
		};

		foreach (string file in files)
			texts.Add(File.ReadAllText(file));

		int found = 0, bad = 0;
		double most = 0;

		for (int n = seed; n < seed + count; n++)
		{
			var r = new Random(n);
			var s = new StringBuilder(texts[r.Next(texts.Count)]);

			for (int k = r.Next(1, 6); k > 0; k--)
			{
				int at = r.Next(s.Length + 1), length = Math.Min(s.Length - at, r.Next(3) == 0 ? r.Next(200) : r.Next(5));

				switch (r.Next(7))
				{
					case 0: s.Remove(at, length); break;
					case 1: if (r.Next(4) == 0) s.Length = at; break;
					case 2: s.Insert(at, s.ToString(at, length)); break;
					case 3: s.Insert(at, s_Bits[r.Next(s_Bits.Length)]); break;
					case 4: if (at < s.Length) s[at] = (char)(r.Next(4) == 0 ? r.Next(65536) : r.Next(128)); break;
					case 5: string bit = s_Bits[r.Next(s_Bits.Length)]; for (int m = r.Next(2000); m > 0 && s.Length < 1000000; m--) s.Insert(at, bit); break;
					case 6: s.Remove(at, length).Insert(at, s_Bits[r.Next(s_Bits.Length)]); break;
				}
			}

			string map = s.ToString(), got;
			const string Code = "function a(b){null.x}class c{static d(){a()}}c.d()\n//# sourceMappingURL=";
			bool isInline = r.Next(2) == 0;
			var watch = Stopwatch.StartNew();
			using var engine = new Engine(new EngineOptions { Libraries = { JsSourceMaps.Library }, TimeLimitMs = 1000, MemoryLimit = 16 << 20, ModuleLoader = (name, from) => new JsSource("dist/x.map", map) });

			try
			{
				engine.Run(Code + (isInline ? "data:;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(map)) : "x.map"), "dist/x.js");
				got = "no error";
			}
			catch (JsException e)
			{
				got = e.ErrorText;

				if (e.Line < 1 || e.Column < 1 || string.IsNullOrEmpty(e.FileName) && e.FileName == null || !e.ScriptStack.StartsWith(got))
					got = "a wrong place: " + e.FileName + ":" + e.Line + ":" + e.Column;

				found += e.FileName != "dist/x.js" ? 1 : 0;
			}
			catch (Exception e) { got = e.ToString(); }

			double time = watch.Elapsed.TotalMilliseconds;
			most = Math.Max(most, time);

			if (got == "TypeError: Cannot read properties of null (reading 'x')" && time < 1000)
				continue;

			bad++;
			Console.WriteLine(n + ": " + time.ToString("0") + " ms, " + got);
		}

		Console.WriteLine($"{count} maps, {found} with the place all the same, the longest {most:0} ms, {bad} bad");
		return bad == 0 ? 0 : 1;
	}
}
