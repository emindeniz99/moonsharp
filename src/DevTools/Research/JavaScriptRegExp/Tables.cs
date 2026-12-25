using System;
using System.Collections.Generic;
using System.Text;

namespace JavaScriptRegExp
{
	/// <summary>tables FILE: every property and every pair of equal characters, against the lines of tables.mjs.</summary>
	static class Tables
	{
		static readonly RegExpMatcher s_Matcher = new RegExpMatcher();

		static string Say(string name, string pattern, string flags, string text)
		{
			RegExpProgram program;
			try { program = new RegExpProgram(pattern, flags); }
			catch (RegExpSyntaxException) { return name + " refused"; }
			int hash = 0, count = 0;
			for (int at = 0; s_Matcher.Execute(program, text, at) == RegExpResult.Match; count++)
			{
				at = s_Matcher.End(0);
				hash = unchecked((hash * 31 + s_Matcher.Start(0)) * 31 + at - s_Matcher.Start(0));
			}
			return name + " " + count + " " + hash;
		}

		internal static int Run(string file)
		{
			StringBuilder all = new StringBuilder(), cased = new StringBuilder();
			for (int c = 0; c < 0x110000; c++)
				if (c < 0xD800 || c > 0xDFFF)
					all.Append(char.ConvertFromUtf32(c));
			string text = all.ToString();
			List<string[]> pairs = new List<string[]>();
			int lines = 0, wrong = 0;
			foreach (string line in System.IO.File.ReadLines(file))
			{
				string[] parts = line.Split(' ');
				if (parts[0] == "cased") continue;
				lines++;
				if (parts[0][0] == '#')
				{
					pairs.Add(new[] { parts[0], line });
					continue;
				}
				string own = Say(parts[0], "\\p{" + parts[0] + "}+", "u", text);
				if (own != line && wrong++ < 40)
					Console.WriteLine(own + ", Chromium " + line);
			}
			foreach (string[] pair in pairs)
				if (pair[0].EndsWith("giu"))
					cased.Append(char.ConvertFromUtf32(Convert.ToInt32(pair[0].Substring(1, pair[0].Length - 4), 16)));
			foreach (string[] pair in pairs)
			{
				bool unicode = pair[0].EndsWith("u");
				string character = char.ConvertFromUtf32(Convert.ToInt32(pair[0].Substring(1, pair[0].IndexOf('g') - 1), 16));
				string own = Say(pair[0], character, unicode ? "iu" : "i", cased.ToString());
				if (own != pair[1] && wrong++ < 40)
					Console.WriteLine(own + ", Chromium " + pair[1]);
			}
			Console.WriteLine((wrong == 0 ? "OK " : "FAIL ") + lines + " lines, " + wrong + " different");
			return wrong == 0 ? 0 : 1;
		}
	}
}
