using System;
using System.IO;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Loaders;
using UnityEditor;
using UnityEngine;

namespace MoonSharp.UnityImporter
{
	/// <summary>
	/// A script that is saved in Play mode goes on in the running game (docs/script-reload.md), and one line in the Console says what
	/// changed. The menu item MoonSharp > Reload Scripts in Play Mode turns it off for the project.
	/// </summary>
	public class ReloadInPlayMode : AssetPostprocessor
	{
		const string Item = "MoonSharp/Reload Scripts in Play Mode";

		// The menu item is off while this file is there.
		const string OffFile = "ProjectSettings/MoonSharpNoReload.txt";

		[MenuItem(Item)]
		public static void Toggle()
		{
			if (File.Exists(OffFile))
				File.Delete(OffFile);
			else
				File.WriteAllText(OffFile, "MoonSharp > Reload Scripts in Play Mode is off while this file is here.\n");
		}

		[MenuItem(Item, true)]
		static bool ShowState()
		{
			Menu.SetChecked(Item, !File.Exists(OffFile));
			return true;
		}

		// Unity loads the code of the project again when play mode starts, unless Domain Reload is off: this runs after that, before the
		// first scene. Without it, the change of the state comes in time.
		[InitializeOnLoadMethod]
		static void EditorStarts()
		{
			EditorApplication.playModeStateChanged += PlayModeChanges;

			if (EditorApplication.isPlayingOrWillChangePlaymode)
				PlayModeChanges(PlayModeStateChange.ExitingEditMode);
		}

		// A game that sets the option itself comes later, and has the last word.
		static void PlayModeChanges(PlayModeStateChange change)
		{
			if (change == PlayModeStateChange.ExitingEditMode)
				Script.DefaultOptions.HotReload = !File.Exists(OffFile);
			else if (change == PlayModeStateChange.EnteredEditMode)
				Script.DefaultOptions.HotReload = false;
		}

		static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets, string[] movedAssets, string[] movedFromAssetPaths)
		{
			if (!EditorApplication.isPlaying || File.Exists(OffFile))
				return;

#if UNITY_5_3_OR_NEWER
			// Also for a file that a script loads later in this session.
			UnityAssetsScriptLoader.ReadAgain();
#endif

			foreach (string asset in importedAssets)
				if (asset.EndsWith(".lua", StringComparison.OrdinalIgnoreCase) || asset.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
					Reload(asset);
		}

		static void Reload(string asset)
		{
			foreach (Script script in ScriptReload.GetScripts())
			{
				foreach (string file in ScriptReload.GetFiles(script))
				{
					if (!IsFileOf(asset, file))
						continue;

					try
					{
						ScriptReload result = script.Reload(file, File.ReadAllText(FileUtil.GetPhysicalPath(asset)));

						if (result.Functions + result.Statements + result.Fields + result.Kept.Count > 0)
							Debug.Log(result.ToString());
					}
					catch (Exception ex)
					{
						InterpreterException error = ex as InterpreterException;
						Debug.LogError("The old text of " + file + " goes on: " + (error != null ? error.DecoratedMessage ?? error.Message : ex.Message));
					}
				}
			}
		}

		// The name of a chunk is what the game gave the script loader: "enemy", "enemy.lua", "ai/enemy.lua".
		static bool IsFileOf(string asset, string file)
		{
			file = "/" + WithoutExtension(file.Replace('\\', '/').TrimStart('/'));
			return ("/" + WithoutExtension(asset)).EndsWith(file, StringComparison.Ordinal);
		}

		// Unity leaves out the last extension of the name, and enemy.lua.txt is a Lua file too.
		static string WithoutExtension(string file)
		{
			foreach (string extension in new[] { ".txt", ".lua" })
				if (file.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
					file = file.Substring(0, file.Length - extension.Length);

			return file;
		}
	}
}
