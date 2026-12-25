using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;

namespace JavaScriptRegExp
{
	/// <summary>limits: hostile patterns end by the limit for steps or memory, in time, on a thread with a small stack; a match allocates nothing.</summary>
	static class Limits
	{
		static int s_Failures;

		static string Times(string text, int n)
		{
			StringBuilder all = new StringBuilder();
			for (int i = 0; i < n; i++)
				all.Append(text);
			return all.ToString();
		}

		internal static int Run()
		{
			// iOS gives a thread 512 KB; the main thread of a phone has 1 MB.
			Thread thread = new Thread(Check, 256 * 1024);
			thread.Start();
			thread.Join();
			Console.WriteLine(s_Failures == 0 ? "OK" : "FAIL " + s_Failures);
			return s_Failures == 0 ? 0 : 1;
		}

		static void Check()
		{
			string[][] hostile = Hostile();
			RegExpMatcher matcher = new RegExpMatcher();
			foreach (string[] h in hostile)
			{
				matcher.Steps = 10000000;
				Stopwatch watch = Stopwatch.StartNew();
				RegExpResult result;
				try { result = matcher.Execute(new RegExpProgram(h[0], h[1]), h[2], 0); }
				catch (Exception e) { Fail(h[0] + ": " + e.GetType().Name); continue; }
				long time = watch.ElapsedMilliseconds;
				Console.WriteLine("{0,-32} {1,-12} {2,6} ms, {3,10} steps left", h[0], result, time, matcher.Steps);
				if (time > 1000)
					Fail(h[0] + " took " + time + " ms");
				matcher.Shrink();
			}

			// Patterns that are large themselves
			foreach (string[] large in LargeOnes())
				Large(large[0], large[1]);

			// Nothing allocated: every kind of instruction, matches and not
			string text = "The 2026-12-25 swords, \"a\\\"b\" aa ab 😀é";
			string[] patterns = { "\\w+", "(\\d{4})-(\\d+)", "(?:(a)|b)*\\b", "\"(?:[^\"\\\\]|\\\\.)*\"", "(?<=(\\w))s", "(?=(a+))\\1", "(?!x).{2,3}?s", "(\\w)\\1", "(?:a{1,2}|b){1,3}", "^.*$", "[é-ÿ]" };
			List<RegExpProgram> programs = new List<RegExpProgram>();
			foreach (string pattern in patterns)
				foreach (string flags in new[] { "", "i", "u", "iv" })
					programs.Add(new RegExpProgram(pattern, flags));
			long bytes = 0;
			for (int round = 0; round < 3; round++)
			{
				long before = GC.GetAllocatedBytesForCurrentThread();
				for (int i = 0; i < 1000; i++)
					foreach (RegExpProgram program in programs)
						for (int at = 0; matcher.Execute(program, text, at) == RegExpResult.Match; )
							at = Math.Max(at + 1, matcher.End(0));
				bytes = GC.GetAllocatedBytesForCurrentThread() - before;
			}
			Console.WriteLine("bytes for 44,000 searches: " + bytes);
			if (bytes != 0)
				Fail("a match allocates");
		}

		// pattern, flags, input
		static string[][] Hostile()
		{
			string a = Times("a", 1000000), few = Times("a", 40);
			return new[]
			{
				new[] { "(a+)+b", "", few }, new[] { "(a*)*b", "", few }, new[] { "(a|aa)+$", "", few + "b" }, new[] { "(a|a?)+b", "", few }, new[] { "(.*)*x", "s", few },
				new[] { "(?:a?){40}a{40}b", "", few }, new[] { "(?:a{0,50}){0,50}b", "", few }, new[] { "^(([a-z])+.)+[A-Z]([a-z])+$", "", few }, new[] { "(?:(?:(?:a*)*)*)*b", "", few },
				new[] { ".*.*.*x", "s", a }, new[] { "a*a*b", "", a }, new[] { "(?:a|b)*c", "", a }, new[] { "(a)*b", "", a }, new[] { "a*?b", "", a }, new[] { "(?:.*?a)*b", "", a }, new[] { "(?=(a*))\\1b", "", a }, new[] { "(a*)\\1b", "", a }, new[] { "(?<=a*)b", "", a }, new[] { "(?<!a+)x", "", a },
				new[] { "(?:){2147483647}", "", "" }, new[] { "(?:){0,2147483647}x", "", few }, new[] { "(?:(?:){1000000}){1000000}", "", "" }, new[] { "(?:a|){1000000}b", "", few }, new[] { "(?:(?=a)|(?!b)){99999999}", "", few }, new[] { "(?:\\b|\\B)+x", "", few }, new[] { "(?:(a)|(b)|(c))*?d", "", a }, new[] { "(a?)*?b", "u", a }, new[] { "(\\p{L}*)*1", "ui", few },
			};
		}

