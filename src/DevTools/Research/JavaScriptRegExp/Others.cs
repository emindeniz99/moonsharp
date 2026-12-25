#if OTHERS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Jint;
using MoonSharp.Interpreter;

namespace JavaScriptRegExp
{
	/// <summary>With -p:Others=true. jint FILE...: how many patterns Jint gets right. jint-speed: Speed.cs in Jint. lua: some of its cases with Lua patterns.</summary>
	static class Others
	{
		internal static int CheckJint(string[] files)
		{
			global::Jint.Engine engine = new global::Jint.Engine(options => options.Constraints.RegexTimeout = TimeSpan.FromSeconds(1));
			engine.Execute("var r; function make(p, f) { try { r = new RegExp(p, f.replace(/[dg]/g, '') + 'd' + (f.includes('y') ? '' : 'g')); return 'ok'; } catch (e) { return 'E'; } }"
				+ "function run(s, i) { r.lastIndex = i; var m = r.exec(s); return m ? Array.from(m.indices, p => p ? p.join(',') : '-').join(';') : 'N'; }");
			for (int file = 1; file < files.Length; file++)
			{
				int[] all = new int[3], right = new int[3];
				int mode = 0;
				bool good = false, counted = false, made = false;
				string pattern = "";
				foreach (string line in File.ReadLines(files[file]))
				{
					string[] parts = line.Split('\t');
					string actual;
					if (parts[0] == "P")
					{
						if (counted && good) right[mode]++;
						pattern = "/" + parts[1] + "/" + parts[2];
						mode = parts[2].Contains("v") ? 2 : parts[2].Contains("u") ? 1 : 0;
						all[mode]++;
						counted = true;
						actual = engine.Invoke("make", Program.Unescape(parts[1]), parts[2]).AsString();
						made = actual == "ok";
						good = actual == parts[3];
						if (!good && Environment.GetEnvironmentVariable("EXAMPLES") != null)
							Console.WriteLine("    " + pattern + ": " + actual);
						continue;
					}
					if (!good || !made) continue;
					try { actual = engine.Invoke("run", Program.Unescape(parts[2]), int.Parse(parts[1])).AsString(); }
					catch (Exception e) { actual = e.GetType().Name; }
					good = actual == parts[3];
					if (!good && Environment.GetEnvironmentVariable("EXAMPLES") != null)
						Console.WriteLine("    " + pattern + " on " + parts[2] + " at " + parts[1] + ": " + actual + ", V8 " + parts[3]);
				}
				if (counted && good) right[mode]++;
				Console.WriteLine("Jint, {0}: {1} of {2} without u and v, {3} of {4} with u, {5} of {6} with v", Path.GetFileName(files[file]), right[0], all[0], right[1], all[1], right[2], all[2]);
			}
			return 0;
		}

		/// <summary>The cases of Speed.cs in a loop of the script around exec, as speed.mjs has it.</summary>
		internal static int JintSpeed()
		{
			global::Jint.Engine engine = new global::Jint.Engine();
			engine.Execute("var r; function make(p, f) { r = new RegExp(p, f + 'g'); } function run(s) { var n = 0; r.lastIndex = 0; for (var m; m = r.exec(s); n++) if (m[0] === '') r.lastIndex++; return n; }");
			foreach (string[] c in Speed.s_Cases)
			{
				engine.Invoke("make", c[1], c[2]);
				double best = double.MaxValue;
				string count = "";
				for (int round = 0; round < 200; round++)
				{
					long start = Stopwatch.GetTimestamp();
					count = engine.Invoke("run", c[3]).ToString();
					best = Math.Min(best, (Stopwatch.GetTimestamp() - start) / (double)Stopwatch.Frequency * 1e9);
				}
				Console.WriteLine(c[0] + "\t" + count + "\t" + best.ToString("0"));
			}
			return 0;
		}

		internal static int Lua()
		{
			Dictionary<string, string> patterns = new Dictionary<string, string>
			{
				{ "words", "[%w_]+" }, { "literal", "return" }, { "no-match", "dragon" }, { "date", "(%d%d%d%d)%-(%d%d)%-(%d%d)" },
				{ "email", "[%w_.+-]+@[%w_-]+%.[%w_.-]+" }, { "template", "{([%w_]+)}" }, { "lazy", "<b>.-</b>" },
			};
			Script script = new Script();
			foreach (string[] c in Speed.s_Cases)
			{
				string pattern;
				if (!patterns.TryGetValue(c[0], out pattern)) continue;
				DynValue run = script.DoString("return function(s, p, n) local c for i = 1, n do c = 0 for _ in s:gmatch(p) do c = c + 1 end end return c end");
				double best = double.MaxValue, count = 0;
				for (int round = 0; round < 20; round++)
				{
					long start = Stopwatch.GetTimestamp();
					count = script.Call(run, c[3], pattern, 1000).Number;
					best = Math.Min(best, (Stopwatch.GetTimestamp() - start) / (double)Stopwatch.Frequency * 1e6);
				}
				Console.WriteLine(c[0] + "\t" + count + "\t" + best.ToString("0"));
			}
			return 0;
		}
	}
}
#endif
