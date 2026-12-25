using System;
using System.Collections.Generic;

namespace JsEngine
{
	// What a script gets as an Error.
	sealed class PartException : Exception
	{
		public PartException(string message) : base(message) { }
	}

	// The parts of a game in one engine. What it has begun with stays: a newer version of a part, and a part that needs one, are for the next engine.
	sealed class PartsOfEngine
	{
		readonly Runtime R;
		readonly JsParts m_Parts;
		readonly Originals m_Originals;
		readonly Func<string, string, ModuleSource> m_LoadBefore;
		readonly Func<string, int, bool> m_LaterBefore;
		readonly Dictionary<string, JsPart> m_Own = new Dictionary<string, JsPart>(); // by name: those that it has begun with
		readonly Dictionary<string, JsScripts> m_Files = new Dictionary<string, JsScripts>(); // by JsPart.File
		readonly Dictionary<string, JsPart> m_Modules = new Dictionary<string, JsPart>(); // whose module this is
		readonly Dictionary<string, JsDownload> m_OnTheWay = new Dictionary<string, JsDownload>(); // by what the import says
		readonly List<string> m_Offered = new List<string>(); // names of parts that need no import

		// Kinds whose bytes are files of JsScripts.
		public static bool IsKnown(string kind) { return IsImported(kind) || kind == "global" || kind == "scripts"; }

		static bool IsImported(string kind) { return kind == "module" || kind == "library"; }

		public static void Add(Runtime r, JsParts parts)
		{
			var own = r.GameParts as PartsOfEngine;

			if (own == null)
				r.GameParts = own = new PartsOfEngine(r, parts);
			else if (own.m_Parts != parts)
				throw new InvalidOperationException("This engine has the parts of another JsParts already");

			own.Offer();
		}

		PartsOfEngine(Runtime runtime, JsParts parts)
		{
			R = runtime;
			m_Parts = parts;
			m_Originals = Originals.Of(runtime);
			m_LoadBefore = R.ModuleLoader;
			m_LaterBefore = R.ImportLater;
			R.ModuleLoader = (specifier, referrer) =>
			{
				try { return Load(specifier, referrer); }
				catch (PartException e) { return new ModuleSource { Wrong = e.Message }; }
			};
			R.ImportLater = Later;
		}

		// What a script does not import.
		void Offer()
		{
			foreach (JsPart part in m_Parts.Installed)
			{
				Func<string, Func<byte[]>, JsLibrary> make;
				string name = part.Name;

				if (m_Offered.Contains(name))
					continue;

				if (part.Kind == "global")
				{
					JsPart own = Own(name);
					JsPackage.Global(name, () => TextOf(own)).Install(R);
				}
				else if (m_Parts.Kinds.TryGetValue(part.Kind, out make))
				{
					JsPart own = Own(name);
					make(name, () => m_Parts.Load(own) ?? throw Damaged(own)).Install(R);
				}
				else
					continue;

				m_Offered.Add(name);
			}
		}

		string TextOf(JsPart part)
		{
			JsScripts files = FilesOf(part);
			return files.Files[Main(files) ?? throw NoMain(part)];
		}

		// ---- which version ----

		// The part that this name means here, or null if it is not installed. With it come those that it needs, so that all of them are of one list.
		JsPart Own(string name)
		{
			JsPart own;

			if (m_Own.TryGetValue(name, out own) || (own = m_Parts.Find(name)) == null)
				return own;

			Dictionary<string, JsPart> all = m_Parts.Now.List.With(new[] { name });

			foreach (JsPart part in all.Values)
			{
				JsPart other;

				if (m_Own.TryGetValue(part.Name, out other) && other.File != part.File)
					throw new PartException(name + " " + own.Version + " needs " + part.Name + " " + part.Version + ", and this engine has begun with " + other.Version + ": it works in the next engine");
			}

			foreach (JsPart part in all.Values)
				m_Own[part.Name] = part;

			return own;
		}

		JsScripts FilesOf(JsPart part)
		{
			JsScripts files;

			if (!m_Files.TryGetValue(part.File, out files))
				m_Files.Add(part.File, files = JsScripts.Read(m_Parts.Load(part) ?? throw Damaged(part)));

			return files;
		}

