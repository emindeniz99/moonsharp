using System;
using System.Collections.Generic;
using System.Text;

namespace JsEngine
{
	// The package.json of a folder.
	sealed class Package
	{
		public string Folder, Name, Main, Module, Type; // null: it does not say
		public Value Exports, Imports;
		public string Mistake;
	}

	// Which file a specifier means, by the rules of Node.js 24 ("Resolution Algorithm Specification" in its page on ES modules, and its page on CommonJS). What is taken here
	// and not there is what bundlers take: `import` finds "./a" and folders too, and TypeScript for .js; "module" of a package.json counts if "main" gives nothing.
	sealed class PackageFiles
	{
		static readonly string[] s_InPackages = { ".js", ".json", ".cjs", ".mjs", ".ts", ".tsx", ".mts", ".jsx" }, s_Outside = { ".ts", ".tsx", ".mts", ".js", ".jsx", ".mjs", ".cjs", ".json" };
		const string BuiltIn = " assert async_hooks buffer child_process cluster console constants crypto dgram diagnostics_channel dns domain events fs http http2 https inspector module net os path perf_hooks "
			+ "process punycode querystring readline repl stream string_decoder sys timers tls trace_events tty url util v8 vm wasi worker_threads zlib ";

		const int MostDeep = 100; // conditions in conditions
		const int MostLong = 4096; // characters of a path: beyond that no system has a file, and to look in each folder above it takes the square of that

		readonly Runtime m_Runtime;
		readonly Func<string, bool> m_Exists;
		public readonly Func<string, string> Read;
		readonly List<string> m_Conditions;
		readonly Dictionary<string, Package> m_Packages = new Dictionary<string, Package>(); // by folder
		bool m_IsRequire;

		/// <summary>Why the last Find gave null, or null if there is nothing to say but that.</summary>
		public string Mistake;

		public PackageFiles(Runtime runtime, Func<string, bool> exists, Func<string, string> read, IEnumerable<string> conditions)
		{
			m_Runtime = runtime;
			m_Exists = exists;
			Read = read;
			m_Conditions = new List<string>(conditions);
		}

		// ---- paths ----

		public static string FolderOf(string path)
		{
			int at = path.LastIndexOf('/');
			return at < 0 ? "" : path.Substring(0, Math.Max(at, path[0] == '/' && at == 0 ? 1 : 0));
		}

		// "a/../b" is "b". Null if it leaves the top.
		static string Join(string folder, string path)
		{
			var parts = new List<string>();
			string all = path.StartsWith("/", StringComparison.Ordinal) || folder.Length == 0 ? path : folder + "/" + path;
			bool isRooted = all.StartsWith("/", StringComparison.Ordinal);

			foreach (string part in all.Split('/'))
			{
				if (part == ".." && (parts.Count == 0 || parts[parts.Count - 1] == ".."))
				{
					if (isRooted)
						continue;

					parts.Add(part); // the names of the host can begin so
				}
				else if (part == "..")
					parts.RemoveAt(parts.Count - 1);
				else if (part != "." && part.Length > 0)
					parts.Add(part);
			}

			return (isRooted ? "/" : "") + string.Join("/", parts);
		}

		static bool IsIn(string path, string folder) { return path.StartsWith(folder + "/", StringComparison.Ordinal) || path.IndexOf("/" + folder + "/", StringComparison.Ordinal) >= 0; }

		public static bool IsInPackages(string path) { return IsIn(path, "node_modules"); }

		// ---- package.json ----

		Package At(string folder)
		{
			Package p;

			if (folder.Length > MostLong)
				return null;

			if (m_Packages.TryGetValue(folder, out p))
			{
				Mistake = p.Mistake ?? Mistake;
				return p;
			}

			string path = folder.Length == 0 ? "package.json" : folder == "/" ? "/package.json" : folder + "/package.json";

			if (!m_Exists(path))
				return null;

			int own;
			p = new Package { Folder = folder, Exports = Value.Undefined, Imports = Value.Undefined };
			string json = Read(path).TrimStart('\ufeff');

			if (!m_Runtime.Reserve(6, out own) || !m_Runtime.ReadJson(json, own))
			{
				if (m_Runtime.IsStopped)
				{
					Mistake = "stopped"; // Load asks IsStopped
					return p;
				}

				m_Packages[folder] = p;
				Mistake = p.Mistake = "Invalid package config " + path + ": it is no JSON";
				return p;
			}

			var o = m_Runtime.Stack[own].Object as PlainObject;

			m_Packages[folder] = p;

			if (o == null)
			{
				Mistake = p.Mistake = "Invalid package config " + path + ": it is no object";
				return p;
			}

			for (int k = 0; k < o.Shape.Count; k++)
			{
				Value v = o.Slot(k);
				string text = v.IsText ? m_Runtime.TextOf(v) : null;

				switch (o.Shape.KeyOf(k).Text)
				{
					case "name": p.Name = text; break;
					case "main": p.Main = text; break;
					case "module": p.Module = text; break;
					case "type": p.Type = text; break;
					case "exports": p.Exports = v.IsText || v.HasProperties ? v : Value.Undefined; break;
					case "imports": p.Imports = v.HasProperties ? v : Value.Undefined; break;
				}
			}

			return p;
		}

