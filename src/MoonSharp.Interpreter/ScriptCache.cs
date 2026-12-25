using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace MoonSharp.Interpreter
{
	/// <summary>
	/// Keeps the bytecode of scripts that came as text, so that the next start of the program does not compile them again.
	/// Give one to <see cref="ScriptOptions.ScriptCache"/> of <see cref="Script.DefaultOptions"/>, before the first script is loaded:
	/// <c>Script.DefaultOptions.ScriptCache = new ScriptCache(folder, version)</c>.
	/// <para>
	/// An entry is found by a hash of the text, of the options that change the code, and of the version. When there is none, or it is
	/// damaged, the text is compiled as without a cache, and nobody hears of it. New entries are written on another thread
	/// some seconds later (<see cref="Save"/>).
	/// </para>
	/// <para>
	/// The code of an entry is checked like that of every dump. But nothing says who wrote it: whoever can write into the folder can
	/// have another script run in place of yours, with what your script may do and no more.
	/// </para>
	/// </summary>
	public sealed class ScriptCache
	{
		// Below it, reading a file takes about as long as compiling the text.
		internal const int LeastText = 4096;

		const string Extension = ".luacache";
		const int SaveAfter = 3000; // milliseconds
		const int ChecksumBytes = 8;

		// What was compiled and is not written yet. Null in its place: an entry that was used.
		sealed class Waiting
		{
			public Script Script;
			public DynValue Function;
		}

		readonly Func<string, byte[]> m_Read;
		readonly Action<string, byte[]> m_Write;
		readonly string m_Folder, m_Version;
		readonly object m_Lock = new object(), m_Saving = new object();
		Dictionary<string, Waiting> m_Waiting = new Dictionary<string, Waiting>();
		bool m_SavesLater;
		int m_Hits, m_Misses;

		/// <summary>
		/// A cache in a folder, which is made when it is needed. Only files that end in .luacache are read, written or deleted there.
		/// </summary>
		/// <param name="folder">The folder. In Unity a subfolder of Application.temporaryCachePath or persistentDataPath.</param>
		/// <param name="version">What changes with each build of the program, in Unity Application.buildGUID: entries of another
		/// one are not used, because another MoonSharp can compile the same text to other code.</param>
		public ScriptCache(string folder, string version)
		{
			if (folder == null)
				throw new ArgumentNullException("folder");

			m_Folder = folder;
			m_Version = version;
			m_Read = ReadFile;
			m_Write = WriteFile;
			MaxBytes = 16 * 1024 * 1024;
		}

		/// <summary>
		/// A cache in a place of your own.
		/// </summary>
		/// <param name="read">Gives the bytes with a name, or null. Called by the thread that loads a script.</param>
		/// <param name="write">Keeps the bytes under a name, 64 characters from 0-9a-f. Called by another thread, or by the one that
		/// calls <see cref="Save"/>. Removing old entries is yours.</param>
		/// <param name="version">As for a folder.</param>
		public ScriptCache(Func<string, byte[]> read, Action<string, byte[]> write, string version)
		{
			if (read == null)
				throw new ArgumentNullException("read");

			if (write == null)
				throw new ArgumentNullException("write");

			m_Read = read;
			m_Write = write;
			m_Version = version;
		}

		/// <summary>
		/// The most bytes in the folder, 16 MB at first. Above it, the oldest entries go that this run of
		/// the program has not used.
		/// </summary>
		public long MaxBytes { get; set; }

		/// <summary>
		/// How many texts were loaded from the cache.
		/// </summary>
		public int Hits { get { lock (m_Lock) return m_Hits; } }

		/// <summary>
		/// How many texts were compiled, because the cache had no entry that could be used. Texts below 4,096 characters and those that a script
		/// gives to load do not use the cache and count nowhere.
		/// </summary>
		public int Misses { get { lock (m_Lock) return m_Misses; } }

		/// <summary>
		/// Writes the entries that wait, on this thread. The cache does it by itself three seconds after a load, on a thread of the
		/// pool. Call it where there are no threads (WebGL), or in a program that ends sooner. Fails silently, as a full disk is no
		/// reason to stop.
		/// </summary>
		public void Save()
		{
			lock (m_Saving)
			{
				Dictionary<string, Waiting> waiting;

				lock (m_Lock)
				{
					waiting = m_Waiting;
					m_Waiting = new Dictionary<string, Waiting>();
					m_SavesLater = false;
				}

				bool written = false;

				foreach (KeyValuePair<string, Waiting> w in waiting)
				{
					try
					{
						if (w.Value != null)
						{
							m_Write(w.Key, Entry(w.Key, w.Value));
							written = true;
						}
						else if (m_Folder != null)
						{
							File.SetLastWriteTimeUtc(PathOf(w.Key), DateTime.UtcNow);
						}
					}
					catch (Exception)
					{
						// No place, no right to write: the text is compiled at the next start too.
					}
				}

				if (written && m_Folder != null)
					DeleteOldFiles();
			}
		}

		/// <summary>
		/// The name of the entry for a text, or null when it can have none.
		/// </summary>
		internal string NameOf(string text, string options)
		{
			try
			{
				// Two texts with halves of surrogate pairs could be the same bytes: this encoding refuses them.
				var utf8 = new UTF8Encoding(false, true);
				byte[] start = utf8.GetBytes(options + "\n" + (m_Version ?? "").Length + "\n" + m_Version + "\n");
				byte[] all = new byte[start.Length + utf8.GetByteCount(text)];
				Buffer.BlockCopy(start, 0, all, 0, start.Length);
				utf8.GetBytes(text, 0, text.Length, all, start.Length);

				// Not SHA256.Create, which brings every other algorithm into an IL2CPP player.
#pragma warning disable SYSLIB0021
				using (var sha = new SHA256Managed())
#pragma warning restore SYSLIB0021
				{
					byte[] hash = sha.ComputeHash(all);
					char[] name = new char[2 * hash.Length];

					for (int k = 0; k < name.Length; k++)
						name[k] = "0123456789abcdef"[(hash[k >> 1] >> (4 - 4 * (k & 1))) & 15];

					return new string(name);
				}
			}
			catch (EncoderFallbackException)
			{
				return null;
			}
		}

		/// <summary>
		/// The dump with a name, or null when there is none or it is damaged.
		/// </summary>
		internal MemoryStream Read(string name)
		{
			byte[] entry;

			try
			{
				entry = m_Read(name);
			}
			catch (Exception)
			{
				return null;
			}

			if (entry == null || entry.Length < ChecksumBytes || BitConverter.ToUInt64(entry, 0) != Checksum(name, entry))
				return null;

			return new MemoryStream(entry, ChecksumBytes, entry.Length - ChecksumBytes);
		}

		internal void Used(string name)
		{
			lock (m_Lock)
			{
				m_Hits++;
				m_Waiting[name] = null;
			}
		}

		// function: null when there is nothing to keep.
		internal void Compiled(string name, Script script, DynValue function)
		{
			lock (m_Lock)
			{
				m_Misses++;

				if (function == null)
					return;

				m_Waiting[name] = new Waiting() { Script = script, Function = function };

				if (m_SavesLater)
					return;

				m_SavesLater = true;
			}

			Task.Delay(SaveAfter).ContinueWith(t => Save(), TaskScheduler.Default);
		}

		static byte[] Entry(string name, Waiting w)
		{
			using (var stream = new MemoryStream())
			{
				stream.Write(new byte[ChecksumBytes], 0, ChecksumBytes);
				w.Script.Dump(w.Function, stream);
				byte[] entry = stream.ToArray();
				BitConverter.GetBytes(Checksum(name, entry)).CopyTo(entry, 0);
				return entry;
			}
		}

		// Finds what a disk does to a file, and a file under another name: a wrong digit in a number is code that passes every other check.
		// Each step gives another result for another word, so one wrong word is always found.
		static ulong Checksum(string name, byte[] entry)
		{
			const ulong factor = 0x9E3779B97F4A7C15;
			ulong sum = (ulong)entry.Length;

			foreach (char c in name)
				sum = (sum ^ c) * factor;

			int k = ChecksumBytes;

			for (; k + 8 <= entry.Length; k += 8)
			{
				sum = (sum ^ BitConverter.ToUInt64(entry, k)) * factor;
				sum ^= sum >> 32;
			}

			for (; k < entry.Length; k++)
				sum = (sum ^ entry[k]) * factor;

			return sum ^ (sum >> 32);
		}

		string PathOf(string name)
		{
			return Path.Combine(m_Folder, name + Extension);
		}

		byte[] ReadFile(string name)
		{
			string path = PathOf(name);
			return File.Exists(path) ? File.ReadAllBytes(path) : null;
		}

		// Under another name first: a program that ends here leaves no half of an entry.
		void WriteFile(string name, byte[] entry)
		{
			string path = PathOf(name), part = path + ".tmp";
			Directory.CreateDirectory(m_Folder);
			File.WriteAllBytes(part, entry);
			File.Delete(path);
			File.Move(part, path);
		}

		void DeleteOldFiles()
		{
			try
			{
				FileInfo[] files = new DirectoryInfo(m_Folder).GetFiles("*" + Extension + "*");
				Array.Sort(files, (a, b) => b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));
				long bytes = 0;

				foreach (FileInfo file in files)
				{
					bytes += file.Length;

					if (bytes > MaxBytes)
						file.Delete();
				}
			}
			catch (Exception)
			{
				// Another program can have the file open: the next time.
			}
		}
	}
}
