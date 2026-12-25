using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using JsEngine.TypeCheck;
using UnityEditor;
using UnityEngine;

namespace JsEngine.Editor
{
	/// <summary>
	/// Type errors of the .ts files below Assets in the Console, without Node: TypeScript's own compiler runs on a thread of its own. Off until somebody sets the tick on the page JavaScript Engine
	/// of the project's settings, and without a .ts file nothing is loaded. A file counts as changed when its text is another one than at the last check: Unity also imports files that are the same.
	/// </summary>
	sealed class TypeErrors : AssetPostprocessor
	{
		const string Waiting = "JsEngine.TypeErrors.Waiting", Warned = "JsEngine.TypeErrors.Warned", Config = "Assets/tsconfig.json", Types = "Packages/org.moonsharp.jsengine/Editor/Types/tsconfig.json",
			Script = "Packages/org.moonsharp.jsengine/Editor/TypeCheck/check.js.txt";
		static readonly Regex s_Message = new Regex(@"^(.+?)\((\d+),(\d+)\): (.*)$", RegexOptions.Singleline);
		static readonly Dictionary<string, string> s_Read = new Dictionary<string, string>(); // the hash of each file as the compiler read it; for the lock
		static TypeChecker s_Checker;
		static volatile string s_Declarations; // the types of the engine, of Unity and of the game's own classes

		// ---- what Unity tells ----

		static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
		{
			List<string> names = null;
			bool isConfig = false;

			foreach (string[] paths in new[] { imported, deleted, moved, movedFrom })
				foreach (string path in paths)
				{
					isConfig |= path == Config;

					// The declarations come from ScriptTypes itself, whether the file is there or not.
					if ((IsScript(path) || IsJsonOfScript(path)) && path.StartsWith("Assets/", StringComparison.Ordinal) && path != ScriptTypes.Declarations)
						(names = names ?? new List<string>()).Add(path);
				}

			if (names == null && !isConfig || !TypeCheckSettings.IsOn)
				return;

			if (isConfig)
				End();
			else
			{
				CheckedFiles last = CheckedFiles.Load();
				names.RemoveAll(path => HashOf(path) == (s_Checker == null ? last.HashOf(path) : HashAsRead(path)));

				if (names.Count == 0)
					return;
			}

			Check(names ?? new List<string>());
		}

		[InitializeOnLoadMethod]
		static void AfterReload()
		{
			// The compiler holds more than 100 MB, and each collection of a game that runs would look at them. So Play ends it, as a reload of the C# code does, and what is left is done afterwards.
			AssemblyReloadEvents.beforeAssemblyReload += End;
			EditorApplication.quitting += End;
			EditorApplication.playModeStateChanged += state =>
			{
				if (state == PlayModeStateChange.ExitingEditMode)
					End();
				else if (state == PlayModeStateChange.EnteredEditMode)
					GoOn();
			};
			EditorApplication.delayCall += GoOn;
		}

		// Goes on with what was not done, or begins if the game's own classes are others than at the last check.
		static void GoOn()
		{
			if (!TypeCheckSettings.IsOn || EditorApplication.isPlayingOrWillChangePlaymode || !HasScripts())
				return;

			if (SessionState.GetBool(Waiting, false) || CheckedFiles.Load().HashOf(ScriptTypes.Declarations) != CheckedFiles.Hash(ScriptTypes.Text()))
				Check(new List<string>());
		}

		// ---- the page of the settings ----

		internal static void Show()
		{
			bool isOn = TypeCheckSettings.IsOn;

			if (EditorGUILayout.ToggleLeft("Type errors of .ts files in the Console, found by TypeScript's own compiler, in the editor only", isOn) != isOn)
			{
				TypeCheckSettings.IsOn = isOn = !isOn;

				if (isOn)
					Check(new List<string>());
				else
				{
					End();
					SessionState.EraseBool(Waiting);
					Forget();
				}
			}

			if (!ScriptErrors.CanRemove)
				EditorGUILayout.LabelField("This version of Unity does not let a package take a line out of the Console: errors that are repaired stay there until you clear it.", EditorStyles.wordWrappedLabel);

			if (!isOn || Package() != null)
				return;

			EditorGUILayout.LabelField("The compiler is not there. It is no part of this package: put typescript-6.0.3.tgz of npm beside the folder Assets, or let the editor fetch it.", EditorStyles.wordWrappedLabel);

			if (CompilerDownload.IsRunning)
				EditorGUILayout.LabelField("Fetching ..", EditorStyles.wordWrappedLabel);
			else if (GUILayout.Button("Fetch " + CompilerDownload.Url + " (4.5 MB, Apache License 2.0)"))
				CompilerDownload.Start(() => Check(new List<string>()));
		}

		// ---- the check ----

		static bool IsScript(string path) { return path.EndsWith(".ts", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".tsx", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".mts", StringComparison.OrdinalIgnoreCase); }

		// What a script imports, or did not find.
		static bool IsJsonOfScript(string path)
		{
			lock (s_Read)
				return path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && s_Read.ContainsKey(path);
		}

		static List<string> Scripts()
		{
			var all = new List<string>();

			foreach (string guid in AssetDatabase.FindAssets("t:JsFile", new[] { "Assets" }))
			{
				string path = AssetDatabase.GUIDToAssetPath(guid);

				if (IsScript(path) && path != ScriptTypes.Declarations)
					all.Add(path);
			}

			return all;
		}

		static bool HasScripts() { return Scripts().Exists(p => !p.EndsWith(".d.ts", StringComparison.OrdinalIgnoreCase)); }

