using System.IO;
using System.Text;

namespace MoonSharp.Interpreter.CoreLib.IO
{
	/// <summary>
	/// Abstract class implementing a file Lua userdata. Methods are meant to be called by Lua code.
	/// </summary>
	internal class FileUserData : StreamFileUserDataBase
	{
		public FileUserData(Script script, string filename, Encoding encoding, string mode)
		{
			Stream stream = Script.GlobalOptions.Platform.IO_OpenFile(script, filename, encoding, mode);

			// A binary file that begins with FF FE is not UTF-16.
			m_Binary = encoding is BinaryEncoding;

			StreamReader reader = (stream.CanRead) ? new StreamReader(stream, encoding, !m_Binary) : null;
			StreamWriter writer = (stream.CanWrite) ? new StreamWriter(stream, encoding) : null;

			base.Initialize(stream, reader, writer);
		}
	}

	/// <summary>
	/// A file that a script opened. When the script leaves it open, the finalizer writes the rest of the buffer, and an
	/// exception there (the disk is full) ends the process on Mono.
	/// </summary>
	internal class ScriptFileStream : FileStream
	{
		public ScriptFileStream(string filename, FileMode mode, FileAccess access, int bufferSize = 4096)
			: base(filename, mode, access, FileShare.ReadWrite | FileShare.Delete, bufferSize)
		{
		}

		protected override void Dispose(bool disposing)
		{
			try
			{
				base.Dispose(disposing);
			}
			catch (IOException) when (!disposing)
			{
			}
		}
	}

	/// <summary>
	/// A file opened with "a" or "a+": every write goes to its end, wherever the script moved the position to and
	/// whatever another handle has written since, as with C's fopen. FileMode.Append moves there only once.
	/// </summary>
	internal class AppendFileStream : ScriptFileStream
	{
		// No buffer of its own (1): StreamReader and StreamWriter have theirs.
		public AppendFileStream(string filename, FileAccess access)
			: base(filename, FileMode.OpenOrCreate, access, 1)
		{
			Seek(0, SeekOrigin.End);
		}

		public override void Write(byte[] array, int offset, int count)
		{
			Seek(0, SeekOrigin.End);
			base.Write(array, offset, count);
		}
	}
}