		// The package that a file belongs to, or null.
		public Package Around(string file)
		{
			for (string folder = file.Length > MostLong ? "" : file; folder.Length > 0 && folder != "/";)
			{
				folder = FolderOf(folder);

				if (folder == "node_modules" || folder.EndsWith("/node_modules", StringComparison.Ordinal))
					return null;

				Package p = At(folder);

				if (p != null)
					return p;
			}

			return null;
		}

		// ---- files and folders ----

		string FileAt(string path)
		{
			if (path.Length == 0 || path.EndsWith("/", StringComparison.Ordinal))
				return null;

			if (m_Exists(path))
				return path;

			bool isInPackages = IsInPackages(path);

			// TypeScript is written with the names that its files would get.
			if (!isInPackages)
			{
				string other = path.EndsWith(".js", StringComparison.Ordinal) ? path.Substring(0, path.Length - 3) + ".ts" : path.EndsWith(".mjs", StringComparison.Ordinal) ? path.Substring(0, path.Length - 4) + ".mts"
					: path.EndsWith(".jsx", StringComparison.Ordinal) ? path.Substring(0, path.Length - 4) + ".tsx" : null;

				if (other != null && m_Exists(other))
					return other;

				if (other != null && other.EndsWith(".ts", StringComparison.Ordinal) && m_Exists(other + "x"))
					return other + "x";
			}

			foreach (string ending in isInPackages ? s_InPackages : s_Outside)
				if (m_Exists(path + ending))
					return path + ending;

			return null;
		}

		string IndexOf(string folder) { return FileAt(folder.Length == 0 ? "index" : folder + "/index"); }

		// What a folder stands for: "main" of its package.json, then "module", then index.
		string FolderAt(string folder)
		{
			Package p = At(folder);
			string found = null;

			if (p != null)
				found = MainAt(p, p.Main) ?? MainAt(p, p.Module);

			return found ?? IndexOf(folder);
		}

		string MainAt(Package p, string main)
		{
			if (string.IsNullOrEmpty(main))
				return null;

			string path = Join(p.Folder, "./" + main);
			return FileAt(path) ?? (path == p.Folder ? null : IndexOf(path));
		}

		// ---- specifiers ----

		// The path of the file, or null. isRequire: require(), whose packages can have other files than for import.
		public string Find(string specifier, string importer, bool isRequire)
		{
			m_IsRequire = isRequire;
			Mistake = null;
			string found = Find(specifier, importer);
			return Mistake == null ? found : null;
		}

		string Find(string specifier, string importer)
		{
			string folder = FolderOf(importer);

			if (specifier.StartsWith("./", StringComparison.Ordinal) || specifier.StartsWith("../", StringComparison.Ordinal) || specifier.StartsWith("/", StringComparison.Ordinal) || specifier == "." || specifier == "..")
			{
				string path = Join(folder, specifier);
				bool isFolder = specifier.EndsWith("/", StringComparison.Ordinal) || specifier.EndsWith("/.", StringComparison.Ordinal) || specifier.EndsWith("..", StringComparison.Ordinal) || specifier == ".";
				return (isFolder ? null : FileAt(path)) ?? FolderAt(path);
			}

			if (specifier.StartsWith("#", StringComparison.Ordinal))
				return FindInternal(specifier, importer);

			if (specifier.StartsWith("node:", StringComparison.Ordinal))
				return Say("'" + specifier + "' is a part of Node.js, which is not here" + From(importer));

			// a, a/b, @a/b and @a/b/c
			int slash = specifier.IndexOf('/'), end = slash;

			if (specifier.StartsWith("@", StringComparison.Ordinal))
				end = slash < 0 ? -2 : specifier.IndexOf('/', slash + 1);

			string name = end >= 0 ? specifier.Substring(0, end) : specifier, rest = end >= 0 ? specifier.Substring(end) : "";

			if (end == -2 || name.Length == 0 || name[0] == '.' || name.IndexOf('\\') >= 0 || name.IndexOf('%') >= 0)
				return Say("Invalid module \"" + specifier + "\" is not a valid package name" + From(importer));

			Package own = Around(importer);

			if (own != null && !own.Exports.IsUndefined && own.Name == name)
				return FromExports(own, rest, importer);

			for (; ; )
			{
				if (folder != "node_modules" && !folder.EndsWith("/node_modules", StringComparison.Ordinal))
				{
					string at = (folder.Length == 0 ? "" : folder == "/" ? "/" : folder + "/") + "node_modules/" + name;
					Package p = At(at);

					if (Mistake != null)
						return null;

					if (p != null && !p.Exports.IsUndefined)
						return FromExports(p, rest, importer);

					string path = Join(at, "." + rest), found = (rest.EndsWith("/", StringComparison.Ordinal) ? null : FileAt(path)) ?? FolderAt(path);

					if (found != null)
						return found;
				}

				if (folder.Length == 0 || folder == "/")
					break;

				folder = FolderOf(folder);
			}

			if (BuiltIn.IndexOf(" " + name + " ", StringComparison.Ordinal) >= 0)
				return Say("Cannot find package '" + name + "'" + From(importer) + ". It is a part of Node.js, which is not here");

			return null;
		}

