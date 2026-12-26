using System.Collections.Generic;

namespace JsEngine
{
	// What `import .. from "./enemy"` may mean, for the importer and for the game.
	static class ModulePaths
	{
		static readonly string[] s_Endings = { ".ts", ".tsx", ".mts", ".js", ".jsx", ".mjs" };

		// The paths to try, in this order. A specifier without a point at its start is a path in the project. As tools for TypeScript do it, ./enemy.js can be enemy.ts.
		public static List<string> For(string specifier, string importer)
		{
			string path = specifier.StartsWith("./") || specifier.StartsWith("../") ? Join(importer, specifier) : specifier;
			var all = new List<string> { path };

			if (path.EndsWith(".js"))
			{
				all.Add(path.Substring(0, path.Length - 3) + ".ts");
				all.Add(path.Substring(0, path.Length - 3) + ".tsx");
			}
			else if (path.EndsWith(".jsx"))
				all.Add(path.Substring(0, path.Length - 4) + ".tsx");
			else if (path.EndsWith(".mjs"))
				all.Add(path.Substring(0, path.Length - 4) + ".mts");

			foreach (string ending in s_Endings)
				all.Add(path + ending);

			foreach (string ending in s_Endings)
				all.Add(path + "/index" + ending);

			return all;
		}

		// What a specifier with a point at its start means in the file importer.
		public static string Join(string importer, string specifier)
		{
			var parts = new List<string>(importer.Split('/'));
			parts.RemoveAt(parts.Count - 1);

			foreach (string part in specifier.Split('/'))
			{
				if (part == ".." && parts.Count > 0 && parts[parts.Count - 1] != "..")
					parts.RemoveAt(parts.Count - 1);
				else if (part != ".")
					parts.Add(part);
			}

			return string.Join("/", parts);
		}
	}
}
