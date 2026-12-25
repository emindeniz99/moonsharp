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
		const string Declarations = "Assets/JsEngine.d.ts", Project = "Assets/tsconfig.json";

		// What the engine itself has beside the standard library of ES2024.
		const string Host = @"declare const console: Record<""log"" | ""info"" | ""warn"" | ""error"" | ""debug"" | ""trace"" | ""dir"" | ""table"" | ""group"" | ""groupEnd"" | ""count"" | ""time"" | ""timeEnd"" | ""assert"", (...values: unknown[]) => void>;
declare function setTimeout(f: (...values: any[]) => void, milliseconds?: number, ...values: unknown[]): number;
declare function setInterval(f: (...values: any[]) => void, milliseconds?: number, ...values: unknown[]): number;
declare function clearTimeout(id: number | undefined): void;
declare function clearInterval(id: number | undefined): void;
";

		[MenuItem("Assets/Create/JavaScript Types for Code Editors", false, 80)]
		static void Create()
		{
			if (!File.Exists(Project))
				File.WriteAllText(Project, "{\n    \"compilerOptions\": {\n        \"target\": \"ESNext\",\n        \"module\": \"ESNext\",\n        \"moduleResolution\": \"Bundler\",\n        \"lib\": [\"ESNext\"],\n        \"types\": [],\n        \"strict\": true,\n        \"noEmit\": true,\n        \"allowJs\": true,\n        \"checkJs\": false,\n        \"skipLibCheck\": true\n    }\n}\n");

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
			var text = new StringBuilder("// Written by the package JavaScript Engine whenever C# was compiled.\n\n").Append(Host);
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

			foreach (string one in all)
				foreach (string type in one.Split(new[] { "\n\n" }, StringSplitOptions.RemoveEmptyEntries))
					if (there.Add(type.Split('\n')[0])) // a type that two assemblies export
						text.Append('\n').Append(type).Append('\n');

			return text.ToString();
		}
	}
}
