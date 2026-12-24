using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using MoonSharp.Interpreter;
using MoonSharp.Samples;
using UnityEditor;
using UnityEngine;

namespace MoonSharp.UnitySamplesCheck
{
	/// <summary>
	/// Plays each sample of the Unity package as a user would: adds the component, presses Play, clicks, edits the
	/// Lua file, and compares what the Console and the screen show. Once with Lua 5.5 and once with Lua 5.2 as the version of
	/// the project (docs/unity-setup.md): both show the same.
	/// </summary>
	static class Program
	{
		static readonly StringWriter s_Console = new StringWriter();
		static readonly TextWriter s_Out = Console.Out;
		static int s_Checks, s_Failed;
		static LuaVersion s_Version;

		static int Main(string[] args)
		{
			// Decimal commas and the dotless i.
			CultureInfo.DefaultThreadCurrentCulture = Thread.CurrentThread.CurrentCulture = new CultureInfo("tr-TR");
			Console.SetOut(s_Console);

			// The samples must not get the warning about reflection, so the project builds with IL2CPP here.
			PlaySessionStarts();
			string luals = args.Length == 2 && args[0] == "--luals" ? args[1] : null;
			Play(LuaVersion.Lua55, luals);
			Play(LuaVersion.Lua52, luals);
			Warning();

			Console.SetOut(s_Out);
			Console.WriteLine((s_Failed == 0 ? "UNITY_SAMPLES_PASS: " : "UNITY_SAMPLES_FAIL: " + s_Failed + " of ") + s_Checks + " checks");
			return s_Failed == 0 ? 0 : 1;
		}

		static void Play(LuaVersion version, string luals)
		{
			s_Version = version;
			Interpreter.Script.DefaultOptions.LanguageVersion = version;

			// A copy, since one test edits a file.
			AssetDatabase.Samples = Directory.CreateTempSubdirectory("unity-samples").FullName;
			foreach (string file in Directory.GetFiles(Source(), "*.*", SearchOption.AllDirectories))
			{
				string copy = Path.Combine(AssetDatabase.Samples, Path.GetRelativePath(Source(), file));
				Directory.CreateDirectory(Path.GetDirectoryName(copy));
				File.Copy(file, copy);
			}

			First();
			Rules();
			Players();
			UpdatesCheck.Run(Path.Combine(AssetDatabase.Samples, "ScriptUpdates"), s_Console, Check, PublishScript);
			Waits();
			Types(luals);

			Directory.Delete(AssetDatabase.Samples, true);
		}

		static string Source()
		{
			string root = AppContext.BaseDirectory;
			while (!File.Exists(Path.Combine(root, "AGENTS.md")))
				root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("run it inside the repository");
			return Path.Combine(root, "src/Unity/Samples");
		}

		// The definitions of each sample, and with "--luals FILE" its script checked with lua-language-server.
		static void Types(string luals)
		{
			MoonSharp.Generated.GeneratedUserData.RegisterAll();
			Types(luals, "FirstScript", FirstScript.CreateScript(new Turner(null)), "Turner:Turn(degrees) end", "Turner\nturner = nil");
			Types(luals, "GameRules", GameRules.CreateScript(new Game()), "---@field EnemyName string", "Game\ngame = nil");
			Types(luals, "ScriptUpdates", ScriptUpdates.CreateScript(new System.Collections.Generic.Dictionary<string, string>(), false), "function require(modname) end");
			Types(luals, "PlayerScripts", new Script(CoreModules.Preset_SoftSandbox));
		}

