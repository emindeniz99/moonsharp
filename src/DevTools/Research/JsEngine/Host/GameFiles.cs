using System;
using System.Collections.Generic;
using JsEngine;

// The scripts of a game by name, such as "items/index.ts": from a folder here, from an asset bundle or a download in a game. How it finds "./enemy" is what
// `"moduleResolution": "Bundler"` in tsconfig.json says: the file itself, then with .ts and .js behind it, then index.ts in a folder. "./enemy.js" can be enemy.ts.
sealed class GameFiles
{
	static readonly string[] s_Endings = { "", ".ts", ".js", "/index.ts", "/index.js" };
	readonly Dictionary<string, string> m_Texts;

	public GameFiles(Dictionary<string, string> texts) { m_Texts = texts; }

	// The ModuleLoader of a Runtime.
	public ModuleSource Load(string specifier, string referrer)
	{
		string name = Join(specifier, referrer);

		if (name == null)
			return null;

		foreach (string ending in s_Endings)
			if (m_Texts.ContainsKey(name + ending))
				return Source(name + ending);

		if (name.EndsWith(".js", StringComparison.Ordinal) && m_Texts.ContainsKey(name.Substring(0, name.Length - 3) + ".ts"))
			return Source(name.Substring(0, name.Length - 3) + ".ts");

		return null;
	}

	ModuleSource Source(string name) { return new ModuleSource { Name = name, Text = m_Texts[name], IsTypeScript = name.EndsWith(".ts", StringComparison.Ordinal) }; }

	// "../b" in "levels/one.ts" is "b". A name without a dot in front starts at the top. Null if it leaves the files.
	static string Join(string specifier, string referrer)
	{
		var parts = new List<string>();

		if (specifier.StartsWith("./", StringComparison.Ordinal) || specifier.StartsWith("../", StringComparison.Ordinal))
		{
			parts.AddRange(referrer.Split('/'));
			parts.RemoveAt(parts.Count - 1);
		}

		foreach (string part in specifier.Split('/'))
		{
			if (part == "..")
			{
				if (parts.Count == 0)
					return null;

				parts.RemoveAt(parts.Count - 1);
			}
			else if (part != "." && part.Length > 0)
			{
				parts.Add(part);
			}
		}

		return string.Join("/", parts);
	}
}