		static Exception Damaged(JsPart part) { return new PartException("The part " + part.Name + " is damaged on this device. JsParts.Install gets it again, or await import(..)"); }

		static Exception NoMain(JsPart part) { return new PartException("The part " + part.Name + " has more than one file and none with the name main or index"); }

		static string Main(JsScripts files)
		{
			if (files.Files.Count == 1)
				foreach (string only in files.Files.Keys)
					return only;

			return Find(files, "main") ?? Find(files, "index");
		}

		static string Find(JsScripts files, string path)
		{
			foreach (string one in ModulePaths.For(path, ""))
				if (files.Files.ContainsKey(one))
					return one;

			return null;
		}

		// ---- import ----

		// level-2 and level-2/boss are both of the part level-2. path: what comes behind the name.
		string NameIn(string specifier, out string path)
		{
			path = "";

			for (int end = specifier.Length; end > 0; end = specifier.LastIndexOf('/', end - 1))
			{
				string name = specifier.Substring(0, end);

				if (!m_Own.ContainsKey(name) && (m_Parts.Now == null || !m_Parts.Now.List.Has(name)))
					continue;

				path = end < specifier.Length ? specifier.Substring(end + 1) : "";
				return name;
			}

			return null;
		}

		ModuleSource Load(string specifier, string referrer)
		{
			JsPart part;
			string path;

			if (specifier.StartsWith("./", StringComparison.Ordinal) || specifier.StartsWith("../", StringComparison.Ordinal))
			{
				if (!m_Modules.TryGetValue(referrer, out part))
					return Before(specifier, referrer);

				path = ModulePaths.Join(referrer.Substring(part.Name.Length + 1), specifier);
			}
			else
			{
				string name = NameIn(specifier, out path);

				if (name == null)
					return Before(specifier, referrer);

				if ((part = Own(name)) == null)
					throw new PartException("The part " + name + " is not installed: await import(\"" + name + "\") gets it, and import .. from cannot wait");

				if (!IsImported(part.Kind))
					return Before(specifier, referrer);
			}

			JsScripts files = FilesOf(part);
			string file = path.Length > 0 ? Find(files, path) : Main(files) ?? throw NoMain(part);

			if (file == null)
				return null;

			string module = part.Name + "/" + file;
			m_Modules[module] = part;
			return new ModuleSource { Name = module, Text = files.Files[file], IsTypeScript = Engine.IsTypeScript(file), Compiled = part.Kind == "library" ? m_Originals.PutInto : (Action<FunctionCode>)null };
		}

		ModuleSource Before(string specifier, string referrer) { return m_LoadBefore != null ? m_LoadBefore(specifier, referrer) : null; }

		// Stack[to] = the promise of an import whose part has to come first, or false.
		bool Later(string specifier, int to)
		{
			string path, name = NameIn(specifier, out path);

			// Before the first list nobody knows the names, so it is a part if the game has nothing with this name. A script that makes up names gets no more than some.
			if (name == null && m_Parts.Now == null && m_OnTheWay.Count < 100 && specifier.Length > 0 && specifier[0] != '.' && specifier[0] != '/' && Before(specifier, "") == null)
				name = specifier;

			if (name == null || IsReady(name))
				return m_LaterBefore != null && m_LaterBefore(specifier, to);

			JsDownload download;

			if (!m_OnTheWay.TryGetValue(specifier, out download))
				m_OnTheWay.Add(specifier, download = new JsDownload(R, specifier, d => m_Parts.Install(name, error =>
				{
					m_OnTheWay.Remove(specifier);

					if (error == null)
						d.Done("");
					else
						d.Fail(error.Message);
				})));

			return download.Import(to);
		}

		// Whether the loader has all that it needs, or cannot be helped by a download.
		bool IsReady(string name)
		{
			JsPart part;

			if (m_Own.ContainsKey(name))
				return true;

			if (!m_Parts.IsThere(name) || (part = m_Parts.Find(name)) == null)
				return false;

			if (!IsImported(part.Kind))
				return true;

			try
			{
				foreach (JsPart one in m_Parts.Now.List.With(new[] { name }).Values)
					if (IsImported(one.Kind))
						FilesOf(one);

				return true;
			}
			catch (PartException)
			{
				return false;
			}
		}
	}
}