		static void Types(string luals, string sample, Script script, params string[] expected)
		{
			string folder = Path.Combine(AssetDatabase.Samples, sample);
			MoonSharp.LuaCats.LuaCatsResult result = MoonSharp.LuaCats.LuaCatsGenerator.Generate(script);
			string all = string.Join("\n", result.Files.Values);

			Check("types: warnings of " + sample, "", string.Join("\n", result.Warnings.Where(w => !w.StartsWith("lua-language-server"))));
			foreach (string text in expected)
				Check("types: " + sample + " has " + text, "True", all.Contains(text).ToString());

			if (luals == null)
				return;

			result.WriteTo(Path.Combine(folder, "LuaTypes"));
			File.WriteAllText(Path.Combine(folder, ".luarc.json"), result.CreateLuarc("LuaTypes"));

			Check("types: lua-language-server on " + sample, "no problems", RunLuals(luals, folder));

			if (sample == "GameRules")
			{
				File.WriteAllText(Path.Combine(folder, "game-rules.lua"), "local g = game g.Gold = 'much'");
				Check("types: lua-language-server sees a mistake", "True", RunLuals(luals, folder).Contains("assign-type-mismatch").ToString());
			}
		}

		static string RunLuals(string luals, string folder)
		{
			var info = new System.Diagnostics.ProcessStartInfo(luals, "--check=. --checklevel=Warning --logpath=" + Path.Combine(AssetDatabase.Samples, "log"))
			{
				WorkingDirectory = folder,
				RedirectStandardOutput = true,
			};

			using (var process = System.Diagnostics.Process.Start(info))
			{
				string output = process.StandardOutput.ReadToEnd();
				process.WaitForExit();
				return process.ExitCode == 0 ? "no problems" : output;
			}
		}

		static void First()
		{
			var sample = Add<FirstScript>();
			Send(sample, "Start");
			Shown("first: start", "Hello from Lua\n");

			Time.deltaTime = 0.5f;
			for (int i = 0; i < 16; i++)
				Send(sample, "Update");
			Shown("first: two rounds", "Once around\nOnce around\n");
			Check("first: turned", "720", sample.transform.Turned.ToString());

			var update = (Action)Delegate.CreateDelegate(typeof(Action), sample, sample.GetType().GetMethod("Update", Any));
			Time.deltaTime = 0.00001f;
			for (int i = 0; i < 100; i++)
				update();
			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 1000; i++)
				update();
			Check("first: garbage of 1000 frames", "0", (GC.GetAllocatedBytesForCurrentThread() - before).ToString());

			// A mistake in the file, and one that shows in Update: reported once.
			sample = Add<FirstScript>();
			sample.luaFile = new TextAsset("x = = 1") { name = "broken" };
			Send(sample, "Start");
			Send(sample, "Update");
			Contains("first: syntax error", "error: broken.lua:(1,");
			sample = Add<FirstScript>();
			sample.luaFile = new TextAsset("function update()\n  local a = nothing.here\nend") { name = "broken" };
			Send(sample, "Start");
			Send(sample, "Update");
			Send(sample, "Update");
			Contains("first: error in update, once", "error: broken.lua:(2,");
		}

		static void Rules()
		{
			var sample = Add<GameRules>();
			string file = AssetDatabase.GetAssetPath(sample.rules), code = File.ReadAllText(file);
			Send(sample, "Start");
			Send(sample, "Update");
			Drawn("rules: start", sample, null, "Wave 1, 0 gold", "Slime: 10 HP");
			Drawn("rules: hit", sample, "Hit", "Wave 1, 0 gold", "Slime: 10 HP");
			Drawn("rules: hit twice", sample, "Hit", "Wave 1, 0 gold", "Slime: 2 HP");
			Drawn("rules: next wave", sample, null, "Wave 2, 2 gold", "Knight: 30 HP");
			Shown("rules: the event", "Slime is gone, 2 gold\n");

			// A new number, while it plays. The enemy, the wave and the gold stay.
			Edit(file, code.Replace("damage = 8", "damage = 33"));
			Send(sample, "Update");
			Drawn("rules: new weapon", sample, "Hit", "Wave 2, 2 gold", "Knight: 30 HP");
			Drawn("rules: new weapon counts", sample, null, "Wave 3, 17 gold", "Slime: 10 HP");
			Shown("rules: one handler, not two", "Knight is gone, 17 gold\n");

			// A file that does not load leaves the old rules in place, and says where the mistake is.
			Edit(file, code.Replace("local weapon = {", "local weapon = = {"));
			Send(sample, "Update");
			Send(sample, "Update");
			Contains("rules: syntax error, once", "error: game-rules.lua:(15,");
			Check("rules: the mistake is on the screen", "True", Draw(sample, null).Last().StartsWith("The rules have a mistake. game-rules.lua:(15,").ToString());
			Drawn("rules: old rules go on", sample, "Hit", "Wave 3, 17 gold", "Slime: 10 HP", null);
			Shown("rules: old rules went on", "Slime is gone, 19 gold\n");

			Edit(file, code.Replace("function hit()", "function hit_()"));
			Send(sample, "Update");
			Contains("rules: a missing function", "error: game-rules.lua has no function hit");

			// A mistake that shows when it runs ends the click, not the game.
			Edit(file, code.Replace("weapon.damage", "weapons.damage"));
			Send(sample, "Update");
			Draw(sample, "Hit");
			Contains("rules: error in a click", "error: game-rules.lua:(29,");
			Drawn("rules: nothing changed", sample, null, "Wave 4, 19 gold", "Knight: 30 HP", null);

			Edit(file, code);
			Send(sample, "Update");
			Drawn("rules: mended", sample, "Hit", "Wave 4, 19 gold", "Knight: 30 HP");
			Drawn("rules: armor", sample, null, "Wave 4, 19 gold", "Knight: 25 HP");
			Shown("rules: quiet", "");
		}

