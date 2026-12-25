#if OTHERS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using MoonSharp.Interpreter;
using JintEngine = Jint.Runtime.RegExp.JintRegExpEngine;
using JintFlags = Jint.Runtime.RegExp.RegExpFlags;
using OkojoRegExp = Okojo.Text.RegularExpressions.RegExp;

namespace JavaScriptRegExp
{
	/// <summary>With -p:Others=true: this engine and those of .NET, Jint and Okojo behind one door. The commands are in README.md.</summary>
	abstract class Engine
	{
		internal const long Steps = 10000000;

		/// <summary>False for a pattern that the engine refuses.</summary>
		internal abstract bool Make(string pattern, string flags);

		/// <summary>The answer in the form of cases.mjs.</summary>
		internal abstract string Answer(string text, int index);

		internal abstract int Count(string text);

		internal static Engine Named(string name)
		{
			switch (name)
			{
				case "ours": return new OurEngine();
				case "dotnet": return new DotNetEngine();
				case "jint": return new JintsEngine();
				default: return new OkojosEngine(name == "okojo-linear");
			}
		}

		sealed class OurEngine : Engine
		{
			readonly RegExpMatcher m_Matcher = new RegExpMatcher();
			RegExpProgram m_Program;

			internal override bool Make(string pattern, string flags)
			{
				try { m_Program = new RegExpProgram(pattern, flags); return true; }
				catch (RegExpSyntaxException) { return false; }
			}

			internal override string Answer(string text, int index)
			{
				m_Matcher.Steps = Steps;
				RegExpResult result = m_Matcher.Execute(m_Program, text, index);
				if (result != RegExpResult.Match)
					return result == RegExpResult.NoMatch ? "N" : "STOPPED";
				StringBuilder all = new StringBuilder();
				for (int i = 0; i < m_Program.GroupCount; i++)
					all.Append(i == 0 ? "" : ";").Append(m_Matcher.End(i) < 0 ? "-" : m_Matcher.Start(i) + "," + m_Matcher.End(i));
				return all.ToString();
			}

			internal override int Count(string text)
			{
				int count = 0;
				m_Matcher.Steps = long.MaxValue;
				for (int at = 0; m_Matcher.Execute(m_Program, text, at) == RegExpResult.Match; count++)
					at = m_Matcher.End(0) == m_Matcher.Start(0) ? m_Matcher.End(0) + 1 : m_Matcher.End(0);
				return count;
			}
		}

		sealed class DotNetEngine : Engine
		{
			Regex m_Regex;

			internal override bool Make(string pattern, string flags)
			{
				RegexOptions options = RegexOptions.CultureInvariant;
				if (flags.Contains("i")) options |= RegexOptions.IgnoreCase;
				if (flags.Contains("m")) options |= RegexOptions.Multiline;
				if (flags.Contains("s")) options |= RegexOptions.Singleline;
				try { m_Regex = new Regex(flags.Contains("y") ? "\\G(?:" + pattern + ")" : pattern, options, TimeSpan.FromSeconds(1)); return true; }
				catch (ArgumentException) { return false; }
			}

			internal override string Answer(string text, int index)
			{
				Match match;
				try { match = m_Regex.Match(text, index); }
				catch (RegexMatchTimeoutException) { return "STOPPED"; }
				if (!match.Success)
					return "N";
				StringBuilder all = new StringBuilder();
				for (int i = 0; i < match.Groups.Count; i++)
					all.Append(i == 0 ? "" : ";").Append(match.Groups[i].Success ? match.Groups[i].Index + "," + (match.Groups[i].Index + match.Groups[i].Length) : "-");
				return all.ToString();
			}

			internal override int Count(string text)
			{
				int count = 0;
				for (Match match = m_Regex.Match(text); match.Success; match = match.NextMatch())
					count++;
				return count;
			}
		}

		sealed class JintsEngine : Engine
		{
			JintEngine m_Engine;

			internal override bool Make(string pattern, string flags)
			{
				JintFlags all = 0;
				foreach (char c in flags)
					all |= c == 'i' ? JintFlags.IgnoreCase : c == 'm' ? JintFlags.Multiline : c == 's' ? JintFlags.DotAll : c == 'u' ? JintFlags.Unicode : c == 'v' ? JintFlags.UnicodeSets : c == 'y' ? JintFlags.Sticky : 0;
				try { m_Engine = JintEngine.Compile(pattern, all, default); return true; }
				catch (Jint.Runtime.RegExp.RegExpSyntaxException) { return false; }
			}

