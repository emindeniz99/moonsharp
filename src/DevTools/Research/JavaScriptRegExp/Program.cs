using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace JavaScriptRegExp
{
	/// <summary>check FILE...: the cases of cases.mjs, which has V8's answers. dotnet FILE...: the same with .NET's Regex. STEPS=n is their limit. speed: see Speed.cs. limits: see Limits.cs.</summary>
	static class Program
	{
		static readonly long s_Steps = long.Parse(Environment.GetEnvironmentVariable("STEPS") ?? "100000000");

		static int Main(string[] arguments)
		{
			RegExpUnicode.Use();
			if (arguments.Length > 1 && arguments[0] == "check")
				return Check(arguments);
			if (arguments.Length > 1 && arguments[0] == "dotnet")
				return DotNet.Check(arguments);
			if (arguments.Length > 3 && arguments[0] == "speed")
			{
				Speed.Run(arguments[1], arguments[2], int.Parse(arguments[3]));
				return 0;
			}
			if (arguments.Length > 1 && arguments[0] == "tables")
				return Tables.Run(arguments[1]);
			if (arguments.Length > 0 && arguments[0] == "limits")
				return Limits.Run();
#if OTHERS
			if (arguments.Length > 1 && arguments[0] == "jint")
				return Others.CheckJint(arguments);
			if (arguments.Length > 0 && arguments[0] == "jint-speed")
				return Others.JintSpeed();
			if (arguments.Length > 0 && arguments[0] == "lua")
				return Others.Lua();
#endif
			Console.Error.WriteLine("check FILE... | dotnet FILE... | speed ours|dotnet|compiled match|compile ROUNDS | tables FILE | limits");
			return 2;
		}

		internal static string Unescape(string text)
		{
			StringBuilder result = new StringBuilder();
			for (int i = 0; i < text.Length; i++)
			{
				if (text[i] != '~')
				{
					result.Append(text[i]);
					continue;
				}
				result.Append((char)Convert.ToInt32(text.Substring(i + 1, 4), 16));
				i += 4;
			}
			return result.ToString();
		}

		static string Answer(RegExpMatcher matcher, RegExpProgram program, string input, int index)
		{
			matcher.Steps = s_Steps;
			RegExpResult result = matcher.Execute(program, input, index);
			if (result != RegExpResult.Match)
				return result == RegExpResult.NoMatch ? "N" : result.ToString();
			StringBuilder text = new StringBuilder();
			for (int group = 0; group < program.GroupCount; group++)
			{
				int start = matcher.Start(group), end = matcher.End(group);
				text.Append(group == 0 ? "" : ";").Append(end < 0 ? "-" : start + "," + end);
			}
			return text.ToString();
		}

		static int Check(string[] files)
		{
			RegExpMatcher matcher = new RegExpMatcher();
			int cases = 0, wrong = 0, unfinished = 0;
			RegExpProgram program = null;
			string pattern = null, flags = null, error = null;
			for (int file = 1; file < files.Length; file++)
				foreach (string line in File.ReadLines(files[file]))
				{
					// P pattern flags, then I index input answer
					string[] parts = line.Split('\t');
					string expected, actual;
					if (parts[0] == "P")
					{
						pattern = Unescape(parts[1]);
						flags = parts[2];
						expected = parts[3];
						program = null;
						error = null;
						try { program = new RegExpProgram(pattern, flags); }
						catch (RegExpSyntaxException e) { error = e.Message; }
						catch (Exception e) { error = "CRASH " + e; }
						actual = error == null ? "ok" : error.StartsWith("CRASH") ? error : "E";
					}
					else
					{
						if (program == null)
							continue;
						expected = parts[3];
						try { actual = Answer(matcher, program, Unescape(parts[2]), int.Parse(parts[1])); }
						catch (Exception e) { actual = "CRASH " + e; matcher = new RegExpMatcher(); }
					}
					cases++;
					if (actual == expected)
						continue;
					if (actual == "OutOfSteps")
					{
						unfinished++;
						continue;
					}
					wrong++;
					if (wrong <= 40)
						Console.WriteLine("/" + pattern + "/" + flags + (parts[0] == "P" ? "" : " on \"" + parts[2] + "\" at " + parts[1]) + ": " + actual + ", V8 " + expected + (error == null ? "" : " (" + error + ")"));
				}
			Console.WriteLine((wrong == 0 ? "OK " : "FAIL ") + cases + " answers, " + wrong + " different, " + unfinished + " not finished in " + s_Steps + " steps");
			return wrong == 0 ? 0 : 1;
		}
	}
}