		// publish.sh as docs/script-updates.md has it, where there are bash and openssl.
		static void PublishScript()
		{
			string folder = Path.Combine(AssetDatabase.Samples, "publish"), scripts = Path.Combine(folder, "my scripts");
			Directory.CreateDirectory(scripts);
			File.Copy(Path.Combine(Source(), "ScriptUpdates/main.lua"), Path.Combine(scripts, "main.lua"));
			File.WriteAllText(Path.Combine(scripts, "text.lua"), "return { welcome = 'Hello!' }");

			string modulus = Shell(folder, "openssl genrsa -out key.pem 3072 2> log.txt && openssl rsa -in key.pem -noout -modulus | cut -d= -f2");
			if (modulus == null)
			{
				s_Out.WriteLine("SKIP publish.sh: no bash or no openssl");
				return;
			}

			Check("updates: publish.sh runs", "", Shell(folder, "bash '" + Path.Combine(Source(), "ScriptUpdates/publish.sh") + "' 1 2 key.pem 'my scripts' out 2>&1"));
			UpdatesCheck.Published(Path.Combine(folder, "out"), modulus.Trim());
		}

		static string Shell(string folder, string command)
		{
			var info = new System.Diagnostics.ProcessStartInfo("bash") { WorkingDirectory = folder, RedirectStandardOutput = true, ArgumentList = { "-c", command } };

			try
			{
				using (var process = System.Diagnostics.Process.Start(info))
				{
					string output = process.StandardOutput.ReadToEnd();
					process.WaitForExit();
					return process.ExitCode == 0 ? output : output.Length > 0 ? output : null;
				}
			}
			catch (System.ComponentModel.Win32Exception)
			{
				return null;
			}
		}

		static void Players()
		{
			var sample = Add<PlayerScripts>();
			sample.milliseconds = 60000;
			Send(sample, "Start");
			Answer("players: the example", sample, null, "fib(4) = 3\nfib(8) = 21\nfib(12) = 144\nfib(16) = 987\nfib(20) = 6765\nFinished.");
			Answer("players: instructions", sample, "Endless loop", "Stopped: it ran more than 5000000 instructions.");
			sample.milliseconds = 1;
			Answer("players: time", sample, "Endless loop", "Stopped: it ran longer than 1 ms.");
			sample.milliseconds = 60000;
			sample.instructions = int.MaxValue;
			Answer("players: memory", sample, "Too much memory", "Error: script:(2,", "not enough memory");
			sample.instructions = 5000000;
			Answer("players: a mistake", sample, "Mistake", "one\nError: script:(2,", "a nil value");
			Answer("players: no files", sample, "Files", "nil\tnil\tnil\tnil\nFinished.");
			Type("players: limits hold in pcall", sample, "while true do pcall(function() while true do end end) end", "Stopped: it ran more than");
			Type("players: endless output", sample, "for i = 1, 1000 do print(('x'):rep(1000)) end", "xxx", "x...\nFinished.");
			Type("players: a long error", sample, "error(('x'):rep(100000))", "Error: ", "xxx...");
			Type("players: nothing stays", sample, "string.rep = nil shared = 1", "Finished.");
			Type("players: a new script for each run", sample, "print(string.rep ~= nil, shared)", "true\tnil\nFinished.");

			// Compiled code as text, which DoString takes.
			var script = new Interpreter.Script();
			var dump = new MemoryStream();
			script.Dump(script.LoadString("print('compiled')"), dump);
			Type("players: no compiled scripts", sample, "MoonSharp_dump_b64::" + Convert.ToBase64String(dump.ToArray()), "Error: attempt to load a binary chunk (mode is 't')");
			Shown("players: the console", "");
		}

