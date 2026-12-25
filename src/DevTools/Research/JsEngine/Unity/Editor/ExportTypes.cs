using System;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace JsEngine.Editor
{
	/// <summary>Writes the types of everything that has [JsExport], in all assemblies, for who writes scripts in TypeScript.</summary>
	public static class ExportTypes
	{
		const string FileName = "exports.d.ts";

		[MenuItem("Assets/Write TypeScript Types of C#")]
		static void Write()
		{
			string folder = AssetDatabase.GetAssetPath(Selection.activeObject);

			if (string.IsNullOrEmpty(folder))
				folder = "Assets";
			else if (!Directory.Exists(folder))
				folder = Path.GetDirectoryName(folder);

			string path = Path.Combine(folder, FileName);
			File.WriteAllText(path, Collect());
			AssetDatabase.Refresh();
			Debug.Log("Wrote " + path);
		}

		/// <summary>The text of a .d.ts file. The generator leaves it in each assembly, only for the editor.</summary>
		public static string Collect()
		{
			var all = new StringBuilder("// Written by Assets > Write TypeScript Types of C#. A change here is lost the next time.\n");

			foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
			{
				Type exports = assembly.GetType("JsEngine.JsExports");
				FieldInfo types = exports == null ? null : exports.GetField("TypeScript");

				if (types != null)
					all.Append("\n// ---- ").Append(assembly.GetName().Name).Append("\n\n").Append((string)types.GetRawConstantValue());
			}

			return all.ToString();
		}
	}
}
