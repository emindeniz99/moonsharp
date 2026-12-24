using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;
using Sample;

namespace MoonSharp.LuaCats.Tests
{
	/// <summary>
	/// Checks the LuaCATS generator against the sample host (Sample.cs):
	/// 1. the definitions match the committed ones in expected/ (--update rewrites them);
	/// 2. the generator reports exactly the members the sample makes unreachable on purpose;
	/// 3. scripts/good.lua, which uses only declared API, runs on the sample script;
	/// 4. with --luals, lua-language-server finds nothing in the definitions or good.lua, and exactly the
	///    marked problems in bad.lua (each line with "-- expect: code");
	/// 5. the TypeScript declarations match typescript/game.d.ts; TypeScript's compiler accepts them and finds exactly
	///    the marked problems in typescript/bad.ts; typescript/good.ts, compiled by TypeScriptToLua, runs on the
	///    sample script; so does typescript/sample, the project of docs/typescript.md. That needs npm and its registry: without them it is skipped, or fails with --require-npm.
	/// </summary>
	public static class Program
	{
		const string Usage = "usage: MoonSharp.LuaCats.Tests <expected-dir> [--update] [--luals <lua-language-server>] [--require-npm]";

		// The members Sample.cs makes unreachable on purpose, and the standard functions lua-language-server
		// keeps offering although the soft sandbox lacks them.
		static readonly string[] ExpectedWarnings =
		{
			"Sample.Player.GetSecret: Sample.Secret is not registered: a script that reads one gets an error (\"cannot convert clr type\"); declared as any",
			"Sample.Player: event Healed is not there for scripts: its handler has a value type or by-reference argument, too many arguments or a result",
		};

		static int s_Failures;

		public static int Main(string[] args)
		{
			if (args.Length < 1)
			{
				Console.Error.WriteLine(Usage);
				return 2;
			}

			string expected = args[0];
			bool update = args.Contains("--update");
			int luals = Array.IndexOf(args, "--luals");

			LuaCatsResult result = LuaCatsGenerator.Generate(SampleApi.CreateScript());

			if (update)
				result.WriteTo(expected);

			CheckFiles(result, expected);
			CheckDeterministic(result);
			CheckWarnings(result);
			CheckGoodScriptRuns();
			LuaCatsResult after = LuaCatsGenerator.Generate(SampleApi.CreateScript());
			Check(after.Files.SequenceEqual(result.Files), "the same files after a script has used the types",
				string.Join("\n", after.Files.Where(f => !result.Files.Contains(f)).Select(f => f.Key + "\n" + f.Value)));

			if (luals >= 0 && luals + 1 < args.Length)
				CheckWithLanguageServer(result, args[luals + 1]);
			else
				Console.WriteLine("SKIP  lua-language-server checks (no --luals)");

			CheckTypeScript(Path.Combine(expected, "..", "typescript", "game.d.ts"), update, args.Contains("--require-npm"));

			Console.WriteLine(s_Failures == 0 ? "LUACATS_TESTS_PASS" : "LUACATS_TESTS_FAIL: " + s_Failures);
			return s_Failures == 0 ? 0 : 1;
		}

		static void Check(bool ok, string what, string detail = null)
		{
			Console.WriteLine((ok ? "ok    " : "FAIL  ") + what + (ok || detail == null ? "" : "\n" + detail));

			if (!ok)
				++s_Failures;
		}

		static void CheckFiles(LuaCatsResult result, string expected)
		{
			IList<string> differences = result.Compare(expected);
			Check(differences.Count == 0, "definitions match " + expected + " (" + result.Files.Count + " files)",
				string.Join("\n", differences) + "\nRun with --update to rewrite them, then review the diff.");
		}

		static void CheckDeterministic(LuaCatsResult result)
		{
			// A second script from the same setup (registrations are already there) gives the same files.
			LuaCatsResult again = LuaCatsGenerator.Generate(SampleApi.CreateScript());
			Check(again.Files.SequenceEqual(result.Files), "a second run gives the same files");
		}

