using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace JsEngine
{
	/// <summary>
	/// Compiled scripts between two starts of a game: a text is compiled once, and later starts read what was kept, for <see cref="EngineOptions.Cache"/>. What is not there, of another build or damaged is
	/// compiled again, and nobody notices but <see cref="Compiled"/>. A script does the same as from its text. Several engines can have one, on several threads.
	/// Who can write where it keeps them can change what the scripts do: see <see cref="WithKey"/>.
	/// </summary>
	public sealed class JsCache
	{
		internal readonly CodeCache Code;
		readonly Store m_Store;

		/// <summary>One that keeps its files where you like. Both functions are called on several threads. What they throw counts as a file that is not there.</summary>
		/// <param name="build">Another text for each build of the game, such as Unity's Application.buildGUID: an engine may only read what the same build wrote.</param>
		/// <param name="read">Gives what was written under a name of up to 50 letters, digits and hyphens, or null.</param>
		/// <param name="write">Keeps the bytes under a name. One that is cut off in the middle is found when it is read.</param>
		public JsCache(string build, Func<string, byte[]> read, Action<string, byte[]> write)
		{
			if (string.IsNullOrEmpty(build))
				throw new ArgumentException("it must be another one for each build of the game", nameof(build));

			Code = m_Store = new Store
			{
				Build = build, Read = read ?? throw new ArgumentNullException(nameof(read)), Write = write ?? throw new ArgumentNullException(nameof(write)),
				Prefix = Bytecode.Version + "-" + Store.Hash(build, 0).ToString("x16") + "-"
			};
		}

		/// <summary>One with files in a folder that belongs to it alone, such as one in Unity's Application.persistentDataPath. Files that no start has used for the longest time go when all have more than mostBytes.</summary>
		public static JsCache InFolder(string folder, string build, long mostBytes = 32 << 20)
		{
			var files = new Folder { Path = folder ?? throw new ArgumentNullException(nameof(folder)), Most = mostBytes };
			return new JsCache(build, files.Read, files.Write);
		}

		/// <summary>
		/// The same, whose files also have a hash made with this key (HMAC-SHA256): without the key nobody can change them. A key that is in the game keeps out a tool that swaps files, and not somebody who
		/// takes the game apart; one from your server or from the keystore of the phone does more.
		/// </summary>
		public JsCache WithKey(byte[] key)
		{
			if (key == null || key.Length == 0)
				throw new ArgumentException("no key", nameof(key));

			var seal = new Seal { Key = (byte[])key.Clone(), Inner = m_Store };
			return new JsCache(m_Store.Build, seal.Read, seal.Write);
		}

		/// <summary>How many scripts came from it, for a look at whether it works.</summary>
		public int Loaded { get { return m_Store.Loaded; } }

		/// <summary>How many were compiled because it did not have them. Short ones, and those with a call of <c>eval</c> by its name, are always compiled and do not count.</summary>
		public int Compiled { get { return m_Store.Compiled; } }

		/// <summary>What the last file that could not be read or written threw, or null.</summary>
		public Exception LastError { get { return m_Store.LastError; } }

		/// <summary>
		/// Writes now what is still to be written, on this thread. <see cref="Engine.Tick"/> does it on another thread, after the scripts have started; only a program without Tick needs this. It compiles
		/// each of these scripts a second time.
		/// </summary>
		public void Write() { m_Store.WriteAll(); }

		sealed class Script
		{
			public string Key, Text;
			public bool IsTypeScript, IsModule, HasBigIntegers;
			public string[] Parameters;
			public Runtime Jsx; // has its settings, else null
		}

		// With hashes that a file has inside, damage is found; that it is the file of this text says the text, which it has too.
		sealed class Store : CodeCache
		{
			public string Build, Prefix;
			public Func<string, byte[]> Read;
			public Action<string, byte[]> Write;
			public int Loaded, Compiled;
			public Exception LastError;
			readonly List<Script> m_Waiting = new List<Script>();
			readonly HashSet<string> m_Known = new HashSet<string>(); // those that wait and those that were written
			volatile bool m_IsWriting;

			// Not against somebody who looks for two texts with the same one: the texts are compared.
			public static ulong Hash(string text, ulong hash)
			{
				const ulong odd = 0x9E3779B97F4A7C15;
				hash ^= (ulong)text.Length * odd;
				ReadOnlySpan<byte> letters = MemoryMarshal.AsBytes(text.AsSpan());
				int k = 0;

				for (; k + 4 <= text.Length; k += 4)
				{
					hash = (hash ^ BinaryPrimitives.ReadUInt64LittleEndian(letters.Slice(2 * k))) * odd;
					hash ^= hash >> 32;
				}

				for (; k < text.Length; k++)
				{
					hash = (hash ^ text[k]) * odd;
					hash ^= hash >> 32;
				}

				return hash;
			}

			public override JsFunction Find(Runtime r, string text, bool isTypeScript, string name, Module into, string[] parameters, string form, Action<FunctionCode> seen, out object wanted)
			{
				string key = Prefix + Hash(text, form != null ? Hash(form, 1) : 0).ToString("x16") + (into != null ? "-m" : parameters != null ? "-c" : "-s") + (isTypeScript ? "t" : "");
				byte[] bytes = null;
				wanted = null;

				try { bytes = Read(key); }
				catch (Exception e) { LastError = e; }

				// Only a name: a script that cannot be kept.
				if (bytes != null && bytes.Length == 0)
					return null;

				JsFunction f = bytes != null ? r.LoadKept(bytes, text, isTypeScript, name, into, parameters != null, seen) : null;

				if (f != null)
					Interlocked.Increment(ref Loaded);
				else
					wanted = new Script { Key = key, Text = text, IsTypeScript = isTypeScript, IsModule = into != null, HasBigIntegers = r.BigInts != null, Parameters = parameters, Jsx = form != null && parameters == null ? r : null };

				return f;
			}

			public override void Keep(object wanted)
			{
				var script = (Script)wanted;
				Interlocked.Increment(ref Compiled);

				lock (m_Waiting)
					if (m_Known.Add(script.Key))
						m_Waiting.Add(script);
			}

			// Compiled again on another thread, since only the engine's own may look at code that runs. The script has begun by now, and the player waits for nothing.
			public override void Begin()
			{
				if (m_Waiting.Count == 0 || m_IsWriting)
					return;

#if UNITY_WEBGL && !UNITY_EDITOR
				WriteOne();
#else
				m_IsWriting = true;
				new Thread(() =>
				{
					WriteAll();
					m_IsWriting = false;
				}, 4 << 20) { IsBackground = true, Name = "JsCache", Priority = ThreadPriority.BelowNormal }.Start();
#endif
			}

			public void WriteAll()
			{
				while (WriteOne()) { }
			}

			bool WriteOne()
			{
				Script script;

				lock (m_Waiting)
				{
					if (m_Waiting.Count == 0)
						return false;

					script = m_Waiting[0];
					m_Waiting.RemoveAt(0);
				}

				try { Write(script.Key, BytesOf(script)); }
				catch (Exception e) { LastError = e; }

				return true;
			}

			static byte[] BytesOf(Script script)
			{
				var r = new Runtime { WantsAll = true };

				if (script.HasBigIntegers)
					Library.BigInts.Install(r);

				if (script.Jsx != null)
					r.TakeJsx(script.Jsx);

				string name = (script.IsTypeScript ? "a.ts" : "a.js") + (script.Jsx != null ? "x" : ""); // the reader gives it that of its start
				Module module = script.IsModule ? new Module { Name = name } : null;
				JsFunction f = null;

				if (script.IsModule)
					Compiler.CompileModule(r, module, script.Text, script.IsTypeScript);
				else
					f = Compiler.CompileScript(r, script.Text, script.IsTypeScript, false, name, null, script.Parameters);

				using var engine = new Engine(r);
				byte[] bytes = engine.Write(f, module, JsBytecode.Source);
				return BytecodeFile.IsTextOnly(bytes) ? Array.Empty<byte>() : bytes;
			}
		}

		sealed class Seal
		{
			public byte[] Key;
			public Store Inner;

			// Of the name too: else one file could take the place of another.
			byte[] Of(string name, byte[] bytes, int count)
			{
				using var hash = new HMACSHA256(Key);
				byte[] head = Encoding.UTF8.GetBytes(name + "\n");
				hash.TransformBlock(head, 0, head.Length, null, 0);
				hash.TransformFinalBlock(bytes, 0, count);
				return hash.Hash;
			}

			public byte[] Read(string name)
			{
				byte[] bytes = Inner.Read(name);
				int count = bytes != null ? bytes.Length - 32 : -1;

				if (count < 0)
					return null;

				byte[] hash = Of(name, bytes, count);
				int other = 0;

				for (int k = 0; k < hash.Length; k++)
					other |= hash[k] ^ bytes[count + k];

				if (other != 0)
					return null;

				Array.Resize(ref bytes, count);
				return bytes;
			}

			public void Write(string name, byte[] bytes)
			{
				var all = new byte[bytes.Length + 32];
				bytes.CopyTo(all, 0);
				Of(name, bytes, bytes.Length).CopyTo(all, bytes.Length);
				Inner.Write(name, all);
			}
		}

		// The names and sizes of all files that are or were there are in a file besides: to list a folder is 170 KB of machine code in a game (IL2CPP), and to read a line of text another 15.
		sealed class Folder
		{
			sealed class Entry
			{
				public string Name;
				public long Size;
				public DateTime Used;
			}

			public string Path;
			public long Most;
			long m_Bytes = -1; // of all files, once somebody has counted them

			string FileOf(string name, string end = ".jsbc") { return System.IO.Path.Combine(Path, name + end); }
			string List { get { return FileOf("list", ".txt"); } }

			public byte[] Read(string name)
			{
				string file = FileOf(name);

				if (!File.Exists(file))
					return null;

				byte[] bytes = File.ReadAllBytes(file);

				// Which were used last. Once a day is enough.
				if (DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > TimeSpan.FromDays(1))
					File.SetLastWriteTimeUtc(file, DateTime.UtcNow);

				return bytes;
			}

			public void Write(string name, byte[] bytes)
			{
				lock (this)
				{
					Directory.CreateDirectory(Path);

					if (m_Bytes < 0)
						Clear();

					// First: a file that no name stands for would stay for ever.
					using (var list = new FileStream(List, FileMode.Append))
						Put(list, name, bytes.Length);

					Replace(FileOf(name), bytes);

					if ((m_Bytes += bytes.Length) > Most)
						Clear();
				}
			}

			// Under another name first, so a file has all of its bytes or is not there. After a crash the next one of the name takes what is left.
			static void Replace(string file, byte[] bytes)
			{
				File.WriteAllBytes(file + ".tmp", bytes);
				File.Delete(file);
				File.Move(file + ".tmp", file);
			}

			void Clear()
			{
				m_Bytes = 0;
				var files = new List<Entry>();
				var known = new HashSet<string>();

				byte[] list = File.Exists(List) ? File.ReadAllBytes(List) : Array.Empty<byte>();
				string name = "";
				long size = -1; // -1: still in the name

				foreach (byte b in list)
					if (b == ' ')
						size = 0;
					else if (b != '\n')
					{
						name = size < 0 && name.Length < 100 ? name + (char)b : name;
						size = size < 0 ? size : size * 10 + (b - '0') & 0xffffffff;
					}
					else
					{
						// Of two lines for one file either will do.
						if (IsName(name) && known.Add(name) && File.Exists(FileOf(name)))
						{
							files.Add(new Entry { Name = name, Size = Math.Max(size, 0), Used = File.GetLastWriteTimeUtc(FileOf(name)) });
							m_Bytes += Math.Max(size, 0);
						}

						name = "";
						size = -1;
					}

				if (m_Bytes <= Most)
					return;

				files.Sort((a, b) => a.Used.CompareTo(b.Used));
				int first = 0;

				// To three quarters, not to do it again with the next file.
				for (; first < files.Count && m_Bytes > Most / 4 * 3; first++)
				{
					m_Bytes -= files[first].Size;
					File.Delete(FileOf(files[first].Name));
				}

				string left = List + ".tmp";

				using (var stream = new FileStream(left, FileMode.Create))
					for (int k = first; k < files.Count; k++)
						Put(stream, files[k].Name, files[k].Size);

				File.Delete(List);
				File.Move(left, List);
			}

			static void Put(FileStream list, string name, long size)
			{
				// In a line of its own also when the game ended in the middle of the one before.
				foreach (char c in "\n" + name + " " + size.ToString(CultureInfo.InvariantCulture) + "\n")
					list.WriteByte((byte)c);
			}

			// Somebody else may have written the list, and what it names can be deleted.
			static bool IsName(string name)
			{
				foreach (char c in name)
					if (c != '-' && !(c >= '0' && c <= '9') && !(c >= 'a' && c <= 'z'))
						return false;

				return name.Length > 0;
			}
		}
	}
}
