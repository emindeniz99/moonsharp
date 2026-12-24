using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;

namespace MoonSharp.ApiCheck
{
	/// <summary>
	/// The public surface of the packages. After a release a public name is there for good, so none may come or go unseen.
	///
	///     dotnet run -c Release --project src/TestRunners/ApiCheck                 fails when the surface is not that of Lists/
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

			int different = 0, members = 0;
			foreach (string assembly in s_Assemblies)
			{
				List<string> now = Surface.Read(Path.Combine(AppContext.BaseDirectory, assembly + ".dll"));
				members += now.Count;
				string list = Path.Combine(Here(), "Lists", assembly + ".txt"), original = Path.Combine(Here(), "Lists", "original", assembly + ".txt");
				if (command == "update")
					File.WriteAllText(list, string.Join("\n", now) + "\n");
				else if (command == "check")
					different += Compare(assembly, File.ReadAllLines(list), now);
				else if (File.Exists(original))
					Compare(assembly, File.ReadAllLines(original), now);
			}
			if (command != "check")
				return 0;
			Console.WriteLine(different == 0 ? "API_CHECK_PASS: " + members + " public types and members"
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

		// Up to the first ": " after the parameters.
		static string Key(string line) { return line.Substring(0, line.IndexOf(": ", StringComparison.Ordinal)); }
	}
}
