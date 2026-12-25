#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace JsEngine
{
	// The editor reads the script files themselves and looks for changes. A changed file gives its new code to the engine that runs, and objects keep their variables.
	// Where that cannot be, all scripts start again.
	public static partial class JsGame
	{
		// Unity compiled C# in play mode, and does not call again what gave the exports: takes those of all assemblies.
		internal static void AddAll()
		{
			foreach (System.Reflection.Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
			{
				Type type = assembly.IsDynamic || assembly == typeof(JsGame).Assembly ? null
					: assembly.GetType("JsEngine.JsPhysics") ?? assembly.GetType("JsEngine.JsPhysics2D") ?? assembly.GetType("JsEngine.JsExports");

				if (type != null)
					Add((Action<Engine>)Delegate.CreateDelegate(typeof(Action<Engine>), type.GetMethod("AddTo")));
			}
		}

		static readonly Dictionary<string, DateTime> s_Files = new Dictionary<string, DateTime>(); // also those that are not there yet
		static readonly HashSet<string> s_Wrong = new HashSet<string>(); // whose new text has a mistake
		static string s_Why; // the scripts have to start again, and could not because of a mistake

		// A script cannot read the disk of who develops the game: import "../../../notes.json".
		static bool IsInProject(string path)
		{
			return (path.StartsWith("Assets/", StringComparison.Ordinal) || path.StartsWith("Packages/", StringComparison.Ordinal)) && Array.IndexOf(path.Split('/', '\\'), "..") < 0;
		}

		// For JsSourceMaps. Nothing starts again when it changes: the script beside it does, and a new script asks for its map.
		static JsSource ReadMap(string path)
		{
			try { return IsInProject(path) && File.Exists(path) ? new JsSource(path, File.ReadAllText(path)) : null; }
			catch (IOException) { return null; }
		}

		static bool ReadFile(string path, out string code)
		{
			code = null;

			if (!IsInProject(path))
				return false;

			s_Files[path] = File.GetLastWriteTimeUtc(path);

			if (!File.Exists(path))
				return false;

			try
			{
				s_Code[path] = code = File.ReadAllText(path);
				return true;
			}
			catch (IOException)
			{
				s_Files.Remove(path); // somebody is writing it: the text of the asset now, and the new one in the next look
				s_Files[path] = default(DateTime);
				return false;
			}
		}

		internal static void LookForChanges()
		{
			List<string> changed = null;
			string why = s_Why;

			foreach (KeyValuePair<string, DateTime> file in s_Files)
				if (File.GetLastWriteTimeUtc(file.Key) != file.Value)
					(changed = changed ?? new List<string>()).Add(file.Key);

			if (changed == null)
				return;

			s_Errors.Clear();
			bool isIncomplete = s_Wrong.Count > 0 || Behaviours.Exists(b => b.HasFailedToBegin);

			foreach (string path in changed)
			{
				bool wasThere = s_Files[path] > s_Nowhere || s_Files[path] == default(DateTime), isThere = File.Exists(path);
				s_Files[path] = File.GetLastWriteTimeUtc(path);

				// An import can mean another file now. A new one that an import still waits for is no reason.
				if (wasThere != isThere && !(isThere && isIncomplete))
					why = why ?? path + (isThere ? " is new" : " is gone");
			}

			if (why != null || !Reload(changed, out why))
			{
				var before = new Dictionary<string, DateTime>(s_Files);
				s_Files.Clear();
				s_Wrong.Clear();
				s_Why = why;

				if (Restart(null) == null)
				{
					s_Why = null;
					Debug.Log("JavaScript: started again, since " + why);
					return;
				}

				// The old scripts go on, and all their files count.
				foreach (KeyValuePair<string, DateTime> file in before)
					if (!s_Files.ContainsKey(file.Key))
						s_Files.Add(file.Key, file.Value);
			}
		}

		static readonly DateTime s_Nowhere = new DateTime(1601, 1, 2, 0, 0, 0, DateTimeKind.Utc); // the time of a file that is not there is before it

		// False: some object would not be as a new one, or not have the new code, for the reason why.
		static bool Reload(List<string> changed, out string why)
		{
			var errors = new List<JsException>();
			var taken = new List<string>();
			var left = new HashSet<string>(changed);
			left.UnionWith(s_Wrong);
			why = null;

			// A file can need what is new in another one, so what failed has another try after one that went well.
			for (bool again = true; again;)
			{
				again = false;
				errors.Clear();

				foreach (string path in left.ToArray())
					try
					{
						if (s_Engine.Reload(path))
						{
							taken.Add(path);
							again = true;
						}

						if (s_Engine.Used.WhyNot != null)
						{
							why = s_Engine.Used.WhyNot + " (" + path + ")";
							return false;
						}

						left.Remove(path);
					}
					catch (JsException e)
					{
						errors.Add(e);
					}

				again &= errors.Count > 0;
			}

			s_Wrong.Clear();
			s_Wrong.UnionWith(left);

			foreach (JsException e in errors)
				Report(e, null);

			foreach (JsBehaviour b in Behaviours.ToArray())
				if (!b.TakeNewCode())
				{
					why = b.Script.Path + " exports another class";
					return false;
				}

			if (taken.Count > 0 && left.Count == 0 && (why = s_Engine.Used.WhyOld()) != null)
				return false;

			if (taken.Count > 0)
				Debug.Log("JavaScript: took the new code of " + string.Join(", ", taken) + ". Variables stay, and start() does not run again");

			return true;
		}
	}
}
#endif
