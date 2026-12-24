using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Loaders;
using MoonSharp.Interpreter.Platforms;
using MoonSharp.UnityImporter;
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
				LinkXml(new InterpreterLinkXml(), "org.moonsharp.moonsharp", dir);
				LinkXml(new DebuggerLinkXml(), "org.moonsharp.debugger.vscode", dir);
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
