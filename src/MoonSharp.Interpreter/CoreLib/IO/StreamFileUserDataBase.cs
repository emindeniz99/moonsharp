using System.IO;
using System.Text;

namespace MoonSharp.Interpreter.CoreLib.IO
{
	/// <summary>
	/// Abstract class implementing a file Lua userdata. Methods are meant to be called by Lua code.
	/// </summary>
	internal abstract class StreamFileUserDataBase : FileUserDataBase
	{
		protected Stream m_Stream;
		protected StreamReader m_Reader;
		protected StreamWriter m_Writer;
		protected bool m_Closed = false;
		protected bool m_Binary = false;
		bool m_HasRead, m_HasWritten; // since the last seek


		protected void Initialize(Stream stream, StreamReader reader, StreamWriter writer)
		{
			m_Stream = stream;
			m_Reader = reader;
			m_Writer = writer;
		}


		private void CheckFileIsNotClosed()
		{
			if (m_Closed)
				throw new ScriptRuntimeException("attempt to use a closed file");
		}


		// The reader has read ahead, and the writer holds text back. C wants a seek between a read and a write of
		// a file that is open for both. A script that leaves it out would lose text without an error.
		void StartReading()
		{
			CheckFileIsNotClosed();

			if (m_HasWritten)
			{
				m_Writer.Flush();

				if (m_Reader != null)
					m_Reader.DiscardBufferedData();
			}

			// StreamReader leaves out the byte order mark of a text file only the first time.
			if (!m_HasRead && !m_Binary && m_Reader != null && m_Stream.CanSeek && m_Stream.Position == 0 && m_Reader.Peek() == '\uFEFF')
				m_Reader.Read();

			m_HasWritten = false;
			m_HasRead = true;
		}

		void StartWriting()
		{
			CheckFileIsNotClosed();

			if (m_HasRead && m_Stream.CanSeek)
				SeekToReadPosition();

			m_HasRead = false;
			m_HasWritten = true;
		}

		protected override bool Eof()
		{
			StartReading();

			if (m_Reader != null)
				return m_Reader.EndOfStream;
			else
				return false;
		}

		protected override string ReadLine()
		{
			StartReading();

			// StreamReader.ReadLine does not tell "\r", "\r\n", "\n" and the end of the file apart.
			var line = new StringBuilder();
			int c = 0;

			while (c != '\n' && (c = m_Reader.Read()) >= 0)
				line.Append((char)c);

			// As C does on Windows in text mode; here files of Windows are read like that everywhere.
			if (!m_Binary && c == '\n' && line.Length > 1 && line[line.Length - 2] == '\r')
				line.Remove(line.Length - 2, 1);

			return line.Length > 0 ? line.ToString() : null;
		}

		protected override string ReadToEnd()
		{
			CheckFileIsNotClosed();

			try
			{
				return m_Reader.ReadToEnd();
			}
			catch (System.OutOfMemoryException)
			{
				throw ScriptRuntimeException.NotEnoughMemory();
			}
		}

		protected override string ReadBuffer(int p)
		{
			CheckFileIsNotClosed();
			// In parts: read(2^30) asks for what the file has, not for a buffer of 2 GB.
			var text = new StringBuilder();
			char[] buffer = new char[System.Math.Min(p, 4096)];
			int length;

			while (p > 0 && (length = m_Reader.ReadBlock(buffer, 0, System.Math.Min(p, buffer.Length))) > 0)
			{
				text.Append(buffer, 0, length);
				p -= length;
			}

			return text.ToString();
		}

		protected override char Peek()
		{
			CheckFileIsNotClosed();
			return (char)m_Reader.Peek();
		}

		protected override void Write(string value)
		{
			StartWriting();
			m_Writer.Write(value);
		}

