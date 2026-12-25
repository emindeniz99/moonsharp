using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;
using MoonSharp.Interpreter.Interop.RegistrationPolicies;
using Sample;

namespace MoonSharp.LuaCats.Tests
{
	/// <summary>
	/// Checks the LuaCATS generator against the sample host (Sample.cs):
	/// 1. the definitions match the committed ones in expected/ (--update rewrites them), and in expected-5.2/ for the
	///    same host with Lua 5.2; everything below runs for both versions;
	/// 2. the generator reports exactly the members the sample makes unreachable on purpose;
	/// 3. scripts/good.lua and good-5.5.lua or good-5.2.lua, which use only declared API, run on the sample script;
	/// 4. with --luals, lua-language-server finds nothing in the definitions or those files, and exactly the
	///    marked problems in bad.lua and bad-5.5.lua or bad-5.2.lua (each line with "-- expect: code");
	/// 5. the report of what a script can reach is the one in expected/reach.txt, and marks what it should mark;
	/// 6. with all modules, the standard library has exactly the gaps that docs/luacats.md lists.
	/// </summary>
	public static class Program
	{
		const string Usage = "usage: MoonSharp.LuaCats.Tests <expected-dir> [--update] [--luals <lua-language-server>]";

		// The members Sample.cs makes unreachable on purpose, and the standard functions lua-language-server
		// keeps offering although the soft sandbox lacks them.
		static readonly string[] ExpectedWarnings =
		{
			"Sample.Player.GetSecret: Sample.Secret is not registered: a script that reads one gets an error (\"cannot convert clr type\"); declared as any",
			"Sample.Quest.Before: a script cannot handle this event: with a number, an enum or a struct a handler has up to 4 parameters, and none by reference",
		};

		// CoreModules.Preset_Complete with Debug, in both versions (docs/luacats.md).
		static readonly string[] ExpectedGaps =
		{
			"debug.gethook", "debug.getlocal", "debug.sethook", "debug.setlocal", "io.popen",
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

			string server = luals >= 0 && luals + 1 < args.Length ? args[luals + 1] : null;

			CheckReachMarks(); // before the sample locks the registration to its own types
			CheckVersion("5.5", SampleApi.CreateScript, expected, update, server);
			CheckVersion("5.2", SampleApi.CreateLua52Script, expected.TrimEnd('/', '\\') + "-5.2", update, server);

			if (server == null)
				Console.WriteLine("SKIP  lua-language-server checks (no --luals)");

			Console.WriteLine(s_Failures == 0 ? "LUACATS_TESTS_PASS" : "LUACATS_TESTS_FAIL: " + s_Failures);
			return s_Failures == 0 ? 0 : 1;
		}

		static void CheckVersion(string version, Func<Script> create, string expected, bool update, string luals)
		{
			Console.WriteLine("Lua " + version);
			LuaCatsResult result = LuaCatsGenerator.Generate(create());

			if (update)
				result.WriteTo(expected);

			CheckFiles(result, expected);
			CheckReach(create, Path.Combine(expected, "reach.txt"), update);
			CheckDeterministic(result, create);
			CheckWarnings(result);
			CheckGaps(create().Options.LanguageVersion);
			CheckGoodScriptRuns(create, "good.lua");
			CheckGoodScriptRuns(create, "good-" + version + ".lua");

			// good.lua called the extension method IsAlive, which leaves a member without overloads in the descriptor.
			Check(LuaCatsGenerator.Generate(create()).Files.SequenceEqual(result.Files), "the same files after scripts have run");

			if (luals != null)
				CheckWithLanguageServer(result, luals, version);
		}

		static void CheckReach(Func<Script> create, string file, bool update)
		{
			string report = ReachReport.Create(create());

			if (update)
				File.WriteAllText(file, report);

			string[] now = report.Split('\n'), before = File.ReadAllText(file).Replace("\r\n", "\n").Split('\n');
			Check(now.SequenceEqual(before), "what a script can reach is in " + file,
				"new:\n  " + string.Join("\n  ", now.Except(before)) + "\ngone:\n  " + string.Join("\n  ", before.Except(now)));
			Check(ReachReport.Create(create()) == report, "a second report is the same");
		}

