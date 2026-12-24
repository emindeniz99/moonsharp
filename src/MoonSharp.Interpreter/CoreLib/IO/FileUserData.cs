using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using MoonSharp.Interpreter.Interop.UserDataRegistries;

namespace MoonSharp.Interpreter.CoreLib.IO
{
	/// <summary>
	/// Abstract class implementing a file Lua userdata. Methods are meant to be called by Lua code.
	/// </summary>
	internal class FileUserData : StreamFileUserDataBase
	{
		private class OpenFile
		{
			public StreamWriter Writer;
			public WeakReference Script, File;
		}

		// All open files. Text of a write waits in the StreamWriter, which has no finalizer. Held here, the writer and
		// its stream are still whole when the finalizer of the file, or the end of the process, closes them.
		static readonly Dictionary<Stream, OpenFile> s_Open = new Dictionary<Stream, OpenFile>();

		static FileUserData()
		{
			// As C's exit does for the files that a program did not close. Unity 7 reloads code by unloading its
			// AssemblyLoadContext, which a handler of ProcessExit would keep; UnloadableTypes calls CloseAll when
			// such a context unloads, and .NET unloads it at the end of the process too.
			if (UnloadableTypes.IsCollectible(typeof(FileUserData).Assembly))
				UnloadableTypes.Watch(typeof(FileUserData));
			else
				AppDomain.CurrentDomain.ProcessExit += (o, e) => CloseAll();
		}

		internal static void CloseAll()
		{
			foreach (KeyValuePair<Stream, OpenFile> open in OpenFiles())
				CloseForgotten(open.Key);
		}

		static KeyValuePair<Stream, OpenFile>[] OpenFiles()
		{
			lock (s_Open)
			{
				var files = new KeyValuePair<Stream, OpenFile>[s_Open.Count];
				((ICollection<KeyValuePair<Stream, OpenFile>>)s_Open).CopyTo(files, 0);
				return files;
			}
		}

		static void CloseForgotten(Stream stream)
		{
			OpenFile open;

			lock (s_Open)
			{
				if (!s_Open.TryGetValue(stream, out open))
					return;

				s_Open.Remove(stream);
			}

			try
			{
				if (open.Writer != null)
					open.Writer.Dispose();

				stream.Dispose();
			}
			catch (Exception)
			{
				// A full disk. Nobody is left to hear of it, and an exception of a finalizer ends the process.
			}
		}

		internal static void CloseFiles(Script script)
		{
			foreach (KeyValuePair<Stream, OpenFile> open in OpenFiles())
			{
				if (open.Value.Script.Target != script)
					continue;

				var file = open.Value.File.Target as FileUserData;

				if (file != null)
					file.m_Closed = true;

				CloseForgotten(open.Key);
			}
		}

		~FileUserData()
		{
			if (m_Stream != null)
				CloseForgotten(m_Stream);
		}

		protected override string Close()
		{
			try
			{
				return base.Close();
			}
			finally
			{
				lock (s_Open)
					s_Open.Remove(m_Stream);

				GC.SuppressFinalize(this);
			}
		}

		public FileUserData(Script script, string filename, Encoding encoding, string mode)
		{
			Stream stream = Script.GlobalOptions.Platform.IO_OpenFile(script, filename, encoding, mode);

			// A binary file that begins with FF FE is not UTF-16.
			m_Binary = encoding is BinaryEncoding;

			StreamReader reader = (stream.CanRead) ? new StreamReader(stream, encoding, !m_Binary) : null;
			StreamWriter writer = (stream.CanWrite) ? new StreamWriter(stream, encoding) : null;

			base.Initialize(stream, reader, writer);

			lock (s_Open)
				s_Open[stream] = new OpenFile { Writer = writer, Script = new WeakReference(script), File = new WeakReference(this) };
		}
	}

	/// <summary>
	/// A file opened with "a" or "a+": every write goes to its end, wherever the script moved the position to and
	/// whatever another handle has written since, as with C's fopen. FileMode.Append moves there only once.
	/// </summary>
	internal class AppendFileStream : FileStream
	{
		// No buffer of its own (1): StreamReader and StreamWriter have theirs.
		public AppendFileStream(string filename, FileAccess access)
			: base(filename, FileMode.OpenOrCreate, access, FileShare.ReadWrite | FileShare.Delete, 1)
		{
			if (access == FileAccess.Write) // "a+" reads from the beginning, as C does on Linux
				SeekToEnd();
		}

		// A pipe or a terminal has no end, and every write goes behind the last one.
		void SeekToEnd()
		{
			if (CanSeek)
				Seek(0, SeekOrigin.End);
		}

		public override void Write(byte[] array, int offset, int count)
		{
			SeekToEnd();
			base.Write(array, offset, count);
		}
	}
}
