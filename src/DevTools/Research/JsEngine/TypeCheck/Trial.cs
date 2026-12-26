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

		// What a game notices of the compiler before, while and after it is there: `app typecheck-play PACKAGE TSCONFIG FOLDER check.js`.
		public static int Play(string[] args)
		{
			var names = new List<string>();

			foreach (string path in Directory.GetFiles(args[3], "*.ts", SearchOption.AllDirectories))
				names.Add(path.Substring(args[3].TrimEnd('/').Length + 1));

			var game = new object[500000]; // about 50 MB

			for (int k = 0; k < game.Length; k++)
				game[k] = new object[] { new byte[40], k > 0 ? game[k / 2] : null };

			Frames("before", game);
			long before = GC.GetTotalMemory(true);
			bool isBack = true;

			// Play comes at different moments of the first check, and then while the compiler waits.
			foreach (int ms in new[] { 100, 500, 1000, 1500, 2000, 3000, 4000, 6000, 8000, -1 })
			{
				Let(ms < 0 ? "let go while it waited" : "let go after " + ms + " ms", game, ms, args, names);
				isBack &= GC.GetTotalMemory(true) < before + 10000000;
			}

			Console.WriteLine(isBack ? "PLAY_PASS" : "PLAY_FAIL: memory of the compiler is still there");
			return isBack ? 0 : 1;
		}

		static void Let(string what, object[] game, int ms, string[] args, List<string> names)
		{
			Stop(what, ms, args, names, game);
			Frames(what, game);
		}

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		static void Stop(string what, int ms, string[] args, List<string> names, object[] game)
		{
			var checker = new TypeChecker(() => new CompilerPackage(args[1]), File.ReadAllText(args[4]), File.ReadAllText(args[2]), name => File.Exists(Path.Combine(args[3], name)) ? File.ReadAllText(Path.Combine(args[3], name)) : null);
			string messages;
			checker.Check(names);

			if (ms > 0)
				Thread.Sleep(ms);
			else
			{
				while (!checker.TryGet(out messages))
					Thread.Sleep(1);

				Frames("it waits", game);
			}

			long began = Stopwatch.GetTimestamp();
			checker.Dispose();

			while (checker.IsAlive)
				Thread.Sleep(1);

			Console.WriteLine(what + ": its thread ended " + (Stopwatch.GetTimestamp() - began) * 1000 / Stopwatch.Frequency + " ms later");
		}

		// 600 frames of a game that makes 20 KB of garbage in each, and what a collection takes.
		static void Frames(string what, object[] game)
		{
			for (int k = 0; k < 3; k++)
				GC.Collect();

			Console.WriteLine(what + ": at once " + GC.GetTotalMemory(false) / 1000000 + " MB of objects");

			for (int k = 0; k < 10; k++)
			{
				Thread.Sleep(100);
				GC.Collect();
				GC.WaitForPendingFinalizers();
				Console.Write(" " + GC.GetTotalMemory(false) / 1000000);
			}

			Console.WriteLine(" MB in the next second");
			long began = Stopwatch.GetTimestamp(), longest = 0;
			int collections = GC.CollectionCount(0);

			for (int f = 0; f < 600; f++)
			{
				long frame = Stopwatch.GetTimestamp();

				for (int k = 0; k < 200; k++)
					game[(f * 200 + k) % game.Length] = new object[] { new byte[60], null };

				longest = Math.Max(longest, Stopwatch.GetTimestamp() - frame);
			}

			double frames = (Stopwatch.GetTimestamp() - began) * 1000.0 / Stopwatch.Frequency;
			collections = GC.CollectionCount(0) - collections;
			began = Stopwatch.GetTimestamp();

			for (int k = 0; k < 5; k++)
				GC.Collect();

			double one = (Stopwatch.GetTimestamp() - began) * 200.0 / Stopwatch.Frequency;
			Console.WriteLine(what + ": " + GC.GetTotalMemory(true) / 1000000 + " MB of objects, process " + long.Parse(File.ReadAllText("/proc/self/statm").Split(' ')[1]) * 4096 / 1000000 + " MB, a collection "
				+ one.ToString("F1") + " ms; 600 frames " + frames.ToString("F1") + " ms with " + collections + " collections, the longest " + (longest * 1000.0 / Stopwatch.Frequency).ToString("F1") + " ms");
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
