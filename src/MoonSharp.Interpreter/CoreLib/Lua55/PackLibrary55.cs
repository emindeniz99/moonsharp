using System;
using System.Collections.Generic;
using System.Text;
using MoonSharp.Interpreter.CoreLib.StringLib;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.CoreLib.Lua55
{
	/// <summary>
	/// string.pack, string.unpack and string.packsize of Lua 5.5 (lstrlib.c), over strings that hold one byte
	/// in each char. The native sizes are those of a 64-bit C compiler (short 2, int 4, long and size_t 8) and
	/// the native byte order is little-endian, on every platform, so that packed data means the same everywhere.
	/// </summary>
	internal static class PackLibrary55
	{
		const int MaxIntegerSize = 16, IntegerSize = 8, NativeAlign = 16;

		enum Kind { Int, UInt, Float, Double, Char, String, ZString, Padding, PadAlign, Nop }

		// The format string and the state its options change.
		sealed class Format
		{
			readonly string m_Text;
			int m_Pos;

			public bool Little = true;
			public int MaxAlign = 1;

			public Format(string text)
			{
				m_Text = text;
			}

			public bool AtEnd
			{
				get { return m_Pos >= m_Text.Length; }
			}

			bool AtDigit
			{
				get { return m_Pos < m_Text.Length && m_Text[m_Pos] >= '0' && m_Text[m_Pos] <= '9'; }
			}

			long Number(long defaultValue)
			{
				if (!AtDigit)
					return defaultValue;

				long a = 0;

				do
				{
					a = a * 10 + (m_Text[m_Pos++] - '0');
				}
				while (AtDigit && a <= (long.MaxValue - 9) / 10);

				return a;
			}

			int LimitedNumber(int defaultValue)
			{
				long size = Number(defaultValue);

				if (size > MaxIntegerSize || size <= 0)
					throw new ScriptRuntimeException("integral size ({0}) out of limits [1,{1}]", (int)size, MaxIntegerSize);

				return (int)size;
			}

			Kind Option(out long size)
			{
				char option = m_Text[m_Pos++];
				size = 0;

				switch (option)
				{
					case 'b': size = 1; return Kind.Int;
					case 'B': size = 1; return Kind.UInt;
					case 'h': size = 2; return Kind.Int;
					case 'H': size = 2; return Kind.UInt;
					case 'l': case 'j': size = 8; return Kind.Int;
					case 'L': case 'J': case 'T': size = 8; return Kind.UInt;
					case 'f': size = 4; return Kind.Float;
					case 'n': case 'd': size = 8; return Kind.Double;
					case 'i': size = LimitedNumber(4); return Kind.Int;
					case 'I': size = LimitedNumber(4); return Kind.UInt;
					case 's': size = LimitedNumber(8); return Kind.String;
					case 'c':
						size = Number(-1);

						if (size == -1)
							throw new ScriptRuntimeException("missing size for format option 'c'");

						return Kind.Char;
					case 'z': return Kind.ZString;
					case 'x': size = 1; return Kind.Padding;
					case 'X': return Kind.PadAlign;
					case ' ': break;
					case '<': case '=': Little = true; break;
					case '>': Little = false; break;
					case '!': MaxAlign = LimitedNumber(NativeAlign); break;
					default: throw new ScriptRuntimeException("invalid format option '{0}'", option);
				}

				return Kind.Nop;
			}

			// The next option, its size and the padding that aligns it at the given offset.
			public Kind Next(long offset, string function, out long size, out int padding)
			{
				Kind kind = Option(out size);
				long align = size;

				if (kind == Kind.PadAlign && (AtEnd || Option(out align) == Kind.Char || align == 0))
					throw ScriptRuntimeException.BadArgument(0, function, "invalid next option for option 'X'");

				padding = 0;

				if (align > 1 && kind != Kind.Char)
				{
					if (align > MaxAlign)
						align = MaxAlign;

					if ((align & (align - 1)) != 0)
						throw ScriptRuntimeException.BadArgument(0, function, "format asks for alignment not power of 2");

					padding = (int)((align - (offset & (align - 1))) & (align - 1));
				}

				return kind;
			}
		}

		public static void Install(Table strings)
		{
			Library55.Add(strings, "pack", pack);
			Library55.Add(strings, "packsize", packsize);
			Library55.Add(strings, "unpack", unpack);
		}

		static void AppendInteger(StringBuilder sb, ulong n, bool little, int size, bool negative)
		{
			int start = sb.Length;
			sb.Append('\0', size);

			for (int i = 0; i < size; i++)
			{
				// Past the eight bytes of an integer comes its sign.
				char b = i < IntegerSize ? (char)((n >> (8 * i)) & 0xFF) : negative ? '\xFF' : '\0';
				sb[little ? start + i : start + size - 1 - i] = b;
			}
		}

		static void AppendBytes(StringBuilder sb, byte[] bytes, bool little)
		{
			if (little != BitConverter.IsLittleEndian)
				Array.Reverse(bytes);

			foreach (byte b in bytes)
				sb.Append((char)b);
		}

		static double Float(CallbackArguments args, int index, string function)
		{
			LuaValue v = Library55.Number(args, index, function);
			return v.Type == LuaValue.IntegerType ? v.Integer : v.Number;
		}

		// No script code runs in it, so a block that does not fit is this function's error.
		static DynValue pack(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			try
			{
				return Pack(executionContext, args);
			}
			catch (OutOfMemoryException)
			{
				throw ScriptRuntimeException.NotEnoughMemory();
			}
		}

		static DynValue Pack(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			Format format = new Format(Library55.String(args, 0, "pack"));
			StringBuilder sb = new StringBuilder();
			int arg = 0;

			while (!format.AtEnd)
			{
				long size;
				int padding;
				Kind kind = format.Next(sb.Length, "pack", out size, out padding);
				executionContext.LibraryWork(1);

				if (size + padding > int.MaxValue - sb.Length)
					throw ScriptRuntimeException.BadArgument(arg, "pack", "result too long");

				LongText.CheckLength(sb.Length + size + padding);
				executionContext.CheckBuffer(sb.Length + (int)size + padding);
				sb.Append('\0', padding);
				arg++;

				switch (kind)
				{
					case Kind.Int:
					{
						long n = Library55.Integer(args, arg, "pack");

						if (size < IntegerSize)
						{
							long limit = 1L << ((int)size * 8 - 1);

							if (n < -limit || n >= limit)
								throw ScriptRuntimeException.BadArgument(arg, "pack", "integer overflow");
						}

						AppendInteger(sb, (ulong)n, format.Little, (int)size, n < 0);
						break;
					}
					case Kind.UInt:
					{
						long n = Library55.Integer(args, arg, "pack");

						if (size < IntegerSize && (ulong)n >= (1UL << ((int)size * 8)))
							throw ScriptRuntimeException.BadArgument(arg, "pack", "unsigned overflow");

						AppendInteger(sb, (ulong)n, format.Little, (int)size, false);
						break;
					}
					case Kind.Float:
						AppendBytes(sb, BitConverter.GetBytes((float)Float(args, arg, "pack")), format.Little);
						break;
					case Kind.Double:
						AppendBytes(sb, BitConverter.GetBytes(Float(args, arg, "pack")), format.Little);
						break;
					case Kind.Char:
					{
						string s = Library55.String(args, arg, "pack");

						if (s.Length > size)
							throw ScriptRuntimeException.BadArgument(arg, "pack", "string longer than given size");

						sb.Append(s).Append('\0', (int)size - s.Length);
						break;
					}
					case Kind.String:
					{
						string s = Library55.String(args, arg, "pack");

						if (size < IntegerSize && (ulong)s.Length >= (1UL << ((int)size * 8)))
							throw ScriptRuntimeException.BadArgument(arg, "pack", "string length does not fit in given size");

						LongText.CheckLength((long)sb.Length + size + s.Length);
						executionContext.CheckBuffer(sb.Length + (int)size + s.Length);
						AppendInteger(sb, (ulong)s.Length, format.Little, (int)size, false);
						sb.Append(s);
						break;
					}
					case Kind.ZString:
					{
						string s = Library55.String(args, arg, "pack");

						if (s.IndexOf('\0') >= 0)
							throw ScriptRuntimeException.BadArgument(arg, "pack", "string contains zeros");

						LongText.CheckLength((long)sb.Length + s.Length + 1);
						executionContext.CheckBuffer(sb.Length + s.Length + 1);
						sb.Append(s).Append('\0');
						break;
					}
					default:
						if (kind == Kind.Padding)
							sb.Append('\0');

						arg--;
						break;
				}
			}

			executionContext.LibraryWork(sb.Length >> 4);
			return executionContext.Result(sb.ToString());
		}

		static DynValue packsize(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			Format format = new Format(Library55.String(args, 0, "packsize"));
			long total = 0;

			while (!format.AtEnd)
			{
				long size;
				int padding;
				Kind kind = format.Next(total, "packsize", out size, out padding);
				executionContext.LibraryWork(1);

				if (kind == Kind.String || kind == Kind.ZString)
					throw ScriptRuntimeException.BadArgument(0, "packsize", "variable-length format");

				size += padding;

				if (total > long.MaxValue - size)
					throw ScriptRuntimeException.BadArgument(0, "packsize", "format result too large");

				total += size;
			}

			return executionContext.Result(total);
		}

		// A number is read from bytes, one in each char. Text with other chars is no result of string.pack.
		static byte ByteOf(string data, int index)
		{
			char c = data[index];
			return c <= 255 ? (byte)c : throw StringLibrary55.NoByte(1, "unpack", index);
		}

		static long ReadInteger(string data, int pos, bool little, int size, bool signed)
		{
			ulong result = 0;
			int limit = size <= IntegerSize ? size : IntegerSize;

			for (int i = limit - 1; i >= 0; i--)
				result = (result << 8) | ByteOf(data, little ? pos + i : pos + size - 1 - i);

			if (size < IntegerSize)
			{
				if (signed)
				{
					ulong mask = 1UL << (size * 8 - 1);
					result = unchecked((result ^ mask) - mask);
				}
			}
			else if (size > IntegerSize)
			{
				int mask = !signed || (long)result >= 0 ? 0 : 0xFF;

				for (int i = limit; i < size; i++)
				{
					if (ByteOf(data, little ? pos + i : pos + size - 1 - i) != mask)
						throw new ScriptRuntimeException("{0}-byte integer does not fit into Lua Integer", size);
				}
			}

			return (long)result;
		}

		static byte[] ReadBytes(string data, int pos, int size, bool little)
		{
			byte[] bytes = new byte[size];

			for (int i = 0; i < size; i++)
				bytes[i] = ByteOf(data, pos + i);

			if (little != BitConverter.IsLittleEndian)
				Array.Reverse(bytes);

			return bytes;
		}

		static DynValue unpack(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			Format format = new Format(Library55.String(args, 0, "unpack"));
			string data = Library55.String(args, 1, "unpack");
			long first = Library55.IsGiven(args, 2) ? Library55.Integer(args, 2, "unpack") : 1;
			long start = StringLibrary55.Start(first, data.Length) - 1;

			if (start > data.Length)
				throw ScriptRuntimeException.BadArgument(2, "unpack", "initial position out of string");

			int pos = (int)start;
			List<DynValue> results = new List<DynValue>();

			while (!format.AtEnd)
			{
				long size;
				int padding;
				Kind kind = format.Next(pos, "unpack", out size, out padding);

				if (padding + size > data.Length - pos)
					throw ScriptRuntimeException.BadArgument(1, "unpack", "data string too short");

				pos += padding;

				if (results.Count >= TableModule.MaxUnpackResults)
					throw new ScriptRuntimeException("too many results");

				executionContext.LibraryWork(1);
				executionContext.CheckResults(results.Count);

				switch (kind)
				{
					case Kind.Int:
					case Kind.UInt:
						results.Add(DynValue.NewInteger(ReadInteger(data, pos, format.Little, (int)size, kind == Kind.Int)));
						break;
					case Kind.Float:
						results.Add(DynValue.NewNumber(BitConverter.ToSingle(ReadBytes(data, pos, 4, format.Little), 0)));
						break;
					case Kind.Double:
						results.Add(DynValue.NewNumber(BitConverter.ToDouble(ReadBytes(data, pos, 8, format.Little), 0)));
						break;
					case Kind.Char:
						results.Add(DynValue.NewString(LongText.Substring(data, pos, (int)size)));
						break;
					case Kind.String:
					{
						ulong length = (ulong)ReadInteger(data, pos, format.Little, (int)size, false);

						if (length > (ulong)(data.Length - pos - size))
							throw ScriptRuntimeException.BadArgument(1, "unpack", "data string too short");

						results.Add(DynValue.NewString(LongText.Substring(data, pos + (int)size, (int)length)));
						pos += (int)length;
						break;
					}
					case Kind.ZString:
					{
						int end = data.IndexOf('\0', pos);

						if (end < 0)
							throw ScriptRuntimeException.BadArgument(1, "unpack", "unfinished string for format 'z'");

						results.Add(DynValue.NewString(LongText.Substring(data, pos, end - pos)));
						pos = end + 1;
						break;
					}
				}

				pos += (int)size;
			}

			results.Add(DynValue.NewInteger(pos + 1));
			return DynValue.NewTuple(results.ToArray());
		}
	}
}
