using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;

namespace JsEngine
{
	/// <summary>
	/// Script files with a version that come after the game is in the store: a part of <c>JsParts</c>, or in Unity <c>JsGame.Start(JsScripts.Read(bytes))</c>. How the bytes come to the
	/// player is up to the game. They have a hash, so a damaged download is found, and a signature if the game wants one, so nobody else can write them.
	/// </summary>
	public sealed class JsScripts
	{
		const int Magic = 0x3153534a, MagicWithBytecode = 0x3253534a; // JSS1, JSS2
		readonly Dictionary<string, string> m_Files = new Dictionary<string, string>();
		readonly Dictionary<string, JsSource> m_Bytecode = new Dictionary<string, JsSource>();

		/// <summary>The files by their path in the project, such as Assets/Scripts/enemy.ts, with their text. It need not be all files of the game.</summary>
		public JsScripts(string version, IEnumerable<KeyValuePair<string, string>> files)
		{
			Version = version ?? throw new ArgumentNullException(nameof(version));

			foreach (KeyValuePair<string, string> file in files ?? throw new ArgumentNullException(nameof(files)))
				m_Files[file.Key] = file.Value ?? throw new ArgumentException("no text for " + file.Key, nameof(files));

			InOrder(m_Files);
		}

		/// <summary>
		/// The same with bytecode (<see cref="CompiledScript.Save"/>), text or both for a file: then two of the list have its path as their name. A game takes the bytecode if its engine reads that version,
		/// and the text if not.
		/// </summary>
		public JsScripts(string version, IEnumerable<JsSource> files)
		{
			Version = version ?? throw new ArgumentNullException(nameof(version));

			foreach (JsSource file in files ?? throw new ArgumentNullException(nameof(files)))
				if (file.Code != null)
					m_Files[file.Name] = file.Code;
				else
					m_Bytecode[file.Name] = file;

			InOrder(m_Files);
			InOrder(m_Bytecode);
		}

		// By their paths. A SortedDictionary would be 25 KB of machine code with IL2CPP.
		static void InOrder<T>(Dictionary<string, T> files)
		{
			var all = new Dictionary<string, T>(files);
			var paths = new string[all.Count];
			all.Keys.CopyTo(paths, 0);
			Array.Sort(paths, string.CompareOrdinal);
			files.Clear();

			foreach (string path in paths)
				files.Add(path, all[path]);
		}

		/// <summary>What the game calls it. The package only keeps it.</summary>
		public string Version { get; }

		/// <summary>The text of each file by its path.</summary>
		public IReadOnlyDictionary<string, string> Files { get { return m_Files; } }

		/// <summary>The bytecode of the files that have some, by their path.</summary>
		public IReadOnlyDictionary<string, JsSource> Bytecode { get { return m_Bytecode; } }

		// What the engine is to load for a path, or null.
		internal JsSource Find(string path)
		{
			string text;
			JsSource source;
			m_Files.TryGetValue(path, out text);
			return m_Bytecode.TryGetValue(path, out source) && (text == null || Engine.CanLoad(source.Bytecode)) ? source : text != null ? new JsSource(path, text) : null;
		}

		/// <summary>For a server or a file. The same files give the same bytes. sign gets what a signature has to cover, and gives the signature.</summary>
		public byte[] ToBytes(Func<byte[], byte[]> sign = null)
		{
			byte[] content = Write(w =>
			{
				w.Write(Version);
				w.Write(m_Files.Count);

				foreach (KeyValuePair<string, string> file in m_Files)
				{
					w.Write(file.Key);
					w.Write(file.Value);
				}

				if (m_Bytecode.Count == 0)
					return;

				w.Write(m_Bytecode.Count);

				foreach (KeyValuePair<string, JsSource> file in m_Bytecode)
				{
					w.Write(file.Key);
					w.Write(file.Value.Bytecode.Length);
					w.Write(file.Value.Bytecode);
				}
			});
			byte[] signature = sign == null ? new byte[0] : sign(content);
			return Write(w =>
			{
				w.Write(m_Bytecode.Count == 0 ? Magic : MagicWithBytecode);
				w.Write(Hash(content));
				w.Write(signature.Length);
				w.Write(signature);
				w.Write(content);
			});
		}

