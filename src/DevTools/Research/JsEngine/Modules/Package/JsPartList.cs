using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace JsEngine
{
	/// <summary>A part of a game that comes after the app: a line of a <see cref="JsPartList"/>.</summary>
	public sealed class JsPart
	{
		internal JsPart(string name, string version, string kind, int size, string file, Version engine, string[] needs)
		{
			Name = name;
			Version = version;
			Kind = kind;
			Size = size;
			File = file;
			Engine = engine;
			Needs = needs;
		}

		/// <summary>What scripts import, such as level-2.</summary>
		public string Name { get; }
		/// <summary>What you call it. The engine only shows it.</summary>
		public string Version { get; }
		/// <summary>module, library, global, scripts, or one of <see cref="JsParts.Kinds"/>.</summary>
		public string Kind { get; }
		/// <summary>The bytes to download.</summary>
		public int Size { get; }
		/// <summary>Its name on the server and on the device: the SHA-256 of its bytes.</summary>
		public string File { get; }
		/// <summary>The oldest <see cref="JsEngine.Engine.Version"/> that can run it.</summary>
		public Version Engine { get; }
		/// <summary>The names of other parts that are installed with it.</summary>
		public IReadOnlyList<string> Needs { get; }
	}

	/// <summary>
	/// The parts of a game that belong together, with a number that goes up. You make it on your machine, <see cref="ToFiles"/> gives what goes on the server, and <see cref="JsParts"/> reads it in the game.
	/// </summary>
	public sealed class JsPartList
	{
		/// <summary>The name of the list on the server.</summary>
		public const string FileName = "parts.list";

		readonly List<JsPart> m_Parts = new List<JsPart>();
		readonly Dictionary<string, byte[]> m_Files = new Dictionary<string, byte[]>(); // not in a list that was read

		/// <param name="app">For which app, and which version of what its C# offers to scripts: "tower-game 1". An app takes no list with another text here.</param>
		/// <param name="number">Higher than that of each list before. An app takes no lower one.</param>
		public JsPartList(string app, int number)
		{
			App = app ?? throw new ArgumentNullException(nameof(app));
			Number = number > 0 ? number : throw new ArgumentOutOfRangeException(nameof(number), "the first list has the number 1");
		}

		/// <summary>For which app it is.</summary>
		public string App { get; }

		/// <summary>The higher one is the newer one.</summary>
		public int Number { get; }

		/// <summary>All parts, also those for other versions of the engine.</summary>
		public IReadOnlyList<JsPart> Parts { get { return m_Parts; } }

		/// <summary>Adds scripts. One file, or one with the name main or index, is what an import of the part gives.</summary>
		/// <param name="name">What scripts import, such as level-2.</param>
		/// <param name="files">Its files, by their path in the part, and its version.</param>
		/// <param name="kind">module: scripts of yours. library: one of npm, which works on when a script changes Array.prototype. global: a library that is there without an import, by the name of the part.
		/// scripts: for <c>JsGame.Start</c> of the Unity package.</param>
		/// <param name="needs">Names of parts in this list that have to be there too.</param>
		/// <param name="engine">The oldest version of the engine that can run it, such as 0.2. A list can have a part more than once, for older engines too.</param>
		public void Add(string name, JsScripts files, string kind = "module", string[] needs = null, string engine = "0.0")
		{
			if (files == null)
				throw new ArgumentNullException(nameof(files));

			Add(name, files.Version, files.ToBytes(), kind, needs, engine);
		}

		/// <summary>Adds a part of another kind, whose bytes only the game knows: <see cref="JsParts.Kinds"/>.</summary>
		public void Add(string name, string version, byte[] bytes, string kind, string[] needs = null, string engine = "0.0")
		{
			if (bytes == null)
				throw new ArgumentNullException(nameof(bytes));

			Version oldest;

			if (!System.Version.TryParse(engine, out oldest))
				throw new ArgumentException("the version of the engine is like 0.2 or 0.2.1, not " + engine, nameof(engine));

			var part = new JsPart(name, version, kind, bytes.Length, NameOf(bytes), oldest, needs ?? new string[0]);
			string wrong = Wrong(part);

			if (wrong != null)
				throw new ArgumentException(wrong);

			m_Parts.Add(part);
			m_Files[part.File] = bytes;
		}

		/// <summary>
		/// What goes on the server, by file name. Upload <see cref="FileName"/> last, and leave the older files there: they never change, and players with an older list ask for them. sign gets what a
		/// signature has to cover, and gives the signature.
		/// </summary>
		public Dictionary<string, byte[]> ToFiles(Func<byte[], byte[]> sign)
		{
			if (sign == null)
				throw new ArgumentNullException(nameof(sign));

			foreach (JsPart part in m_Parts)
				foreach (string name in part.Needs)
					if (!m_Parts.Exists(p => p.Name == name))
						throw new InvalidOperationException(part.Name + " needs " + name + ", which is not in the list");

			var text = new StringBuilder("app " + App + "\n");

			foreach (JsPart p in m_Parts)
			{
				text.Append("part ").Append(p.Name).Append(' ').Append(p.Version).Append(' ').Append(p.Kind).Append(' ').Append(p.Size.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(p.File).Append(' ').Append(p.Engine);

				foreach (string name in p.Needs)
					text.Append(' ').Append(name);

				text.Append('\n');
			}

			return new Dictionary<string, byte[]>(m_Files)
			{
				{ FileName, new JsScripts(Number.ToString(CultureInfo.InvariantCulture), new Dictionary<string, string> { { "parts", text.ToString() } }).ToBytes(sign) }
			};
		}

		// ---- reading ----

		// An InvalidDataException if something is wrong with it. Nothing of it is read before the signature is right.
		internal static JsPartList Read(byte[] data, Func<byte[], byte[], bool> isSigned)
		{
			JsScripts envelope = JsScripts.Read(data, isSigned);
			string text;
			int number;

			if (!envelope.Files.TryGetValue("parts", out text) || !int.TryParse(envelope.Version, NumberStyles.None, CultureInfo.InvariantCulture, out number) || number < 1 || !text.StartsWith("app ", StringComparison.Ordinal))
				throw new InvalidDataException("this is no list of parts");

			string[] lines = text.Split('\n');
			var list = new JsPartList(lines[0].Substring(4), number);

			for (int k = 1; k < lines.Length; k++)
			{
				// For later versions: what an app of today may leave out. Any other line that it does not know is for a newer one.
				if (lines[k].Length == 0 || lines[k].StartsWith("x-", StringComparison.Ordinal))
					continue;

				string[] words = lines[k].Split(' ');
				int size;
				Version engine;

				if (words.Length < 7 || words[0] != "part" || !int.TryParse(words[4], NumberStyles.None, CultureInfo.InvariantCulture, out size) || !System.Version.TryParse(words[6], out engine))
					throw new InvalidDataException("the list of parts has a line that this version of the engine does not know: " + lines[k]);

				var needs = new string[words.Length - 7];
				Array.Copy(words, 7, needs, 0, needs.Length);
				var part = new JsPart(words[1], words[2], words[3], size, words[5], engine, needs);
				string wrong = list.Wrong(part);

				if (wrong != null)
					throw new InvalidDataException("the list of parts is wrong: " + wrong);

				list.m_Parts.Add(part);
			}

			return list;
		}

		// The rules for the words of a line, whoever writes it.
		string Wrong(JsPart part)
		{
			if (!IsWord(part.Name) || part.Name[0] == '.' || part.Name[0] == '/')
				return "a part has a name like level-2 or @tower/shop, without spaces";

			if (!IsWord(part.Version) || !IsWord(part.Kind) || !Array.TrueForAll((string[])part.Needs, IsWord))
				return "the version, the kind and the needs of " + part.Name + " are words without spaces";

			if (!IsHash(part.File))
				return "the file of " + part.Name + " is no hash";

			return m_Parts.Exists(p => p.Name == part.Name && p.Engine == part.Engine) ? part.Name + " is there twice for one version of the engine" : null;
		}

		static bool IsWord(string s) { return !string.IsNullOrEmpty(s) && s.Length <= 200 && Array.TrueForAll(s.ToCharArray(), c => c > ' ' && c < 127); }

		// It becomes the name of a file.
		static bool IsHash(string s) { return s.Length == 64 && Array.TrueForAll(s.ToCharArray(), c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f'); }

		internal static string NameOf(byte[] bytes)
		{
			var text = new StringBuilder(64);

			foreach (byte b in JsScripts.Hash(bytes))
				text.Append(b.ToString("x2"));

			return text.ToString();
		}

		internal bool Has(string name) { return m_Parts.Exists(p => p.Name == name); }

		// The one for this engine: of several the one for the newest that is not newer than this. An InvalidDataException if there is none.
		JsPart Find(string name)
		{
			JsPart found = null;
			Version engine = Engine.Version;

			foreach (JsPart p in m_Parts)
				if (p.Name == name && p.Engine <= engine && (found == null || p.Engine > found.Engine))
					found = p;

			return found ?? throw new InvalidDataException(Has(name) ? "the part " + name + " needs a newer engine than " + engine + ": the player needs a newer version of the app" : "there is no part " + name + " in list " + Number);
		}

		// These parts and all that they need.
		internal Dictionary<string, JsPart> With(IEnumerable<string> names)
		{
			var all = new Dictionary<string, JsPart>();
			var open = new List<string>(names);

			for (int k = 0; k < open.Count; k++)
			{
				string name = open[k];

				if (all.ContainsKey(name))
					continue;

				JsPart part = Find(name);
				all.Add(name, part);

				foreach (string other in part.Needs)
					open.Add(other);
			}

			return all;
		}

		// Those that this engine can run.
		internal List<JsPart> ForThisEngine()
		{
			var all = new List<JsPart>();

			foreach (JsPart p in m_Parts)
				if (p.Engine <= Engine.Version && Find(p.Name) == p)
					all.Add(p);

			return all;
		}
	}
}
