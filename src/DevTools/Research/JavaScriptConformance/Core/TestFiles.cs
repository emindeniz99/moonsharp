using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace JavaScriptConformance
{
	/// <summary>The files of a checkout of test262, by paths such as "test/language/asi/S7.9_A1.js" and "harness/assert.js".</summary>
	public interface ITestFiles
	{
		/// <summary>Null when there is no such file.</summary>
		byte[] ReadBytes(string path);

		/// <summary>The paths of all tests, in ordinal order, without the files that only other tests import.</summary>
		IEnumerable<string> Tests();
	}

	public static class TestFilesExtensions
	{
		/// <summary>The file as UTF-8. Null when there is no such file.</summary>
		public static string ReadText(this ITestFiles files, string path)
		{
			byte[] bytes = files.ReadBytes(path);

			if (bytes == null)
				return null;

			int skip = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
			return Encoding.UTF8.GetString(bytes, skip, bytes.Length - skip);
		}

		internal static bool IsTest(string path)
		{
			return path.StartsWith("test/", StringComparison.Ordinal) && path.EndsWith(".js", StringComparison.Ordinal) && path.IndexOf("_FIXTURE", StringComparison.Ordinal) < 0;
		}
	}

	public sealed class FolderFiles : ITestFiles
	{
		readonly string m_Root;

		public FolderFiles(string root) { m_Root = Path.GetFullPath(root); }

		public byte[] ReadBytes(string path)
		{
			string full = Path.GetFullPath(Path.Combine(m_Root, path));
			return full.StartsWith(m_Root + Path.DirectorySeparatorChar, StringComparison.Ordinal) && File.Exists(full) ? File.ReadAllBytes(full) : null;
		}

		public IEnumerable<string> Tests()
		{
			return Directory.EnumerateFiles(Path.Combine(m_Root, "test"), "*.js", SearchOption.AllDirectories)
				.Select(x => x.Substring(m_Root.Length + 1).Replace('\\', '/')).Where(TestFilesExtensions.IsTest).OrderBy(x => x, StringComparer.Ordinal).ToList();
		}
	}

	/// <summary>The same from one zip file ("bench pack"), for a program on a device.</summary>
	public sealed class ZipFiles : ITestFiles
	{
		readonly Dictionary<string, byte[]> m_Files = new Dictionary<string, byte[]>(StringComparer.Ordinal);

		public ZipFiles(Stream stream)
		{
			using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
			{
				foreach (ZipArchiveEntry entry in zip.Entries)
				{
					using (Stream from = entry.Open())
					using (var to = new MemoryStream())
					{
						from.CopyTo(to);
						m_Files[entry.FullName] = to.ToArray();
					}
				}
			}
		}

		public byte[] ReadBytes(string path)
		{
			byte[] bytes;
			return m_Files.TryGetValue(path, out bytes) ? bytes : null;
		}

		public IEnumerable<string> Tests()
		{
			return m_Files.Keys.Where(TestFilesExtensions.IsTest).OrderBy(x => x, StringComparer.Ordinal).ToList();
		}
	}
}
