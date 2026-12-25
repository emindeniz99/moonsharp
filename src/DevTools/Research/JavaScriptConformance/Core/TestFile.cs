using System;
using System.Collections.Generic;
using System.Linq;

namespace JavaScriptConformance
{
	/// <summary>A test and what its front matter says ("Metadata" in INTERPRETING.md of test262).</summary>
	public sealed class TestFile
	{
		static readonly string[] s_None = new string[0];

		public string Path { get; private set; }
		public string Source { get; private set; }
		public string[] Flags { get; private set; }
		public string[] Features { get; private set; }
		public string[] Includes { get; private set; }

		/// <summary>The error that has to come, or null.</summary>
		public string NegativeType { get; private set; }
		public Phase NegativePhase { get; private set; }

		public bool IsModule { get { return Has("module"); } }
		public bool IsRaw { get { return Has("raw"); } }
		public bool IsAsync { get { return Has("async"); } }

		/// <summary>False when the test needs an agent that cannot block, such as the main thread of a browser.</summary>
		public bool CanBlock { get { return !Has("CanBlockIsFalse"); } }

		bool Has(string flag) { return Array.IndexOf(Flags, flag) >= 0; }

		/// <summary>How the test runs: once as sloppy and once as strict code, unless its flags say otherwise.</summary>
		public IEnumerable<Mode> Modes
		{
			get
			{
				if (IsModule)
					return new[] { Mode.Module };

				if (IsRaw || Has("noStrict"))
					return new[] { Mode.Sloppy };

				return Has("onlyStrict") ? new[] { Mode.Strict } : new[] { Mode.Sloppy, Mode.Strict };
			}
		}

		public static TestFile Read(ITestFiles files, string path)
		{
			string source = files.ReadText(path);

			if (source == null)
				throw new ArgumentException("no such test: " + path);

			return Parse(path, source);
		}

		public static TestFile Parse(string path, string source)
		{
			var test = new TestFile { Path = path, Source = source, Flags = s_None, Features = s_None, Includes = s_None };
			int from = source.IndexOf("/*---", StringComparison.Ordinal);
			int to = from < 0 ? -1 : source.IndexOf("---*/", from, StringComparison.Ordinal);

			if (to < 0)
				return test;

			string[] lines = source.Substring(from + 5, to - from - 5).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
			// The keys of the front matter are the lines that are least indented; what is below one is its value.
			int outer = lines.Where(x => x.Trim().Length > 0).Select(Indent).DefaultIfEmpty(0).Min();

			for (int i = 0; i < lines.Length; i++)
			{
				int colon = lines[i].IndexOf(':');

				if (colon < 0 || lines[i].Trim().Length == 0 || Indent(lines[i]) != outer)
					continue;

				string key = lines[i].Substring(0, colon).Trim(), value = lines[i].Substring(colon + 1);
				var below = new List<string>();

				// A list may stand at the indentation of its key: "- a" is no key.
				while (i + 1 < lines.Length && (lines[i + 1].Trim().Length == 0 || Indent(lines[i + 1]) > outer || lines[i + 1].TrimStart().StartsWith("- ", StringComparison.Ordinal)))
					below.Add(lines[++i]);

				switch (key)
				{
					case "flags": test.Flags = List(value, below); break;
					case "features": test.Features = List(value, below); break;
					case "includes": test.Includes = List(value, below); break;
					case "negative": test.Negative(below); break;
				}
			}

			return test;
		}

		void Negative(List<string> lines)
		{
			foreach (string line in lines)
			{
				int colon = line.IndexOf(':');

				if (colon < 0)
					continue;

				string key = line.Substring(0, colon).Trim(), value = Plain(line.Substring(colon + 1));

				if (key == "type")
					NegativeType = value;
				else if (key == "phase")
					NegativePhase = value == "parse" ? Phase.Parse : value == "resolution" ? Phase.Resolution : value == "runtime" ? Phase.Runtime
						: throw new FormatException(Path + ": unknown phase " + value);
			}

			if (NegativeType == null)
				throw new FormatException(Path + ": negative without a type");
		}

		static int Indent(string line) { return line.Length - line.TrimStart(' ', '\t').Length; }

		static string Plain(string value)
		{
			int comment = value.IndexOf(" #", StringComparison.Ordinal);
			return (comment < 0 ? value : value.Substring(0, comment)).Trim().Trim('"', '\'');
		}

		// [a, b], also over several lines, or "- a" on lines of their own.
		static string[] List(string value, List<string> below)
		{
			string all = Plain(value);

			if (all.StartsWith("[", StringComparison.Ordinal) || all.Length == 0 && below.Any(x => x.TrimStart().StartsWith("[", StringComparison.Ordinal)))
			{
				all += string.Join(" ", below.Select(Plain));
				return all.Trim().Trim('[', ']').Split(',').Select(Plain).Where(x => x.Length > 0).ToArray();
			}

			if (all.Length > 0)
				return new[] { all };

			return below.Select(x => x.Trim()).Where(x => x.StartsWith("- ", StringComparison.Ordinal)).Select(x => Plain(x.Substring(2))).ToArray();
		}
	}

	public enum Mode { Sloppy, Strict, Module }
}
