using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace MoonSharp.Interpreter.IO
{
	/// <summary>
	/// "Optimized" BinaryReader which shares strings and use a dumb compression for integers
	/// </summary>
	public class BinDumpBinaryReader : BinaryReader
	{
		public BinDumpBinaryReader(Stream s) : this(s, Encoding.UTF8) { }
		public BinDumpBinaryReader(Stream s, Encoding e) : this(s, e, 1, false) { }

		// Reads window bytes at once from a stream that can seek: Position is where this reader is, not the one of the stream.
		internal BinDumpBinaryReader(Stream s, Encoding e, int window, bool leaveOpen)
			: base(s, e, leaveOpen)
		{
			m_Stream = s;
			m_Encoding = e;
			m_Window = new byte[window];
		}

		readonly Stream m_Stream;
		readonly Encoding m_Encoding;
		readonly byte[] m_Window;
		int m_At, m_End;
		readonly List<string> m_Strings = new List<string>();

		/// <summary>
		/// Where the next byte is in the stream. Setting it moves the stream there, too.
		/// </summary>
		internal long Position
		{
			get { return m_Stream.Position - (m_End - m_At); }
			set
			{
				m_Stream.Position = value;
				m_At = m_End = 0;
			}
		}

		/// <summary>
		/// How many bytes are left: a count that is read can be no larger.
		/// </summary>
		internal long Left
		{
			get { return m_Stream.Length - Position; }
		}

		public sealed override int ReadInt32()
		{
			int b = m_At < m_End ? m_Window[m_At++] : Next(); // most numbers are one byte

			if (b == 0x7F)
				return (short)(Next() | Next() << 8);
			else if (b == 0x7E)
				return Next() | Next() << 8 | Next() << 16 | Next() << 24;
			else
				return (sbyte)b;
		}

		public sealed override uint ReadUInt32()
		{
			int b = m_At < m_End ? m_Window[m_At++] : Next(); // most numbers are one byte

			if (b == 0x7F)
				return (uint)(Next() | Next() << 8);
			else if (b == 0x7E)
				return (uint)(Next() | Next() << 8 | Next() << 16 | Next() << 24);
			else
				return (uint)b;
		}

		// BinaryReader goes a long way for a few bytes, and a dump is made of them.
		byte Next()
		{
			if (m_At == m_End)
				Fill();

			return m_Window[m_At++];
		}

		void Fill()
		{
			m_At = 0;
			m_End = m_Stream.Read(m_Window, 0, m_Window.Length);

			if (m_End == 0)
				throw new EndOfStreamException();
		}

		public sealed override byte ReadByte()
		{
			return Next();
		}

		public sealed override sbyte ReadSByte()
		{
			return (sbyte)Next();
		}

		public sealed override bool ReadBoolean()
		{
			return Next() != 0;
		}

		public sealed override ulong ReadUInt64()
		{
			ulong value = 0;

			for (int shift = 0; shift < 64; shift += 8)
				value |= (ulong)Next() << shift;

			return value;
		}

		public sealed override long ReadInt64()
		{
			return (long)ReadUInt64();
		}

		public sealed override double ReadDouble()
		{
			return BitConverter.Int64BitsToDouble(ReadInt64());
		}

		// As BinaryReader reads it, out of the window when it is there.
		string ReadText()
		{
			int length = Read7BitEncodedInt();

			if (length < 0)
				throw new IOException("Invalid string length");

			if (length <= m_End - m_At)
			{
				m_At += length;
				return m_Encoding.GetString(m_Window, m_At - length, length);
			}

			// The length is not believed: the room grows with the bytes that are there.
			byte[] bytes = new byte[Math.Min(length, 4096)];

			for (int read = 0; read < length; )
			{
				if (m_At == m_End)
					Fill();

				if (read == bytes.Length)
					Array.Resize(ref bytes, (int)Math.Min(length, 2L * read));

				int count = Math.Min(m_End - m_At, bytes.Length - read);
				Buffer.BlockCopy(m_Window, m_At, bytes, read, count);
				m_At += count;
				read += count;
			}

			return m_Encoding.GetString(bytes, 0, length);
		}

		public sealed override string ReadString()
		{
			int pos = ReadInt32();

			if (pos < m_Strings.Count)
			{
				return m_Strings[pos];
			}
			else if (pos == m_Strings.Count)
			{
				string str = ReadText();
				m_Strings.Add(str);
				return str;
			}
			else
			{
				throw new IOException("string map failure");
			}
		}
	}
}
