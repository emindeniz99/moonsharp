using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using JsEngine.TypeCheck;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace JsEngine.Editor
{
	/// <summary>
	/// Type errors of the .ts files below Assets in the Console, without Node: TypeScript's own compiler runs on a thread of its own. Off until somebody sets the tick on the page JavaScript Engine
	/// of the project's settings, and without a .ts file nothing is loaded. A message belongs to the import of its file: Unity takes it out of the Console when the file is imported again,
	/// so a file is imported again when what the compiler says of it has changed, by a custom dependency.
	/// </summary>
	sealed class TypeErrors : AssetPostprocessor
	{
		const string Waiting = "JsEngine.TypeErrors.Waiting", Warned = "JsEngine.TypeErrors.Warned", Config = "Assets/tsconfig.json", Types = "Packages/org.moonsharp.jsengine/Editor/Types/tsconfig.json",
			Script = "Packages/org.moonsharp.jsengine/Editor/TypeCheck/check.js.txt";
		static readonly Regex s_Message = new Regex(@"^(.+?)\((\d+),(\d+)\): (.*)$", RegexOptions.Singleline);
		static readonly Dictionary<string, string> s_Read = new Dictionary<string, string>(); // the hash of each file as the compiler read it; for the lock
		static readonly HashSet<string> s_Again = new HashSet<string>(); // these are imported only for their messages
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
					if (IsScript(path) && path.StartsWith("Assets/", StringComparison.Ordinal) && path != ScriptTypes.Declarations && !s_Again.Contains(path))
						(names = names ?? new List<string>()).Add(path);
				}

			if (names == null && !isConfig || !TypeCheckSettings.IsOn)
				return;

			if (isConfig)
				End();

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

			TypeMessages last = TypeMessages.Load();

			foreach (string path in last.Paths)
				AssetDatabase.RegisterCustomDependency(TypeMessages.Dependency(path), last.HashOf(path));

			if (SessionState.GetBool(Waiting, false) || last.Declarations != TypeMessages.Hash(ScriptTypes.Text()))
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
					Say(new TypeMessages());
				}
			}

			if (!isOn || Package() != null)
				return;

			EditorGUILayout.LabelField("The compiler is not there. It is no part of this package: put typescript-6.0.3.tgz of npm beside the folder Assets, or let the editor fetch it.", EditorStyles.wordWrappedLabel);

			if (CompilerDownload.IsRunning)
				EditorGUILayout.LabelField("Fetching ..", EditorStyles.wordWrappedLabel);
			else if (GUILayout.Button("Fetch " + CompilerDownload.Url + " (4.5 MB, Apache License 2.0)"))
				CompilerDownload.Start(() => Check(new List<string>()));
		}

		// ---- the check ----

		static bool IsScript(string path) { return path.EndsWith(".ts", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".mts", StringComparison.OrdinalIgnoreCase); }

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
						Say(new TypeMessages());
					else if (HasScripts() && !SessionState.GetBool(Warned, false))
					{
						SessionState.SetBool(Warned, true);
						Debug.LogWarning("TypeScript: the types are not checked, since the compiler is not there. Project Settings > JavaScript Engine says how to get it");
					}

					return;
				}

				s_Declarations = ScriptTypes.Text();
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
				s_Read[name] = text == null ? "" : TypeMessages.Hash(text);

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
			var all = new TypeMessages { Declarations = TypeMessages.Hash(s_Declarations) };

			// A line that begins with a space belongs to the one before.
			foreach (string message in Regex.Split(said, @"\n(?! )"))
			{
				Match m = s_Message.Match(message);
				string path = m.Groups[1].Value, place = path + ":" + m.Groups[2].Value, hash = null;

				lock (s_Read)
					s_Read.TryGetValue(path, out hash);

				if (hash != null)
					all.Add(path, hash, m.Groups[4].Value + " (" + place + ":" + m.Groups[3].Value + ")\n<a href=\"" + path + "\" line=\"" + m.Groups[2].Value + "\">" + place + "</a>");
				else if (message.Length > 0)
					all.Add("", "", message);
			}

			Say(all);
		}

		static void Say(TypeMessages all)
		{
			TypeMessages old = TypeMessages.Load();
			all.Save();

			// What belongs to no file, as a mistake in tsconfig.json, or to the declarations that nobody has written to a file.
			foreach (string path in new[] { "", ScriptTypes.Declarations })
				if (!File.Exists(path) && all.HashOf(path) != old.HashOf(path))
					foreach (string message in all.For(path))
						Debug.LogError("TypeScript: " + message);

			var paths = new HashSet<string>(old.Paths);
			paths.UnionWith(all.Paths);
			paths.RemoveWhere(p => all.HashOf(p) == old.HashOf(p) || !File.Exists(p));

			if (paths.Count == 0)
				return;

			foreach (string path in paths)
				AssetDatabase.RegisterCustomDependency(TypeMessages.Dependency(path), all.HashOf(path));

			s_Again.UnionWith(paths);
			AssetDatabase.StartAssetEditing();

			try
			{
				foreach (string path in paths)
					AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
			}
			finally
			{
				AssetDatabase.StopAssetEditing();
				s_Again.Clear();
			}
		}

		// The importer of a script: what the compiler said of this text. While the text is another one, nobody knows yet.
		internal static void Report(AssetImportContext ctx, string code)
		{
			if (!IsScript(ctx.assetPath))
				return;

			ctx.DependsOnCustomDependency(TypeMessages.Dependency(ctx.assetPath));

			foreach (string message in TypeMessages.Load().For(ctx.assetPath, code))
				ctx.LogImportError(message);
		}

		static void End()
		{
			EditorApplication.update -= Look;

			if (s_Checker != null)
				s_Checker.Dispose();

			s_Checker = null;
		}
	}

	/// <summary>What the compiler said at its last check, in a file, since an importer can run in another process: the hash of the declarations, and a line for each message with the path, the hash of the text and the message.</summary>
	sealed class TypeMessages
	{
		const string Kept = "Library/JsEngine.TypeErrors.txt";
		readonly List<string[]> m_All = new List<string[]>();
		public string Declarations = "";

		public static string Dependency(string path) { return "JsEngine.TypeErrors/" + path; }

		public static string Hash(string text) { return Hash128.Compute(text).ToString(); }

		public IEnumerable<string> Paths { get { return new HashSet<string>(m_All.ConvertAll(m => m[0])); } }

		public void Add(string path, string hash, string message) { m_All.Add(new[] { path, hash, message.Replace("\r", "") }); }

		public List<string> For(string path) { return m_All.FindAll(m => m[0] == path).ConvertAll(m => m[2]); }

		public List<string> For(string path, string code)
		{
			if (!m_All.Exists(m => m[0] == path))
				return new List<string>();

			string hash = Hash(code);
			return m_All.FindAll(m => m[0] == path && m[1] == hash).ConvertAll(m => m[2]);
		}

		// Another one for each other text with messages, and always the same for a file without.
		public Hash128 HashOf(string path)
		{
			var all = new StringBuilder();

			foreach (string[] m in m_All)
				if (m[0] == path)
					all.Append(m[1]).Append(m[2]);

			return all.Length == 0 ? default(Hash128) : Hash128.Compute(all.ToString());
		}

		public static TypeMessages Load()
		{
			var all = new TypeMessages();

			if (!File.Exists(Kept))
				return all;

			string[] lines = File.ReadAllLines(Kept);

			for (int k = 0; k < lines.Length; k++)
				if (k == 0)
					all.Declarations = lines[k];
				else if (lines[k].Split('\t') is string[] m && m.Length == 3)
					all.Add(m[0], m[1], m[2].Replace('\v', '\n'));

			return all;
		}

		public void Save()
		{
			var text = new StringBuilder(Declarations + "\n");

			foreach (string[] m in m_All)
				text.Append(m[0]).Append('\t').Append(m[1]).Append('\t').Append(m[2].Replace('\t', ' ').Replace('\n', '\v')).Append('\n');

			File.WriteAllText(Kept, text.ToString());
		}
	}
}
