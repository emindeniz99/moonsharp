using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace JsEngine.Editor
{
	/// <summary>The scripts of the project for players who have the game already: what <see cref="JsScripts.Read"/> takes.</summary>
	public static class ScriptExport
	{
		/// <summary>All .js, .ts, .jsx and .tsx files below Assets, the .json files that they import, and what they reach of packages. A build script signs them: <c>ScriptExport.All("1.0.1").ToBytes(Sign)</c>.</summary>
		public static JsScripts All(string version)
		{
			var files = new Dictionary<string, string>();

			foreach (string path in Paths())
			{
				files[path] = File.ReadAllText(path);

				foreach (JsFile.Module m in AssetDatabase.LoadAssetAtPath<JsFile>(path).m_Modules)
					if (m.Path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
						files[m.Path] = m.Code;
			}

#if JSENGINE_PACKAGES && UNITY_EDITOR
			foreach (KeyValuePair<string, string> file in PackageExport.Collect())
				files[file.Key] = file.Value;
#endif
			var scripts = new JsScripts(version, files);
			JsGame.Check(scripts);
			return scripts;
		}

		/// <summary>
		/// The same as bytecode, which starts faster and does not show the text: <see cref="JsBytecode"/> says what stays in it. withText: the text too, for a game whose engine is of another version; without
		/// it such a game stays with the scripts that it has.
		/// </summary>
		public static JsScripts Compiled(string version, JsBytecode parts = JsBytecode.Places, bool withText = true)
		{
			JsScripts all = All(version);
			var files = new List<JsSource>();
			var options = new EngineOptions();

			foreach (JsLibrary library in JsGame.Options.Libraries)
				options.Libraries.Add(library);

			using (var engine = new Engine(options))
				foreach (KeyValuePair<string, string> file in all.Files)
				{
					bool isText = JsScripts.IsOfPackage(file.Key) || file.Key.EndsWith(".json", StringComparison.OrdinalIgnoreCase); // JsPackages wants to read it

					if (isText || withText)
						files.Add(new JsSource(file.Key, file.Value));

					if (isText)
						continue;

					var stream = new MemoryStream();
					engine.CompileModule(file.Value, file.Key).Save(stream, parts);
					files.Add(new JsSource(file.Key, stream.ToArray()));
				}

			return new JsScripts(version, files);
		}

		// Without the asset of the packages.
		internal static IEnumerable<string> Paths()
		{
			return AssetDatabase.FindAssets("t:JsFile", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath)
				.Where(path => !path.EndsWith(".d.ts", StringComparison.OrdinalIgnoreCase) && !path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase));
		}

		[MenuItem("Assets/Write Scripts for Players", false, 81)]
		static void Write()
		{
			string path = EditorUtility.SaveFilePanel("Scripts for players", "", "scripts-" + Application.version, "bytes");

			if (string.IsNullOrEmpty(path))
				return;

			JsScripts all = All(Application.version);
			File.WriteAllBytes(path, all.ToBytes());
			Debug.Log("JavaScript: " + path + " has " + all.Files.Count + " files, without a signature");
		}
	}
}