		// name, pattern
		static string[][] LargeOnes()
		{
			return new[]
			{
				new[] { "many levels", Times("(", 100000) },
				new[] { "closed levels", Times("(?:", 240) + "a" + Times(")", 240) },
				new[] { "closed levels, repeated", Times("(?:", 240) + "a" + Times(")*", 240) },
				new[] { "levels of classes", Times("[", 100000) },
				new[] { "levels of lookbehind", Times("(?<=", 240) + "a" + Times(")", 240) },
				new[] { "groups", Times("(a)", 50000) },
				new[] { "alternatives", "a" + Times("|ab", 50000) },
				new[] { "a chain of loops", Times("a*", 50000) },
				new[] { "classes", Times("[^a-y]", 50000) },
				new[] { "names", Names(3000) },
				new[] { "references", Times("\\1", 50000) + "(a)" },
				new[] { "different sets", Sets(5000) },
				new[] { "loops of different sets", Sets(10000).Replace("]", "y-~]*") },
				new[] { "a long string", "[\\q{" + Times("a", 100000) + "}]" },
				new[] { "many strings", "[\\q{a" + Times("|aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaab", 2000) + "}]" },
				new[] { "emoji", Times("[\\p{RGI_Emoji}--\\q{a}]", 20) },
				new[] { "emoji, too many", Times("\\p{RGI_Emoji}", 3000) },
				new[] { "large properties", Times("\\p{L}", 20000) + Times("[^\\P{Ll}]", 500) },
				new[] { "letters, the last first", Downwards(1) },
				new[] { "large classes", Downwards(8) },
				new[] { "too many names", Names(30000) },
			};
		}

		static string Downwards(int times)
		{
			StringBuilder all = new StringBuilder("[");
			for (int c = 55000; c > 300; c -= 2)
				all.Append((char)c);
			return Times(all.Append(']').ToString(), times);
		}

		/// <summary>All of them for Others.cs: name, pattern, flags, input.</summary>
		internal static string[][] Cases()
		{
			List<string[]> all = new List<string[]>();
			foreach (string[] h in Hostile())
				all.Add(new[] { h[0], h[0], h[1], h[2] });
			foreach (string[] large in LargeOnes())
				all.Add(new[] { large[0], large[1], "v", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa" });
			return all.ToArray();
		}

		static string Names(int n)
		{
			StringBuilder all = new StringBuilder();
			for (int i = 0; i < n; i++)
				all.Append("(?<n").Append(i).Append(">a)");
			return all.ToString();
		}

		static string Sets(int n)
		{
			StringBuilder all = new StringBuilder();
			for (int i = 0; i < n; i++)
				all.Append('[').Append((char)(0x4E00 + i)).Append("x]");
			return all.ToString();
		}

		static void Large(string name, string pattern)
		{
			Stopwatch watch = Stopwatch.StartNew();
			string result;
			try
			{
				RegExpProgram program = new RegExpProgram(pattern, "v");
				result = "compiled";
				long compiled = watch.ElapsedMilliseconds;
				RegExpMatcher matcher = new RegExpMatcher { Steps = 10000000 };
				result += " in " + compiled + " ms, " + matcher.Execute(program, "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", 0);
			}
			catch (RegExpSyntaxException e) { result = e.Message; }
			catch (Exception e) { result = e.GetType().Name; Fail(name + ": " + result); }
			Console.WriteLine("{0,-32} {1}, {2} ms", name, result, watch.ElapsedMilliseconds);
			if (watch.ElapsedMilliseconds > 1000)
				Fail(name + " took " + watch.ElapsedMilliseconds + " ms");
		}

		static void Fail(string message)
		{
			s_Failures++;
			Console.WriteLine("FAIL " + message);
		}
	}
}