		protected override string Close()
		{
			CheckFileIsNotClosed();

			m_Closed = true; // also when the last text does not fit on the disk

			try
			{
				if (m_Writer != null)
					m_Writer.Dispose();
			}
			finally
			{
				if (m_Reader != null)
					m_Reader.Dispose();

				m_Stream.Dispose();
			}

			return null;
		}

		protected internal override void Flush()
		{
			CheckFileIsNotClosed();

			// After a read there is no text to write, and Mono's FileStream loses what it has read ahead.
			if (m_Writer != null && !m_HasRead)
				m_Writer.Flush();
		}

		protected override DynValue Seek(string whence, long offset)
		{
			CheckFileIsNotClosed();

			SeekOrigin origin;

			if (whence == "set")
				origin = SeekOrigin.Begin;
			else if (whence == "end")
				origin = SeekOrigin.End;
			else
				origin = SeekOrigin.Current;

			if (!m_Stream.CanSeek)
				return DynValue.NewTuple(DynValue.Nil, DynValue.NewString("Illegal seek"), DynValue.NewNumber(29));

			try
			{
				if (origin == SeekOrigin.Current && m_HasRead)
					SeekToReadPosition();

				m_Stream.Seek(offset, origin);
				m_HasRead = m_HasWritten = false;

				// The reader holds text read ahead from the old position.
				if (m_Reader != null)
					m_Reader.DiscardBufferedData();
			}
			catch (IOException)
			{
				// Before the start of the file: C's fseek fails with EINVAL, and Lua returns nil and the message.
				return DynValue.NewTuple(DynValue.Nil, DynValue.NewString("Invalid argument"), DynValue.NewNumber(22));
			}

			return DynValue.NewNumber(m_Stream.Position);
		}

		/// <summary>
		/// Moves the stream from where the reader's buffer ends back to the first character the script has not read.
		/// With the stream at its end the reader can give only what it holds, and that text's bytes are what it read
		/// ahead (more than they are when the file is not valid in its encoding: "rb" reads such a file exactly).
		/// </summary>
		void SeekToReadPosition()
		{
			long position = m_Stream.Position;

			m_Stream.Seek(0, SeekOrigin.End);
			string ahead = m_Reader.ReadToEnd();
			m_Reader.DiscardBufferedData();

			if (ahead.Length > 0)
			{
				if (m_Reader.CurrentEncoding is UTF8Encoding)
				{
					int split = SplitCharacterBytes(position);

					// .NET ends the text with U+FFFD for them, Mono drops them.
					if (split > 0 && ahead[ahead.Length - 1] == '\uFFFD')
						ahead = ahead.Substring(0, ahead.Length - 1);

					position -= split;
				}

				position -= m_Reader.CurrentEncoding.GetByteCount(ahead);
			}

			m_Stream.Seek(position, SeekOrigin.Begin);
		}

		// The bytes before position that begin a UTF-8 character whose other bytes come after it.
		int SplitCharacterBytes(long position)
		{
			for (int count = 1; count <= 3 && count <= position; count++)
			{
				m_Stream.Seek(position - count, SeekOrigin.Begin);
				int b = m_Stream.ReadByte();

				if ((b & 0xC0) != 0x80)
					return (b >= 0xF0 ? 4 : b >= 0xE0 ? 3 : b >= 0xC0 ? 2 : 1) > count ? count : 0;
			}

			return 0;
		}

		protected override void SetBuffering(string mode)
		{
			CheckFileIsNotClosed();

			if (m_Writer == null)
				return;

			// AutoFlush flushes the stream, see Flush.
			if (m_HasRead && m_Stream.CanSeek)
			{
				SeekToReadPosition();
				m_HasRead = false;
			}

			m_Writer.AutoFlush = (mode == "no" || mode == "line");
		}

		protected internal override bool isopen()
		{
			return !m_Closed;
		}

		protected override bool CanRead
		{
			get { return m_Reader != null; }
		}

		protected override bool IsBinary { get { return m_Binary; } }

		protected override bool CanWrite
		{
			get { return m_Writer != null; }
		}

	}
}
