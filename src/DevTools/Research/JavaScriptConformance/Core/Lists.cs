using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JavaScriptConformance
{
	/// <summary>
	/// What an engine leaves out by decision, one on a line with its reason: "feature Temporal # reason", "path test/intl402/ # reason", or
	/// "keep test/staging/set-methods/ # reason" for a part of a path above that runs all the same.
	/// </summary>
	public sealed class LeftOut
	{
		readonly HashSet<string> m_Features = new HashSet<string>(StringComparer.Ordinal);
		readonly List<string> m_Folders = new List<string>(), m_Kept = new List<string>();
		readonly HashSet<string> m_Files = new HashSet<string>(StringComparer.Ordinal);

		public void Read(TextReader reader, string name)
		{
			int number = 0;

			for (string line; (line = reader.ReadLine()) != null;)
			{
				number++;
				int comment = line.IndexOf('#');
				string rule = (comment < 0 ? line : line.Substring(0, comment)).Trim();

				if (rule.Length == 0)
					continue;

				int space = rule.IndexOf(' ');
				string kind = space < 0 ? "" : rule.Substring(0, space), value = rule.Substring(space + 1).Trim();

				if (comment < 0 || line.Substring(comment + 1).Trim().Length == 0)
					throw new FormatException(name + ":" + number + ": no reason after a '#'");

				if (kind == "feature")
					m_Features.Add(value);
				else if (kind == "keep")
					m_Kept.Add(value);
				else if (kind != "path")
					throw new FormatException(name + ":" + number + ": 'feature', 'path' or 'keep' expected");
				else if (value.EndsWith("/", StringComparison.Ordinal))
					m_Folders.Add(value);
				else
					m_Files.Add(value);
			}
		}

		public bool HasPath(string path)
		{
			return m_Files.Contains(path) || m_Folders.Any(x => path.StartsWith(x, StringComparison.Ordinal)) && !m_Kept.Any(x => path.StartsWith(x, StringComparison.Ordinal));
		}

		/// <summary>Null, or the feature of the test that is left out.</summary>
		public string FeatureOf(TestFile test) { return test.Features.FirstOrDefault(m_Features.Contains); }
	}

	/// <summary>
	/// The failures that are known, one on a line: "Failed Strict test/...js". A run is good when it has exactly these. The list may only
	/// get shorter: <see cref="Shorten"/> takes out what passes now and never adds.
	/// </summary>
	public sealed class ExpectedFailures
	{
		readonly List<string> m_Head = new List<string>();
		readonly SortedDictionary<string, Outcome> m_Lines = new SortedDictionary<string, Outcome>(StringComparer.Ordinal); // by "path mode"

		public ExpectedFailures(TextReader reader)
		{
			for (string line; (line = reader.ReadLine()) != null;)
			{
				if (line.StartsWith("#", StringComparison.Ordinal) || line.Trim().Length == 0)
				{
					m_Head.Add(line);
					continue;
				}

				string[] parts = line.Split(new[] { ' ' }, 3);
				m_Lines.Add(parts[2] + " " + parts[1], (Outcome)Enum.Parse(typeof(Outcome), parts[0]));
			}
		}

		public int Count { get { return m_Lines.Count; } }

		static string Key(Result r) { return r.Path + " " + r.Mode; }

		public static string Line(Result r) { return r.Outcome + " " + r.Mode + " " + r.Path; }

		/// <summary>Failures that the list does not have, or has with another outcome.</summary>
		public List<Result> New(IEnumerable<Result> results)
		{
			Outcome known;
			return results.Where(x => x.Outcome != Outcome.Passed && (!m_Lines.TryGetValue(Key(x), out known) || known != x.Outcome)).ToList();
		}

		/// <summary>Lines whose test passed.</summary>
		public List<Result> Fixed(IEnumerable<Result> results) { return results.Where(x => x.Outcome == Outcome.Passed && m_Lines.ContainsKey(Key(x))).ToList(); }

		/// <summary>Lines whose test did not run, for a run of all tests: it is gone, or left out now.</summary>
		public List<string> Unknown(IEnumerable<Result> results)
		{
			var ran = new HashSet<string>(results.Select(Key), StringComparer.Ordinal);
			return m_Lines.Keys.Where(x => !ran.Contains(x)).ToList();
		}

		public void Shorten(IEnumerable<string> unknown, IEnumerable<Result> good)
		{
			foreach (string key in unknown.Concat(good.Select(Key)).ToList())
				m_Lines.Remove(key);
		}

		public void Write(TextWriter writer)
		{
			foreach (string line in m_Head)
				writer.Write(line + "\n");

			foreach (KeyValuePair<string, Outcome> line in m_Lines)
			{
				int space = line.Key.LastIndexOf(' ');
				writer.Write(line.Value + line.Key.Substring(space) + " " + line.Key.Substring(0, space) + "\n");
			}
		}
	}
}
