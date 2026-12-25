using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEngine;

namespace JsEngine.Editor
{
	/// <summary>
	/// Tells code editors such as VS Code what scripts can use: Assets/JsEngine.d.ts has the exported classes of all assemblies, as the source generator describes them, and
	/// Assets/tsconfig.json says that this is no browser. The first one is written anew whenever C# was compiled, once it is there.
	/// </summary>
	static class ScriptTypes
	{
		internal const string Declarations = "Assets/JsEngine.d.ts";
		const string Project = "Assets/tsconfig.json";

		const string Own = "Packages/org.moonsharp.jsengine/Editor/Types/";

		[MenuItem("Assets/Create/JavaScript Types for Code Editors", false, 80)]
		static void Create()
		{
			if (!File.Exists(Project))
				File.WriteAllText(Project, AssetDatabase.LoadAssetAtPath<TextAsset>(Own + "tsconfig.json").text);

			Write();
			AssetDatabase.Refresh();
		}

		[DidReloadScripts]
		static void Renew()
		{
			if (File.Exists(Declarations))
				Write();
		}

		static void Write()
		{
			string text = Text();

			if (!File.Exists(Declarations) || File.ReadAllText(Declarations) != text)
				File.WriteAllText(Declarations, text);
		}

		internal static string Text()
		{
			var text = new StringBuilder("// Written by the package JavaScript Engine whenever C# was compiled.\n\n");

			// The engine's own, and what UnityTypes adds by hand.
			bool hasWeb = JsModules.IsOn(Array.Find(JsModules.All, m => m.Name == "Web"), JsModules.Selected); // its AbortSignal is an EventTarget, and web.d.ts has it

			foreach (string file in hasWeb ? new[] { "engine", "timers", "unity" } : new[] { "engine", "timers", "abort", "unity" })
				text.Append(AssetDatabase.LoadAssetAtPath<JsFile>(Own + file + ".d.ts").Code).Append('\n');

			// And a module's, such as Modules/Web/web.d.ts.
			foreach (JsModules.Module m in JsModules.All)
			{
				JsFile types = JsModules.IsOn(m, JsModules.Selected) ? AssetDatabase.LoadAssetAtPath<JsFile>("Packages/org.moonsharp.jsengine/Modules/" + m.Name + "/" + m.Name.ToLowerInvariant() + ".d.ts") : null;

				if (types != null)
					text.Append(types.Code).Append('\n');
			}

			var there = new HashSet<string>();
			var all = new List<string>();

			foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
			{
				Type exports = assembly.IsDynamic ? null : assembly.GetType("JsEngine.JsExports");
				FieldInfo field = exports == null ? null : exports.GetField("TypeScript");

				if (field != null)
					all.Add((string)field.GetRawConstantValue());
			}

			all.Sort(StringComparer.Ordinal);

			// Two assemblies can export the same type.
			foreach (string one in all)
				foreach (string type in one.Split(new[] { "\n\n" }, StringSplitOptions.RemoveEmptyEntries))
				{
					int name = type.IndexOf("declare ", StringComparison.Ordinal);

					if (there.Add(type.Substring(name, type.IndexOf('{', name) - name)))
						text.Append('\n').Append(type).Append('\n');
				}

			return text.ToString();
		}
	}
}
