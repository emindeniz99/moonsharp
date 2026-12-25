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
		public BinDumpBinaryReader(Stream s) : base(s) { m_Stream = s; }
		public BinDumpBinaryReader(Stream s, Encoding e) : base(s, e) { m_Stream = s; }
		internal BinDumpBinaryReader(Stream s, Encoding e, bool leaveOpen) : base(s, e, leaveOpen) { m_Stream = s; }

		readonly Stream m_Stream;
		List<string> m_Strings = new List<string>();

		public override int ReadInt32()
		{
			int b = Next();

			if (b == 0x7F)
				return (short)(Next() | Next() << 8);
			else if (b == 0x7E)
				return Next() | Next() << 8 | Next() << 16 | Next() << 24;
			else
				return (sbyte)b;
		}

		public override uint ReadUInt32()
		{
			int b = Next();

			if (b == 0x7F)
				return (uint)(Next() | Next() << 8);
			else if (b == 0x7E)
				return (uint)(Next() | Next() << 8 | Next() << 16 | Next() << 24);
			else
				return (uint)b;
		}

		// BinaryReader goes a long way for a few bytes, and a dump is made of them.
		int Next()
		{
			int b = m_Stream.ReadByte();

			if (b < 0)
				throw new EndOfStreamException();

			return b;
		}

		public override string ReadString()
		{
			int pos = ReadInt32();

			if (pos < m_Strings.Count)
			{
				return m_Strings[pos];
			}
			else if (pos == m_Strings.Count)
			{
				string str = base.ReadString();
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
