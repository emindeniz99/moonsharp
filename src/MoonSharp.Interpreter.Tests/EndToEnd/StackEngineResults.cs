using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// What the engine for stack code gave for the programs of these tests. They ran on both engines and compared the two until the stack
	/// engine went; its results stayed, in StackEngineResults.Recorded.cs. They were recorded by the last commit that had it.
	///
	/// A change that gives another result on purpose writes them anew: run the tests with the variable MOONSHARP_RECORD_RESULTS, the name of a
	/// folder, once with each version of Lua, then src/DevTools/record-results.py with that folder. Look at each line of the difference.
	/// </summary>
	internal static partial class StackEngineResults
	{
		/// <summary>
		/// The results of <paramref name="cases"/>, one for each, have to be the recorded ones for the version of Lua that is the default.
		/// </summary>
		public static void Check(IList<string> cases, IList<string> results, [CallerMemberName] string test = null)
		{
			Assert.AreEqual(cases.Count, results.Count, test);
			string name = test + " " + Script.DefaultOptions.LanguageVersion;
			string folder = Environment.GetEnvironmentVariable("MOONSHARP_RECORD_RESULTS");

			if (!string.IsNullOrEmpty(folder))
			{
				File.WriteAllText(Path.Combine(folder, name + ".txt"), Record(name, results));
				return;
			}

			string[] recorded;
			// Those that are the same in both versions of Lua are there once.
			Assert.IsTrue(s_Recorded.TryGetValue(name, out recorded) || s_Recorded.TryGetValue(test, out recorded), "nothing is recorded for " + name);
			var expected = new List<string>();

			// The numbers of the texts that follow, "3*20" for a text that comes 20 times.
			foreach (string part in recorded[0].Split(' '))
			{
				string[] run = part.Split('*');

				for (int k = run.Length == 2 ? int.Parse(run[1]) : 1; k > 0; k--)
					expected.Add(recorded[int.Parse(run[0])]);
			}

			Assert.AreEqual(expected.Count, results.Count, test);
			var other = new List<string>();

			for (int k = 0; k < results.Count; k++)
				if (results[k] != expected[k])
					other.Add(cases[k].Replace("\n", " | ") + "\n    recorded: " + expected[k] + "\n    now:      " + results[k]);

			if (other.Count > 0)
				Assert.Fail(string.Format("{0} of {1} differ:\n{2}", other.Count, results.Count, string.Join("\n", other.GetRange(0, Math.Min(40, other.Count)).ToArray())));
		}

		/// <summary>
		/// The same for a test with one result.
		/// </summary>
		public static void Check(string result, [CallerMemberName] string test = null)
		{
			Check(new[] { test }, new[] { result }, test);
		}

		static string Record(string test, IList<string> results)
		{
			var numbers = new Dictionary<string, int>();
			var texts = new StringBuilder();
			var order = new StringBuilder();

			for (int k = 0; k < results.Count;)
			{
				int number, run = 1;

				if (!numbers.TryGetValue(results[k], out number))
				{
					numbers[results[k]] = number = numbers.Count + 1;
					texts.Append("\t\t\t\t").Append(Literal(results[k])).Append(",\n");
				}

				while (k + run < results.Count && results[k + run] == results[k])
					run++;

				order.Append(k > 0 ? " " : "").Append(number).Append(run > 1 ? "*" + run : "");
				k += run;
			}

			return "\t\t\t{ \"" + test + "\", new[] {\n\t\t\t\t\"" + order + "\",\n" + texts + "\t\t\t} },\n";
		}

		static string Literal(string text)
		{
			var literal = new StringBuilder("\"");

			foreach (char c in text)
				literal.Append(c == '\n' ? "\\n" : c == '\r' ? "\\r" : c == '\t' ? "\\t" : c == '"' || c == '\\' ? "\\" + c : c < ' ' || c > '~' ? "\\u" + ((int)c).ToString("X4") : c.ToString());

			return literal.Append('"').ToString();
		}
	}
}