		static void CheckReachMarks()
		{
			Type[] types = { typeof(UnityEngine.Thing), typeof(Reaching.Tools), typeof(System.Reflection.MethodInfo) };

			foreach (Type type in types)
				UserData.RegisterType(type);

			var script = new Script(CoreModules.None);
			script.Globals["same"] = script.Globals;
			script.Globals["code"] = script.DoString("return function() end");
			script.Globals["many"] = new Table(script, UserData.Create(new Reaching.Tools()));
			string[] lines = ReachReport.Create(script).Split('\n');

			foreach (string line in new[]
			{
				"Reaching.Tools.Any: Object [object]",
				"Reaching.Tools.All(): System.Collections.Generic.List<Object> [object]",
				"Reaching.Tools.Make(Type kind): Reaching.Tools [type] [static]",
				"Reaching.Tools.Kinds: Type[], read-only [type]",
				"Reaching.Tools.Run(String methodName): Void [name]",
				"Reaching.Tools.Invoke(String what): Void [name]",
				"Reaching.Tools.Name(String text): Void",
				"UnityEngine.Thing.Find(String text): UnityEngine.Thing [engine] [static]",
				"UnityEngine.Thing.Tag: String [engine]",
				"type UnityEngine.Thing [engine]",
				"type System.Reflection.MethodInfo [type]",
				"global code: Lua function",
				"global many[1]: Reaching.Tools",
			})
				Check(lines.Contains(line), "report: " + line, string.Join("\n", lines.Where(l => l.StartsWith(line.Substring(0, Math.Min(line.Length, 18))))));

			Check(!lines.Any(l => l.StartsWith("!")), "report: no word about a policy that registers nothing");
			IRegistrationPolicy policy = UserData.RegistrationPolicy;
			UserData.RegistrationPolicy = InteropRegistrationPolicy.Automatic;
			Check(ReachReport.Create(script).Contains("\n! The registration policy registers a type"), "report: a policy that registers types by itself");
			UserData.RegistrationPolicy = policy;

			foreach (Type type in types)
				UserData.UnregisterType(type);
		}

		static void CheckGaps(LuaVersion version)
		{
			const string offers = "lua-language-server still offers ";
			string[] gaps = LuaCatsGenerator.Generate(new Script(CoreModules.Preset_Complete | CoreModules.Debug, version)).Warnings
				.Where(w => w.StartsWith(offers)).Select(w => w.Substring(offers.Length).Split(',')[0]).ToArray();

			Check(gaps.SequenceEqual(ExpectedGaps), "with all modules, the missing functions are the documented ones", "got: " + string.Join(", ", gaps));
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

		static void CheckDeterministic(LuaCatsResult result, Func<Script> create)
		{
			// A second script from the same setup (registrations are already there) gives the same files.
			LuaCatsResult again = LuaCatsGenerator.Generate(create());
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

		static void CheckGoodScriptRuns(Func<Script> create, string name)
		{
			Script script = create();
			string good = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "scripts", name));

			try
			{
				script.DoString(good, null, name);
				Check(true, name + " runs on the sample script");
			}
			catch (InterpreterException ex)
			{
				Check(false, name + " runs on the sample script", ex.DecoratedMessage ?? ex.Message);
			}
		}

		static void CheckWithLanguageServer(LuaCatsResult result, string luals, string version)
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

				foreach (string good in new[] { "good.lua", "good-" + version + ".lua" })
				{
					found = RunWorkspace(luals, result, root, Path.Combine(scripts, good));
					Check(found.Count == 0, "lua-language-server: " + good + " has no diagnostics", string.Join("\n", found));
				}

				foreach (string name in new[] { "bad.lua", "bad-" + version + ".lua" })
				{
					string bad = Path.Combine(scripts, name);
					var want = File.ReadAllLines(bad)
						.Select((text, i) => new { Line = i + 1, Match = Regex.Match(text, "-- expect: ([a-z-]+)") })
						.Where(x => x.Match.Success)
						.Select(x => x.Line + " " + x.Match.Groups[1].Value)
						.ToList();
					found = RunWorkspace(luals, result, root, bad);
					var got = found.Select(f => string.Join(" ", f.Split(' ').Take(2))).Distinct().ToList();
					Check(got.SequenceEqual(want), "lua-language-server: " + name + " gets exactly the " + want.Count + " expected diagnostics",
						"expected:\n  " + string.Join("\n  ", want) + "\ngot:\n  " + string.Join("\n  ", found));
				}
			}
			finally
			{
				Directory.Delete(root, true);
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

// Stand-ins for what the report marks.
namespace UnityEngine
{
	public class Thing
	{
		public string Tag;
		public static Thing Find(string text) { return null; }
	}
}

namespace Reaching
{
	public class Tools
	{
		public object Any;
		public System.Type[] Kinds { get { return null; } }
		public System.Collections.Generic.List<object> All() { return null; }
		public static Tools Make(System.Type kind) { return null; }
		public void Run(string methodName) { }
		public void Invoke(string what) { }
		public void Name(string text) { }
	}
}
