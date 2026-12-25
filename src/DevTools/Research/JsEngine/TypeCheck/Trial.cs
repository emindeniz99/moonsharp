using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace JsEngine.TypeCheck
{
	// An editor for the prototype: a main thread that must not wait, and changes to files while a check runs. `app typecheck PACKAGE TSCONFIG FOLDER check.js`.
	static class Trial
	{
		public static int Run(string[] args)
		{
			string folder = args[3];
			var added = new Dictionary<string, string>();
			var names = new List<string>();

			foreach (string path in Directory.GetFiles(folder, "*.ts", SearchOption.AllDirectories))
				names.Add(path.Substring(folder.TrimEnd('/').Length + 1).Replace('\\', '/'));

			names.Sort(string.CompareOrdinal);

			using (var checker = new TypeChecker(() => new CompilerPackage(args[1]), File.ReadAllText(args[4]), File.ReadAllText(args[2]), name =>
			{
				string more, path = Path.Combine(folder, name);

				lock (added)
					added.TryGetValue(name, out more);

				return File.Exists(path) ? File.ReadAllText(path) + more : null;
			}))
			{
				Action<string, string> change = (name, text) => { lock (added) added[name] = text; };
				Wait(checker, "the first check", names, 0, null);
				change(names[0], "\nexport const added: number = \"text\";\n");
				Wait(checker, "a change", new[] { names[0] }, 0, null);

				foreach (string name in names)
					change(name, "\nexport {}; const added: number = \"" + name + "\";\n");

				// Three more changes while it works: only the last check says something.
				Wait(checker, "a change in all, and three more meanwhile", names, 3, k => { change(names[k], "\nexport {}; const again: number = \"" + k + "\";\n"); checker.Check(new[] { names[k] }); });
			}

			return 0;
		}

		static void Wait(TypeChecker checker, string what, IEnumerable<string> names, int more, Action<int> then)
		{
			long began = Stopwatch.GetTimestamp(), last = began, longest = 0;
			int collections = GC.CollectionCount(0), rounds = 0;
			string messages;
			checker.Check(names);

			while (!checker.TryGet(out messages))
			{
				Thread.Sleep(1);
				long now = Stopwatch.GetTimestamp();
				longest = Math.Max(longest, now - last);
				last = now;

				if (rounds < more && now - began > (rounds + 1) * Stopwatch.Frequency / 10)
					then(rounds++);
			}

			Console.WriteLine("--- " + what + "\n" + messages);
			Console.Error.WriteLine(what + ": " + (Stopwatch.GetTimestamp() - began) * 1000 / Stopwatch.Frequency + " ms, the main thread waited " + longest * 1000 / Stopwatch.Frequency
				+ " ms at most, " + (GC.CollectionCount(0) - collections) + " collections");
		}
	}
}
