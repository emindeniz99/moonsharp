using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace JsEngine.Editor
{
	/// <summary>
	/// The mistakes in scripts, in the Console until they are repaired. The messages of an import stay there although the file was imported again, and Unity has no public way to take one out.
	/// Its own packages use two internal methods, which are called here by reflection: such a message stays when the Console is cleared or C# is compiled, and goes when it is told to. Without them,
	/// in another version of Unity, the messages are common ones, and a line says when a file has none any more. Nothing else in the package uses what is internal in Unity.
	/// </summary>
	sealed class ScriptErrors : AssetPostprocessor
	{
		public const string Syntax = "syntax", Types = "types";
		const string Kept = "Library/JsEngine.Errors.txt", Shown = "JsEngine.ScriptErrors.Shown";

		delegate void LogSticky(int identifier, LogType logType, LogOption logOptions, string message, UnityEngine.Object context);
		static LogSticky s_Log = Find<LogSticky>("LogSticky");
		static Action<int> s_Remove = Find<Action<int>>("RemoveLogEntriesByIdentifier");

		public static bool CanRemove { get { return s_Log != null && s_Remove != null; } }

		static T Find<T>(string name) where T : Delegate
		{
			MethodInfo like = typeof(T).GetMethod("Invoke");
			MethodInfo m = typeof(Debug).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public, null, Array.ConvertAll(like.GetParameters(), p => p.ParameterType), null);
			return m == null || m.ReturnType != typeof(void) ? null : (T)Delegate.CreateDelegate(typeof(T), m);
		}

		// The importer can run in another process, so it writes what is wrong into the asset.
		static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
		{
			var paths = new HashSet<string>();
			var now = new List<string[]>();

			foreach (string[] all in new[] { imported, deleted, moved, movedFrom })
				foreach (string path in all)
					if (IsScript(path) && paths.Add(path) && File.Exists(path) && AssetDatabase.LoadAssetAtPath<JsFile>(path) is JsFile file)
						foreach (string mistake in file.m_Mistakes)
							now.Add(new[] { Syntax, path, mistake });

			if (paths.Count > 0)
				Replace(Syntax, paths.Contains, now);
		}

		static bool IsScript(string path)
		{
			foreach (string end in new[] { ".ts", ".tsx", ".mts", ".js", ".jsx", ".mjs" })
				if (path.EndsWith(end, StringComparison.OrdinalIgnoreCase))
					return true;

			return false;
		}

		// An editor that starts has an empty Console.
		[InitializeOnLoadMethod]
		static void AfterReload()
		{
			if (!SessionState.GetBool(Shown, false))
				EditorApplication.delayCall += ShowAll;
		}

		static void ShowAll()
		{
			SessionState.SetBool(Shown, true);

			foreach (string[] one in Load())
			{
				Remove(one);
				Log(one);
			}
		}

		public static bool Has(string kind, string path) { return Load().Exists(e => e[0] == kind && e[1] == path); }

		/// <summary>From now on the messages of this kind for these files are those of now, each with its kind, its path and its text.</summary>
		public static void Replace(string kind, Predicate<string> isFile, List<string[]> now)
		{
			List<string[]> all = Load(), old = all.FindAll(e => e[0] == kind && isFile(e[1]));
			Predicate<string[]> isOld = n => old.Exists(o => o[1] == n[1] && o[2] == n[2]);
			var gone = old.FindAll(o => !now.Exists(n => o[1] == n[1] && o[2] == n[2]));

			if (gone.Count == 0 && now.TrueForAll(isOld))
				return;

			foreach (string[] one in gone)
				Remove(one);

			foreach (string[] one in now)
				if (!isOld(one))
					Log(one);

			all.RemoveAll(old.Contains);
			all.AddRange(now);
			Save(all);

			if (!CanRemove)
				foreach (string path in new HashSet<string>(gone.ConvertAll(e => e[1])))
					if (!all.Exists(e => e[1] == path))
						Debug.Log("JavaScript: " + (path.Length > 0 ? path : "tsconfig.json") + " has no error any more");
		}

		static void Log(string[] one)
		{
			string text = one[2];
			Match place = Regex.Match(text, @"\(([^()\n]+):(\d+):\d+\)", RegexOptions.RightToLeft);

			if (place.Success)
				text += "\n<a href=\"" + place.Groups[1].Value + "\" line=\"" + place.Groups[2].Value + "\">" + place.Groups[1].Value + ":" + place.Groups[2].Value + "</a>";

			UnityEngine.Object file = one[1].Length > 0 ? AssetDatabase.LoadMainAssetAtPath(one[1]) : null;

			if (CanRemove)
				s_Log(Identifier(one), LogType.Error, LogOption.NoStacktrace, text, file);
			else
				Debug.LogFormat(LogType.Error, LogOption.NoStacktrace, file, "{0}", text);
		}

		static void Remove(string[] one)
		{
			if (CanRemove)
				s_Remove(Identifier(one));
		}

		// The same after each reload, and one for each message. string.GetHashCode promises neither.
		static int Identifier(string[] one)
		{
			uint hash = 2166136261;

			foreach (char c in string.Join("\t", one))
				hash = (hash ^ c) * 16777619;

			return (int)hash;
		}

		static List<string[]> Load()
		{
			var all = new List<string[]>();

			if (File.Exists(Kept))
				foreach (string line in File.ReadAllLines(Kept))
					if (line.Split('\t') is string[] one && one.Length == 3)
						all.Add(new[] { one[0], one[1], one[2].Replace('\v', '\n') });

			return all;
		}

		static void Save(List<string[]> all)
		{
			var text = new StringBuilder();

			foreach (string[] one in all)
				text.Append(one[0]).Append('\t').Append(one[1]).Append('\t').Append(one[2].Replace('\n', '\v')).Append('\n');

			File.WriteAllText(Kept, text.ToString());
		}

		/// <summary>A message as it can be kept and compared.</summary>
		public static string Clean(string message) { return message.Replace("\r", "").Replace('\t', ' '); }
	}
}
