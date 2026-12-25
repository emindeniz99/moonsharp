using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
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

			foreach (Script script in ScriptReload.GetScripts())
				Reload(script, importedAssets);
		}

		class SavedFile
		{
			public string Asset, Name, Text, Error;
			// After how many other files it was tried last.
			public int TriedAfter = -1;
		}

		// Files that are saved together can need each other's new text, and Unity lists them in any order.
		static void Reload(Script script, string[] assets)
		{
			var saved = new List<SavedFile>();

			foreach (string asset in assets)
				if (asset.EndsWith(".lua", StringComparison.OrdinalIgnoreCase) || asset.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
					foreach (string name in ScriptReload.GetFiles(script))
						if (IsFileOf(asset, name))
							saved.Add(new SavedFile { Asset = asset, Name = name });

			// A file comes after those that it requires: "local power = Enemy.power" is no error when Enemy is still the old one, but nil.
			var files = new List<SavedFile>();

			foreach (SavedFile file in saved)
				AddAfterRequired(file, saved, files);

			// Files that find each other through globals show no order. One that failed is tried again when another has changed since.
			int changed = 0;
			bool again = true;

			while (again)
			{
				again = false;

				foreach (SavedFile file in files)
				{
					if (file.TriedAfter == changed || (file.TriedAfter >= 0 && file.Error == null))
						continue;

					file.TriedAfter = changed;

					if (TryReload(script, file))
					{
						changed++;
						again = true;
					}
				}
			}

			foreach (SavedFile file in files)
				if (file.Error != null)
					Debug.LogError("The old text of " + file.Name + " goes on: " + file.Error);
		}

		static void AddAfterRequired(SavedFile file, List<SavedFile> saved, List<SavedFile> files)
		{
			// A text that is there already was seen: files can require each other.
			if (file.Text != null)
				return;

			try
			{
				file.Text = File.ReadAllText(FileUtil.GetPhysicalPath(file.Asset));
			}
			catch (Exception ex)
			{
				Debug.LogError("The old text of " + file.Name + " goes on: " + ex.Message);
				return;
			}

			foreach (Match module in Regex.Matches(file.Text, "\\brequire\\s*\\(?\\s*[\"']([^\"']+)[\"']"))
				foreach (SavedFile other in saved)
					if (IsFileOf(other.Asset, module.Groups[1].Value.Replace('.', '/')))
						AddAfterRequired(other, saved, files);

			files.Add(file);
		}

		// Whether something changed. An error waits: another file may repair it.
		static bool TryReload(Script script, SavedFile file)
		{
			try
			{
				file.Error = null;
				ScriptReload result = script.Reload(file.Name, file.Text);

				if (result.Functions + result.Statements + result.Fields + result.Kept.Count == 0)
					return false;

				Debug.Log(result.ToString());
				return true;
			}
			catch (Exception ex)
			{
				InterpreterException error = ex as InterpreterException;
				file.Error = error != null ? error.DecoratedMessage ?? error.Message : ex.Message;
				return false;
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
