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
		const string SettingsFile = "ProjectSettings/MoonSharpBytecode.json";

		// The settings of the build that runs, and only there while one runs. A file, since Unity can import in
		// processes of their own, which do not share a static field.
		const string BuildFile = "Library/MoonSharpBytecode.json";

		internal const string Dependency = "MoonSharp/Bytecode";

		[Serializable]
		class Settings
		{
			public bool compileAtBuild = false;
			public bool lineNumbers = true;

			// ScriptOptions of the game that change how a script is compiled.
			public string luauFeatures = "None";
			public bool useLuaErrorLocations = false;
		}

		[MenuItem(Item)]
		public static void Toggle()
		{
			Settings settings = Read(SettingsFile);
			settings.compileAtBuild = !settings.compileAtBuild;
			File.WriteAllText(SettingsFile, JsonUtility.ToJson(settings, true) + "\n");
		}

		[MenuItem(Item, true)]
		static bool ShowState()
		{
			Menu.SetChecked(Item, Read(SettingsFile).compileAtBuild);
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
				Settings settings = Read(SettingsFile);

				if (!settings.compileAtBuild)
				{
					End();
					return;
				}

				Check(settings);

				// The hash has all that the bytecode depends on but the script: the settings and the compiler.
				string text = JsonUtility.ToJson(settings);
				File.WriteAllText(BuildFile, text);
				AssetDatabase.RegisterCustomDependency(Dependency, Hash128.Compute(text + typeof(Script).Module.ModuleVersionId));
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
		static void Check(Settings settings)
		{
			string[] files = AssetDatabase.GetAllAssetPaths().Where(p => p.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)
				&& IsForPlayer(p) && AssetImporter.GetAtPath(p) is LuaImporter).ToArray();
			var errors = new List<string>();

			foreach (string file in files)
			{
				try
				{
					Compile(File.ReadAllText(FileUtil.GetPhysicalPath(file)), file, settings);
				}
				catch (InterpreterException ex)
				{
					errors.Add(ex.DecoratedMessage);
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
			return IsForPlayer(file) && File.Exists(BuildFile) ? Compile(source, file, Read(BuildFile)) : source;
		}

		static string Compile(string source, string file, Settings settings)
		{
			var script = new Script(CoreModules.None);
			script.Options.LuauFeatures = (LuauFeatures)Enum.Parse(typeof(LuauFeatures), settings.luauFeatures);
			script.Options.UseLuaErrorLocations = settings.useLuaErrorLocations;

			var dump = new MemoryStream();
			script.Dump(script.LoadString(source, null, file), dump, settings.lineNumbers);

			// As text, since a script is read from TextAsset.text.
			return StringModule.BASE64_DUMP_HEADER + Convert.ToBase64String(dump.ToArray());
		}

		static Settings Read(string file)
		{
			return File.Exists(file) ? JsonUtility.FromJson<Settings>(File.ReadAllText(file)) : new Settings();
		}
	}
}