			// A timestamp of Stopwatch
			static long Second() { return Stopwatch.GetTimestamp() + Stopwatch.Frequency; }

			internal override string Answer(string text, int index)
			{
				int[] at;
				try
				{
					Jint.Runtime.RegExp.RegExpInterpreter.ScanLoopInfo scan = m_Engine._scanInfo;
					at = Jint.Runtime.RegExp.RegExpInterpreter.Execute(m_Engine._bytecode, text, index, in scan, Second());
				}
				catch (RegexMatchTimeoutException) { return "STOPPED"; }
				catch (OperationCanceledException) { return "STOPPED"; }
				if (at == null)
					return "N";
				StringBuilder all = new StringBuilder();
				for (int i = 0; i < m_Engine.CaptureCount; i++)
					all.Append(i == 0 ? "" : ";").Append(at[i * 2] < 0 || at[i * 2 + 1] < 0 ? "-" : at[i * 2] + "," + at[i * 2 + 1]);
				return all.ToString();
			}

			internal override int Count(string text)
			{
				int count = 0;
				int[] at;
				Jint.Runtime.RegExp.RegExpInterpreter.ScanLoopInfo scan = m_Engine._scanInfo;
				for (int index = 0; index <= text.Length && (at = Jint.Runtime.RegExp.RegExpInterpreter.Execute(m_Engine._bytecode, text, index, in scan, 0)) != null; count++)
					index = at[1] == at[0] ? at[1] + 1 : at[1];
				return count;
			}
		}

		sealed class OkojosEngine : Engine
		{
			readonly bool m_Linear;
			OkojoRegExp m_Regex;
			Okojo.Text.RegularExpressions.CaptureRange[] m_Captures;
			internal OkojosEngine(bool linear) { m_Linear = linear; }

			internal override bool Make(string pattern, string flags)
			{
				Okojo.Text.RegularExpressions.RegExpOptions options = Okojo.Text.RegularExpressions.RegExpOptions.Default with { EnableLinearEngine = m_Linear, MaxSteps = Steps };
				try
				{
					m_Regex = OkojoRegExp.Compile(pattern, flags, options);
					m_Captures = new Okojo.Text.RegularExpressions.CaptureRange[m_Regex.RequiredCaptureCount];
					return true;
				}
				catch (Okojo.Text.RegularExpressions.RegExpParseException) { return false; }
			}

			internal override string Answer(string text, int index)
			{
				bool success;
				try
				{
					Okojo.Text.RegularExpressions.MatchRange range;
					success = m_Regex.Flags.HasFlag(Okojo.Text.RegularExpressions.RegExpFlags.Sticky) ? m_Regex.TryMatchAt(text, index, m_Captures, out range) : m_Regex.TryMatch(text, index, m_Captures, out range);
				}
				catch (Okojo.Text.RegularExpressions.RegExpExecutionException) { return "STOPPED"; }
				if (!success)
					return "N";
				StringBuilder all = new StringBuilder();
				for (int i = 0; i < m_Regex.RequiredCaptureCount; i++)
					all.Append(i == 0 ? "" : ";").Append(m_Captures[i].Success ? m_Captures[i].Index + "," + m_Captures[i].End : "-");
				return all.ToString();
			}

			internal override int Count(string text)
			{
				int count = 0;
				Okojo.Text.RegularExpressions.MatchRange range;
				for (int at = 0; at <= text.Length && m_Regex.TryMatch(text, at, m_Captures, out range); count++)
					at = range.Length == 0 ? range.End + 1 : range.End;
				return count;
			}
		}
	}

	static class Others
	{
		internal static int Run(string[] arguments)
		{
			string what = arguments[0];
			if (what == "lua")
				return Lua();
			Engine engine = Engine.Named(arguments[1]);
			if (what == "right")
				for (int i = 2; i < arguments.Length; i++)
					Right(engine, arguments[1], arguments[i]);
			else if (what == "times")
				Times(engine);
			else
				Hostile(engine, int.Parse(arguments[2]));
			return 0;
		}

