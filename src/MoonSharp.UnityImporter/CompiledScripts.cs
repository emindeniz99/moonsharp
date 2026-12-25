using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.CoreLib;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace MoonSharp.UnityImporter
{
	/// <summary>
	/// The menu item MoonSharp > Compile Scripts at Build: while a player is built, <see cref="LuaImporter"/> gives the
	/// bytecode of a .lua file in place of its source. Nothing is written into the project, and the editor and play mode
	/// have the source. Off until somebody turns it on (docs/game-start.md).
	/// </summary>
	public class CompiledScripts : IPreprocessBuildWithReport
	{
		const string Item = "MoonSharp/Compile Scripts at Build";

		// The menu item is on while this file is there. A build without line numbers has "lineNumbers = false" in it.
		const string SettingsFile = "ProjectSettings/MoonSharpBytecode.txt";

		// How the build that runs compiles, and only there while one runs. A file, since Unity can import in processes
		// of their own, which do not share a static field.
		const string BuildFile = "Library/MoonSharpBytecode.txt";

		internal const string Dependency = "MoonSharp/Bytecode";

		[MenuItem(Item)]
		public static void Toggle()
		{
			if (File.Exists(SettingsFile))
				File.Delete(SettingsFile);
			else
				File.WriteAllText(SettingsFile, "lineNumbers = true\n");
		}

		[MenuItem(Item, true)]
		static bool ShowState()
		{
			Menu.SetChecked(Item, File.Exists(SettingsFile));
			return true;
		}

		/// <summary>
		/// For builds that are not a player: <c>CompiledScripts.ForBuild(() => BuildPipeline.BuildAssetBundles(...))</c>.
		/// The .lua files are bytecode while the action runs, if the menu item is on.
		/// </summary>
		public static void ForBuild(Action build)
		{
			Start();

			try
			{
				build();
			}
			finally
			{
				End();
			}
		}

		public int callbackOrder { get { return 0; } }

		public void OnPreprocessBuild(BuildReport report)
		{
			// Unity calls this in the next frame: after the build, also after one that failed.
			EditorApplication.delayCall += End;
			Start();
		}

		// Batch mode can end before that frame, and an editor can crash.
		[InitializeOnLoadMethod]
		static void EditorStarts()
		{
			if (!BuildPipeline.isBuildingPlayer && !AssetDatabase.IsAssetImportWorkerProcess())
				EditorApplication.delayCall += End;
		}

		static void Start()
		{
			try
			{
				if (!File.Exists(SettingsFile))
				{
					End();
					return;
				}

				// The options that change how a script is compiled, as the game sets them.
				ScriptOptions options = Script.DefaultOptions;
				bool lines = !File.ReadAllText(SettingsFile).Replace(" ", "").Contains("lineNumbers=false");
				string how = lines + "," + options.UseLuaErrorLocations + "," + (int)options.LuauFeatures + "," + (int)options.LanguageVersion;
				Check(how);

				// The hash has all that the bytecode depends on but the script: the options and the compiler.
				File.WriteAllText(BuildFile, how);
				AssetDatabase.RegisterCustomDependency(Dependency, Hash128.Compute(how + typeof(Script).Module.ModuleVersionId));
				AssetDatabase.Refresh();
			}
			catch (Exception ex) when (!(ex is BuildFailedException))
			{
				// Unity goes on with a build after any other exception.
				throw new BuildFailedException(ex);
			}
		}

		static void End()
		{
			if (!File.Exists(BuildFile))
				return;

			AssetDatabase.RegisterCustomDependency(Dependency, Hash128.Compute("source"));
			File.Delete(BuildFile);
			AssetDatabase.Refresh();
		}

		// Unity takes nothing from a folder called Editor into a player.
		static bool IsForPlayer(string file)
		{
			return !file.Contains("/Editor/");
		}

		// An error of an import does not stop a build, so all scripts are compiled once before it.
		static void Check(string how)
		{
			string[] files = AssetDatabase.GetAllAssetPaths().Where(p => p.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)
				&& IsForPlayer(p) && AssetImporter.GetAtPath(p) is LuaImporter).ToArray();
			var errors = new List<string>();

			foreach (string file in files)
			{
				try
				{
					Compile(File.ReadAllText(FileUtil.GetPhysicalPath(file)), file, how);
				}
				catch (InterpreterException ex)
				{
					errors.Add(ex.DecoratedMessage ?? ex.Message);
				}
			}

			if (errors.Count > 0)
				throw new BuildFailedException(string.Join("\n", errors));

			if (files.Length == 0)
				Debug.LogWarning(Item + " is on, but the project has no .lua file that MoonSharp imports. It does not compile .txt files.");
		}

		/// <summary>What the asset of a .lua file has as its text: the source, or during a build its bytecode.</summary>
		internal static string TextFor(string file, string source)
		{
			return IsForPlayer(file) && File.Exists(BuildFile) ? Compile(source, file, File.ReadAllText(BuildFile)) : source;
		}

		static string Compile(string source, string file, string how)
		{
			string[] options = how.Split(',');
			var script = new Script(CoreModules.None, (LuaVersion)int.Parse(options[3]));
			script.Options.LuauFeatures = (LuauFeatures)int.Parse(options[2]);
			script.Options.UseLuaErrorLocations = bool.Parse(options[1]);

			var dump = new MemoryStream();
			script.Dump(script.LoadString(source, null, file), dump, bool.Parse(options[0]));

			CheckForPlayer(dump.ToArray(), file, how);

			// As text, since a script is read from TextAsset.text.
			return StringModule.BASE64_DUMP_HEADER + Convert.ToBase64String(dump.ToArray());
		}

		/// <summary>
		/// Loads bytecode as a player loads it, with the check of its code, and has the refusal as an error of the build: the
		/// check has refused code of the compiler before, and a player would say so only when the game starts.
		/// </summary>
		internal static void CheckForPlayer(byte[] bytecode, string file, string how)
		{
			string[] options = how.Split(',');
			var script = new Script(CoreModules.None, (LuaVersion)int.Parse(options[3]));
			script.Options.LuauFeatures = (LuauFeatures)int.Parse(options[2]);

			try
			{
				script.LoadStream(new MemoryStream(bytecode), null, file);
			}
			catch (SyntaxErrorException ex)
			{
				throw new ScriptRuntimeException(file + ": the bytecode of this script would not load in a player: " + ex.Message);
			}
		}
	}
}
