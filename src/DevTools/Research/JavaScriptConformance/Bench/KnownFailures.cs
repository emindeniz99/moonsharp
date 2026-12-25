using System.Text;
using System.Text.RegularExpressions;

namespace JavaScriptConformance;

/// <summary>
/// The tests that our engine does not pass yet, for a list of tens of thousands: a line for each folder, then its files. "all" behind a folder:
/// nothing in it and below it passes. "sloppy" or "strict" behind a file: only this mode fails. "!": the test breaks the engine (an exception of C#,
/// a crash, a hang), which a plain failure must not become. The list may only get shorter.
/// </summary>
sealed class KnownFailures
{
	const string HEAD = "# The tests that our engine does not pass. Made and shortened by own.sh; never add a line by hand. ../README.md has the format.\n";

	readonly Dictionary<(string, Mode), bool> m_Known = new(); // true: breaks

	static bool Breaks(Result x) => x.Outcome > Outcome.NotYet;

	/// <param name="results">All tests of the run: a folder with "all" means those of them that are in it.</param>
	public KnownFailures(string file, IReadOnlyList<Result> results)
	{
		if (!File.Exists(file))
		{
			foreach (Result x in results.Where(x => x.Outcome != Outcome.Passed))
				m_Known[(x.Path, x.Mode)] = Breaks(x);

			return;
		}

		var whole = new HashSet<string>();
		var single = new Dictionary<string, (string Mode, bool Breaks)>();
		string folder = null;

		foreach (string line in File.ReadLines(file).Where(x => x.Length > 0 && x[0] != '#'))
		{
			string[] parts = line.Trim().Split(' ');

			if (line[0] != ' ')
			{
				folder = parts[0];

				if (parts.Length > 1)
					whole.Add(folder);
			}
			else
				single.Add(folder + parts[0], (parts.FirstOrDefault(x => x is "sloppy" or "strict"), parts.Contains("!")));
		}

		foreach (Result x in results)
		{
			if (Parents(x.Path).Any(whole.Contains))
				m_Known[(x.Path, x.Mode)] = false;
			else if (single.TryGetValue(x.Path, out var one) && (one.Mode == null || one.Mode == x.Mode.ToString().ToLowerInvariant()))
				m_Known[(x.Path, x.Mode)] = one.Breaks;
		}
	}

	static IEnumerable<string> Parents(string path)
	{
		for (int k = path.LastIndexOf('/'); k > 0; k = path.LastIndexOf('/', k - 1))
			yield return path.Substring(0, k + 1);
	}

	public List<Result> Worse(IEnumerable<Result> results) => results.Where(x => x.Outcome != Outcome.Passed && (!m_Known.TryGetValue((x.Path, x.Mode), out bool breaks) || Breaks(x) && !breaks)).ToList();

	public List<Result> Better(IEnumerable<Result> results) => results.Where(x => m_Known.TryGetValue((x.Path, x.Mode), out bool breaks) && (x.Outcome == Outcome.Passed || breaks && !Breaks(x))).ToList();

	/// <summary>The list without what is better. What is worse does not come in.</summary>
	public void Write(string file, IReadOnlyList<Result> results)
	{
		var left = results.Where(x => x.Outcome != Outcome.Passed && m_Known.ContainsKey((x.Path, x.Mode))).ToDictionary(x => (x.Path, x.Mode), x => Breaks(x) && m_Known[(x.Path, x.Mode)]);
		var mixed = new HashSet<string>(results.Where(x => !left.TryGetValue((x.Path, x.Mode), out bool breaks) || breaks).SelectMany(x => Parents(x.Path)));
		var text = new StringBuilder(HEAD);
		string open = null;

		foreach (var test in results.GroupBy(x => x.Path).OrderBy(x => x.Key, StringComparer.Ordinal))
		{
			string whole = Parents(test.Key).LastOrDefault(x => !mixed.Contains(x)), folder = whole ?? Parents(test.Key).First();
			List<Mode> modes = test.Select(x => x.Mode).Where(x => left.ContainsKey((test.Key, x))).ToList();

			if (modes.Count == 0)
				continue;

			if (folder != open)
				text.Append(open = folder).Append(whole != null ? " all\n" : "\n");

			if (whole == null)
				text.Append(' ').Append(test.Key.AsSpan(folder.Length)).Append(modes.Count < test.Count() ? " " + modes[0].ToString().ToLowerInvariant() : "").Append(modes.Any(x => left[(test.Key, x)]) ? " !\n" : "\n");
		}

		File.WriteAllText(file, text.ToString());
	}

	// ---- the tables ----

	/// <summary>What a message says without names, numbers and places, so that one cause is one text.</summary>
	static string Cause(string message)
	{
		message = Regex.Replace(message, @" ?\((?:[^()]*, )?line \d+, column \d+\)", "");
		message = Regex.Replace(message, @"(?<=Expected SameValue\().*(?=\) to be)", "..");
		return message.Length > 110 ? message.Substring(0, 110) : message;
	}

	public static string Table(IReadOnlyList<Result> results)
	{
		var text = new StringBuilder("# Our engine and test262\n\nMade by `own.sh`. Runs, not files: most tests run as sloppy and as strict code.\n\n| Folder | Runs | Passed | | Failed | Not there yet | Broken |\n|---|---:|---:|---:|---:|---:|---:|\n");

		void Row(string name, IEnumerable<Result> some)
		{
			List<Result> x = some.ToList();
			int passed = x.Count(y => y.Outcome == Outcome.Passed);
			text.Append("| ").Append(name).Append(" | ").Append(x.Count).Append(" | ").Append(passed).Append(" | ").Append(100 * passed / x.Count).Append("% | ").Append(x.Count(y => y.Outcome == Outcome.Failed)).Append(" | ")
				.Append(x.Count(y => y.Outcome == Outcome.NotYet)).Append(" | ").Append(x.Count(Breaks)).Append(" |\n");
		}

		string Part(string path, int count) => string.Join('/', path.Split('/').Skip(1).SkipLast(1).Take(count));
		Row("**all**", results);

		foreach (var top in results.GroupBy(x => Part(x.Path, 1)).OrderBy(x => x.Key, StringComparer.Ordinal))
		{
			Row("**" + top.Key + "**", top);

			foreach (var folder in top.GroupBy(x => Part(x.Path, x.Path.Contains("/language/expressions/") || x.Path.Contains("/language/statements/") ? 3 : 2)).Where(x => x.Key != top.Key).OrderBy(x => x.Key, StringComparer.Ordinal))
				Row(folder.Key, folder);
		}

		foreach (string part in new[] { "language", "built-ins" })
		{
			text.Append("\n## What fails most under `").Append(part).Append("`\n\n| Runs | Outcome | Message | One test |\n|---:|---|---|---|\n");

			foreach (var cause in results.Where(x => x.Outcome != Outcome.Passed && x.Path.StartsWith("test/" + part + "/")).GroupBy(x => (x.Outcome, Cause(x.Message))).OrderByDescending(x => x.Count()).Take(40))
				text.Append("| ").Append(cause.Count()).Append(" | ").Append(cause.Key.Outcome).Append(" | ").Append(cause.Key.Item2.Replace("|", "\\|")).Append(" | ").Append(cause.First().Path.Substring(6 + part.Length)).Append(" |\n");
		}

		return text.ToString();
	}
}
