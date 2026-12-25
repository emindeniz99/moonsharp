using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using MoonSharp.Interpreter.Loaders;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Runs the Lua 5.2 differential suite (Lua52Differential): run.lua writes one line per case, and each line
	/// must be the one lua5.2 wrote (expected/) or the one known-differences.txt lists. A new or changed
	/// difference fails, and so does a listed one that is gone, so the entry has to go with the fix. A case that
	/// ends the host or hangs is a difference like any other: no script error may be one pcall cannot catch.
	/// </summary>
	[TestFixture]
	[Lua52]
	public class Lua52DifferentialGuardTests
	{
		const string Root = "Lua52Differential/";

		static readonly string[] CaseFiles =
		{
			"bit32", "coroutines", "errors", "format", "getinfo", "hostcrash", "library", "load", "math", "metamethods",
			"misc", "select", "strings", "syntax", "tables", "tonumber", "tostring", "varnames",
		};

		/// <summary>
		/// Cases whose result is Math.Sin or Math.Cos of the runtime. Mono 6.8 computes them differently for large
		/// numbers, so only .NET is held to them. (Mono is the runtime whose double.TryParse refuses "1e400".)
		/// </summary>
		static readonly HashSet<string> RuntimeResults = new HashSet<string>
		{
			"math\tmath.sin(1e300)", "math\tmath.sin(2^53)", "math\tmath.cos(1e300)", "math\tmath.cos(2^53)",
		};

		// The expected files come from x64, where 0/0 is a NaN with its sign bit set, which C prints as "-nan". On ARM64
		// it has none, and Lua prints "nan" there. The zero is parsed: from a constant, the C++ compiler of an IL2CPP build
		// divides itself and gives a NaN without a sign on x64 too.
		static double s_Zero = double.Parse("0");
		static readonly bool s_NanHasSign = BitConverter.DoubleToInt64Bits(s_Zero / s_Zero) < 0;

		// A run of a case file that executes this many instructions is reported as a hang of its current case.
		const long InstructionLimit = 200 * 1000 * 1000;

		static readonly Regex Fraction = new Regex(@"^(-?\d+)p(-?\d+)$");

		[Test]
		public void Lua52Differential_EveryCaseMatchesLua52OrAKnownDifference()
		{
			CompareAll();
		}

		/// <summary>
		/// With ScriptOptions.UseLuaErrorLocations, a case that differs from Lua only by the position in a message
		/// must equal Lua's output, and every other case must give what it gives without the option.
		/// </summary>
		[Test]
		public void Lua52Differential_LuaErrorLocationsRemoveThePositionDifferences()
		{
			Dictionary<string, string> known = ReadKnownDifferences();
			var problems = new List<string>();
			int positionOnly = 0;

			foreach (string file in new[] { "coroutines", "errors", "load", "metamethods", "syntax", "tables", "varnames" })
			{
				string cases = ReadText("cases/" + file + ".lua");
				List<string> expected = ResultLines(ReadText("expected/" + file + ".txt"));
				List<string> observed = Run(cases, expected, true);
				Assert.AreEqual(expected.Count, observed.Count, file + ": number of result lines");

				for (int i = 0; i < expected.Count; i++)
				{
					string listed, line = file + "\t" + observed[i], lua = file + "\t" + expected[i];

					if (!known.TryGetValue(file + "\t" + NameOf(expected[i]), out listed))
						listed = lua;
					else if (listed.EndsWith("\t*"))
						continue;

					bool samePosition = Position.Replace(listed, "\"") == Position.Replace(lua, "\"");

					if (samePosition && listed != lua)
						positionOnly++;

					if (samePosition ? line != lua : Position.Replace(line, "\"") != Position.Replace(listed, "\""))
						problems.Add(line + "\n  Lua 5.2: " + lua);
				}
			}

			Assert.Greater(positionOnly, 35, "listed cases that differ by the position only");

			if (problems.Count > 0)
				Assert.Fail(problems.Count + " problems\n" + string.Join("\n", problems.ToArray()));
		}

		// The position at the start of a message, in MoonSharp's or Lua's format, with the quote in front of it.
		static readonly Regex Position = new Regex(@"""(=?\w+|=\(load\)|\[string \\34.*?\\34\]):(\d+|\([\d,-]+\)): ");

		static void CompareAll()
		{
			Dictionary<string, string> known = ReadKnownDifferences();
			var unseen = new HashSet<string>(known.Keys);
			var problems = new List<string>();
			int total = 0;

			foreach (string file in CaseFiles)
			{
				string cases = ReadText("cases/" + file + ".lua");
				string[] sources = ("\n" + cases).Split(new[] { "\n--@@ " }, StringSplitOptions.None);
				List<string> expected = ResultLines(ReadText("expected/" + file + ".txt"));
				List<string> observed = Run(cases, expected, false);

				Assert.AreEqual(expected.Count, observed.Count, file + ": number of result lines");
				Assert.AreEqual(expected.Count, sources.Length - 1, file + ": number of cases");
				total += expected.Count;

				for (int i = 0; i < expected.Count; i++)
				{
					string name = file + "\t" + NameOf(expected[i]);
					string line = file + "\t" + observed[i];
					string listed;

					known.TryGetValue(name, out listed);
					unseen.Remove(name);

					if (!s_NanHasSign && listed == null && name.EndsWith(" 0/0"))
						expected[i] = expected[i].Replace("-nan", "nan").Replace("-NAN", "NAN");

					if (!RunsHere(name, sources[i + 1]))
						continue;

					if (observed[i] == expected[i] || (file == "math" && SameButForRounding(expected[i], observed[i])))
					{
						if (listed != null)
							problems.Add("fixed, remove it from known-differences.txt: " + name);
					}
					else if (listed == null)
						problems.Add("new difference: " + line + "\n  Lua 5.2: " + file + "\t" + expected[i]);
					else if (listed != line && listed != name + "\t*")
						problems.Add("changed difference: " + line + "\n  listed: " + listed);
				}
			}

			foreach (string name in unseen)
				problems.Add("known-differences.txt lists a case that does not exist: " + name);

			Assert.Greater(total, 5000, "the case files were not found");

			if (problems.Count > 0)
				Assert.Fail(problems.Count + " problems\n" + string.Join("\n", problems.ToArray()));
		}

		/// <summary>False for a case this runtime (<see cref="RuntimeResults"/>) or platform (no io on Unity) cannot run.</summary>
		static bool RunsHere(string name, string source)
		{
			double d;

			if (RuntimeResults.Contains(name) && !double.TryParse("1e400", NumberStyles.Float, CultureInfo.InvariantCulture, out d))
				return false;

			return Script.GlobalOptions.Platform.FilterSupportedCoreModules(CoreModules.IO) != 0
				|| !Regex.IsMatch(source, @"\bio\.|os\.(tmpname|getenv|setlocale)");
		}

		/// <summary>
		/// True when the results differ only by one in the last digit of a fraction (written as mantissa and power of
		/// two): Math.Exp, Math.Log and the like come from the platform's C library, and libraries round differently.
		/// </summary>
		static bool SameButForRounding(string expected, string observed)
		{
			string[] e = expected.Split('\t', ' '), o = observed.Split('\t', ' ');

			if (e.Length != o.Length)
				return false;

			for (int i = 0; i < e.Length; i++)
			{
				if (e[i] == o[i])
					continue;

				Match a = Fraction.Match(e[i]), b = Fraction.Match(o[i]);

				if (!a.Success || !b.Success || a.Groups[2].Value != b.Groups[2].Value
					|| Math.Abs(long.Parse(a.Groups[1].Value) - long.Parse(b.Groups[1].Value)) > 1)
					return false;
			}

			return true;
		}

		/// <summary>
		/// Runs one case file through run.lua and returns its result lines. After a case that ends the run, the next
		/// run starts behind it, as run_fork.sh does.
		/// </summary>
		static List<string> Run(string cases, List<string> expected, bool luaLocations)
		{
			int count = expected.Count;
			string runner = ReadText("run.lua");
			var lines = new List<string>();

			while (lines.Count < count)
			{
				var output = new StringBuilder();
				var script = new Script(CoreModules.Preset_Complete).AllowingDumps(); // the reference Lua loads dumps
				script.Options.InterruptHandler = executed => executed > InstructionLimit;
				script.Options.DebugPrint = s => { };
				script.Options.UseLuaErrorLocations = luaLocations;
				// Unity's default loader has its own text for a missing file.
				script.Options.ScriptLoader = new FileSystemScriptLoader();

				// run.lua reads the case file and writes its lines through this io; the cases get the real one through _G.
				var file = new Table(script);
				file["read"] = DynValue.NewCallback((ctx, args) => DynValue.NewString(cases));
				file["close"] = DynValue.NewCallback((ctx, args) => DynValue.Nil);

				var io = new Table(script);
				io["open"] = DynValue.NewCallback((ctx, args) => DynValue.NewTable(file));
				io["write"] = DynValue.NewCallback((ctx, args) =>
				{
					foreach (DynValue v in args.GetArray())
						output.Append(v.CastToString());

					return DynValue.Nil;
				});

				var env = new Table(script) { MetaTable = new Table(script) };
				env.MetaTable["__index"] = script.Globals;
				env["io"] = io;
				env["arg"] = new Table(script, DynValue.NewString("cases"), DynValue.NewNumber(lines.Count + 1));

				string end = null;

				try
				{
					script.DoString(runner, env, "run.lua");
				}
				catch (ScriptInterruptedException)
				{
					end = "HANG";
				}
				catch (Exception ex)
				{
					end = "CRASH\t" + ex.GetType().FullName;
				}

				lines.AddRange(ResultLines(output.ToString()));

				if (end != null && lines.Count < count)
					lines.Add(NameOf(expected[lines.Count]) + "\t" + end);
				else if (lines.Count < count)
					break;
			}

			return lines;
		}

		static string NameOf(string line)
		{
			return line.Substring(0, line.IndexOf('\t'));
		}

		/// <summary>The lines that hold a result: a case may print, which leaves other lines in expected/.</summary>
		static List<string> ResultLines(string text)
		{
			var lines = new List<string>();

			foreach (string line in text.Split('\n'))
				if (line.IndexOf('\t') >= 0)
					lines.Add(line);

			return lines;
		}

		/// <summary>The listed lines by file and case name, both columns joined by the tab.</summary>
		static Dictionary<string, string> ReadKnownDifferences()
		{
			var known = new Dictionary<string, string>();

			foreach (string line in ReadText("known-differences.txt").Split('\n'))
			{
				if (line.Length == 0 || line[0] == '#')
					continue;

				string[] columns = line.Split('\t');
				known.Add(columns[0] + "\t" + columns[1], line);
			}

			return known;
		}

		/// <summary>Reads through the script loader, so the Unity runs find the files among the test bed's text assets.</summary>
		static string ReadText(string file)
		{
			var script = new Script(CoreModules.None);
			object content = script.Options.ScriptLoader.LoadFile(Root + file, script.Globals);
			string text = content as string;

			if (text == null)
				using (var reader = new StreamReader((Stream)content, Encoding.UTF8))
					text = reader.ReadToEnd();

			return text.Replace("\r\n", "\n");
		}
	}
}