		/// <summary>
		/// What <see cref="ToBytes"/> wrote. An InvalidDataException if a byte is wrong or missing. isSigned gets what was signed and the signature, and says whether it is
		/// yours; without it nobody looks at the signature. Nothing of the files is read before that.
		/// </summary>
		public static JsScripts Read(byte[] data, Func<byte[], byte[], bool> isSigned = null)
		{
			if (data == null)
				throw new ArgumentNullException(nameof(data));

			try
			{
				var r = new BinaryReader(new MemoryStream(data));

				int magic = r.ReadInt32();

				if (magic != Magic && magic != MagicWithBytecode)
					throw new InvalidDataException("these are no scripts of JsScripts.ToBytes");

				byte[] hash = r.ReadBytes(32);
				int length = r.ReadInt32();

				// ReadBytes makes the whole array before it reads, and one wrong bit here can ask for 2 GB.
				if (length < 0 || length > data.Length)
					throw new InvalidDataException("the scripts are damaged: their hash is another one");

				byte[] signature = r.ReadBytes(length), content = r.ReadBytes(data.Length);

				if (!Same(hash, Hash(content)))
					throw new InvalidDataException("the scripts are damaged: their hash is another one");

				if (isSigned != null && !IsSigned(content, signature, isSigned))
					throw new InvalidDataException("the signature of the scripts is wrong");

				r = new BinaryReader(new MemoryStream(content));
				string version = r.ReadString();
				var files = new List<JsSource>();

				for (int count = r.ReadInt32(); count > 0; count--)
				{
					string name = r.ReadString();
					files.Add(new JsSource(name, r.ReadString()));
				}

				for (int count = magic == Magic ? 0 : r.ReadInt32(); count > 0; count--)
				{
					string name = r.ReadString();
					length = r.ReadInt32();

					if (length < 0 || length > content.Length)
						throw new InvalidDataException("the scripts are damaged: something is missing");

					files.Add(new JsSource(name, r.ReadBytes(length)));
				}

				// The first bytes are not signed: they must not hide a part of the rest.
				if (r.BaseStream.Position != content.Length)
					throw new InvalidDataException("the scripts are damaged: there is something behind them");

				return new JsScripts(version, files);
			}
			catch (Exception e) when (e is IOException || e is FormatException)
			{
				throw new InvalidDataException("the scripts are damaged: something is missing");
			}
		}

		static bool IsSigned(byte[] content, byte[] signature, Func<byte[], byte[], bool> check)
		{
			try
			{
				return signature.Length > 0 && check(content, signature);
			}
			catch (Exception)
			{
				return false; // RSA.VerifyData of Unity has an IndexOutOfRangeException for a signature of zeros
			}
		}

		static byte[] Write(Action<BinaryWriter> write)
		{
			var stream = new MemoryStream();
			write(new BinaryWriter(stream));
			return stream.ToArray();
		}

		internal static byte[] Hash(byte[] content)
		{
			using (SHA256 sha = SHA256.Create())
				return sha.ComputeHash(content);
		}

		internal static bool Same(byte[] a, byte[] b)
		{
			if (a.Length != b.Length)
				return false;

			for (int k = 0; k < a.Length; k++)
				if (a[k] != b[k])
					return false;

			return true;
		}

		internal static bool IsOfPackage(string path) { return path.StartsWith("node_modules/", StringComparison.Ordinal); }

		/// <summary>Reads all files without running them. The first mistake in the syntax is a <see cref="JsException"/>.</summary>
		internal void Check(Runtime r) // of who only reads files
		{
			foreach (string path in m_Bytecode.Keys)
			{
				JsSource source = Find(path);
				string text, name;
				bool isTypeScript;

				if (source.Bytecode != null && source.Loader(r, source.Bytecode, path, new Module { Name = path }, out text, out isTypeScript, out name) == null && text == null)
					throw new JsException(r.ErrorFor(r.Error), default(JsValue), false, null);
			}

			foreach (KeyValuePair<string, string> file in m_Files)
			{
				// A file of a package can be one of CommonJS.
				if (file.Key.EndsWith(".d.ts", StringComparison.OrdinalIgnoreCase) || file.Key.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || IsOfPackage(file.Key) || Find(file.Key).Bytecode != null)
					continue;

				try
				{
					r.CodeOf(file.Value, Engine.IsTypeScript(file.Key), file.Key, new Module { Name = file.Key });
				}
				catch (JsError e)
				{
					throw new JsException(e, default(JsValue), false, null);
				}
			}
		}
	}
}