		// A script that waits for C#: nothing of it runs but in the frame in which the work is done.
		static void Waits()
		{
			string resources = Path.Combine(Application.dataPath, "Resources");
			Directory.CreateDirectory(resources);
			File.Copy(Path.Combine(Source(), "Loading/Resources/moonsharp-sample-level.txt"), Path.Combine(resources, "moonsharp-sample-level.txt"), true);

			var sample = Add<Loading>();
			Send(sample, "Start");
			Drawn("waits: before the file is there", sample, null, "Loading...");
			Frame(sample, 0.5f);
			Drawn("waits: the file", sample, null, "Level 1: The Cellar\nThree slimes and a key.\n");
			Frame(sample, 1);
			Drawn("waits: one second of two", sample, null, "Level 1: The Cellar\nThree slimes and a key.\n");
			Frame(sample, 1);
			Frame(sample, 0);
			Drawn("waits: a task that failed", sample, null, "Not loaded: loading.lua:(11,40-86): there is no text named moonsharp-sample-nothing");
			Frame(sample, 2);
			Drawn("waits: countdown", sample, null, "Starts in 3");
			Frame(sample, 1);
			Frame(sample, 1);
			Drawn("waits: countdown goes on", sample, null, "Starts in 1");
			Frame(sample, 1);
			Drawn("waits: the end", sample, null, "Go!");

			// An object that is destroyed while its script waits: the script does not go on.
			sample = Add<Loading>();
			Send(sample, "Start");
			Send(sample, "OnDestroy");
			Frame(sample, 1);
			Drawn("waits: destroyed", sample, null, "Loading...");

			sample = Add<Loading>();
			sample.luaFile = new TextAsset("loader:Wait(1)\nlocal a = nothing.here") { name = "broken" };
			Send(sample, "Start");
			Frame(sample, 1);
			Contains("waits: an error after a wait", "error: broken.lua:(2,");
			Directory.Delete(resources, true);
		}

		// What Unity does between two frames, and Update.
		static void Frame(MonoBehaviour sample, float seconds)
		{
			Resources.Frame();
#if UNITY_2023_1_OR_NEWER
			Awaitable.Frame(seconds);
#endif
			Time.deltaTime = seconds;
			Send(sample, "Update");
		}

		public class Coins { }
		public class Gems { }
		[MoonSharpUserData(AccessMode = InteropAccessMode.HideMembers)] public class Hidden { }
		[MoonSharpUserData] public class Marked { }

		// Types without generated bindings: one line, for the first of them.
		static void Warning()
		{
			UserData.RegisterType<DayOfWeek>();
			UserData.RegisterType<int[]>();
			UserData.UnregisterType<Hidden>();
			UserData.RegisterType<Hidden>(InteropAccessMode.HideMembers);
			new Interpreter.Script(CoreModules.Preset_Complete).DoString("return io, dynamic.prepare('1')");
			Shown("warning: not for an enum, an array, hidden members or the library's own types", "");

			UserData.RegisterType<Coins>();
			UserData.RegisterType<Gems>();
			Contains("warning: the first type only", "warning: MoonSharp: scripts reach MoonSharp.UnitySamplesCheck.Program+Coins through reflection.", "Mark it with [MoonSharpUserData]");

			PlaySessionStarts();
			UserData.UnregisterType<Marked>(); // the samples registered it with RegisterAll
			UserData.RegisterType<Marked>();
			Contains("warning: a marked type", "warning: MoonSharp: scripts reach MoonSharp.UnitySamplesCheck.Program+Marked through", "The type has [MoonSharpUserData], but call");

			PlayerSettings.Backend = ScriptingImplementation.Mono2x;
			PlaySessionStarts();
			UserData.UnregisterType<Coins>();
			UserData.RegisterType<Coins>();
			Shown("warning: silent for a project that builds with Mono", "");
		}

