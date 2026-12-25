using System.Collections.Generic;

namespace DocSamples
{
	/// <summary>What a sample needs around it to run. A sample that runs as it is has none.</summary>
	sealed class Context
	{
		public string Usings, Before, After, Types; // code of the sample's language
		public string With; // an earlier sample that this one goes on from
		public string WithText; // an earlier sample that this one gets as the string "text"
		public string Output; // text that it must print
		public string Output52; // the same in Lua 5.2, where that differs
		public string Only; // "5.5" or "5.2": the sample is about one version of Lua
		public string Warning; // text of the only warning that the source generator must give
		public string Skip; // the reason why it is not run
		public bool Luau; // Lua: ScriptOptions.LuauFeatures
		public bool Objects; // Lua: it uses the objects of Objects.cs
		public string Generated; // C#: the source generator writes the sample for these types
		public string Program; // text: C# that prints it, but for what follows "..."
		public bool Unchecked; // Lua: the comments do not name what it prints
		public string Port; // C#: a port that the sample opens; another program may have it, so 0 stands for it here
		public Dictionary<string, string> Files = new Dictionary<string, string>();
	}

	static class Contexts
	{
		// The file of a sample of the Unity package.
		static string Sample(string path)
		{
			string root = System.AppContext.BaseDirectory;
			while (!System.IO.File.Exists(System.IO.Path.Combine(root, "AGENTS.md")))
				root = System.IO.Path.GetDirectoryName(root);
			return System.IO.File.ReadAllText(System.IO.Path.Combine(root, "src/Unity/Samples", path));
		}

		// What the samples of frames.md use of Unity, and routines.lua as Sample.Text.
		static readonly string FramesUnity = "namespace UnityEngine { public class Object { public string name = \"game\"; public static void DontDestroyOnLoad(Object o) { } }"
			+ " public class GameObject : Object { } public class MonoBehaviour : Object { public GameObject gameObject; }"
			+ " public class TextAsset : Object { public string text; public TextAsset(string t) { text = t; } }"
			+ " public static class Time { public static float deltaTime = 0.5f; }"
			+ " public static class Debug { public static void LogError(object m, object o) { System.Console.WriteLine(m); } } }"
			+ " static class Sample { public static string Text = " + Microsoft.CodeAnalysis.CSharp.SyntaxFactory.Literal(Sample("Routines/routines.lua")).ToString() + "; }";

		const string FramesSend = " static void Send(object o, string m) { o.GetType().GetMethod(m, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(o, null); }";