		static void Right(Engine engine, string name, string file)
		{
			int[] all = new int[3], right = new int[3];
			int mode = 0, stopped = 0;
			bool good = false, made = false;
			string pattern = "";
			bool examples = Environment.GetEnvironmentVariable("EXAMPLES") != null;
			foreach (string line in File.ReadLines(file))
			{
				string[] parts = line.Split('\t');
				string actual;
				if (parts[0] == "P")
				{
					if (good) right[mode]++;
					pattern = "/" + parts[1] + "/" + parts[2];
					mode = parts[2].Contains("v") ? 2 : parts[2].Contains("u") ? 1 : 0;
					all[mode]++;
					try { made = engine.Make(Program.Unescape(parts[1]), parts[2]); actual = made ? "ok" : "E"; }
					catch (Exception e) { made = false; actual = e.GetType().Name; }
					good = actual == parts[3];
					if (!good && examples)
						Console.WriteLine("    " + pattern + ": " + actual);
					continue;
				}
				if (!good || !made) continue;
				string text = Program.Unescape(parts[2]);
				int index = int.Parse(parts[1]);
				// The letter of the standard and the browsers differ here.
				if (mode != 0 && index > 0 && index < text.Length && char.IsLowSurrogate(text[index]) && char.IsHighSurrogate(text[index - 1])) continue;
				try { actual = engine.Answer(text, index); }
				catch (Exception e) { actual = e.GetType().Name; }
				if (actual == "STOPPED") { stopped++; continue; }
				good = actual == parts[3];
				if (!good && examples)
					Console.WriteLine("    " + pattern + " on " + parts[2] + " at " + parts[1] + ": " + actual + ", V8 " + parts[3]);
			}
			if (good) right[mode]++;
			Console.WriteLine("{0}, {1}: {2} of {3} without u and v, {4} of {5} with u, {6} of {7} with v; {8} texts stopped", name, Path.GetFileName(file), right[0], all[0], right[1], all[1], right[2], all[2], stopped);
		}

		// name, matches, ns for a pass, bytes for a pass, ns to compile
		static void Times(Engine engine)
		{
			foreach (string[] c in Speed.s_Cases)
			{
				engine.Make(c[1], c[2]);
				int count = engine.Count(c[3]), passes = 1;
				double best = double.MaxValue, make = double.MaxValue;
				for (int round = 0; round < 5; )
				{
					long start = Stopwatch.GetTimestamp();
					for (int i = 0; i < passes; i++)
						engine.Count(c[3]);
					double seconds = Stopwatch.GetElapsedTime(start).TotalSeconds;
					if (seconds < 0.02) { passes *= 2; continue; }
					best = Math.Min(best, seconds / passes * 1e9);
					round++;
				}
				long before = GC.GetAllocatedBytesForCurrentThread();
				for (int i = 0; i < 100; i++)
					engine.Count(c[3]);
				long bytes = (GC.GetAllocatedBytesForCurrentThread() - before) / 100;
				for (int round = 0; round < 10; round++)
				{
					long start = Stopwatch.GetTimestamp();
					for (int i = 0; i < 300; i++)
						engine.Make(c[1], c[2]);
					make = Math.Min(make, Stopwatch.GetElapsedTime(start).TotalSeconds / 300 * 1e9);
				}
				Console.WriteLine(c[0] + "\t" + count + "\t" + best.ToString("0") + "\t" + bytes + "\t" + make.ToString("0"));
			}
		}

		// One of the cases of Limits.cs, on a thread with 256 KB; the process can end.
		static void Hostile(Engine engine, int number)
		{
			string[][] cases = Limits.Cases();
			if (number >= cases.Length)
			{
				Console.WriteLine("no such case");
				return;
			}
			string[] c = cases[number];
			System.Threading.Thread thread = new System.Threading.Thread(() =>
			{
				Stopwatch watch = Stopwatch.StartNew();
				string result;
				try { result = engine.Make(c[1], c[2]) ? engine.Answer(c[3], 0) : "refused"; }
				catch (Exception e) { result = e.GetType().Name; }
				if (result.Contains(",")) result = "a match";
				Console.WriteLine("{0}\t{1}\t{2} ms\t{3} MB", c[0], result, watch.ElapsedMilliseconds, GC.GetTotalAllocatedBytes() / 1000000);
			}, 256 * 1024);
			thread.Start();
			thread.Join();
		}

		static int Lua()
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