		// What Unity does when play mode starts.
		static void PlaySessionStarts()
		{
			foreach (Type type in typeof(Interpreter.Script).Assembly.GetTypes())
				foreach (MethodInfo method in type.GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
					if (method.IsDefined(typeof(RuntimeInitializeOnLoadMethodAttribute), false))
						method.Invoke(null, null);
		}

		const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic;

		static T Add<T>() where T : MonoBehaviour, new()
		{
			T sample = new GameObject().AddComponent<T>();
			Send(sample, "Reset");
			return sample;
		}

		static void Send(MonoBehaviour sample, string message)
		{
			sample.GetType().GetMethod(message, Any).Invoke(sample, null);
		}

		static void Edit(string file, string code)
		{
			DateTime later = File.GetLastWriteTimeUtc(file).AddSeconds(2);
			File.WriteAllText(file, code);
			File.SetLastWriteTimeUtc(file, later);
		}

		// The labels of one OnGUI. A button that it presses acts at the end of it, so the next one shows the result.
		static string[] Draw(MonoBehaviour sample, string pressed)
		{
			GUILayout.PressedButton = pressed;
			GUILayout.Drawn.Clear();
			Send(sample, "OnGUI");
			GUILayout.PressedButton = null;
			return GUILayout.Drawn.ToArray();
		}

		// null: any one text.
		static void Drawn(string what, MonoBehaviour sample, string pressed, params string[] expected)
		{
			string[] drawn = Draw(sample, pressed);
			for (int i = 0; i < Math.Min(drawn.Length, expected.Length); i++)
				expected[i] = expected[i] ?? drawn[i];
			Check(what, string.Join("\n", expected), string.Join("\n", drawn));
		}

		static void Type(string what, PlayerScripts sample, string code, params string[] parts)
		{
			GUILayout.Typed = code;
			Answer(what, sample, null, parts);
			GUILayout.Typed = null;
		}

		// Run, after a click on an example: the answer starts with the first part and holds the others.
		static void Answer(string what, PlayerScripts sample, string example, params string[] parts)
		{
			if (example != null)
				Draw(sample, example);
			Draw(sample, "Run");
			string answer = Draw(sample, null).Last().Replace("\r\n", "\n");
			Check(what + ": length", "True", (answer.Length < 3000).ToString());
			Check(what, parts[0], parts.Length == 1 && !parts[0].EndsWith("than") ? answer : answer.Substring(0, Math.Min(answer.Length, parts[0].Length)));
			foreach (string part in parts.Skip(1))
				Check(what + ": " + part, part, answer.Contains(part) ? part : answer);
		}

		static void Shown(string what, string expected)
		{
			Check(what, expected, s_Console.ToString().Replace("\r\n", "\n"));
			s_Console.GetStringBuilder().Clear();
		}

		// One message in the Console, with this text at its start and the other one in it.
		static void Contains(string what, string expected, string other = "")
		{
			string text = s_Console.ToString().TrimEnd();
			Check(what + ": " + other, "True", text.Contains(other).ToString());
			Check(what, expected, text.Contains('\n') ? text : text.Substring(0, Math.Min(text.Length, expected.Length)));
			s_Console.GetStringBuilder().Clear();
		}

		static void Check(string what, string expected, string actual)
		{
			s_Checks++;
			if (expected == actual)
				return;
			s_Failed++;
			s_Out.WriteLine("WRONG " + s_Version + " " + what + ": expected\n  " + expected + "\ngot\n  " + actual);
		}
	}
}
