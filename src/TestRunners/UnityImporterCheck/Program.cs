using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Loaders;
using MoonSharp.Interpreter.Platforms;
using MoonSharp.UnityImporter;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEditor.Build;
using UnityEngine;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace MoonSharp.UnityImporterCheck
{
	/// <summary>
	/// Imports .lua files from disk and loads them as a game does, and asks for the link.xml files as a build
	/// does. The exit code is the number of failed checks.
	/// </summary>
	static class Program
	{
		static int s_Failures;

		static int Main()
		{
			string dir = Directory.CreateTempSubdirectory("moonsharp-importer-").FullName;
			try
			{
				Claims();
				Loader(dir);
				Text(dir);
#if UNITY_5_3_OR_NEWER
				Print();
#endif
				Definitions(dir);
				Bytecode(dir);
				PlayMode(dir);
				LinkXml(new InterpreterLinkXml(), "org.moonsharp.moonsharp", dir);
			}
			finally
			{
				Directory.Delete(dir, true);
			}

			Console.WriteLine(s_Failures == 0 ? "UnityImporterCheck: passed" : "UnityImporterCheck: " + s_Failures + " check(s) failed");
			return s_Failures;
		}

		// Claiming "lua" twice, here and in another package, makes Unity reject both importers.
		static void Claims()
		{
			var attribute = (ScriptedImporterAttribute)Attribute.GetCustomAttribute(typeof(LuaImporter), typeof(ScriptedImporterAttribute));
			string claimed = string.Join(",", attribute.fileExtensions);
			string offered = string.Join(",", attribute.overrideFileExtensions ?? new string[0]);
#if MOONSHARP_NO_LUA_IMPORTER
			Equal("extensions with MOONSHARP_NO_LUA_IMPORTER", "claims '', offered for 'lua'", $"claims '{claimed}', offered for '{offered}'");
#else
			Equal("extensions", "claims 'lua', offered for ''", $"claims '{claimed}', offered for '{offered}'");
#endif
		}

		static void Text(string dir)
		{
			const string code = "#!/usr/bin/env lua\r\nlocal s = 'gün, 日本, 😀'\r\n\treturn s, #'a\\r\\n'\n\n";

			foreach (bool mark in new[] { false, true })
			{
				string name = mark ? "UTF-8 with a byte order mark" : "UTF-8";
				TextAsset asset = Import(dir, "text.lua", code, new UTF8Encoding(mark));
				Equal(name, code, asset.text);
				Equal(name + ", run", "gün, 日本, 😀", new Script().DoString(asset.text).Tuple[0].String);
			}

			Equal("empty file", "", Import(dir, "empty.lua", "", new UTF8Encoding(false)).text);
		}

#if UNITY_5_3_OR_NEWER
		static void Print()
		{
			var script = new Script();
			script.DoString("print('one', 2, nil) print() print('{0}')");
			Equal("print, in the console", "one\t2\tnil||{0}", string.Join("|", Debug.Logged));

			Debug.Logged.Clear();
			string own = "";
			script.Options.DebugPrint = s => own += s;
			script.DoString("print('one', 2)");
			Equal("print with a DebugPrint of the host", "one\t2, console: 0", own + ", console: " + Debug.Logged.Count);
		}
#endif

		static void Loader(string dir)
		{
			var utf8 = new UTF8Encoding(false);
			Resources.Assets.Add(Import(dir, "main.lua", "return require('game.util').name", utf8));
			Resources.Assets.Add(Import(dir, "util.lua", "return { name = ... }", utf8));

			// What the user gets without choosing a loader: MoonSharp finds Unity's types and reads Resources.
			var loader = Script.DefaultOptions.ScriptLoader as UnityAssetsScriptLoader;
#if UNITY_5_3_OR_NEWER
			// The package calls Unity's API itself: stripping removes what only reflection uses.
			Equal("compiled in Unity", true.ToString(), PlatformAutoDetector.IsUnityNative.ToString());
#endif
			Equal("default loader", "main,util", loader == null ? "not UnityAssetsScriptLoader" : string.Join(",", loader.GetLoadedScripts()));

			foreach (string paths in new[] { "?", "?.lua", "scripts/?.lua" })
				foreach (string file in new[] { "main", "main.lua" })
					Equal($"DoFile(\"{file}\") that requires with the path {paths}", "game.util", RunFile(file, paths));

#if UNITY_5_3_OR_NEWER
			// Play mode a second time, with the static fields of the first: always so in Unity 7, and before it
			// with Domain Reload turned off. A script changed in between must run with its new text.
			var kept = new UnityAssetsScriptLoader();
			int main = Resources.Assets.FindIndex(a => a.name == "main");
			Resources.Assets[main] = new TextAsset("return 'changed'") { name = "main" };
			Equal("default loader before play mode starts again", "return require('game.util').name", (string)loader.LoadFile("main.lua", null));
			RuntimeInitializeOnLoadMethodAttribute.Run(typeof(Script).Assembly, RuntimeInitializeLoadType.SubsystemRegistration);
			Equal("default loader in the second play session", "changed", new Script().DoFile("main.lua").String);
			Equal("a loader kept from the first play session", "return 'changed'", (string)kept.LoadFile("main", null));
			Equal("a loader made from a dictionary", "x", (string)new UnityAssetsScriptLoader(new Dictionary<string, string> { { "main", "x" } }).LoadFile("main", null));
			Resources.Assets[main] = Import(dir, "main.lua", "return require('game.util').name", utf8);
			RuntimeInitializeOnLoadMethodAttribute.Run(typeof(Script).Assembly, RuntimeInitializeLoadType.SubsystemRegistration);
#endif

			// A project that kept a .txt copy next to its .lua file has two assets with one name.
			Resources.Assets.Insert(1, new TextAsset("return 'copy'") { name = "main" });
			Equal("scripts after two with one name", "main,util", string.Join(",", new UnityAssetsScriptLoader().GetLoadedScripts().OrderBy(n => n)));
		}

		static class NoScript { }
		static class TwoScripts
		{
			[MoonSharp.LuaCats.LuaCatsScript] static Script A() { return null; }
			[MoonSharp.LuaCats.LuaCatsScript] static Script B() { return null; }
		}
		const string Scripts = "Assets/Resources/MoonSharp/Scripts/", Dump = "MoonSharp_dump_b64::";

		// MoonSharp > Compile Scripts at Build, in a project folder.
		// A script that is saved in play mode goes on in the game that runs.
		static void PlayMode(string dir)
		{
			string before = Directory.GetCurrentDirectory(), project = Path.Combine(dir, "play");

			foreach (string folder in new[] { Scripts + "ai", "ProjectSettings" })
				Directory.CreateDirectory(Path.Combine(project, folder));

			Directory.SetCurrentDirectory(project);

			// Unity calls it when it has loaded the editor code.
			typeof(ReloadInPlayMode).GetMethod("EditorStarts", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).Invoke(null, null);

			try
			{
				File.WriteAllText(Scripts + "main.lua", "local enemy = require 'enemy'\nlocal n = 0\nfunction update() n = n + 1 return enemy.name(n) end");
				File.WriteAllText(Scripts + "ai/enemy.lua", "local M = { speed = 5 }\nfunction M.name(n) return 'old ' .. M.speed .. ' ' .. n end\nreturn M");
				File.WriteAllText(Scripts + "later.lua", "return 'old'");
				AssetDatabase.Refresh();

				EditorApplication.Play(true);
				RuntimeInitializeOnLoadMethodAttribute.Run(typeof(Script).Assembly, RuntimeInitializeLoadType.SubsystemRegistration);
				Script game = Game();
				game.DoFile("main.lua");
				string first = game.Call(game.Globals.Get("update")).String;
				Debug.Logged.Clear();
				string text = File.ReadAllText(Scripts + "ai/enemy.lua");
				File.WriteAllText(Scripts + "ai/enemy.lua", text.Replace("speed = 5", "speed = 7").Replace("old", "new"));
				File.WriteAllText(Scripts + "later.lua", "return 'new'");
				AssetDatabase.Refresh();
				Equal("a script saved in play mode", "old 5 1, new 7 2", first + ", " + game.Call(game.Globals.Get("update")).String);
				Equal("the line in the console", "enemy.lua: 1 function, 0 statements and 1 field changed", string.Join("|", Debug.Logged));
#if UNITY_5_3_OR_NEWER
				Equal("a file that is loaded later", "new", game.DoFile("later.lua").String);
#endif

				Debug.Logged.Clear();
				File.WriteAllText(Scripts + "ai/enemy.lua", "local M = { speed = 9 }\nfunction M.name(n) x y end\nreturn M");
				AssetDatabase.Refresh();
				Equal("a script with an error", "new 7 3", game.Call(game.Globals.Get("update")).String);
				Equal("the error in the console", "error: The old text of enemy.lua goes on: enemy.lua:(2,21-22): syntax error near 'y'", string.Join("|", Debug.Logged));

				SavedTogether();
				Debug.Logged.Clear();

				ReloadInPlayMode.Toggle();
				File.WriteAllText(Scripts + "ai/enemy.lua", text);
				AssetDatabase.Refresh();
				Equal("with the menu item off", "new 7 4", game.Call(game.Globals.Get("update")).String);
				EditorApplication.Play(false);
				EditorApplication.Play(true);
				Equal("the option with the menu item off", "False", Script.DefaultOptions.HotReload.ToString());
				ReloadInPlayMode.Toggle();
				EditorApplication.Play(false);
				Equal("the option in edit mode", "False", Script.DefaultOptions.HotReload.ToString());
			}
			finally
			{
				Directory.SetCurrentDirectory(before);
			}
		}

		// Two files of one save, in each order in which Unity can list them.
		static void SavedTogether()
		{
			const string Enemy = "local Enemy = {}\nfunction Enemy.hp() return 1 end\n", Power = "function Enemy.power() return 7 end\n";
			const string Hit = "function hit() return tostring(power) end";

			foreach (bool enemyFirst in new[] { true, false })
			{
				string order = enemyFirst ? ", the needed file first" : ", the needed file last";

				Equal("a new line that calls a new function" + order, "7; b.lua: 0 functions, 1 statement and 0 fields changed|a.lua: 0 functions, 1 statement and 0 fields changed",
					Together(enemyFirst, "local Enemy = require 'b'\n" + Hit, Enemy + "return Enemy",
						"local Enemy = require 'b'\nlocal power = Enemy.power()\n" + Hit, Enemy + Power + "return Enemy"));

				// No error says that the value is missing.
				Equal("a new line that copies a new field" + order, "7; b.lua: 0 functions, 0 statements and 1 field changed|a.lua: 0 functions, 1 statement and 0 fields changed",
					Together(enemyFirst, "local Enemy = require('b')\n" + Hit, "local Enemy = { hp = 1 }\nreturn Enemy",
						"local Enemy = require('b')\nlocal power = Enemy.power\n" + Hit, "local Enemy = { hp = 1, power = 7 }\nreturn Enemy"));

				// Through a global: no text says which file needs the other.
				Equal("a global of the other file" + order, "7; b.lua: 0 functions, 1 statement and 0 fields changed|a.lua: 0 functions, 1 statement and 0 fields changed",
					Together(enemyFirst, Hit, "Enemy = {}\n" + Enemy.Substring(Enemy.IndexOf('\n') + 1),
						"local power = Enemy.power()\n" + Hit, "Enemy = {}\n" + Enemy.Substring(Enemy.IndexOf('\n') + 1) + Power));

				const string A = "The old text of a.lua goes on: a.lua:(1,0-27): attempt to call a nil value (field 'power')";
				const string B = "The old text of b.lua goes on: b.lua:(3,0-17): attempt to call a nil value (global 'speed')";
				Equal("files that need and require each other" + order, "nil; error: " + (enemyFirst ? A + "|error: " + B : B + "|error: " + A),
					Together(enemyFirst, Hit, "Enemy = {}\n" + Enemy.Substring(Enemy.IndexOf('\n') + 1),
						"local power = Enemy.power()\nfunction speed() return 1 end\nfunction other() return require 'b' end\n" + Hit,
						"Enemy = {}\n" + Enemy.Substring(Enemy.IndexOf('\n') + 1) + "Enemy.x = speed()\nfunction Enemy.other() return require 'a' end\n" + Power));

				// What a statement before the error did outside of the script stays done, so there is no try more than needed.
				Equal("tries for an error that no other file repairs" + order, enemyFirst ? "nil; 1" : "nil; 2",
					Together(enemyFirst, Hit, "Enemy = {}", "count()\nlocal power = Enemy.power()\n" + Hit, "Enemy = { hp = 1 }", true));
			}
		}

		static int s_Game;

		// What hit() of a.lua says and the lines in the Console after both files were saved, or how often the script called count.
		static string Together(bool bFirst, string a, string b, string newA, string newB, bool tries = false)
		{
			// Names of its own: the scripts of the other cases are alive and would reload these files too.
			string n = (++s_Game).ToString(), fileA = Scripts + "a" + n + ".lua", fileB = Scripts + "b" + n + ".lua";
			int count = 0;
			File.WriteAllText(fileA, a.Replace("'b'", "'b" + n + "'"));
			File.WriteAllText(fileB, b);
			AssetDatabase.Refresh();
			Script game = Game();
			game.Globals["count"] = (Action)(() => count++);
			game.DoString("require 'b" + n + "'");
			game.DoFile("a" + n + ".lua");
			File.WriteAllText(fileA, newA.Replace("'b'", "'b" + n + "'"));
			File.WriteAllText(fileB, newB.Replace("'a'", "'a" + n + "'"));
			Debug.Logged.Clear();

			string[] none = new string[0], files = { fileA, fileB };
			typeof(ReloadInPlayMode).GetMethod("OnPostprocessAllAssets", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
				.Invoke(null, new object[] { bFirst ? files.Reverse().ToArray() : files, none, none, none });
			return game.Call(game.Globals.Get("hit")).String + "; " + (tries ? count.ToString() : string.Join("|", Debug.Logged).Replace(n + ".lua", ".lua"));
		}

		static void Bytecode(string dir)
		{
			string before = Directory.GetCurrentDirectory(), project = Path.Combine(dir, "game");
			const string main = "local secret = 'words'\nfunction fail(t)\n\treturn t.a.b\nend\nreturn require 'util'";

			foreach (string folder in new[] { Scripts, "Assets/Editor", "Library", "ProjectSettings" })
				Directory.CreateDirectory(Path.Combine(project, folder));

			Directory.SetCurrentDirectory(project);
			Debug.Logged.Clear();

			try
			{
				File.WriteAllText(Scripts + "main.lua", main);
				File.WriteAllText(Scripts + "util.lua", "return 'util 1'");
				File.WriteAllText("Assets/Editor/draft.lua", "not finished");
				string[] files = Files();
				AssetDatabase.Refresh();

				Equal("off: a build has the source", main, Build(() => AssetDatabase.TextOf(Scripts + "main.lua")));
				Equal("off: nothing is imported again", "3", AssetDatabase.Imports.ToString());
				Equal("off: menu item", "False", IsOn());

				CompiledScripts.Toggle();
				Equal("on: menu item", "True", IsOn());

				string dump = Build(() => AssetDatabase.TextOf(Scripts + "main.lua"));
				Equal("a build has bytecode", Dump, dump.Substring(0, Dump.Length));
				string bytes = Encoding.UTF8.GetString(Convert.FromBase64String(dump.Substring(Dump.Length)));
				Equal("no source in it", "False False", bytes.Contains("local secret") + " " + bytes.Contains("return t"));
				Equal("no folder of the project in it", "False", bytes.Contains("Assets").ToString());
				Equal("DoFile and require in a build", "util 1", Build(() => Game().DoFile("main.lua").String));
				Equal("a line in an error", "main.lua:(3,1-13): attempt to index a nil value (field 'a')", Build(Fail));

				Equal("play mode after a build has the source", main, AssetDatabase.TextOf(Scripts + "main.lua"));
				Equal("play mode after a build", "util 1", Game().DoFile("main.lua").String);
				Equal("no new file in the project", string.Join("\n", files), string.Join("\n", Files().Where(f => f != "ProjectSettings/MoonSharpBytecode.txt")));

				// Changed, renamed and deleted scripts between two builds.
				File.WriteAllText(Scripts + "util.lua", "return 'util 2'");
				Equal("a changed script", "util 2", Build(() => Game().DoFile("main.lua").String));
				File.Move(Scripts + "util.lua", Scripts + "other.lua");
				Equal("a renamed script", "main,other", Build(() => string.Join(",", new UnityAssetsScriptLoader().GetLoadedScripts())));
				File.Delete(Scripts + "other.lua");
				Equal("a deleted script", "main", Build(() => string.Join(",", new UnityAssetsScriptLoader().GetLoadedScripts())));

				// An error stops the build, names each file and leaves the source.
				File.WriteAllText(Scripts + "a.lua", "x =\n\n= 1");
				File.WriteAllText("Assets/b.lua", "return 1 2");
				Equal("scripts with errors", "Assets/Resources/MoonSharp/Scripts/a.lua:(3,0-1): unexpected symbol near '='\nAssets/b.lua:(1,9-10): <eof> expected near '2'", Build(() => "built"));
				Equal("after a build that stopped", main, AssetDatabase.TextOf(Scripts + "main.lua"));
				File.Delete(Scripts + "a.lua");
				File.Delete("Assets/b.lua");

				// The build loads what it compiled as a player does, and bytecode that a player would refuse stops it. No
				// script is known that compiles to such bytecode, so the check gets a dump with one byte less.
				var bytecode = new MemoryStream();
				var compiler = new Script(CoreModules.None);
				compiler.Dump(compiler.LoadString("return 1", null, "Assets/a.lua"), bytecode);
				string how = "True,False," + (int)compiler.Options.LuauFeatures + "," + (int)compiler.Options.LanguageVersion;
				Equal("bytecode that a player loads", "", Refusal(() => CompiledScripts.CheckForPlayer(bytecode.ToArray(), "Assets/a.lua", how)));
				Equal("bytecode that a player would refuse", "Assets/a.lua: the bytecode of this script would not load in a player: bad binary format (the chunk ends too early)",
					Refusal(() => CompiledScripts.CheckForPlayer(bytecode.ToArray().Take((int)bytecode.Length - 1).ToArray(), "Assets/a.lua", how)));

				Settings("lineNumbers = false");
				Equal("without line numbers", "main.lua:(0,0): attempt to index a nil value (field 'a')", Build(Fail));
				// Two builds in one method of a build script: no frame between them.
				new CompiledScripts().OnPreprocessBuild(null);
				string without = AssetDatabase.TextOf(Scripts + "main.lua");
				Settings("lineNumbers = true");
				Equal("other settings in the next build", "True", Build(() => (AssetDatabase.TextOf(Scripts + "main.lua").Length > without.Length).ToString()));
				// What the game sets at its start, which the editor runs too (docs/game-start.md).
				File.WriteAllText(Scripts + "luau.lua", "local n = 1 n += 2 return tostring(n)");
				Equal("Luau that nobody turned on", Scripts + "luau.lua:(1,14-15): syntax error near '+'", Build(() => "built"));
				Script.DefaultOptions.LuauFeatures = LuauFeatures.CompoundAssignment;
				Equal("Luau", "3", Build(() => Game().DoFile("luau.lua").String));

				// A process that imports has options of its own: those of the build count.
				Equal("options of the build", "3", Build(() =>
				{
					Script.DefaultOptions.LuauFeatures = LuauFeatures.None;
					File.WriteAllText(Scripts + "luau.lua", "local n = 1 n += 2 return tostring(n) ");
					AssetDatabase.Refresh();
					return Game().DoFile("luau.lua").String;
				}));
				File.Delete(Scripts + "luau.lua");

				// The version of Lua: that of the game, also for a process that imports, and a clear error when a script has another.
				File.WriteAllText(Scripts + "version.lua", "return tostring(7 // 2)");
				Equal("Lua 5.5", "3", Build(() => Game().DoFile("version.lua").String));
				Equal("a script of Lua 5.2 in a build for 5.5", "bad binary format (the chunk was compiled for Lua 5.5 and this script runs Lua 5.2)", Build(() =>
				{
					var script = new Script(LuaVersion.Lua52);
					script.Options.ScriptLoader = new UnityAssetsScriptLoader();
					try { return script.DoFile("version.lua").String; }
					catch (SyntaxErrorException ex) { return ex.Message; }
				}));
				File.WriteAllText(Scripts + "version.lua", "return tostring(10 / 2)");
				Script.DefaultOptions.LanguageVersion = LuaVersion.Lua52;
				Equal("Lua 5.2", "5", Build(() =>
				{
					Script.DefaultOptions.LanguageVersion = LuaVersion.Lua55;
					File.AppendAllText(Scripts + "version.lua", " ");
					AssetDatabase.Refresh();
					var script = new Script(LuaVersion.Lua52);
					script.Options.ScriptLoader = new UnityAssetsScriptLoader();
					return script.DoFile("version.lua").String;
				}));
				File.Delete(Scripts + "version.lua");
				File.WriteAllText(Scripts + "lines.lua", "local s = 'a' ..\n{}");
				string location = Build(() => Error("lines.lua"));
				Script.DefaultOptions.UseLuaErrorLocations = true;
				Equal("the option for Lua's error positions", "lines.lua:1: attempt to concatenate a table value", Build(() => Error("lines.lua")));
				Script.DefaultOptions.UseLuaErrorLocations = false;
				Equal("without it", "lines.lua:(1,0-2,2): attempt to concatenate a table value", location);
				File.Delete(Scripts + "lines.lua");

				// Asset bundles: no build of a player.
				string bundle = null;
				CompiledScripts.ForBuild(() => bundle = AssetDatabase.TextOf(Scripts + "main.lua"));
				Equal("ForBuild", Dump, bundle.Substring(0, Dump.Length));
				Equal("after ForBuild", main, AssetDatabase.TextOf(Scripts + "main.lua"));
				try { CompiledScripts.ForBuild(() => throw new IOException()); } catch (IOException) { }
				Equal("after ForBuild that failed", main, AssetDatabase.TextOf(Scripts + "main.lua"));

				// The editor ended before the frame after the build.
				new CompiledScripts().OnPreprocessBuild(null);
				EditorApplication.delayCall = null;
				Equal("the editor ends in a build", Dump, AssetDatabase.TextOf(Scripts + "main.lua").Substring(0, Dump.Length));
				var start = typeof(CompiledScripts).GetMethod("EditorStarts", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
				BuildPipeline.isBuildingPlayer = true;
				start.Invoke(null, null);
				Equal("code loaded again in a build", "True", (EditorApplication.delayCall == null).ToString());
				BuildPipeline.isBuildingPlayer = false;

				CompiledScripts.Toggle();
				new CompiledScripts().OnPreprocessBuild(null);
				Equal("turned off after that, and built at once", main, AssetDatabase.TextOf(Scripts + "main.lua"));
				CompiledScripts.Toggle();
				new CompiledScripts().OnPreprocessBuild(null);
				EditorApplication.delayCall = null;
				start.Invoke(null, null);
				EditorApplication.Frame();
				Equal("the next start of the editor", main, AssetDatabase.TextOf(Scripts + "main.lua"));
				Equal("console", "", string.Join("\n", Debug.Logged));

				AssetDatabase.LuaFilesHaveAnImporter = false;
				Build(() => "");
				Equal("no .lua file", "warning: MoonSharp/Compile Scripts at Build is on, but", string.Join("\n", Debug.Logged).Substring(0, 54));
			}
			finally
			{
				AssetDatabase.LuaFilesHaveAnImporter = true;
				Debug.Logged.Clear();
				Directory.SetCurrentDirectory(before);
			}
		}

		static string[] Files()
		{
			return Directory.GetFiles(".", "*", SearchOption.AllDirectories).Select(f => f.Substring(2).Replace('\\', '/')).OrderBy(f => f, StringComparer.Ordinal).ToArray();
		}

		static void Settings(string text)
		{
			File.WriteAllText("ProjectSettings/MoonSharpBytecode.txt", text + "\n");
		}

		static string IsOn()
		{
			typeof(CompiledScripts).GetMethod("ShowState", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).Invoke(null, null);
			return Menu.Checked.Contains("MoonSharp/Compile Scripts at Build").ToString();
		}

		static Script Game()
		{
			var script = new Script();
			script.Options.ScriptLoader = new UnityAssetsScriptLoader();
			return script;
		}

		static string Fail()
		{
			// The module util is not there in every project of these checks.
			Script script = Game();
			script.Globals["require"] = (Func<string, string>)(name => name);
			script.DoFile("main.lua");
			try { return script.Call(script.Globals["fail"], new Table(script)).ToString(); }
			catch (ScriptRuntimeException ex) { return ex.DecoratedMessage; }
		}

		static string Error(string file)
		{
			try { return Game().DoFile(file).ToString(); }
			catch (ScriptRuntimeException ex) { return ex.DecoratedMessage; }
		}

		// One build of a player: what the player does, or the error that stopped the build. Then the next frame.
		static string Refusal(Action check)
		{
			try
			{
				check();
				return "";
			}
			catch (InterpreterException ex)
			{
				return ex.DecoratedMessage ?? ex.Message;
			}
		}

		static string Build(Func<string> player)
		{
			try
			{
				new CompiledScripts().OnPreprocessBuild(null);
				return player();
			}
			catch (BuildFailedException ex)
			{
				return ex.InnerException == null ? ex.Message : ex.InnerException.GetType().Name + ": " + ex.InnerException.Message;
			}
			finally
			{
				EditorApplication.Frame();
			}
		}

		class WrongScript { [MoonSharp.LuaCats.LuaCatsScript] Script Create() { return null; } }
		static class FailingScript { [MoonSharp.LuaCats.LuaCatsScript] static Script Create() { throw new Exception("no scene"); } }
		static class GameScript
		{
			[MoonSharp.LuaCats.LuaCatsScript]
			static Script Create()
			{
				var script = new Script(CoreModules.Preset_SoftSandbox);
				script.Globals["heal"] = (Func<string, int, bool>)((who, amount) => true);
				return script;
			}
		}

		// The menu item that writes the LuaCATS definitions, in a project folder.
		static void Definitions(string dir)
		{
			var item = (UnityEditor.MenuItem)Attribute.GetCustomAttribute(typeof(MoonSharp.LuaCats.UnityMenu).GetMethod("Generate"), typeof(UnityEditor.MenuItem));
			Equal("menu item", "MoonSharp/Generate LuaCATS Definitions", item.menuItem);

			string before = Directory.GetCurrentDirectory(), project = Path.Combine(dir, "project");
			Directory.CreateDirectory(project);
			Directory.SetCurrentDirectory(project);

			try
			{
				Equal("no script", "Which script? Put [LuaCatsScript]", Generate(typeof(NoScript)).Substring(0, 33));
				Equal("two scripts", true.ToString(), Generate(typeof(TwoScripts)).Contains("there are 2: ").ToString());
				Equal("a method of an object", true.ToString(), Generate(typeof(WrongScript)).EndsWith("must be static, without parameters, and return a Script").ToString());
				Equal("a script that fails", true.ToString(), Generate(typeof(FailingScript)).EndsWith("FailingScript.Create failed: no scene").ToString());
				Equal("files after errors", "", string.Join(",", Directory.GetFileSystemEntries(project)));

				Equal("definitions", "Wrote 2 files to " + Path.GetFullPath("LuaTypes"), Generate(typeof(GameScript)));
				Equal("a global function", true.ToString(), File.ReadAllText("LuaTypes/_globals.lua").Replace("integer", "number") // integer in Lua 5.5
					.Contains("---@param who string\n---@param amount number\n---@return boolean\nfunction heal(who, amount) end").ToString());
				Equal("settings", true.ToString(), File.ReadAllText(".luarc.json").Contains("\"LuaTypes\"").ToString());

				File.WriteAllText("LuaTypes/mine.lua", "---@meta\n");
				Equal("a second time", "Wrote 2 files to " + Path.GetFullPath("LuaTypes"), Generate(typeof(GameScript)));
				Equal("a file of the user stays", true.ToString(), File.Exists("LuaTypes/mine.lua").ToString());

				File.WriteAllText(".luarc.json", "{}");
				Equal("settings of the user", "warning: .luarc.json is not changed", Generate(typeof(GameScript)).Substring(0, 35));
				UnityEditor.TypeCache.Project = typeof(GameScript);
				MoonSharp.LuaCats.UnityMenu.Reach();
				Debug.Logged.Clear();
				Equal("what scripts reach", true.ToString(), File.ReadAllText("LuaReach.txt").Contains("\nglobal heal(String who, Int32 amount): Boolean\n").ToString());

				Equal("settings of the user stay", "{}", File.ReadAllText(".luarc.json"));
			}
			finally
			{
				Directory.SetCurrentDirectory(before);
			}
		}

		// What the console shows, or the message of the exception.
		static string Generate(Type project)
		{
			UnityEditor.TypeCache.Project = project;
			Debug.Logged.Clear();

			try
			{
				MoonSharp.LuaCats.UnityMenu.Generate();
				return string.Join("\n", Debug.Logged);
			}
			catch (InvalidOperationException ex)
			{
				return ex.Message;
			}
			finally
			{
				Debug.Logged.Clear();
			}
		}

		// Unity passes this path to its linker, which keeps the standard library because of it. Null is skipped.
		static void LinkXml(IUnityLinkerProcessor processor, string package, string folder)
		{
			Equal("link.xml without the package " + package, null, processor.GenerateAdditionalLinkXmlFile(null, null));

			PackageInfo.Installed.Add(package, folder);
			Equal("link.xml of " + package, Path.Combine(folder, "Runtime", "link.xml"), processor.GenerateAdditionalLinkXmlFile(null, null));
			PackageInfo.Installed.Clear();
		}

		static string RunFile(string file, string paths)
		{
			try
			{
				var script = new Script();
				script.Options.ScriptLoader = new UnityAssetsScriptLoader { ModulePaths = ScriptLoaderBase.UnpackStringPaths(paths) };
				return script.DoFile(file).String;
			}
			catch (Exception ex)
			{
				return ex.GetType().Name + ": " + ex.Message;
			}
		}

		static TextAsset Import(string dir, string file, string text, Encoding encoding)
		{
			string path = Path.Combine(dir, file);
			File.WriteAllText(path, text, encoding);

			var ctx = new AssetImportContext(path);
			new LuaImporter().OnImportAsset(ctx);
			return (TextAsset)ctx.mainObject;
		}

		static void Equal(string check, string expected, string actual)
		{
			if (expected == actual)
			{
				Console.WriteLine("ok   " + check);
				return;
			}

			s_Failures++;
			Console.WriteLine($"FAIL {check}\n     expected: {expected}\n     actual:   {actual}");
		}
	}
}