		static string Package()
		{
			if (File.Exists("node_modules/typescript/lib/typescript.js"))
				return "node_modules/typescript";

			string[] found = Directory.GetFiles(".", "typescript-*.tgz");
			Array.Sort(found, StringComparer.Ordinal);
			return found.Length > 0 ? found[found.Length - 1] : null;
		}

		// changed: these, and all files if the compiler is not loaded.
		static void Check(List<string> changed)
		{
			SessionState.SetBool(Waiting, true);

			if (EditorApplication.isPlayingOrWillChangePlaymode)
				return;

			if (s_Checker == null)
			{
				string package = Package();

				if (package == null || !HasScripts())
				{
					SessionState.EraseBool(Waiting);

					if (package != null) // the last script is gone
						Forget();
					else if (HasScripts() && !SessionState.GetBool(Warned, false))
					{
						SessionState.SetBool(Warned, true);
						Debug.LogWarning("TypeScript: the types are not checked, since the compiler is not there. Project Settings > JavaScript Engine says how to get it");
					}

					return;
				}

				s_Declarations = ScriptTypes.Text();

				lock (s_Read)
					s_Read.Clear();

				package = Path.GetFullPath(package);
				string root = Path.GetFullPath("."), config = File.Exists(Config) ? File.ReadAllText(Config) : AssetDatabase.LoadAssetAtPath<TextAsset>(Types).text;
				s_Checker = new TypeChecker(() => new CompilerPackage(package), AssetDatabase.LoadAssetAtPath<TextAsset>(Script).text, config, name => Read(root, name));
				changed.AddRange(Scripts());
				changed.Add(ScriptTypes.Declarations);
				EditorApplication.update += Look;
			}

			s_Checker.Check(changed);
		}

		// On the thread of the compiler.
		static string Read(string root, string name)
		{
			string path = Path.Combine(root, name), text = name == ScriptTypes.Declarations ? s_Declarations : File.Exists(path) ? File.ReadAllText(path) : null;

			lock (s_Read)
				s_Read[name] = text == null ? "" : CheckedFiles.Hash(text);

			return text;
		}

		static void Look()
		{
			string said;

			if (EditorApplication.isCompiling || EditorApplication.isUpdating)
				return;

			try
			{
				if (!s_Checker.TryGet(out said))
					return;
			}
			catch (InvalidOperationException e)
			{
				Debug.LogWarning("TypeScript: " + e.Message);
				SessionState.EraseBool(Waiting);
				End();
				return;
			}

			SessionState.EraseBool(Waiting);
			var all = new List<string[]>();

			// A line that begins with a space belongs to the one before.
			foreach (string message in Regex.Split(ScriptErrors.Clean(said), @"\n(?! )"))
			{
				Match m = s_Message.Match(message);
				string path = m.Groups[1].Value, text = m.Groups[4].Value;

				if (!m.Success)
				{
					if (message.Length > 0)
						all.Add(new[] { ScriptErrors.Types, "", "TypeScript: " + message });
				}
				// Nobody can repair the declarations: without Unity's physics they name types that are not there.
				else if (path == ScriptTypes.Declarations)
					continue;
				// A mistake in the syntax is there already, from the importer.
				else if (!text.StartsWith("error TS1", StringComparison.Ordinal) || text.IndexOf(':') != 12 || !ScriptErrors.Has(ScriptErrors.Syntax, path))
				{
					string[] lines = text.Split(new[] { '\n' }, 2);
					all.Add(new[] { ScriptErrors.Types, path, lines[0] + " (" + path + ":" + m.Groups[2].Value + ":" + m.Groups[3].Value + ")" + (lines.Length > 1 ? "\n" + lines[1] : "") });
				}
			}

			ScriptErrors.Replace(ScriptErrors.Types, path => true, all);

			lock (s_Read)
				CheckedFiles.Save(s_Read);
		}

		static void Forget()
		{
			ScriptErrors.Replace(ScriptErrors.Types, path => true, new List<string[]>());
			CheckedFiles.Save(new Dictionary<string, string>());
		}

		static string HashOf(string path) { return File.Exists(path) ? CheckedFiles.Hash(File.ReadAllText(path)) : ""; }

		static string HashAsRead(string path)
		{
			string hash;

			lock (s_Read)
				return s_Read.TryGetValue(path, out hash) ? hash : "";
		}

		static void End()
		{
			EditorApplication.update -= Look;

			if (s_Checker != null)
				s_Checker.Dispose();

			s_Checker = null;
		}
	}

	/// <summary>The hash of each file at the last check, and of the declarations, in a file: neither a project that is opened nor a file that Unity imports again is a reason for a check.</summary>
	sealed class CheckedFiles
	{
		const string Kept = "Library/JsEngine.TypeCheck.txt";
		readonly Dictionary<string, string> m_All = new Dictionary<string, string>();

		public static string Hash(string text) { return Hash128.Compute(text).ToString(); }

		public string HashOf(string path)
		{
			string hash;
			return m_All.TryGetValue(path, out hash) ? hash : "";
		}

		public static CheckedFiles Load()
		{
			var all = new CheckedFiles();

			if (File.Exists(Kept))
				foreach (string line in File.ReadAllLines(Kept))
					all.m_All[line.Substring(33)] = line.Substring(0, 32);

			return all;
		}

		public static void Save(Dictionary<string, string> all)
		{
			var text = new StringBuilder();

			foreach (KeyValuePair<string, string> one in all)
				if (one.Value.Length > 0)
					text.Append(one.Value).Append(' ').Append(one.Key).Append('\n');

			File.WriteAllText(Kept, text.ToString());
		}
	}
}