		string Say(string mistake)
		{
			Mistake = Mistake ?? mistake;
			return null;
		}

		static string From(string importer) { return importer.Length == 0 ? "" : " imported from " + importer; }
		static string FileOf(Package p) { return (p.Folder.Length == 0 ? "" : p.Folder + "/") + "package.json"; }

		// ---- "exports" and "imports" ----

		// How a target ended when it is no path.
		// None: no condition holds. Refused: it is null. Wrong: no right target, so the next one of a list counts. Failed: that is the end. Both have a Mistake.
		enum Outcome : byte { Found, None, Refused, Wrong, Failed }

		string FromExports(Package p, string rest, string importer)
		{
			string key = "." + rest, path = null;
			var all = p.Exports.Object as PlainObject;
			bool hasPaths = false, hasOthers = false;

			for (int k = 0; !p.Exports.IsText && all != null && k < all.Shape.Count; k++)
				if (all.Shape.KeyOf(k).Text.StartsWith(".", StringComparison.Ordinal))
					hasPaths = true;
				else
					hasOthers = true;

			if (hasPaths && hasOthers)
				return Say("Invalid package config " + FileOf(p) + ": \"exports\" cannot contain some keys starting with '.' and some not");

			Outcome outcome = hasPaths ? Match(p, all, key, false, importer, out path) : key == "." ? Target(p, p.Exports, null, key, false, importer, out path) : Outcome.None;

			if (outcome >= Outcome.Wrong)
				return null;

			if (outcome != Outcome.Found)
				return Say(key == "." ? "No \"exports\" main defined in " + FileOf(p) + From(importer) : "Package subpath '" + key + "' is not defined by \"exports\" in " + FileOf(p) + From(importer));

			return Existing(path, importer);
		}

		// "exports" names a file exactly.
		string Existing(string path, string importer)
		{
			return m_Exists(path) ? path : Say("Cannot find module '" + path + "'" + From(importer));
		}

		// #name: "imports" of the package that the importer is in.
		string FindInternal(string specifier, string importer)
		{
			Package p = Around(importer);
			string path = null;
			var all = p != null ? p.Imports.Object as PlainObject : null;

			if (specifier == "#" || specifier.EndsWith("/", StringComparison.Ordinal))
				return Say("Invalid module \"" + specifier + "\" is not a valid internal imports specifier name" + From(importer));

			Outcome outcome = all == null || p.Imports.IsText ? Outcome.None : Match(p, all, specifier, true, importer, out path);

			if (outcome >= Outcome.Wrong)
				return null;

			if (outcome != Outcome.Found)
				return Say("Package import specifier \"" + specifier + "\" is not defined" + (p != null ? " in package " + FileOf(p) : "") + From(importer));

			return path;
		}

