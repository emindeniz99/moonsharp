using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace MoonSharp.ApiCheck
{
	/// <summary>
	/// The public surface of the packages. After a release what Lists/promised.txt names is there for a whole major version, so none
	/// of it may come or go unseen. The other public types may change: a difference there is printed and fails nothing.
	///
	///     dotnet run -c Release --project src/TestRunners/ApiCheck                 fails when the promised part is not that of Lists/
	///     dotnet run -c Release --project src/TestRunners/ApiCheck -- update       writes Lists/ anew, to commit with the change
	///     dotnet run -c Release --project src/TestRunners/ApiCheck -- compare      new, changed and gone since MoonSharp 2.0.0
	///     dotnet run -c Release --project src/TestRunners/ApiCheck -- list DLL     the surface of any assembly
	///
	/// Lists/original has the surface of the original's last release (Lists/original/README.md).
	/// </summary>
	static class Program
	{
		static readonly string[] s_Assemblies = { "MoonSharp.Interpreter", "MoonSharp.Hosting", "MoonSharp.VsCodeDebugger", "MoonSharp.RemoteDebugger" };

		static string Here([CallerFilePath] string file = null) { return Path.GetDirectoryName(file); }

		static int Main(string[] args)
		{
			string command = args.Length > 0 ? args[0] : "check";
			if (command == "list" && args.Length == 2)
			{
				Surface.Read(args[1]).ForEach(Console.WriteLine);
				return 0;
			}
			if (args.Length > 1 || !new[] { "check", "update", "compare" }.Contains(command))
			{
				Console.WriteLine("ApiCheck [update | compare | list DLL]");
				return 2;
			}

			int different = 0, other = 0, members = 0, promised = 0;
			var promise = new Promise(File.ReadAllLines(Path.Combine(Here(), "Lists", "promised.txt")));
			foreach (string assembly in s_Assemblies)
			{
				List<string> now = Surface.Read(Path.Combine(AppContext.BaseDirectory, assembly + ".dll"));
				members += now.Count;
				string list = Path.Combine(Here(), "Lists", assembly + ".txt"), original = Path.Combine(Here(), "Lists", "original", assembly + ".txt");
				promise.Add(now);
				promised += now.Count(promise.Covers);
				if (command == "update")
					File.WriteAllText(list, string.Join("\n", now) + "\n");
				else if (command == "check")
				{
					string[] before = File.ReadAllLines(list);
					promise.Add(before);
					different += Compare(assembly, before.Where(promise.Covers), now.Where(promise.Covers));
					other += Compare(assembly + ", not promised", before.Where(l => !promise.Covers(l)), now.Where(l => !promise.Covers(l)));
				}
				else if (File.Exists(original))
					Compare(assembly, File.ReadAllLines(original), now);
			}
			if (command == "compare")
				return 0;

			List<string> mistakes = promise.Mistakes();
			mistakes.ForEach(Console.WriteLine);
			if (mistakes.Count > 0)
			{
				Console.WriteLine("API_CHECK_FAIL: " + mistakes.Count + " mistakes in Lists/promised.txt");
				return 1;
			}
			if (command == "update")
				return 0;
			Console.WriteLine(different == 0 ? "API_CHECK_PASS: " + promised + " of " + members + " public types and members are promised"
					+ (other == 0 ? "" : "; " + other + " differences in the others, for the next \"-- update\"")
				: "API_CHECK_FAIL: " + different + " differences. If they are meant: docs/MIGRATING.md for what a host can see, then\n"
					+ "  dotnet run -c Release --project src/TestRunners/ApiCheck -- update");
			return different == 0 ? 0 : 1;
		}

		/// <summary>Prints "+ line", "- line", and "~ before" with "  now" for a member that has the same name and parameters.</summary>
		static int Compare(string assembly, IEnumerable<string> before, IEnumerable<string> now)
		{
			var gone = before.Except(now).ToList();
			var added = now.Except(before).ToList();
			var changed = gone.Join(added, Key, Key, (a, b) => (a, b)).ToList();
			gone = gone.Except(changed.Select(c => c.a)).ToList();
			added = added.Except(changed.Select(c => c.b)).ToList();
			if (gone.Count + added.Count + changed.Count > 0)
				Console.WriteLine("== " + assembly + ": " + added.Count + " new, " + changed.Count + " changed, " + gone.Count + " gone");
			gone.ForEach(l => Console.WriteLine("- " + l));
			changed.ForEach(c => Console.WriteLine("~ " + c.a + "\n  " + c.b));
			added.ForEach(l => Console.WriteLine("+ " + l));
			return gone.Count + added.Count + changed.Count;
		}

		/// <summary>Lists/promised.txt, and which type a line of a list belongs to.</summary>
		sealed class Promise
		{
			static readonly Regex s_Type = new Regex(@"^[^(]*: (\[Obsolete[^]]*\] )?(static |sealed |abstract )?(class|struct|enum|interface|delegate)\b");
			readonly HashSet<string> m_Promised, m_MayChange;
			readonly List<string> m_Assemblies;
			readonly HashSet<string> m_Types = new HashSet<string>(), m_Lines = new HashSet<string>();

			public Promise(string[] file)
			{
				const string mayChange = "may change ";
				List<string> names = file.Select(l => l.Split('#')[0].Trim()).Where(l => l.Length > 0).ToList();
				m_MayChange = names.Where(n => n.StartsWith(mayChange)).Select(n => n.Substring(mayChange.Length)).ToHashSet();
				m_Assemblies = names.Where(n => n.EndsWith(".*")).Select(n => n.Substring(0, n.Length - 1)).ToList();
				m_Promised = names.Where(n => !n.StartsWith(mayChange) && !n.EndsWith(".*")).ToHashSet();
			}

			public void Add(IEnumerable<string> lines)
			{
				m_Lines.UnionWith(lines);
				m_Types.UnionWith(lines.Where(l => s_Type.IsMatch(l)).Select(Key));
			}

			public bool Covers(string line)
			{
				return Promised(TypeOf(line)) && !m_MayChange.Contains(Member(line));
			}

			static string Member(string line) { return Key(line).Split('(')[0]; }

			bool Promised(string type)
			{
				return m_Promised.Contains(type) || m_Assemblies.Any(a => type.StartsWith(a));
			}

			// The longest one: a nested type has lines of its own.
			string TypeOf(string line)
			{
				string head = line.Split('(')[0];
				for (int end = head.Length; end > 0; end = head.LastIndexOfAny(new[] { '.', ':' }, end - 1))
				{
					if (m_Types.Contains(head.Substring(0, end)))
						return head.Substring(0, end);
				}
				throw new InvalidOperationException("no type for " + line);
			}

			/// <summary>Names of types that are not there, and types that a promised member shows and the file does not name.</summary>
			public List<string> Mistakes()
			{
				List<string> mistakes = m_Promised.Where(t => !m_Types.Contains(t)).Select(t => "not a public type: " + t).ToList();
				var members = m_Lines.Where(l => Promised(TypeOf(l))).Select(Member).ToHashSet();
				mistakes.AddRange(m_MayChange.Where(n => !m_Types.Contains(n) && !members.Contains(n)).Select(n => "\"may change\", but no public type and no member of a promised one: " + n));
				ILookup<string, string> byName = m_Types.ToLookup(t => t.Split('<')[0].Split('.').Last());
				var shown = new HashSet<string>();

				foreach (string line in m_Lines.Where(Covers).OrderBy(l => l, StringComparer.Ordinal))
				{
					int parameters = line.IndexOf('(');
					string declaration = line.Substring(parameters >= 0 ? parameters : Key(line).Length);

					foreach (string type in Regex.Matches(declaration, @"\w+").SelectMany(m => byName[m.Value]).Where(t => !Promised(t) && shown.Add(t) && !m_MayChange.Contains(t)))
						mistakes.Add("neither promised nor \"may change\": " + type + ", which this shows: " + line);
				}

				mistakes.AddRange(m_MayChange.Where(t => !shown.Contains(t) && m_Types.Contains(t)).Select(t => "\"may change\", but no promised member shows it: " + t));
				return mistakes;
			}
		}

		// Up to the first ": " after the parameters.
		static string Key(string line) { return line.Substring(0, line.IndexOf(": ", StringComparison.Ordinal)); }
	}
}
