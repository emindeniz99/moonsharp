using System.Collections.Generic;
using System.IO;
using System.Text;

namespace MoonSharp.Interpreter.IO
{
	/// <summary>
	/// "Optimized" BinaryWriter which shares strings and use a dumb compression for integers
	/// </summary>
	public class BinDumpBinaryWriter : BinaryWriter
	{
		readonly Dictionary<string, int> m_StringMap = new Dictionary<string, int>();

		public BinDumpBinaryWriter(Stream s) : base(s) { }
		public BinDumpBinaryWriter(Stream s, Encoding e) : base(s, e) { }

		/// <summary>
		/// For a part of the same dump: it shares the strings with <paramref name="whole"/>.
		/// </summary>
		internal BinDumpBinaryWriter(Stream s, Encoding e, BinDumpBinaryWriter whole) : base(s, e)
		{
			m_StringMap = whole.m_StringMap;
		}

		public override void Write(uint value)
		{
			byte v8 = (byte)value;

			if ((uint)v8 == value && (v8 != 0x7F) && (v8 != 0x7E))
			{
				base.Write(v8);
			}
			else
			{
				ushort v16 = (ushort)value;

				if ((uint)v16 == value)
				{
					base.Write((byte)0x7F);
					base.Write(v16);
				}
				else
				{
					base.Write((byte)0x7E);
					base.Write(value);
				}
			}
		}

		public override void Write(int value)
		{
			sbyte vsbyte = (sbyte)value;

			if ((int)vsbyte == value && (vsbyte != 0x7F) && (vsbyte != 0x7E))
			{
				base.Write(vsbyte);
			}
			else
			{
				short vshort = (short)value;

				if ((int)vshort == value)
				{
					base.Write((sbyte)0x7F);
					base.Write(vshort);
				}
				else
				{
					base.Write((sbyte)0x7E);
					base.Write(value);
				}
			}
		}

		public override void Write(string value)
		{
			int pos;

			if (m_StringMap.TryGetValue(value, out pos))
			{
				this.Write(m_StringMap[value]);
			}
			else
			{
				// UTF-8 has no form for half of a surrogate pair: the writer would put U+FFFD there, and the
				// function would run with another string from the dump than from its source.
				for (int i = 0; i < value.Length; i++)
				{
					if (char.IsSurrogate(value[i]))
					{
						if (char.IsHighSurrogate(value[i]) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
							i++;
						else
							throw new System.ArgumentException("unable to dump a string with an unpaired surrogate (U+" + ((int)value[i]).ToString("X4") + ")");
					}
				}

				pos = m_StringMap.Count;
				m_StringMap[value] = pos;

				this.Write(pos);
				base.Write(value);
			}
		}
	}
}