		public static readonly Dictionary<string, Context> All = new Dictionary<string, Context>
		{
			["features.md csharp 2"] = new Context { Output = "Runtime\nmain.lua 2:1-22\nfield pet\nmain chunk 2\n" },
			["README.md csharp 2"] = new Context { Output = "Ann\t6\n1\n" },
			["README.md lua 1"] = new Context { Before = "player = { Gold = 0 } ", Unchecked = true, Output = "gold: 5" },
			["README.md csharp 1"] = new Context
			{
				Types = "namespace UnityEngine { public class MonoBehaviour { } public static class Debug { public static void LogError(object m, object o) { System.Console.WriteLine(m); } } }",
				Before = "Script.DefaultOptions.ScriptLoader = new MoonSharp.Interpreter.Loaders.FileSystemScriptLoader(); Script.DefaultOptions.DebugPrint = Console.WriteLine;",
				After = "typeof(Main).GetMethod(\"Start\", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(new Main(), null);",
				Files = { ["main.lua"] = "player.Gold = player.Gold + 5 print('gold: ' .. player.Gold)" },
				Output = "gold: 5",
			},
			// Unity calls the method; here the sample does.
			["unity-setup.md csharp 1"] = new Context
			{
				Types = "namespace UnityEngine { public enum RuntimeInitializeLoadType { SubsystemRegistration }"
					+ " public class RuntimeInitializeOnLoadMethodAttribute : System.Attribute { public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType t) { } } }"
					+ "namespace UnityEditor { public class InitializeOnLoadMethodAttribute : System.Attribute { } }",
				Before = "Script.DefaultOptions.DebugPrint = Console.WriteLine;",
				After = "typeof(LuaSettings).GetMethod(\"UseLua52\", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).Invoke(null, null);"
					+ "new Script().DoString(\"print(10 / 2, unpack({ 1 }))\");",
				Output = "5\t1",
			},
			["unity-setup.md csharp 2"] = new Context
			{
				// As in Unity, where the loader finds a module by its name.
				Before = "Script.DefaultOptions.ScriptLoader = new MoonSharp.Interpreter.Loaders.FileSystemScriptLoader { ModulePaths = new[] { \"?.lua\" } };",
				Files = { ["main.lua"] = "print(require 'util')", ["util.lua"] = "return 'from util'" },
				Output = "from util",
			},
			// The action runs, on a stub of the editor.
			["game-start.md csharp 1"] = new Context
			{
				Types = "public enum BuildAssetBundleOptions { None } public static class EditorUserBuildSettings { public static int activeBuildTarget; }"
					+ "public static class BuildPipeline { public static void BuildAssetBundles(string to, BuildAssetBundleOptions o, int target) { System.Console.WriteLine(to); } }"
					+ "namespace MoonSharp.UnityImporter { public static class CompiledScripts { public static void ForBuild(System.Action build) { build(); } } }",
				Output = "Bundles",
			},
			["game-start.md csharp 2"] = new Context
			{
				After = "Script.DefaultOptions.DebugPrint = Console.WriteLine; string made = Compile(\"print('one')\\nlocal t\\nt.x = 1\", \"main.lua\"); Console.WriteLine(made.Substring(0, 21));"
					+ "try { new Script().DoStream(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(made)), null, \"main.lua\"); } catch (InterpreterException e) { Console.WriteLine(e.DecoratedMessage); }",
				Output = "MoonSharp_dump_b64::H\none\nmain.lua:(3,0-7): attempt to index a nil value (local 't')",
				Output52 = "MoonSharp_dump_b64::H\none\nmain.lua:(3,0-7): attempt to index local 't' (a nil value)",
			},
			["game-start.md csharp 3"] = new Context
			{
				Usings = "using System.Threading.Tasks;",
				Before = "Script.DefaultOptions.DebugPrint = Console.WriteLine;"
					+ "using (var dump = new MemoryStream()) { var other = new Script(); other.Dump(other.LoadString(\"print('loaded')\", null, \"main.lua\"), dump); File.WriteAllBytes(\"main.lua\", dump.ToArray()); }",
				Output = "loaded",
			},
			["await.md lua 1"] = new Context
			{
				Before = "local web = { Get = function(self, url) return 'news' end } local show = print ", Unchecked = true, Output = "news",
			},
			// As in the editor: a client gets a connection, and the port is free after OnDestroy.
			["debugging.md csharp 2"] = new Context
			{
				Types = "namespace UnityEngine { public class MonoBehaviour { } }",
				Before = "const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;",
				After = "var debugging = new ScriptDebugging(); debugging.Attach(new Script(), \"game\"); debugging.Attach(new Script(), \"mods\");"
					+ "int port = ((MoonSharp.VsCodeDebugger.MoonSharpVsCodeDebugServer)typeof(ScriptDebugging).GetField(\"server\", Any).GetValue(debugging)).Port;"
					+ "using (var client = new System.Net.Sockets.TcpClient(\"127.0.0.1\", port)) Console.WriteLine(client.Connected);"
					+ "typeof(ScriptDebugging).GetMethod(\"OnDestroy\", Any).Invoke(debugging, null);"
					+ "new MoonSharp.VsCodeDebugger.MoonSharpVsCodeDebugServer(port).Start().Dispose(); Console.WriteLine(\"free\");",
				Output = "True\nfree",
				Port = "41912",
			},
			["script-reload.md csharp 1"] = new Context { Output = "enemy.lua: 0 functions, 1 statement and 0 fields changed\n8" },
			["profiling.md csharp 1"] = new Context { Output = "near (game.lua:2)" },
			["await.md csharp 1"] = new Context { Output = "32" },
			["await.md csharp 2"] = new Context { Before = "Script.DefaultOptions.DebugPrint = Console.WriteLine;", Output = "later" },
			["await.md csharp 3"] = new Context { Output = "6 8" },
			// Start, then OnDestroy while the script waits: the catch block of the sample takes the cancellation.
			["await.md csharp 4"] = new Context { Before = "Script.DefaultOptions.DebugPrint = Console.WriteLine;", Output = "both started\nfast\nslow" },
			["await.md csharp 5"] = new Context { Only = "5.5", Output = "waited\ndoor closed\nafter" },
			["await.md csharp 6"] = new Context
			{
				Types = "namespace UnityEngine { public class MonoBehaviour { } public static class Debug { public static void LogError(object m, object o) { System.Console.WriteLine(m); } } }",
				Before = "Script.DefaultOptions.DebugPrint = Console.WriteLine;",
				After = "var shop = new Shop(); var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;"
					+ "typeof(Shop).GetMethod(\"Start\", flags).Invoke(shop, null); typeof(Shop).GetMethod(\"OnDestroy\", flags).Invoke(shop, null);"
					+ "System.Threading.Thread.Sleep(1300); Console.WriteLine(\"stopped\");",
				Output = "stopped",
			},
			["features.md csharp 1"] = new Context { After = "Console.WriteLine(MoonSharpFactorial());", Output = "120" },
			// The scheduler of the Unity sample, then twelve frames of a quarter of a second.
			["frames.md lua 1"] = new Context
			{
				Before = Sample("Routines/routines.lua") + " local door = { Locked = true } ",
				After = " print(door.Locked, door.Light) for i = 1, 8 do routines.update(0.25) end door.Open = true print(door.Light)"
					+ " routines.update(0.25) print(door.Light, door.Sound) routines.update(0.25) print(door.Sound, routines.count())",
				Unchecked = true, Output = "false\tnil\nnil\ngreen\tnil\nclick\t0",
			},
			["frames.md lua 2"] = new Context
			{
				Before = Sample("Routines/routines.lua") + " local finish local loader = { Load = function(self, name, done) finish = function() done('text of ' .. name) end end }"
					+ " local show = print routines.start(function() ",
				After = " end) routines.update(1) print(routines.count()) finish() routines.update(1) print(routines.count())",
				Unchecked = true, Output = "1\ntext of level2\n0",
			},
			["frames.md csharp 4"] = new Context
			{
				Before = "UserData.RegisterType<Loader>(); var script = new Script(); script.Options.DebugPrint = Console.WriteLine; script.Globals[\"loader\"] = new Loader();",
				After = "script.DoString(\"loader:Load('level2', function(text) print(text) end)\");",
				Output = "the text of level2",
			},
			// upgrading.md: what a game from MoonSharp 2.0.0 meets, as Lua 5.5, with Lua 5.2 set, and in C#.
			["upgrading.md lua 1"] = new Context { Only = "5.2" },
			["upgrading.md lua 2"] = new Context { Only = "5.5" },
			["upgrading.md csharp 1"] = new Context { Output = "67 100 99" },
			// The game of first-game.md: its script alone with a tower and a field made of tables, then the whole game for
			// 40 seconds of 60 frames, with a button of the shop pressed twice and a new version of the script.
			["first-game.md lua 1"] = new Context
			{
				Before = Sample("Routines/routines.lua") + " tower = { Health = 20, Gold = 25, Damage = 5, Reload = 0.25 }"
					+ " local alive = {} field = setmetatable({ Spawn = function(self, kind, health) alive[#alive + 1] = { Health = health, Reward = 3,"
					+ " Hit = function(e, damage) e.Health = e.Health - damage if e.Health <= 0 then table.remove(alive, 1) on_enemy_killed(e) end end } end,"
					+ " Nearest = function() return alive[1] end }, { __index = function(_, k) if k == 'Alive' then return #alive end end }) ",
				After = " for frame = 1, 2400 do routines.update(1 / 60) end print(tower.Message, tower.Gold, buy('cannon'), buy('moat'))",
				Unchecked = true, Output = "You win\t121\tbought cannon\tno such thing: moat",
			},
			["first-game.md csharp 1"] = new Context
			{
				WithText = "first-game.md lua 1",
				Types = FramesUnity,
				After = "var game = new Game { scheduler = new TextAsset(Sample.Text), game = new TextAsset(text) }; Send(game, \"Start\"); Time.deltaTime = 1 / 60f;"
					+ " for (int frame = 1; frame <= 2400; frame++) { Send(game, \"Update\");"
					+ " if (frame == 300) Console.WriteLine(game.Buy(\"cannon\") + \", \" + game.Buy(\"moat\") + \", damage \" + game.tower.Damage);"
					+ " if (frame == 600) { Console.WriteLine(game.tower.Message + \", \" + game.field.Alive + \" alive\"); game.Load(text.Replace(\"for number = 1, 3 do\", \"for number = 1, 4 do\")); } }"
					+ " Console.WriteLine(game.tower.Message + \", health \" + game.tower.Health + \", gold \" + game.tower.Gold + \", \" + game.field.Alive + \" alive\");" + FramesSend,
				Output = "bought cannon, no such thing: moat, damage 10\nWave 3, 1 alive\nYou win, health 20, gold 215, 0 alive",
			},
			// A script that is loaded again: without the stop there are two routines, and both print.
			["frames.md csharp 2"] = new Context
			{
				Types = FramesUnity,
				Before = "var script = new Script(); script.Options.DebugPrint = Console.WriteLine; script.DoString(Sample.Text);"
					+ " string newText = \"routines.start(function() while true do wait(1) print('new') end end)\";"
					+ " script.DoString(\"routines.start(function() while true do wait(1) print('old') end end)\");",
				After = "script.DoString(\"routines.update(1) routines.update(1) print(routines.count())\");",
				Output = "new\nnew\n1",
			},
			// Unity calls Start, Update and OnDestroy; here the sample does, with half a second in a frame.
			["frames.md csharp 1"] = new Context
			{
				Types = FramesUnity,
				Before = "Script.DefaultOptions.DebugPrint = Console.WriteLine;",
				After = "var r = new Routines { scheduler = new TextAsset(Sample.Text), game = new TextAsset(\"routines.start(function() print('a') wait(1) print('b') end)\") };"
					+ " Send(r, \"Start\"); Send(r, \"Update\"); Send(r, \"Update\");" + FramesSend,
				Output = "a\nb",
			},
			["frames.md csharp 3"] = new Context
			{
				With = "frames.md csharp 1",
				Types = FramesUnity + " [MoonSharpUserData] public class Lamp { public bool On { get; set; } }",
				Before = "Script.DefaultOptions.DebugPrint = Console.WriteLine; UserData.RegisterType<Lamp>();",
				After = "var r = new Routines { scheduler = new TextAsset(Sample.Text), game = new TextAsset(\"function blink(lamp) while true do lamp.On = not lamp.On print(lamp.On) wait(1) end end\") };"
					+ " Send(r, \"Start\"); var lamp = new LampObject { routines = r }; Send(lamp, \"Start\"); Send(r, \"Update\"); Send(r, \"Update\");"
					+ " Send(lamp, \"OnDestroy\"); Send(r, \"Update\"); Send(r, \"Update\");" + FramesSend,
				Output = "true\nfalse",
			},
			["frame-garbage.md lua 1"] = new Context
			{
				Before = "local at = setmetatable({ Length = 1 }, { __sub = function(a, b) return a end }) local near, player = 0, { Position = at }"
					+ " local enemy = { Position = at, DistanceTo = function() return 1 end } ",
				After = " print(near)", Unchecked = true, Output = "2",
			},
			["frame-garbage.md lua 3"] = new Context
			{
				After = " start(function() wait(0.5) print('half') wait(1) print('done') error('oops', 0) end) for i = 1, 20 do update_coroutines(0.1) end print(#running, #wake)",
				Unchecked = true, Output = "half\ndone\noops\n0\t0",
			},
			["frame-garbage.md lua 4"] = new Context
			{
				After = " shoot(1, 2) shoot(3, 4) update_bullets(0.5) update_bullets(0.6) print(#bullets, #free) shoot(5, 6) print(#bullets, #free, bullets[1].x)",
				Unchecked = true, Output = "0\t2\n1\t1\t5",
			},
			["frame-garbage.md lua 2"] = new Context
			{
				Before = "local enemy = { GetPosition = function() return 1, 2, 3 end } ", After = " print(x, y, z)", Unchecked = true, Output = "1\t2\t3",
			},
			["frame-garbage.md csharp 1"] = new Context
			{
				After = "MoonSharp.Generated.GeneratedUserData.RegisterAll(); var script = new Script(); script.Options.DebugPrint = Console.WriteLine; script.Globals[\"enemy\"] = new Enemy { X = 1, Y = 2, Z = 3 }; script.DoString(\"print(enemy:GetPosition())\");",
				Output = "1.0\t2.0\t3.0", Output52 = "1\t2\t3",
			},
			["frame-garbage.md csharp 2"] = new Context
			{
				After = "var script = new Script(); script.Options.DebugPrint = Console.WriteLine; script.DoString(\"function update(dt) print(dt) end\"); var game = new Game(); game.Start(script); game.Update(0.5f);",
				Output = "0.5",
			},
			["MIGRATING.md lua 1"] = new Context { Objects = true },
			["MIGRATING.md lua 2"] = new Context { Objects = true },
			["MIGRATING.md lua 3"] = new Context { Objects = true },
			["MIGRATING.md lua 4"] = new Context { Objects = true },
			["MIGRATING.md lua 5"] = new Context { Unchecked = true, Output = "x\tnil\nerror " },
			["MIGRATING.md lua 6"] = new Context { Before = "print(json.serialize((function() ", After = " end)()))" },
			["MIGRATING.md lua 9"] = new Context { Unchecked = true },
			["MIGRATING.md csharp 1"] = new Context { Before = "var script = new Script();", After = "Console.WriteLine(a);", Output = "13.5" },
			["MIGRATING.md csharp 2"] = new Context { Before = "var script = new Script();", After = "Console.WriteLine(script.DoString(\"return add(2, 3)\"));", Output = "5" },
			["MIGRATING.md csharp 3"] = new Context { Before = "var script = new Script();", After = "Console.WriteLine(script.DoString(\"return add(2, 3)\"));", Output = "5" },
			["MIGRATING.md csharp 4"] = new Context
			{
				Before = "Script.DefaultOptions.DebugPrint = Console.WriteLine; var script = new Script(); string textFromAPlayer = \"print('source')\";"
					+ "var dump = new MemoryStream(); script.Dump(script.LoadString(\"print('dump')\"), dump); byte[] myOwnDump = dump.ToArray();",
				After = "try { script.DoString(\"MoonSharp_dump_b64::\" + Convert.ToBase64String(myOwnDump)); } catch (SyntaxErrorException e) { Console.WriteLine(e.Message); }",
				Output = "source\ndump\nattempt to load a binary chunk (mode is 't')",
			},
			["MIGRATING.md lua 12"] = new Context { Before = "local _, m = pcall(function() return nil .. x.y end) ", After = "print('found') end", Unchecked = true },
			["MIGRATING.md lua 14"] = new Context { Unchecked = true, Output = "50\t76\t86" },
			["MIGRATING.md lua 15"] = new Context { Unchecked = true },
			["MIGRATING.md lua 16"] = new Context { Before = "local f = io.open('x.txt') ", Files = { ["x.txt"] = "x\n" }, Unchecked = true },
			["MIGRATING.md lua 17"] = new Context { Before = "t = {} ", Unchecked = true },
			["debugging.md csharp 1"] = new Context { Port = "41912", Files = { ["scripts/main.lua"] = "print('ran')" }, Output = "ran" },
			// One Lua file for both C# samples; the second needs xlua-ng, whose doc_samples.py compiles and runs it.
			["choosing.md lua 1"] = new Context
			{
				After = " start(3) while shoot({ Shots = 10, Fire = function() return 7 end }) do end",
				Unchecked = true, Output = "10 shots, 15 coins",
			},
			["choosing.md csharp 1"] = new Context { WithText = "choosing.md lua 1", After = "Level.Play(text);", Output = "10 shots, 15 coins" },
			["MIGRATING.md text 1"] = new Context
			{
				Program = @"var script = new Script(CoreModules.Preset_Complete);
					var loader = new MoonSharp.Interpreter.Loaders.FileSystemScriptLoader { ModulePaths = new[] { ""scripts/?.lua"" }, IgnoreLuaPathGlobal = true };
					script.Options.ScriptLoader = loader;
					try { script.DoString(""\n\nlocal util = require('util')"", null, ""main""); } catch (InterpreterException e) { Console.WriteLine(""now: "" + e.DecoratedMessage); }",
			},
			["MIGRATING.md text 2"] = new Context
			{
				Only = "5.2", // the text of the message
				Program = @"try { new Script().DoString(new string('\n', 9) + ""local function update()\nlocal t\nt.x = 1 end\n\n\n\n\n\n\n\nupdate()"", null, ""main.lua""); }
					catch (ScriptRuntimeException e) { Console.WriteLine(e.GetType().Name + "": "" + e.Message + ""\n"" + e.StackTrace); }",
			},
			["hosting.md java 1"] = new Context { Skip = "DocSamplesTest of src/Hosting/java compiles it" },
			["hosting.md java 2"] = new Context { Skip = "DocSamplesTest of src/Hosting/java compiles it" },
			["hosting.md text 1"] = new Context { Skip = "a drawing" },
			["profiling.md text 1"] = new Context { Skip = "measured times" },
			["profiling.md text 2"] = new Context { Skip = "needs Unity; UnitySamplesCheck runs the sample" },
			["registration.md text 1"] = new Context { Skip = "lines of a made-up game; the tests of LuaCATS compare such a list" },
			["script-updates.md  1"] = new Context { Skip = "shortened hashes" },
			// Two starts of a game with a script of 5,000 characters.
			["script-updates.md csharp 2"] = new Context
			{
				Usings = "using System.IO; using UnityEngine;",
				Types = "namespace UnityEngine { public static class Application { public static string temporaryCachePath = \"cache\", buildGUID = \"1\"; } }",
				After = "string text = \"return 5 --\" + new string('-', 5000); new Script().DoString(text); Script.DefaultOptions.ScriptCache.Save();"
					+ "Console.WriteLine(new Script().DoString(text).Number + \" \" + Script.DefaultOptions.ScriptCache.Hits); Script.DefaultOptions.ScriptCache = null;",
				Output = "5 1",
			},
			["MIGRATING.md  1"] = new Context { Skip = "two versions side by side" },
			["ROADMAP.md text 1"] = new Context { Skip = "needs the licence file of a Unity" },
			["choosing.md csharp 2"] = new Context { Skip = "needs xlua-ng, whose Test/Native/doc_samples.py runs the same sample from its docs/EXAMPLES.md" },
			["hosting.md csharp 1"] = new Context
			{
				Before = "var gameApi = new Table(null); try {",
				After = "} catch (ScriptRuntimeException e) { Console.WriteLine(e.Message); }",
				Output = "attempt to modify a read-only table",
			},
			["hosting.md csharp 2"] = new Context
			{
				Before = "var script = new Script(); string code = \"x = 1 print(x, _G.x)\";",
				After = "Console.WriteLine(script.Globals[\"x\"] == null);",
				Output = "1\t1\nTrue",
			},
			["hosting.md csharp 3"] = new Context
			{
				Before = "string code = \"local t = {} for i = 1, 1e7 do t[i] = {} end\"; void Log(string text) { Console.WriteLine(text); }",
				Output = "not enough memory",
			},
			["safe-scripts.md csharp 1"] = new Context
			{
				Before = "string code = \"while true do end\"; void Log(string text) { Console.WriteLine(text); }",
				Output = "out of time",
			},
			["safe-scripts.md csharp 2"] = new Context
			{
				Before = "string code = \"print(pcall(error, 'a'))\";",
				After = "Console.WriteLine(mod.TimeLimitMs);",
				Output = "false\ta\n5",
			},
			["lua-differences.md lua 1"] = new Context { Only = "5.5" },
			["lua-differences.md lua 2"] = new Context { Before = "local out, f = {}, function() return 1 end ", After = " assert(out[1] == 1)", Unchecked = true },
			["lua-differences.md lua 3"] = new Context { Luau = true, After = " print(describe({ { name = 'a', count = 5 }, { name = 'b' }, { name = 'c', count = 1 } }))", Unchecked = true, Output = "a: 2, c: one, " },
			["int64.md csharp 1"] = new Context
			{
				Only = "5.5",
				After = "MoonSharp.Generated.GeneratedUserData.RegisterAll(); Script.DefaultOptions.DebugPrint = Console.WriteLine; var script = new Script(); script.Globals[\"u\"] = new Unit();"
					+ "script.DoString(\"u.Flags = 1 << 63 | 1 print(string.format('%x', u.Flags), math.ult(1, u.Flags), u.Flags & 1 << 63 ~= 0)\");",
				Output = "8000000000000001\ttrue\ttrue",
			},
			["luacats.md csharp 1"] = new Context
			{
				Before = "Directory.CreateDirectory(\"scripts\");",
				After = "Console.WriteLine(File.ReadAllText(\"scripts/types/_globals.lua\"));",
				Types = "static class ScriptApi { public static Script CreateScript() { var s = new Script(); s.Globals[\"answer\"] = 42; return s; } }",
				Output = "answer",
			},
			["luacats.md csharp 2"] = new Context
			{
				Types = "[MoonSharpUserData] public class Player { public int Gold { get; set; } }"
					+ "namespace MoonSharp.LuaCats { public class LuaCatsScriptAttribute : System.Attribute { } }",
			},
			["luacats.md lua 3"] = new Context { Output = "true", Unchecked = true },
			["luacats.md lua 1"] = new Context { Unchecked = true },
			["luacats.md lua 2"] = new Context { Unchecked = true },
			["source-generator.md csharp 1"] = new Context
			{
				// One warning for a struct of another assembly, not one for each member that is written.
				Usings = "using Vector2 = System.Numerics.Vector2;",
				Warning = "Scripts can use all of System.Numerics.Vector2, but these members only through reflection, which is slower on IL2CPP: ",
			},
			["source-generator.md csharp 2"] = new Context
			{
				Types = "[MoonSharpUserData] public class Player { public int Twice(int n) { return 2 * n; } }",
				After = "var script = new Script(); script.Globals[\"p\"] = new Player(); Console.WriteLine(script.DoString(\"return p:Twice(21)\"));",
				Output = "42",
			},
			["source-generator.md csharp 3"] = new Context { Generated = "[MoonSharpUserData] public class Calc { public int Add(int a, int b) { return a + b; } public void Reset() { } }" },
			["source-generator.md csharp 4"] = new Context { Generated = "[MoonSharpUserData] public class Calc { public void Each(System.Action<int> f) { f(1); } }" },
			["registration.md csharp 2"] = new Context
			{
				With = "registration.md csharp 1",
				After = "Console.WriteLine(ScriptApi.CreateScript().DoString(\"return Player.Create():Greet()\").String + \" \""
					+ " + UserData.GetDescriptorForType<Player>(false).GetType().BaseType.Name + \" \" + UserData.IsTypeRegistered<Hidden>());",
				Types = "public class Inventory { } public class Team { } [MoonSharpUserData] public class Hidden { }"
					+ "[MoonSharpUserData] public class Player { public static Player Create() { return new Player(); } }"
					+ "public static class PlayerExtensions { public static string Greet(this Player p) { return \"hi\"; } }",
				Output = "hi GeneratedUserDataDescriptor False",
			},
		};
	}
}