		// The entry for a key: the same, or the pattern with the longest part before its *.
		Outcome Match(Package p, PlainObject all, string key, bool isImports, string importer, out string path)
		{
			int best = -1, longest = -1;
			string bestKey = "";
			path = null;

			for (int k = 0; k < all.Shape.Count; k++)
			{
				string one = all.Shape.KeyOf(k).Text;
				int star = one.IndexOf('*');

				if (star < 0)
				{
					if (one == key && !key.EndsWith("/", StringComparison.Ordinal))
						return Target(p, all.Slot(k), null, key, isImports, importer, out path);

					continue;
				}

				if (one.IndexOf('*', star + 1) >= 0 || key.Length < one.Length || !key.StartsWith(one.Substring(0, star), StringComparison.Ordinal) || !key.EndsWith(one.Substring(star + 1), StringComparison.Ordinal))
					continue;

				if (star > longest || star == longest && one.Length > bestKey.Length)
				{
					best = k;
					longest = star;
					bestKey = one;
				}
			}

			return best < 0 ? Outcome.None : Target(p, all.Slot(best), key.Substring(longest, key.Length - bestKey.Length + 1), key, isImports, importer, out path);
		}

		// match: what stands for the *, or null.
		Outcome Target(Package p, Value target, string match, string key, bool isImports, string importer, out string path, int depth = 0)
		{
			path = null;

			if (target.IsText)
			{
				string text = m_Runtime.TextOf(target), whole = match == null ? text : m_Runtime.RoomForText((long)text.Length * (match.Length + 1)) ? text.Replace("*", match) : null;

				if (whole == null)
					return Failed("out of memory");

				if (!text.StartsWith("./", StringComparison.Ordinal))
				{
					// "#dep": "other-package"
					if (isImports && !text.StartsWith("../", StringComparison.Ordinal) && !text.StartsWith("/", StringComparison.Ordinal) && text.IndexOf(':') < 0)
					{
						if (text.Length == 0 || text[0] == '.')
							return Failed("Invalid module \"" + whole + "\" is not a valid package name" + From(FileOf(p)));

						path = text[0] == '#' ? null : Find(whole, FileOf(p));
						return path != null ? Outcome.Found : Failed("Cannot find package '" + whole + "' imported from " + FileOf(p));
					}

					return WrongTarget(p, text, key, isImports, importer);
				}

				if (HasBadPart(text.Substring(2)))
					return WrongTarget(p, text, key, isImports, importer);

				if (match != null && HasBadPart(match))
					return Failed("Invalid module \"" + key + "\" request is not a valid match in pattern" + From(importer));

				path = Join(p.Folder, whole);

				if (isImports)
					path = Existing(path, importer);

				return path != null ? Outcome.Found : Outcome.Failed;
			}

			if (target.IsNullish)
				return Outcome.Refused;

			// The stack of a phone has 1 MB, and nothing catches its end.
			if (depth > MostDeep)
				return Failed("Invalid package config " + FileOf(p) + ": \"" + (isImports ? "imports" : "exports") + "\" is too deep");

			var list = target.Object as JsArray;

			if (list != null)
			{
				Outcome last = Outcome.Refused;
				string mistake = null;

				for (int k = 0; k < list.Length; k++)
				{
					Outcome one = Target(p, list.Items[k], match, key, isImports, importer, out path, depth + 1);

					if (one == Outcome.Found || one == Outcome.Failed)
						return one;

					if (one == Outcome.Wrong)
						mistake = Mistake;

					if (one != Outcome.None)
						last = one;

					Mistake = null;
				}

				Mistake = last == Outcome.Wrong ? mistake : null;
				return list.Length == 0 ? Outcome.Refused : last;
			}

			var all = target.Object as PlainObject;

			if (all == null)
				return WrongTarget(p, m_Runtime.TextOf(target), key, isImports, importer);

			for (int k = 0; k < all.Shape.Count; k++)
				if (Holds(all.Shape.KeyOf(k).Text))
				{
					Outcome one = Target(p, all.Slot(k), match, key, isImports, importer, out path, depth + 1);

					if (one != Outcome.None)
						return one;
				}

			return Outcome.None;
		}

		bool Holds(string condition) { return condition == "default" || condition == "module-sync" || condition == (m_IsRequire ? "require" : "import") || m_Conditions.Contains(condition); }

		Outcome Failed(string mistake)
		{
			Say(mistake);
			return Outcome.Failed;
		}

		Outcome WrongTarget(Package p, string target, string key, bool isImports, string importer)
		{
			Say("Invalid \"" + (isImports ? "imports" : "exports") + "\" target \"" + target + "\" defined " + (key == "." ? "for '.' " : "for '" + key + "' ") + "in the package config " + FileOf(p) + From(importer));
			return Outcome.Wrong;
		}

		// Nothing in "exports" can point out of the package, or to the packages in it.
		static bool HasBadPart(string path)
		{
			foreach (string part in path.Replace("%2e", ".").Replace("%2E", ".").Split('/', '\\'))
				if (part == "." || part == ".." || string.Equals(part, "node_modules", StringComparison.OrdinalIgnoreCase))
					return true;

			return false;
		}
	}
}
