using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace JavaScriptConformance;

/// <summary>
/// bench run ENGINE [options]: runs test262. Exit 0 when the failures are the expected ones, 1 when not.
/// bench census FILE: what each test needs, for table.py.
/// bench pack FILE.zip [PATH...]: the harness and the tests under these paths in one file, for a program on a device.
/// bench device ENGINE FILE.zip JOURNAL: runs them in this process, as such a program does.
/// bench random ENGINE ENGINE FROM COUNT: runs the random programs of COUNT seeds in both engines and compares what they print.
/// bench eval ENGINE TEXT|FILE: what a script prints, with print(x).
/// ../README.md has the options.
/// </summary>
static class Program
{
	static readonly string[] s_Commands = { "run", "check", "census", "pack", "device", "random", "eval", "worker" };
	static string s_Work, s_Tests;

	static IEngine Create(string name) => name switch
	{
		"own" => new OwnEngine(),
#if OTHERS
		"jint" => new JintEngine(),
		"quickjs-ng" => new QuickJs(s_Work, s_Tests),
#endif
		_ => throw new ArgumentException("unknown engine: " + name),
	};

	static int Main(string[] args)
	{
		if (args.Length < 2 || !s_Commands.Contains(args[0]))
		{
			Console.Error.WriteLine("usage: bench run own|jint|quickjs-ng [--work FOLDER] [--tests FOLDER] [--left-out FILE]... [--only PATH]... [--expected FILE] [--shorten]\n"
				+ "                 [--out FILE] [--jobs N] [--timeout SECONDS] [--memory MB]\n       bench census FILE\n       bench pack FILE.zip [PATH]...\n       bench device ENGINE FILE.zip JOURNAL [--timeout SECONDS]\n       bench random ENGINE ENGINE FROM COUNT [--out FILE]\n       bench eval ENGINE TEXT|FILE");
			return 64;
		}

		var options = new Dictionary<string, List<string>>();
		var rest = new List<string>();

		for (int i = 1; i < args.Length; i++)
		{
			if (!args[i].StartsWith("--"))
				rest.Add(args[i]);
			else if (args[i] == "--shorten")
				options[args[i]] = new();
			else
				(options.TryGetValue(args[i], out var list) ? list : options[args[i]] = new()).Add(args[++i]);
		}

		string Option(string name, string standard) => options.TryGetValue(name, out var list) ? list[^1] : standard;
		s_Work = Path.GetFullPath(Option("--work", Environment.GetEnvironmentVariable("JS_CONFORMANCE") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache/javascript-conformance")));
		s_Tests = Path.GetFullPath(Option("--tests", Path.Combine(s_Work, "test262")));
		var files = new FolderFiles(s_Tests);

		if (args[0] == "worker")
			return Workers.Work(Create(rest[0]), files);

		if (args[0] == "random")
			return Compare(Create(rest[0]), Create(rest[1]), files, int.Parse(rest[2]), int.Parse(rest[3]), Option("--out", null));

		if (args[0] == "eval")
		{
			Console.WriteLine(Run(Create(rest[0]), files, File.Exists(rest[1]) ? File.ReadAllText(rest[1]) : rest[1]));
			return 0;
		}

		if (args[0] == "check")
		{
			List<string> wrong = SelfCheck.Run(Create(rest[0]), files, true, true);
			wrong.ForEach(Console.WriteLine);
			return wrong.Count == 0 ? 0 : 1;
		}

#if OTHERS
		if (args[0] == "census")
		{
			var census = new Census(files);
			using var writer = new StreamWriter(rest[0]);
			writer.WriteLine("base\t\t\t" + string.Join(";", census.Base()));

			foreach (string path in files.Tests())
			{
				TestFile test = TestFile.Read(files, path);
				SortedSet<string> needs = census.Needs(test);
				writer.WriteLine(string.Join("\t", path, string.Join(" ", test.Flags) + (test.NegativeType == null ? "" : " negative:" + test.NegativePhase), string.Join(";", test.Features), needs == null ? "?" : string.Join(";", needs)));
			}

			return 0;
		}
#endif

		// What an app does: this process runs the tests of the zip file and ends when one hangs. Exit code 3: start it again.
		if (args[0] == "device")
		{
			using FileStream zip = File.OpenRead(rest[1]);
			bool complete = new OnDevice(Create(rest[0]), new ZipFiles(zip), rest[2]) { Timeout = TimeSpan.FromSeconds(double.Parse(Option("--timeout", "20"))) }.Run();
			Console.WriteLine(OnDevice.Summary(rest[2], 20));
			return complete ? 0 : 3;
		}

		if (args[0] == "pack")
			return Pack(files, rest);

		var out_ = new LeftOut();

		foreach (string file in options.GetValueOrDefault("--left-out") ?? new())
			using (var reader = new StreamReader(file))
				out_.Read(reader, file);

		List<string> only = options.GetValueOrDefault("--only") ?? new();
		int byPath = 0, byFeature = 0;
		var tests = new List<(string, Mode)>();

		foreach (string path in files.Tests())
		{
			if (only.Count > 0 && !only.Any(path.StartsWith))
				continue;

			if (out_.HasPath(path))
			{
				byPath++;
				continue;
			}

			TestFile test = TestFile.Read(files, path);

			if (out_.FeatureOf(test) != null)
			{
				byFeature++;
				continue;
			}

			tests.AddRange(test.Modes.Select(x => (path, x)));
		}

		var workers = new Workers { Arguments = new[] { rest[0], "--work", s_Work, "--tests", s_Tests } };
		workers.Count = int.Parse(Option("--jobs", workers.Count.ToString()));
		workers.Timeout = TimeSpan.FromSeconds(double.Parse(Option("--timeout", "30")));
		workers.Memory = long.Parse(Option("--memory", "2048")) << 20;

		// In a process of its own, as the tests.
		if (workers.Call("check", out string output) != 0)
		{
			Console.WriteLine("The engine does not pass the self-check, so no result means anything:\n" + output);
			return 2;
		}

		var watch = Stopwatch.StartNew();
		Result[] results = workers.Run(tests, done => { if (done % 10000 == 0) Console.Error.WriteLine("{0} of {1}, {2:0} s", done, tests.Count, watch.Elapsed.TotalSeconds); });

		// What ended a process or took too long can be the machine's fault: once more, alone.
		var again = Enumerable.Range(0, results.Length).Where(i => results[i].Outcome >= Outcome.Hung).ToList();
		int count = workers.Count;
		workers.Count = 1;
		Result[] second = workers.Run(again.Select(i => tests[i]).ToList(), _ => { });

		for (int k = 0; k < again.Count; k++)
		{
			if (second[k].Outcome != results[again[k]].Outcome)
				Console.WriteLine("alone {0}, before {1}: {2} {3}", second[k].Outcome, results[again[k]].Outcome, second[k].Mode, second[k].Path);

			results[again[k]] = second[k];
		}

		Console.WriteLine("{0}: {1} runs of {2} tests in {3:0} s with {4} processes, {5} started again; left out: {6} tests by path, {7} by feature", rest[0], results.Length,
			tests.Select(x => x.Item1).Distinct().Count(), watch.Elapsed.TotalSeconds, count, workers.Restarts, byPath, byFeature);
		Console.WriteLine(string.Join(", ", results.GroupBy(x => x.Outcome).OrderBy(x => x.Key).Select(x => x.Count() + " " + x.Key)));

		if (options.ContainsKey("--out"))
			File.WriteAllLines(Option("--out", null), results.Select(x => string.Join("\t", x.Path, x.Mode, x.Outcome, x.Milliseconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), Workers.Escape(x.Message))));

		if (options.ContainsKey("--table"))
			File.WriteAllText(Option("--table", null), KnownFailures.Table(results));

		if (options.ContainsKey("--known"))
			return Compare(results, Option("--known", null), (only.Count == 0 || only.Count == 1 && only[0] == "test/staging/") && options.ContainsKey("--shorten"));

		string expected = Option("--expected", null);

		if (expected == null)
			return results.All(x => x.Outcome == Outcome.Passed) ? 0 : 1;

		// The first list of an engine. After that lines come in by hand only.
		if (!File.Exists(expected))
		{
			File.WriteAllText(expected, "# Known failures. This list may only get shorter: --shorten takes out what passes. See ../README.md.\n"
				+ string.Concat(results.Where(x => x.Outcome != Outcome.Passed).OrderBy(x => x.Path + " " + x.Mode, StringComparer.Ordinal).Select(x => ExpectedFailures.Line(x) + "\n")));
			Console.WriteLine("made " + expected);
			return 0;
		}

		ExpectedFailures known;
		using (var reader = new StreamReader(expected))
			known = new ExpectedFailures(reader);

		List<Result> bad = known.New(results), good = known.Fixed(results);
		List<string> unknown = only.Count > 0 ? new() : known.Unknown(results);
		bad.ForEach(x => Console.WriteLine("NEW {0}: {1}", ExpectedFailures.Line(x), Workers.Escape(x.Message)));
		good.ForEach(x => Console.WriteLine("passes, but is on the list: {0} {1}", x.Mode, x.Path));
		unknown.ForEach(x => Console.WriteLine("on the list, but did not run: {0}", x));
		Console.WriteLine("{0} expected failures; {1} new, {2} pass now, {3} did not run", known.Count, bad.Count, good.Count, unknown.Count);

		if (options.ContainsKey("--shorten"))
		{
			known.Shorten(unknown, good);
			using (var writer = new StreamWriter(expected))
				known.Write(writer);
			good.Clear();
			unknown.Clear();
		}

		return bad.Count + good.Count + unknown.Count == 0 ? 0 : 1;
	}

	/// <summary>What got better and worse against the list of our engine. Exit 1 when something got worse.</summary>
	static int Compare(Result[] results, string file, bool shorten)
	{
		const int c_Names = 30;
		var known = new KnownFailures(file, results);
		List<Result> worse = known.Worse(results), better = known.Better(results);

		foreach (var (name, list) in new[] { ("better", better), ("WORSE", worse) })
		{
			foreach (Result x in list.Take(c_Names))
				Console.WriteLine("{0}: {1} {2}{3}", name, x.Path, x.Mode, x.Outcome == Outcome.Passed ? "" : " " + x.Outcome + ": " + Workers.Escape(x.Message));

			if (list.Count > c_Names)
				Console.WriteLine("... {0} more; --out FILE has every result", list.Count - c_Names);
		}

		Console.WriteLine("{0} better, {1} worse than {2}", better.Count, worse.Count, file);

		if (shorten || !File.Exists(file))
			known.Write(file, results);

		return worse.Count == 0 ? 0 : 1;
	}

	/// <summary>One line for each piece that differs: the seed, what each engine printed for the shrunk piece, that piece, the whole one.</summary>
	static int Compare(IEngine left, IEngine right, ITestFiles files, int from, int count, string file)
	{
		const int c_Pieces = 40;
		using TextWriter writer = file == null ? TextWriter.Null : new StreamWriter(file, false, new UTF8Encoding(false, false));
		int pieces = 0, different = 0, refused = 0;

		for (int seed = from; seed < from + count; seed++)
		{
			// A piece that no engine reads, such as a use of "??" beside "||", would take its whole program with it.
			var good = new List<string>();

			foreach (string piece in new RandomPrograms(seed).Pieces(c_Pieces))
			{
				string test = "function f(log) {\n" + piece + "\n}";
				string l = Run(left, files, test), r = Run(right, files, test);

				if (l != r)
				{
					different++;
					writer.WriteLine(string.Join("\t", seed, "read", Workers.Escape(l), Workers.Escape(r), Workers.Escape(piece)));
				}
				else if (l != "")
					refused++;
				else
					good.Add(piece);
			}

			string source = RandomPrograms.Program(good);
			writer.Flush();
			string[] a = Run(left, files, source).Split('\n'), b = Run(right, files, source).Split('\n');
			pieces += good.Count;

			for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
			{
				string x = i < a.Length ? a[i] : "nothing", y = i < b.Length ? b[i] : "nothing";

				if (x == y)
					continue;

				different++;
				string small = "";

				if (i < good.Count)
				{
					small = Shrink(good[i], text =>
					{
						if (RandomPrograms.Known.Matches(text).Count > RandomPrograms.Known.Matches(good[i]).Count)
							return false;

						string source = RandomPrograms.Program(new[] { text }), l = Run(left, files, source);
						return !l.StartsWith("Parse") && Run(right, files, source) is var r && !r.StartsWith("Parse") && l != r;
					});
					string whole = RandomPrograms.Program(new[] { small });
					(x, y) = (Run(left, files, whole), Run(right, files, whole));
				}

				writer.WriteLine(string.Join("\t", seed, i, Workers.Escape(x), Workers.Escape(y), Line(small), Line(i < good.Count ? good[i] : "")));
				writer.Flush();
			}
		}

		Console.WriteLine("{0} programs of {1} pieces, {2} pieces refused by both, {3} different", count, pieces, refused, different);
		return different == 0 ? 0 : 1;
	}

	static string Line(string piece) => piece.Replace("\n", " ");

	static string Run(IEngine engine, ITestFiles files, string source)
	{
		var lines = new List<string>();

		try
		{
			using IRealm realm = engine.Open(TestFile.Parse("random.js", source), files, lines.Add);
			realm.RunScript(source, "random.js");
		}
		catch (ScriptError e)
		{
			lines.Add(e.Phase + " " + e.Name);
		}
		catch (Exception e)
		{
			lines.Add("the engine: " + e.GetType().Name + " " + e.Message);
		}

		return string.Join("\n", lines).TrimEnd('\n');
	}

	/// <summary>Takes tokens out of a piece as long as the two engines still print different things, neither of them because it cannot read the piece.</summary>
	static string Shrink(string piece, Func<string, bool> differs)
	{
		List<string> tokens = Regex.Matches(piece, "\\(let \\w+ = 0; \\w+ < \\d+; \\w+\\+\\+\\)|`(?:[^`$]|\\$\\{[^}]*\\})*`|\"(?:[^\"\\\\]|\\\\.)*\"|'[^']*'|\\w+|=>|\\s+|.").Select(x => x.Value).ToList();

		// Again from the start after each round that took something: a piece often goes only after a later one.
		for (int n = tokens.Count / 2, count = tokens.Count; n > 0; n = n > 1 ? n / 2 : tokens.Count < count ? (count = tokens.Count) / 2 : 0)
			for (int i = 0; i < tokens.Count;)
			{
				List<string> shorter = tokens.Take(i).Concat(tokens.Skip(i + n)).ToList();

				if (differs(string.Concat(shorter)))
					tokens = shorter;
				else
					i += n;
			}

		return string.Concat(tokens);
	}

	static int Pack(ITestFiles files, List<string> rest)
	{
		string root = s_Tests;
		using var zip = ZipFile.Open(rest[0], ZipArchiveMode.Create);
		int count = 0;

		// With the files that other tests import.
		foreach (string path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Select(x => Path.GetRelativePath(root, x)).OrderBy(x => x, StringComparer.Ordinal))
		{
			if (!path.StartsWith("harness/") && !(rest.Count == 1 ? path.StartsWith("test/") : rest.Skip(1).Any(path.StartsWith)))
				continue;

			zip.CreateEntryFromFile(Path.Combine(root, path), path);
			count++;
		}

		Console.WriteLine("{0} files, {1:0.0} MB", count, new FileInfo(rest[0]).Length / 1e6);
		return 0;
	}
}
