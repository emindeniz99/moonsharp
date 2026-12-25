using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace JsEngine.Editor
{
	/// <summary>The scripts of the project for players who have the game already: what <see cref="JsScripts.Read"/> takes.</summary>
	public static class ScriptExport
	{
		/// <summary>All .js and .ts files below Assets. A build script signs them: <c>ScriptExport.All("1.0.1").ToBytes(Sign)</c>.</summary>
		public static JsScripts All(string version)
		{
			var files = new Dictionary<string, string>();

			foreach (string guid in AssetDatabase.FindAssets("t:JsFile", new[] { "Assets" }))
			{
				string path = AssetDatabase.GUIDToAssetPath(guid);

				if (!path.EndsWith(".d.ts", StringComparison.OrdinalIgnoreCase))
					files[path] = File.ReadAllText(path);
			}

			var scripts = new JsScripts(version, files);
			scripts.Check();
			return scripts;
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