		static void CheckWarnings(LuaCatsResult result)
		{
			string[] got = result.Warnings.Where(w => !w.StartsWith("lua-language-server still offers")).ToArray();
			Check(got.SequenceEqual(ExpectedWarnings), "warnings are exactly the deliberate gaps",
				"got:\n  " + string.Join("\n  ", got));

			// The soft sandbox has no io and debug modules, so they are turned off, not reported.
			Check(!result.Warnings.Any(w => w.StartsWith("lua-language-server still offers")),
				"no standard library mismatches left", string.Join("\n", result.Warnings));
		}

		static void CheckGoodScriptRuns()
		{
			Script script = SampleApi.CreateScript();
			string good = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "scripts", "good.lua"));

			try
			{
				script.DoString(good, null, "good.lua");
				Check(true, "good.lua runs on the sample script");
			}
			catch (InterpreterException ex)
			{
				Check(false, "good.lua runs on the sample script", ex.DecoratedMessage ?? ex.Message);
			}
		}

		static void CheckWithLanguageServer(LuaCatsResult result, string luals)
		{
			string root = Path.Combine(Path.GetTempPath(), "moonsharp-luacats-" + Guid.NewGuid().ToString("N"));
			string scripts = Path.Combine(AppContext.BaseDirectory, "scripts");

			try
			{
				// The definitions on their own, as workspace files rather than a library, so they are checked too.
				string defs = Path.Combine(root, "defs");
				result.WriteTo(defs);
				File.WriteAllText(Path.Combine(defs, ".luarc.json"), result.CreateLuarc("../none"));
				var found = RunLanguageServer(luals, defs, Path.Combine(root, "log-defs"));
				Check(found.Count == 0, "lua-language-server: definitions have no diagnostics", string.Join("\n", found));

				found = RunWorkspace(luals, result, root, Path.Combine(scripts, "good.lua"));
				Check(found.Count == 0, "lua-language-server: good.lua has no diagnostics", string.Join("\n", found));

				string bad = Path.Combine(scripts, "bad.lua");
				var want = File.ReadAllLines(bad)
					.Select((text, i) => new { Line = i + 1, Match = Regex.Match(text, "-- expect: ([a-z-]+)") })
					.Where(x => x.Match.Success)
					.Select(x => x.Line + " " + x.Match.Groups[1].Value)
					.ToList();
				found = RunWorkspace(luals, result, root, bad);
				var got = found.Select(f => string.Join(" ", f.Split(' ').Take(2))).Distinct().ToList();
				Check(got.SequenceEqual(want), "lua-language-server: bad.lua gets exactly the " + want.Count + " expected diagnostics",
					"expected:\n  " + string.Join("\n  ", want) + "\ngot:\n  " + string.Join("\n  ", found));
			}
			finally
			{
				Directory.Delete(root, true);
			}
		}

		static void CheckTypeScript(string expected, bool update, bool required)
		{
			TypeScriptResult result = TypeScriptGenerator.Generate(SampleApi.CreateScript());

			if (update)
				File.WriteAllText(expected, result.Text);

			Check(File.Exists(expected) && File.ReadAllText(expected).Replace("\r\n", "\n") == result.Text, "TypeScript: " + expected + " is up to date",
				"Run with --update to rewrite it, then review the diff.");
			Check(result.Warnings.SequenceEqual(ExpectedWarnings.Select(w => Regex.Replace(w, "^Sample.Player", "Player"))),
				"TypeScript: warnings are exactly the deliberate gaps", string.Join("\n", result.Warnings));

			string root = Path.Combine(Path.GetTempPath(), "moonsharp-typescript-" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(root);

			try
			{
				string from = Path.Combine(AppContext.BaseDirectory, "typescript");
				foreach (string file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
				{
					string to = Path.Combine(root, Path.GetRelativePath(from, file));
					Directory.CreateDirectory(Path.GetDirectoryName(to));
					File.Copy(file, to);
				}
				File.WriteAllText(Path.Combine(root, "game.d.ts"), result.Text);
				string sample = Path.Combine(root, "sample");
				CheckSampleDeclarations(Path.Combine(Path.GetDirectoryName(expected), "sample"), sample, update);

				string output;
				if (Run(root, "npm", out output, "ci", "--ignore-scripts", "--no-audit", "--no-fund", "--fetch-retries=" + (required ? 2 : 0)) != 0)
				{
					if (required)
						Check(false, "TypeScript: npm installs the compiler", output);
					else
						Console.WriteLine("SKIP  TypeScript compiler checks (npm could not install it: " + output.Trim().Split('\n')[0] + ")");
					return;
				}

				int exit = Run(root, "node", out output, "node_modules/typescript-to-lua/dist/tstl.js", "-p", "tsconfig.json", "--pretty", "false");
				Check(exit == 0, "TypeScript: declarations and good.ts have no errors", output);

				if (exit == 0)
					CheckCompiledScriptRuns(File.ReadAllText(Path.Combine(root, "good.lua")));

				string config = Path.Combine(root, "tsconfig.json");
				File.WriteAllText(config, File.ReadAllText(config).Replace("\"files\": [\"game.d.ts\", \"good.ts\"]", "\"files\": [\"game.d.ts\", \"bad.ts\"]"));
				Run(root, "node", out output, "node_modules/typescript/bin/tsc", "--noEmit", "-p", "tsconfig.json", "--pretty", "false");

				string[] want = File.ReadAllLines(Path.Combine(root, "bad.ts"))
					.Select((text, i) => (i + 1) + " " + Regex.Match(text, "// expect: (TS[0-9]+)").Groups[1].Value).Where(x => !x.EndsWith(" ")).ToArray();
				string[] got = Regex.Matches(output, @"^(\S+)\(([0-9]+),[0-9]+\): error (TS[0-9]+)", RegexOptions.Multiline)
					.Select(m => (m.Groups[1].Value == "bad.ts" ? "" : m.Groups[1].Value + " ") + m.Groups[2].Value + " " + m.Groups[3].Value).ToArray();
				Check(got.SequenceEqual(want), "TypeScript: bad.ts gets exactly the " + want.Length + " expected errors", output);

				exit = Run(sample, "node", out output, "../node_modules/typescript-to-lua/dist/tstl.js", "--pretty", "false");
				Check(exit == 0, "TypeScript: the sample has no errors", output);

				if (exit == 0)
					CheckSampleRuns(File.ReadAllText(Path.Combine(root, "Assets/Resources/MoonSharp/Scripts/game.lua")));
			}
			finally
			{
				Directory.Delete(root, true);
			}
		}

		static void CheckSampleDeclarations(string committed, string copy, bool update)
		{
			// The registry is one for the process: the sample has only its own types in it.
			UserData.RegistrationPolicy = InteropRegistrationPolicy.Default;
			foreach (Type t in UserData.GetRegisteredTypes().Where(t => t.Assembly != typeof(Script).Assembly).ToList())
				UserData.UnregisterType(t);

			string text = TypeScriptGenerator.Generate(Game.ScriptApi.CreateScript()).Text;

			if (update)
				File.WriteAllText(Path.Combine(committed, "src/game.d.ts"), text);

			Check(File.ReadAllText(Path.Combine(committed, "src/game.d.ts")).Replace("\r\n", "\n") == text, "TypeScript: the sample's game.d.ts is up to date",
				"Run with --update to rewrite it, then review the diff.");
			File.WriteAllText(Path.Combine(copy, "src/game.d.ts"), text);

			string page = File.ReadAllText(Path.Combine(committed, "../../../../../docs/typescript.md")).Replace("\r\n", "\n");
			string[] missing = new[] { "tsconfig.json", "src/main.ts" }
				.Where(f => !page.Contains(File.ReadAllText(Path.Combine(committed, f)).Replace("\r\n", "\n"))).ToArray();
			Check(missing.Length == 0, "TypeScript: docs/typescript.md shows the sample as it is", "other text: " + string.Join(", ", missing));
		}

		static void CheckSampleRuns(string lua)
		{
			var said = new StringWriter { NewLine = "\n" };
			TextWriter console = Console.Out;
			Console.SetOut(said);

			try
			{
				Script script = Game.ScriptApi.CreateScript();
				var player = script.Globals.Get("player").ToObject<Game.Player>();
				var update = script.DoString(lua, null, "game.lua").Table.Get("update").Function.ToDelegate<Action<float>>();

				for (int frame = 0; frame < 5; frame++)
				{
					player.Mood = frame < 3 ? Game.Mood.Calm : Game.Mood.Happy;
					update(0.5f);
				}
				update(0.5f);
			}
			catch (InterpreterException ex)
			{
				said.Write(ex.DecoratedMessage ?? ex.Message);
			}
			finally
			{
				Console.SetOut(console);
			}

			Check(said.ToString() == "Ann has 5 gold\nAnn has 15 gold\nAnn has 25 gold\n",
				"TypeScript: the sample runs with its C# object", said.ToString());
		}

		static void CheckCompiledScriptRuns(string lua)
		{
			try
			{
				SampleApi.CreateScript().DoString(lua, null, "good.lua");
				Check(true, "TypeScript: the compiled good.ts runs on the sample script");
			}
			catch (InterpreterException ex)
			{
				Check(false, "TypeScript: the compiled good.ts runs on the sample script", ex.DecoratedMessage ?? ex.Message);
			}
		}

		/// <summary>Runs a program; -1 when it is not there or takes more than two minutes.</summary>
		static int Run(string folder, string program, out string output, params string[] args)
		{
			// npm is a .cmd file on Windows.
			bool shell = OperatingSystem.IsWindows() && program == "npm";
			var psi = new ProcessStartInfo(shell ? "cmd.exe" : program)
			{
				WorkingDirectory = folder,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
			};

			foreach (string a in shell ? new[] { "/c", program }.Concat(args) : args)
				psi.ArgumentList.Add(a);

			try
			{
				using (Process p = Process.Start(psi))
				{
					var stdout = p.StandardOutput.ReadToEndAsync();
					var stderr = p.StandardError.ReadToEndAsync();

					if (!p.WaitForExit(120000))
					{
						p.Kill(true);
						output = program + " did not finish in 120 s";
						return -1;
					}

					output = stdout.Result + stderr.Result;
					return p.ExitCode;
				}
			}
			catch (System.ComponentModel.Win32Exception ex)
			{
				output = ex.Message;
				return -1;
			}
		}

		static List<string> RunWorkspace(string luals, LuaCatsResult result, string root, string script)
		{
			string ws = Path.Combine(root, "ws-" + Path.GetFileNameWithoutExtension(script));
			result.WriteTo(Path.Combine(ws, "types"));
			File.WriteAllText(Path.Combine(ws, ".luarc.json"), result.CreateLuarc("types"));
			File.Copy(script, Path.Combine(ws, Path.GetFileName(script)));
			return RunLanguageServer(luals, ws, Path.Combine(root, "log-" + Path.GetFileNameWithoutExtension(script)));
		}

		/// <summary>Runs check mode; returns "line code message" for each Warning or Error, sorted by line.</summary>
		static List<string> RunLanguageServer(string luals, string workspace, string logs)
		{
			var psi = new ProcessStartInfo(luals)
			{
				UseShellExecute = false,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
			};
			psi.ArgumentList.Add("--check=" + workspace);
			psi.ArgumentList.Add("--checklevel=Warning");
			psi.ArgumentList.Add("--check_format=json");
			psi.ArgumentList.Add("--logpath=" + logs);

			using (Process p = Process.Start(psi))
			{
				p.StandardOutput.ReadToEndAsync();
				p.StandardError.ReadToEndAsync();

				if (!p.WaitForExit(180000))
				{
					p.Kill(true);
					throw new TimeoutException("lua-language-server did not finish in 180 s: " + workspace);
				}
			}

			// LuaLS writes [] when it finds nothing and {uri: [diagnostic]} otherwise. No file means it did
			// not run, which must not pass as "no diagnostics".
			string report = Path.Combine(logs, "check.json");
			if (!File.Exists(report))
				throw new InvalidOperationException("lua-language-server wrote no " + report);

			var found = new List<string>();
			using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(report)))
			{
				if (doc.RootElement.ValueKind == JsonValueKind.Object)
				{
					foreach (JsonProperty file in doc.RootElement.EnumerateObject())
					{
						foreach (JsonElement d in file.Value.EnumerateArray())
						{
							int line = d.GetProperty("range").GetProperty("start").GetProperty("line").GetInt32() + 1;
							string message = d.GetProperty("message").GetString().Split('\n')[0];
							found.Add(string.Format("{0} {1} {2}: {3}", line, d.GetProperty("code").GetString(),
								Path.GetFileName(Uri.UnescapeDataString(file.Name)), message));
						}
					}
				}
			}

			return found.OrderBy(f => int.Parse(f.Split(' ')[0])).ThenBy(f => f, StringComparer.Ordinal).ToList();
		}
	}
}
