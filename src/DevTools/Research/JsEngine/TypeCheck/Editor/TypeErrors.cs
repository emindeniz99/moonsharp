using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace JsEngine.TypeCheck
{
	/// <summary>
	/// A prototype: type errors of the .ts files below Assets in the Console, without Node. It does something only if the folder of the project has the package `typescript`, as
	/// typescript-6.0.3.tgz from npm or in node_modules, and nothing before the first change of a script: until then no compiler is loaded.
	/// </summary>
	sealed class TypeErrors : AssetPostprocessor
	{
		const string Said = "JsEngine.TypeErrors", Waiting = "JsEngine.TypeErrors.Waiting";
		static readonly Regex s_Message = new Regex(@"^(.+?)\((\d+),(\d+)\): (error|warning) (.*)$");
		static TypeChecker s_Checker;

		static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
		{
			var names = new List<string>();

			foreach (string[] paths in new[] { imported, deleted, moved, movedFrom })
				foreach (string path in paths)
					if (path.StartsWith("Assets/", StringComparison.Ordinal) && IsScript(path))
						names.Add(path);

			if (names.Count > 0)
				Check(names);
		}

		// A reload of the C# code ends the compiler, and so does Play. What it had to do, or what changed since, is checked afterwards.
		[InitializeOnLoadMethod]
		static void AfterReload()
		{
			AssemblyReloadEvents.beforeAssemblyReload += End;
			EditorApplication.quitting += End;

			// The compiler holds more than 100 MB, and each collection of a game that runs would look at them.
			EditorApplication.playModeStateChanged += state =>
			{
				if (state == PlayModeStateChange.ExitingEditMode)
					End();
				else if (state == PlayModeStateChange.EnteredEditMode)
					GoOn();
			};

			EditorApplication.delayCall += GoOn;
		}

		static void GoOn()
		{
			if (SessionState.GetBool(Waiting, false))
				Check(new List<string>());
		}

		static bool IsScript(string path) { return path.EndsWith(".ts", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".mts", StringComparison.OrdinalIgnoreCase); }

		static string Package()
		{
			if (File.Exists("node_modules/typescript/lib/typescript.js"))
				return "node_modules/typescript";

			string[] found = Directory.GetFiles(".", "typescript-*.tgz");
			Array.Sort(found, StringComparer.Ordinal);
			return found.Length > 0 ? found[found.Length - 1] : null;
		}

		static void Check(List<string> names)
		{
			SessionState.SetBool(Waiting, true);

			if (EditorApplication.isPlayingOrWillChangePlaymode)
				return;

			if (s_Checker == null)
			{
				string package = Package(), config = "Assets/tsconfig.json", script = AssetDatabase.GUIDToAssetPath("b7f1c86f5c0e4b6c9b0c1f3a3f6f0a51"); // of check.js.txt

				if (package == null)
				{
					SessionState.EraseBool(Waiting);
					return;
				}

				package = Path.GetFullPath(package);
				string root = Path.GetFullPath(".");
				s_Checker = new TypeChecker(() => new CompilerPackage(package), File.ReadAllText(script), File.Exists(config) ? File.ReadAllText(config) : "{}", name =>
				{
					string path = Path.Combine(root, name);
					return File.Exists(path) ? File.ReadAllText(path) : null;
				});

				foreach (string path in Directory.GetFiles("Assets", "*.*", SearchOption.AllDirectories))
					if (IsScript(path))
						names.Add(path.Replace('\\', '/'));

				EditorApplication.update += Look;
			}

			s_Checker.Check(names);
		}

		static void Look()
		{
			string messages;

			try
			{
				if (!s_Checker.TryGet(out messages))
					return;
			}
			catch (InvalidOperationException e)
			{
				Debug.LogWarning(e.Message);
				SessionState.EraseBool(Waiting);
				End();
				return;
			}

			SessionState.EraseBool(Waiting);
			string before = SessionState.GetString(Said, "");
			SessionState.SetString(Said, messages);
			var old = new HashSet<string>(Regex.Split(before, @"\n(?! )"));

			// The Console keeps what it has, so only what is new is said.
			foreach (string message in Regex.Split(messages, @"\n(?! )"))
				if (message.Length > 0 && !old.Contains(message))
					Say(message);

			if (messages.Length == 0 && before.Length > 0)
				Debug.Log("TypeScript: no errors any more");
		}

		static void Say(string message)
		{
			Match m = s_Message.Match(message.Split('\n')[0]);
			string path = m.Groups[1].Value, place = path + ":" + m.Groups[2].Value;

			if (m.Success)
				message = path + "(" + m.Groups[2].Value + "," + m.Groups[3].Value + "): " + message.Substring(m.Groups[4].Index) + "\n(at <a href=\"" + path + "\" line=\"" + m.Groups[2].Value + "\">" + place + "</a>)";

			Debug.LogFormat(m.Groups[4].Value == "warning" ? LogType.Warning : LogType.Error, LogOption.NoStacktrace, m.Success ? AssetDatabase.LoadMainAssetAtPath(path) : null, "{0}", message);
		}

		static void End()
		{
			EditorApplication.update -= Look;

			if (s_Checker != null)
				s_Checker.Dispose();

			s_Checker = null;
		}
	}
}
