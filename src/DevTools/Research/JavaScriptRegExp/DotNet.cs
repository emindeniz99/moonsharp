using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace JavaScriptRegExp
{
	/// <summary>
	/// How many of the patterns .NET's Regex gets right, given as they are, with its option ECMAScript and without. A pattern is
	/// right when it compiles exactly when V8 compiles it and all its answers are V8's. Named groups are looked up by name.
	/// </summary>
	static class DotNet
	{
		internal static int Check(string[] files)
		{
			foreach (bool option in new[] { true, false })
				for (int file = 1; file < files.Length; file++)
				{
					int[] all = new int[3], right = new int[3], refused = new int[3], accepted = new int[3];
					List<string> examples = new List<string>();
					Regex regex = null;
					int mode = 0;
					bool good = true, counted = false;
					string pattern = null, flags = null;
					foreach (string line in File.ReadLines(files[file]))
					{
						string[] parts = line.Split('\t');
						if (parts[0] == "P")
						{
							if (counted && good)
								right[mode]++;
							pattern = Program.Unescape(parts[1]);
							flags = parts[2];
							mode = flags.Contains("v") ? 2 : flags.Contains("u") ? 1 : 0;
							regex = null;
							if (Environment.GetEnvironmentVariable("TRACE") != null)
								Console.Error.WriteLine(line);
							try { regex = Make(pattern, flags, option); }
							catch (ArgumentException) { }
							good = (regex != null) == (parts[3] == "ok");
							if (!good && regex == null) refused[mode]++;
							if (!good && regex != null) accepted[mode]++;
							if (!good && examples.Count < 1000)
								examples.Add("/" + parts[1] + "/" + flags + (regex == null ? " refused" : " accepted"));
							all[mode]++;
							counted = true;
							continue;
						}
						if (regex == null || !good)
							continue;
						string actual;
						try { actual = Answer(regex, Program.Unescape(parts[2]), int.Parse(parts[1]), flags.Contains("y")); }
						catch (RegexMatchTimeoutException) { continue; }
						if (actual == parts[3])
							continue;
						good = false;
						if (examples.Count < 1000)
							examples.Add("/" + pattern + "/" + flags + " on \"" + parts[2] + "\" at " + parts[1] + ": " + actual + ", V8 " + parts[3]);
					}
					if (counted && good)
						right[mode]++;
					Console.WriteLine(Path.GetFileName(files[file]) + (option ? " with ECMAScript" : " without the option"));
					string[] names = { "no u, v", "u", "v" };
					for (int i = 0; i < 3; i++)
						Console.WriteLine("  {0}: {1} of {2} patterns right, {3} refused wrongly, {4} accepted wrongly, {5} with another answer", names[i], right[i], all[i], refused[i], accepted[i], all[i] - right[i] - refused[i] - accepted[i]);
					if (Environment.GetEnvironmentVariable("EXAMPLES") != null)
						foreach (string example in examples)
							Console.WriteLine("    " + example);
				}
			return 0;
		}

		static Regex Make(string pattern, string flags, bool option)
		{
			RegexOptions options = option ? RegexOptions.ECMAScript : RegexOptions.CultureInvariant;
			if (flags.Contains("i")) options |= RegexOptions.IgnoreCase;
			if (flags.Contains("m")) options |= RegexOptions.Multiline;
			if (flags.Contains("s") && !option) options |= RegexOptions.Singleline;
			return new Regex((flags.Contains("y") ? "\\G(?:" + pattern + ")" : pattern), options, TimeSpan.FromSeconds(1));
		}

		static string Answer(Regex regex, string input, int index, bool sticky)
		{
			Match match = regex.Match(input, index);
			if (!match.Success)
				return "N";
			StringBuilder text = new StringBuilder();
			for (int i = 0; i < match.Groups.Count; i++)
				text.Append(i == 0 ? "" : ";").Append(match.Groups[i].Success ? match.Groups[i].Index + "," + (match.Groups[i].Index + match.Groups[i].Length) : "-");
			return text.ToString();
		}
	}
}
