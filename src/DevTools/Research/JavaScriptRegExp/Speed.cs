using System;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace JavaScriptRegExp
{
	/// <summary>
	/// The patterns that scripts of games use, all matches in a text: this engine beside .NET's Regex. Prints a line for each:
	/// name, matches, nanoseconds for one pass over the text, bytes that a pass allocates. speed.mjs is the same for V8.
	/// </summary>
	static class Speed
	{
		static readonly string s_Prose = Repeat("The old Smith sold 3 swords for $120 and a Sword of Dawn; mail smith.the-elder@forge.example.com or meet at 2026-12-25, if the return is safe. ", 8);
		static readonly string s_Json = Repeat("{\"name\":\"Iron \\\"Will\\\" Sword\",\"damage\":12.5,\"tags\":[\"sharp\",\"heavy\"],\"sold\":false},", 12);
		static readonly string s_Code = Repeat("if (player.hp < 10 and level_3 > 2.75) then heal(player, 25) else return attack(\"boss\") end\n", 10);
		static readonly string s_Csv = Repeat("sword,12,\"sharp, heavy\",,3.5\n", 20);
		static readonly string s_Template = Repeat("Hello {name}, you have {gold} gold and {gems} gems in <b>your bag</b> and <b>bank</b>. ", 10);
		static readonly string s_Names = Repeat("Éva Żaneta met Łukasz and Ömer in İstanbul, 東京 and Zürich 😀. ", 10);

		// name, pattern, flags, text
		internal static readonly string[][] s_Cases =
		{
			new[] { "words", "\\w+", "", s_Prose },
			new[] { "literal", "return", "", s_Prose },
			new[] { "no-match", "dragon", "", s_Prose },
			new[] { "date", "(\\d{4})-(\\d{2})-(\\d{2})", "", s_Prose },
			new[] { "email", "[\\w.+-]+@[\\w-]+\\.[\\w.-]+", "", s_Prose },
			new[] { "ignore-case", "sword of (\\w+)", "i", s_Prose },
			new[] { "keywords", "\\b(?:if|else|while|for|return|function)\\b", "", s_Prose },
			new[] { "lookbehind", "(?<=\\$)\\d+", "", s_Prose },
			new[] { "strings", "\"(?:[^\"\\\\]|\\\\.)*\"", "", s_Json },
			new[] { "tokens", "\\s*(?:(\\d+\\.?\\d*)|([A-Za-z_]\\w*)|(\\S))", "", s_Code },
			new[] { "csv", "(?:^|,)(?:\"([^\"]*)\"|([^,\\n]*))", "m", s_Csv },
			new[] { "template", "\\{(\\w+)\\}", "", s_Template },
			new[] { "lazy", "<b>.*?</b>", "", s_Template },
			new[] { "trim", "^\\s+|\\s+$", "", "   " + s_Prose + "   " },
			new[] { "number", "^-?\\d+(?:\\.\\d+)?(?:[eE][+-]?\\d+)?$", "", "-12345.678e10" },
			new[] { "names", "\\p{Lu}\\p{L}+", "u", s_Names },
			new[] { "backtrack", "(?:a|ab|b)*c", "", "abababababababab" },
		};

		static string Repeat(string text, int times)
		{
			StringBuilder all = new StringBuilder();
			for (int i = 0; i < times; i++)
				all.Append(text);
			return all.ToString();
		}

		static readonly RegExpMatcher s_Matcher = new RegExpMatcher();

		static int Ours(RegExpProgram program, string text)
		{
			int count = 0;
			for (int at = 0; s_Matcher.Execute(program, text, at) == RegExpResult.Match; count++)
				at = s_Matcher.End(0) == s_Matcher.Start(0) ? s_Matcher.End(0) + 1 : s_Matcher.End(0);
			return count;
		}

		static int Theirs(Regex regex, string text)
		{
			int count = 0;
			for (Match match = regex.Match(text); match.Success; match = match.NextMatch())
				count++;
			return count;
		}

		/// <summary>engine: ours, dotnet or compiled; what: match or compile.</summary>
		internal static void Run(string engine, string what, int rounds)
		{
			foreach (string[] c in s_Cases)
			{
				RegexOptions options = RegexOptions.CultureInvariant;
				if (c[2] == "i") options |= RegexOptions.IgnoreCase;
				if (c[2] == "m") options |= RegexOptions.Multiline;
				if (engine == "compiled") options |= RegexOptions.Compiled;
				bool ours = engine == "ours", make = what == "compile";
				RegExpProgram program = ours ? new RegExpProgram(c[1], c[2]) : null;
				Regex regex = ours ? null : new Regex(c[1], options);
				int count = ours ? Ours(program, c[3]) : Theirs(regex, c[3]);
				double best = double.MaxValue, bytes = 0;
				int passes = 1;
				for (int round = 0; round < rounds; round++)
				{
					long before = GC.GetTotalMemory(false), start = Stopwatch.GetTimestamp();
					for (int i = 0; i < passes; i++)
					{
						if (make && ours) program = new RegExpProgram(c[1], c[2]);
						else if (make) regex = new Regex(c[1], options);
						else if (ours) Ours(program, c[3]);
						else Theirs(regex, c[3]);
					}
					double seconds = (Stopwatch.GetTimestamp() - start) / (double)Stopwatch.Frequency;
					if (seconds < 0.02)
					{
						passes *= seconds < 0.002 ? 8 : 2;
						round--;
						continue;
					}
					best = Math.Min(best, seconds / passes * 1e9);
					bytes = Math.Max(bytes, (GC.GetTotalMemory(false) - before) / (double)passes);
				}
				Console.WriteLine(c[0] + "\t" + count + "\t" + best.ToString("0") + "\t" + bytes.ToString("0"));
			}
		}
	}

#if ENABLE_IL2CPP
	static class EntryPoint
	{
		static void Main(string[] arguments)
		{
			if (arguments.Length < 3)
				return;
			RegExpUnicode.Use();
			Speed.Run(arguments[0], arguments[1], int.Parse(arguments[2]));
		}
	}
#endif
}
