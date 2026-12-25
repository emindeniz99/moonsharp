using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace JsEngine.TypeCheck
{
	// The files of the npm package `typescript` that a check needs, from its folder or from the .tgz as npm gives it.
	public sealed class CompilerPackage
	{
		readonly string m_Folder;
		readonly Dictionary<string, byte[]> m_Files;

		public CompilerPackage(string path)
		{
			if (Directory.Exists(path))
				m_Folder = Path.Combine(path, "lib");
			else
				using (var file = File.OpenRead(path))
				using (var tar = new GZipStream(file, CompressionMode.Decompress))
					m_Files = Read(tar);

			if (Text("typescript.js") == null)
				throw new FileNotFoundException("The package has no lib/typescript.js: from version 7 on TypeScript is a program for one kind of computer. Use 6.0.3 or 5.9.3.");
		}

		// A file of its folder lib, or null.
		public string Text(string name)
		{
			if (m_Folder != null)
			{
				string path = Path.Combine(m_Folder, name);
				return File.Exists(path) ? File.ReadAllText(path) : null;
			}

			byte[] bytes;
			return m_Files.TryGetValue(name, out bytes) ? Encoding.UTF8.GetString(bytes) : null;
		}

		// tar: a block of 512 bytes with the name at 0 and the size in octal digits at 124, and the file in as many blocks as it needs.
		static Dictionary<string, byte[]> Read(Stream tar)
		{
			const string Lib = "package/lib/";
			var files = new Dictionary<string, byte[]>();
			var head = new byte[512];

			while (Fill(tar, head) && head[0] != 0)
			{
				string name = Encoding.ASCII.GetString(head, 0, 100).TrimEnd('\0');
				var bytes = new byte[Convert.ToInt32(Encoding.ASCII.GetString(head, 124, 11).Trim('\0', ' '), 8)];

				if (!Fill(tar, bytes) || !Fill(tar, new byte[(512 - bytes.Length % 512) % 512]))
					throw new InvalidDataException("The package ends too early");

				if (name == Lib + "typescript.js" || name.StartsWith(Lib + "lib.", StringComparison.Ordinal))
					files[name.Substring(Lib.Length)] = bytes;
			}

			return files;
		}

		static bool Fill(Stream from, byte[] all)
		{
			int at = 0;

			for (int n = 1; at < all.Length && n > 0; at += n)
				n = from.Read(all, at, all.Length - at);

			return at == all.Length;
		}
	}
}
