using System;
using System.Globalization;
using System.Text;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.CoreLib.StringLib
{
	/// <summary>
	/// string.format as Lua 5.2.4's str_format, with the conversions of C's printf as glibc writes them, in one
	/// pass over the format string into a reused StringBuilder.
	/// Floating-point conversions write the exact value of the double rounded to the requested digits (halfway
	/// cases to even), as glibc does, instead of using double.ToString: .NET Framework and Mono (and so Unity)
	/// round a 15-digit text there, so "%.2f" of 1.005 was "1.01" and "%.0f" of 2.5 was "3" on those runtimes
	/// and "1.00" and "2" on .NET Core and in Lua. The text is now the same on every runtime.
	/// Not as in C: the sign of a NaN is read from the double, so "%f" of 0/0 is "-nan" where the processor makes
	/// negative NaNs (x86, as Lua 5.2 there) and "nan" where it makes positive ones (ARM64, as native Lua there).
	/// </summary>
	internal static class LuaFormatter
	{
		[ThreadStatic]
		static StringBuilder t_Builder;

		[ThreadStatic]
		static char[] t_Scratch;

		// The text of one number conversion, and the decimal digits it is made from.
		[ThreadStatic]
		static StringBuilder t_Body;

		[ThreadStatic]
		static char[] t_Digits;

		static readonly char[] s_Nan = { 'n', 'a', 'n' }, s_NanUpper = { 'N', 'A', 'N' };
		static readonly char[] s_Inf = { 'i', 'n', 'f' }, s_InfUpper = { 'I', 'N', 'F' };

		const double TwoPow63 = 9223372036854775808.0;
		const double TwoPow64 = 18446744073709551616.0;

		static readonly ulong[] s_Pow10 =
		{
			1UL, 10UL, 100UL, 1000UL, 10000UL, 100000UL, 1000000UL, 10000000UL, 100000000UL, 1000000000UL,
			10000000000UL, 100000000000UL, 1000000000000UL, 10000000000000UL, 100000000000000UL,
			1000000000000000UL, 10000000000000000UL, 100000000000000000UL, 1000000000000000000UL,
			10000000000000000000UL,
		};

		struct Spec
		{
			public bool Left, Plus, Space, Alternate, Zero;
			public int Width;
			// -1 when the specifier has no '.'.
			public int Precision;
		}

		internal static DynValue Format(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			string fmt = LuaPatterns.CheckString(executionContext, args, 0, "format");
			Script script = executionContext.GetScript();
			char[] buffer = script.JoinBuffer();
			int i, arg;
			LuaValue[] items;
			int first, count = args.Slots(out items, out first);
			int written = FormatShort(script, buffer, fmt, items, first + 1, count - 1, out i, out arg);

			if (i == fmt.Length)
				return executionContext.Result(new string(buffer, 0, written));

			StringBuilder sb = t_Builder;
			if (sb == null)
				t_Builder = sb = new StringBuilder(128);
			sb.Length = 0;
			sb.Append(buffer, 0, written);

			string result = null;

			try
			{
				FormatInto(executionContext, sb, fmt, args, i, arg);
				result = LongText.ToString(sb);
			}
#if ENABLE_IL2CPP && !UNITY_6000_0_OR_NEWER
			catch (OutOfMemoryException) // a filter loses the stack trace of every exception: see Processing_LoopValue
			{
				if (!(t_Builder == sb))
					throw;

#else
			catch (OutOfMemoryException) when (t_Builder == sb) // no __tostring has run: see ToLuaString
			{
#endif
				throw ScriptRuntimeException.NotEnoughMemory();
			}
			finally
			{
				// After an error too: the thread must not keep a text that was too long for the memory.
				if (result == null || sb.Capacity > 4096)
					t_Builder = null;
			}

			return executionContext.Result(result);
		}

		/// <summary>
		/// The whole text, when <see cref="FormatShort"/> can write it; else null. The arguments after the format are the
		/// <paramref name="count"/> values from <paramref name="first"/> on.
		/// </summary>
		internal static string FormatLine(Script script, string fmt, LuaValue[] items, int first, int count)
		{
			char[] buffer = script.JoinBuffer();
			int i, arg;
			int written = FormatShort(script, buffer, fmt, items, first, count, out i, out arg);
			return i == fmt.Length ? new string(buffer, 0, written) : null;
		}

		/// <summary>
		/// The start of the text as long as it is what a line on a screen has: letters, %d and %.1f with or without a width and '0',
		/// %s of a string or a number. Stops before the first conversion that is anything else, or an error, or too long for the
		/// buffer: <paramref name="i"/> is its '%', <paramref name="arg"/> the number of arguments that are written. Runs no code of
		/// the script. Returns the length of the text.
		/// </summary>
		static int FormatShort(Script script, char[] buffer, string fmt, LuaValue[] items, int first, int count, out int i, out int arg)
		{
			const int Room = 100; // of a number: a width of 99

			int last = buffer.Length - Room, at = 0;
			bool lua55 = script.Lua55;
			arg = 0;

			for (i = 0; i < fmt.Length && at <= last; i++)
			{
				char c = fmt[i];

				if (c != '%')
				{
					buffer[at++] = c;
					continue;
				}

				int k = i + 1, width = 0, decimals = -1;
				c = k < fmt.Length ? fmt[k] : '\0';

				if (c == '%')
				{
					buffer[at++] = c;
					i = k;
					continue;
				}

				bool left = c == '-';

				if (left)
					c = ++k < fmt.Length ? fmt[k] : '\0';

				bool zero = c == '0' && !left;

				if (zero)
					c = ++k < fmt.Length ? fmt[k] : '\0';

				for (int d = 0; d < 2 && IsDigit(c) && (d > 0 || c != '0'); d++)
				{
					width = width * 10 + (c - '0');
					c = ++k < fmt.Length ? fmt[k] : '\0';
				}

				if (c == '.')
				{
					decimals = 0;
					c = ++k < fmt.Length ? fmt[k] : '\0';

					if (IsDigit(c))
					{
						decimals = c - '0';
						c = ++k < fmt.Length ? fmt[k] : '\0';
					}
				}

				if (arg >= count)
					return at;

				ref LuaValue v = ref items[first + arg];
				bool negative;
				ulong digits;

				if (c == 'd' && decimals < 0)
				{
					long l;

					if (v.Type == LuaValue.IntegerType)
						l = v.Integer;
					else if (!lua55 && v.Type == DataType.Number && v.Number > -1e15 && v.Number < 1e15)
						l = (long)v.Number;
					else
						return at;

					decimals = 0;
					negative = l < 0;
					digits = negative ? (ulong)-(l + 1) + 1 : (ulong)l;
				}
				else if (c == 'f' && decimals <= 6 && (v.Type == DataType.Number || v.Type == LuaValue.IntegerType))
				{
					double d = v.Type == DataType.Number ? v.Number : v.Integer;
					negative = BitConverter.DoubleToInt64Bits(d) < 0;
					d = Math.Abs(d);

					if (!(d < 1e12))
						return at;

					if (decimals < 0)
						decimals = 6;

					digits = Rounded(d, -decimals);
				}
				else
				{
					if (c != 's' || zero || decimals >= 0)
						return at;

					// C, and so Lua 5.2, ends a string at a zero, which with a width is an error in Lua 5.5. A number can have
					// a __tostring.
					if (v.Type == DataType.String ? v.Object == null || ((!lua55 || k != i + 1) && ((string)v.Object).IndexOf('\0') >= 0) : script.GetTypeMetatable(DataType.Number) != null)
						return at;

					int end = NumberFormatting.Append(buffer, at, ref v, lua55);

					if (end < 0)
						return at;

					int pad = width - (end - at);

					if (pad > 0)
					{
						if (!left)
							Array.Copy(buffer, at, buffer, at + pad, end - at);

						for (int p = left ? end : at, stop = p + pad; p < stop; p++)
							buffer[p] = ' ';

						end += pad;
					}

					at = end;
					arg++;
					i = k;
					continue;
				}

				int begin = at;
				at = AppendShort(buffer, at, digits, decimals, negative, left ? 0 : width, zero);

				while (left && at - begin < width)
					buffer[at++] = ' ';

				arg++;
				i = k;
			}

			return at;
		}

		// digits / 10^decimals, with padding before the sign, or zeros after it.
		static int AppendShort(char[] buffer, int at, ulong digits, int decimals, bool negative, int width, bool zero)
		{
			int length = 1;

			for (ulong t = digits; t >= 10; t /= 10)
				length++;

			if (length <= decimals)
				length = decimals + 1;

			int number = length;
			length += (decimals > 0 ? 1 : 0) + (negative ? 1 : 0);
			int pad = width - length;

			if (negative && zero)
				buffer[at++] = '-';

			for (; pad > 0; pad--)
				buffer[at++] = zero ? '0' : ' ';

			if (negative && !zero)
				buffer[at++] = '-';

			int end = at + number + (decimals > 0 ? 1 : 0);

			for (int k = 0, p = end; k < number; k++, digits /= 10)
			{
				if (k == decimals && k > 0)
					buffer[--p] = '.';

				buffer[--p] = (char)('0' + (int)(digits % 10));
			}

			return end;
		}

		// Numbers and strings are read without creating a DynValue; anything else converts or fails as before.
		static double CheckNumber(CallbackArguments args, int arg)
		{
			LuaValue v = args.GetLuaValue(arg);
			return v.Type == DataType.Number ? v.Number : args.AsType(arg, "format", DataType.Number).Number;
		}

		static double CheckFloat(ScriptExecutionContext executionContext, CallbackArguments args, int arg)
		{
			if (!executionContext.Lua55)
				return CheckNumber(args, arg);

			LuaValue v = Lua55.Library55.Number(args, arg, "format");
			return Lua55.Library55.Float(ref v);
		}

		// %p: the number in the text of the value (or one made of a string's characters), or "(null)" for a value
		// without one.
		static string Address(ScriptExecutionContext executionContext, CallbackArguments args, int arg)
		{
			object o = args.GetLuaValue(arg).Object;
			string text = o as string;

			if (text != null)
			{
				// Not GetHashCode, which .NET makes another one in every process.
				uint hash = 2166136261;

				foreach (char c in text)
					hash = unchecked((hash ^ c) * 16777619);

				return "0x" + hash.ToString("x12", CultureInfo.InvariantCulture);
			}

			RefIdObject counted = o as RefIdObject;
			return counted != null ? "0x" + counted.NumberIn(executionContext.GetScript()).ToString("x8", CultureInfo.InvariantCulture) : "(null)";
		}

		// Lua 5.3 and later: an integer, or a float or a numeral with the value of one.
		static long CheckInteger(CallbackArguments args, int arg)
		{
			LuaValue v = args.GetLuaValue(arg);
			long i;

			if (v.Type == LuaValue.IntegerType)
				return v.Integer;

			v = Lua55.Library55.Number(args, arg, "format");

			if (!Lua55.Library55.TryInteger(ref v, out i))
				throw ScriptRuntimeException.BadArgument(args.NumberInMessage(arg), "format", "number has no integer representation");

			return i;
		}

		// %q of a value that is no string, in Lua 5.4 and later: text that reads back as the same value.
		static void AppendLiteral(StringBuilder sb, CallbackArguments args, int arg)
		{
			LuaValue v = args.GetLuaValue(arg);

			switch (v.Type)
			{
				case LuaValue.IntegerType:
					sb.Append(v.Integer == long.MinValue ? "0x8000000000000000" : LuaInteger.ToString(v.Integer));
					break;
				case DataType.Number:
					if (double.IsNaN(v.Number))
						sb.Append("(0/0)");
					else if (double.IsInfinity(v.Number))
						sb.Append(v.Number > 0 ? "1e9999" : "-1e9999");
					else
						AppendFloat(sb, v.Number, 'a', new Spec { Precision = -1 });
					break;
				case DataType.Nil:
				case DataType.Void:
					sb.Append("nil");
					break;
				case DataType.Boolean:
					sb.Append(v.Number != 0 ? "true" : "false");
					break;
				default:
					throw ScriptRuntimeException.BadArgument(args.NumberInMessage(arg), "format", "value has no literal form");
			}
		}

		static bool IsDigit(char c)
		{
			return c >= '0' && c <= '9';
		}

		// The flags of a conversion as bits, 0 for any other character. string.IndexOf costs more to call
		// than these comparisons.
		const int MinusFlag = 1, PlusFlag = 2, SpaceFlag = 4, HashFlag = 8, ZeroFlag = 16;
		const int PrecisionSeen = 32; // beside the flags: the conversion had a '.'

		static int Flag(char c)
		{
			return c == '-' ? MinusFlag : c == '+' ? PlusFlag : c == ' ' ? SpaceFlag : c == '#' ? HashFlag : c == '0' ? ZeroFlag : 0;
		}

		// Lua 5.5's getformat refuses a specification of 21 or more flags, digits and periods.
		const int MaxSpec55 = 21;

		// Lua 5.4's checkformat: each conversion takes the flags that C defines for it, a width of two digits
		// that does not start with '0', and a precision where it means something. i is after the '%'.
		static void CheckSpec55(string fmt, int i, CallbackArguments args, int arg)
		{
			// First the usual shape in one pass: flags, a width, a precision, the conversion. Anything that
			// this does not accept is looked at again below, which finds the error or accepts it after all.
			int at = i, seen = 0, allowed = 0;

			// Every flag is at or below '0'; a digit of a width and a conversion are above it.
			for (int flag; at < fmt.Length && fmt[at] <= '0' && (flag = Flag(fmt[at])) != 0; at++)
				seen |= flag;

			int digits = at;

			while (at < fmt.Length && IsDigit(fmt[at]))
				at++;

			digits = at - digits;

			if (at < fmt.Length && fmt[at] == '.')
			{
				int from = ++at;

				while (at < fmt.Length && IsDigit(fmt[at]))
					at++;

				digits = Math.Max(digits, at - from);
				seen |= PrecisionSeen;
			}

			switch (at < fmt.Length ? fmt[at] : '\0')
			{
				case 's': allowed = MinusFlag | PrecisionSeen; break;
				case 'd': case 'i': allowed = MinusFlag | PlusFlag | ZeroFlag | SpaceFlag | PrecisionSeen; break;
				case 'x': case 'X': allowed = MinusFlag | HashFlag | ZeroFlag | PrecisionSeen; break;
				case 'f': case 'g': case 'e': allowed = MinusFlag | PlusFlag | SpaceFlag | HashFlag | ZeroFlag | PrecisionSeen; break;
				default: seen = -1; break; // the rarer conversions, and what is none
			}

			if ((seen & ~allowed) == 0 && digits <= 2 && at - i < MaxSpec55)
				return;

			int end = i;

			while (end < fmt.Length && (IsDigit(fmt[end]) || fmt[end] == '.' || Flag(fmt[end]) != 0))
				end++;

			if (end - i >= MaxSpec55)
				throw new ScriptRuntimeException("invalid format (too long)");

			char conversion = end < fmt.Length ? fmt[end] : '\0';
			int flags;
			bool precision = true;

			switch (conversion)
			{
				case 'c': case 'p': flags = MinusFlag; precision = false; break;
				case 's': flags = MinusFlag; break;
				case 'd': case 'i': flags = MinusFlag | PlusFlag | ZeroFlag | SpaceFlag; break;
				case 'u': flags = MinusFlag | ZeroFlag; break;
				case 'o': case 'x': case 'X': flags = MinusFlag | HashFlag | ZeroFlag; break;
				case 'a': case 'A': case 'e': case 'E': case 'f': case 'g': case 'G': flags = MinusFlag | PlusFlag | SpaceFlag | HashFlag | ZeroFlag; break;
				case 'q':
					if (end != i)
						throw new ScriptRuntimeException("specifier '%q' cannot have modifiers");
					return;
				default:
					throw new ScriptRuntimeException("invalid conversion '%{0}' to 'format'", fmt.Substring(i, Math.Min(end + 1, fmt.Length) - i));
			}

			// Nothing between the '%' and the conversion: nothing to check.
			if (end == i)
				return;

			int p = i;

			while ((Flag(fmt[p]) & flags) != 0)
				p++;

			if (fmt[p] != '0')
			{
				for (int d = 0; d < 2 && IsDigit(fmt[p]); d++)
					p++;

				if (fmt[p] == '.' && precision)
				{
					p++;

					for (int d = 0; d < 2 && IsDigit(fmt[p]); d++)
						p++;
				}
			}

			if (p != end)
			{
				// Lua reads the number of most conversions before it looks at the flags.
				if ("diouxX".IndexOf(conversion) >= 0)
					CheckInteger(args, arg);
				else if ("feEgG".IndexOf(conversion) >= 0)
					Lua55.Library55.Number(args, arg, "format");

				throw new ScriptRuntimeException("invalid conversion specification: '%{0}'", fmt.Substring(i, end + 1 - i));
			}
		}

		// The interrupt handler can call Lua, and that string.format.
		static void Work(ScriptExecutionContext executionContext, StringBuilder sb, int units)
		{
			t_Builder = null;
			executionContext.LibraryWork(units);
			t_Builder = sb;
		}

		// From character i of the format string on, after the conversions of arg arguments.
		static void FormatInto(ScriptExecutionContext executionContext, StringBuilder sb, string fmt, CallbackArguments args, int i, int arg)
		{
			int n = fmt.Length;
			int argCount = args.Count;
			bool lua55 = executionContext.Lua55;
			int turns = 0;

			while (i < n)
			{
				if ((++turns & 63) == 0)
					Work(executionContext, sb, 512); // 1.5 us for a long float

				executionContext.CheckBuffer(sb.Length);
				int pct = fmt.IndexOf('%', i);
				if (pct < 0)
				{
					sb.Append(fmt, i, n - i);
					break;
				}

				if (pct > i)
					sb.Append(fmt, i, pct - i);

				i = pct + 1;

				if (i < n && fmt[i] == '%')
				{
					sb.Append('%');
					i++;
					continue;
				}

				if (++arg >= argCount)
					throw ScriptRuntimeException.BadArgument(args.NumberInMessage(arg), "format", "no value");

				if (lua55)
					CheckSpec55(fmt, i, args, arg);

				// Lua 5.2's scanformat: flags, up to two width digits, '.', up to two precision digits.
				Spec spec = new Spec { Precision = -1 };
				int flagStart = i;

				for (; i < n; i++)
				{
					char f = fmt[i];
					if (f == '-') spec.Left = true;
					else if (f == '+') spec.Plus = true;
					else if (f == ' ') spec.Space = true;
					else if (f == '#') spec.Alternate = true;
					else if (f == '0') spec.Zero = true;
					else break;
				}

				if (i - flagStart >= 6 && !lua55) // Lua 5.5 counts the characters instead, in CheckSpec55
					throw new ScriptRuntimeException("invalid format (repeated flags)");

				for (int d = 0; d < 2 && i < n && IsDigit(fmt[i]); d++, i++)
					spec.Width = spec.Width * 10 + (fmt[i] - '0');

				if (i < n && fmt[i] == '.')
				{
					i++;
					spec.Precision = 0;
					for (int d = 0; d < 2 && i < n && IsDigit(fmt[i]); d++, i++)
						spec.Precision = spec.Precision * 10 + (fmt[i] - '0');
				}

				if (i < n && IsDigit(fmt[i]))
					throw new ScriptRuntimeException("invalid format (width or precision too long)");

				// The format string ends in a '\0' for this scan, as in C.
				char ch = i < n ? fmt[i] : '\0';
				i++;

				switch (ch)
				{
					case 'c':
						// Lua 5.3 and later take an integer, or a float that is one.
						AppendPadded(sb, lua55 ? ToChar(CheckInteger(args, arg)) : ToChar(CheckNumber(args, arg)), spec);
						break;
					case 'd':
					case 'i':
						{
							if (lua55)
							{
								long integer = CheckInteger(args, arg);
								AppendInteger(sb, integer < 0 ? (ulong)(-(integer + 1)) + 1 : (ulong)integer, integer < 0, ch, spec);
								break;
							}

							double d = CheckNumber(args, arg);
							if (!(d >= -TwoPow63 && d < TwoPow63))
								throw ScriptRuntimeException.BadArgument(args.NumberInMessage(arg), "format", "not a number in proper range");
							long l = (long)d;
							AppendInteger(sb, l < 0 ? (ulong)(-(l + 1)) + 1 : (ulong)l, l < 0, ch, spec);
							break;
						}
					case 'o':
					case 'u':
					case 'x':
					case 'X':
						{
							if (lua55)
							{
								AppendInteger(sb, (ulong)CheckInteger(args, arg), false, ch, spec);
								break;
							}

							double d = CheckNumber(args, arg);
							// (-1, 2^64): what Lua 5.2's cast to an unsigned 64-bit integer keeps within one of the value.
							if (!(d > -1 && d < TwoPow64))
								throw ScriptRuntimeException.BadArgument(args.NumberInMessage(arg), "format", "not a non-negative number in proper range");
							ulong u = d < TwoPow63 ? (ulong)(long)d : (ulong)(long)(d - TwoPow63) | 0x8000000000000000UL;
							AppendInteger(sb, u, false, ch, spec);
							break;
						}
					case 'e':
					case 'E':
					case 'f':
					case 'g':
					case 'G':
					case 'a':
					case 'A':
						AppendFloat(sb, CheckFloat(executionContext, args, arg), ch, spec);
						break;
					case 'p' when lua55:
						AppendStringArg(sb, Address(executionContext, args, arg), spec);
						break;
					case 'q':
						if (lua55 && args.GetLuaValue(arg).Type != DataType.String)
						{
							AppendLiteral(sb, args, arg);
							break;
						}

						AppendQuoted(executionContext, sb, LuaPatterns.CheckString(executionContext, args, arg, "format"));
						break;
					case 's':
						string text = ToLuaString(executionContext, args, arg);

						// Without a modifier Lua 5.3 and later take the whole string, zeros too.
						if (lua55 && fmt[i - 2] == '%')
						{
							LongText.Append(sb, text);
							break;
						}

						if (lua55 && text.IndexOf('\0') >= 0)
							throw ScriptRuntimeException.BadArgument(args.NumberInMessage(arg), "format", "string contains zeros");

						AppendStringArg(sb, text, spec);
						break;
					default:
						throw new ScriptRuntimeException("invalid option '%" + ch + "' to 'format'");
				}
			}
		}

		/// <summary>
		/// %c: the number truncated to an integer. 0 to 65535 is that UTF-16 character, as before (Lua 5.2 keeps
		/// the low byte, which is the same for 0 to 255); anything else gives its low byte, as Lua 5.2 does
		/// (luaL_checkint, then C's unsigned char): -1 is 255, and a number outside the 64-bit range gives 0.
		/// </summary>
		static char ToChar(double d)
		{
			return ToChar(d >= -TwoPow63 && d < TwoPow63 ? (long)d : 0);
		}

		static char ToChar(long l)
		{
			return l >= 0 && l <= 0xFFFF ? (char)l : (char)(l & 0xFF);
		}

		/// <summary>One character padded with spaces to the width ('0' pads with spaces too, as glibc does).</summary>
		static void AppendPadded(StringBuilder sb, char c, Spec spec)
		{
			int pad = spec.Width - 1;
			if (!spec.Left && pad > 0)
				sb.Append(' ', pad);
			sb.Append(c);
			if (spec.Left && pad > 0)
				sb.Append(' ', pad);
		}

		/// <summary>
		/// %d %i %o %u %x %X: the precision is the minimum number of digits (0 with a precision of 0 has none),
		/// and with a precision '0' does not pad; '#' adds "0x" to a non-zero hexadecimal number and a leading 0 to
		/// an octal one; '+' and ' ' sign the signed conversions only.
		/// </summary>
		static void AppendInteger(StringBuilder sb, ulong magnitude, bool negative, char conv, Spec spec)
		{
			char[] buf = Scratch(24 + Math.Max(spec.Precision, 0));
			int p = buf.Length;
			int radix = conv == 'o' ? 8 : (conv == 'x' || conv == 'X') ? 16 : 10;
			string digits = conv == 'X' ? "0123456789ABCDEF" : "0123456789abcdef";

			if (!(magnitude == 0 && spec.Precision == 0))
			{
				ulong v = magnitude;
				do
				{
					buf[--p] = digits[(int)(v % (ulong)radix)];
					v /= (ulong)radix;
				}
				while (v != 0);
			}

			while (buf.Length - p < spec.Precision)
				buf[--p] = '0';

			if (conv == 'o' && spec.Alternate && (p == buf.Length || buf[p] != '0'))
				buf[--p] = '0';

			string prefix = "";
			if (conv == 'd' || conv == 'i')
				prefix = negative ? "-" : spec.Plus ? "+" : spec.Space ? " " : "";
			else if (spec.Alternate && magnitude != 0 && radix == 16)
				prefix = conv == 'X' ? "0X" : "0x";

			AppendField(sb, prefix, buf, p, buf.Length - p, spec, spec.Zero && spec.Precision < 0);
		}

		/// <summary>
		/// Writes sign or prefix and body padded to the width: spaces before them, zeros between them
		/// (<paramref name="zeroPad"/>, not with '-'), or spaces after them with '-'.
		/// </summary>
		static void AppendField(StringBuilder sb, string prefix, char[] body, int start, int length, Spec spec, bool zeroPad)
		{
			int pad = spec.Width - prefix.Length - length;

			if (pad > 0 && !spec.Left && !zeroPad)
				sb.Append(' ', pad);
			sb.Append(prefix);
			if (pad > 0 && !spec.Left && zeroPad)
				sb.Append('0', pad);
			sb.Append(body, start, length);
			if (pad > 0 && spec.Left)
				sb.Append(' ', pad);
		}

		static char[] Scratch(int length)
		{
			char[] buf = t_Scratch;
			if (buf == null || buf.Length < length)
				t_Scratch = buf = new char[Math.Max(length, 128)];
			return buf;
		}

		// --------------------------------------------------------------------------------------------------------
		// Floating point
		// --------------------------------------------------------------------------------------------------------

		static void AppendFloat(StringBuilder sb, double d, char conv, Spec spec)
		{
			bool upper = conv == 'E' || conv == 'G' || conv == 'A';
			bool negative = BitConverter.DoubleToInt64Bits(d) < 0;
			string sign = negative ? "-" : spec.Plus ? "+" : spec.Space ? " " : "";

			if (double.IsNaN(d) || double.IsInfinity(d))
			{
				char[] text = double.IsNaN(d) ? (upper ? s_NanUpper : s_Nan) : (upper ? s_InfUpper : s_Inf);
				AppendField(sb, sign, text, 0, text.Length, spec, false);
				return;
			}

			double ad = Math.Abs(d);

			if (conv == 'f')
			{
				// %.2f, the most frequent of them: from the digits to the field, without a builder between.
				int decimals = spec.Precision < 0 ? 6 : spec.Precision;
				int count = RoundedDigits(ad, -decimals);
				char[] digits = t_Digits;
				char[] text = Scratch(count + decimals + 2);
				int n = 0, from = 0;

				if (count <= decimals)
					text[n++] = '0';

				while (from < count - decimals)
					text[n++] = digits[from++];

				if (decimals > 0 || spec.Alternate)
					text[n++] = '.';

				for (int zeros = decimals - count; zeros > 0; zeros--)
					text[n++] = '0';

				while (from < count)
					text[n++] = digits[from++];

				AppendField(sb, sign, text, 0, n, spec, spec.Zero);
				return;
			}

			StringBuilder body = t_Body;
			if (body == null)
				t_Body = body = new StringBuilder(64);
			body.Length = 0;
			string prefix = sign;

			switch (conv)
			{
				case 'e':
				case 'E':
					AppendExponential(body, ad, spec.Precision < 0 ? 6 : spec.Precision, spec.Alternate, conv);
					break;
				case 'g':
				case 'G':
					AppendGeneral(body, ad, spec.Precision < 0 ? 6 : spec.Precision == 0 ? 1 : spec.Precision, spec.Alternate, upper);
					break;
				default:
					prefix = sign + (upper ? "0X" : "0x");
					AppendHexFloat(body, ad, spec.Precision, spec.Alternate, upper);
					break;
			}

			char[] buf = Scratch(body.Length);
			body.CopyTo(0, buf, 0, body.Length);
			AppendField(sb, prefix, buf, 0, body.Length, spec, spec.Zero);
		}

		// The <count> digits of round(ad * 10^decimals) in t_Digits, with a decimal point before the last
		// <decimals> of them.
		static void AppendWithPoint(StringBuilder sb, int count, int decimals, bool alternate)
		{
			char[] digits = t_Digits;

			if (count <= decimals)
			{
				sb.Append('0');
				if (decimals > 0 || alternate)
					sb.Append('.');
				sb.Append('0', decimals - count);
				sb.Append(digits, 0, count);
				return;
			}

			sb.Append(digits, 0, count - decimals);
			if (decimals > 0 || alternate)
				sb.Append('.');
			sb.Append(digits, count - decimals, decimals);
		}

		/// <summary>
		/// The digits of <paramref name="ad"/> (positive or zero) rounded to <paramref name="precision"/> + 1
		/// significant digits, into t_Digits, and the decimal exponent of the first one.
		/// </summary>
		static void SignificantDigits(double ad, int precision, out int exponent)
		{
			if (ad == 0)
			{
				exponent = 0;
				char[] zeros = DigitBuffer(precision + 1);
				for (int k = 0; k <= precision; k++)
					zeros[k] = '0';
				return;
			}

			// The logarithm is only an estimate; the digit count of the rounded result settles it.
			exponent = (int)Math.Floor(Math.Log10(ad));

			for (int attempt = 0; ; attempt++)
			{
				int count = RoundedDigits(ad, exponent - precision);

				if (count == precision + 1 || attempt == 4)
				{
					// 10^precision can also come from an exponent estimated one too high (1e-7 is just below
					// 10^-7): one exponent lower, the digits fit unless they round up to a power of ten there too.
					bool powerOfTen = IsPowerOfTen(count);

					if (powerOfTen && RoundedDigits(ad, exponent - 1 - precision) == precision + 1)
					{
						exponent--;
						return;
					}

					// Write the power of ten back (the check above overwrote it).
					if (powerOfTen)
						RoundedDigits(ad, exponent - precision);

					return;
				}

				exponent += count > precision + 1 ? 1 : -1;
			}
		}

		static bool IsPowerOfTen(int count)
		{
			char[] digits = t_Digits;
			if (digits[0] != '1')
				return false;
			for (int k = 1; k < count; k++)
				if (digits[k] != '0')
					return false;
			return true;
		}

		/// <summary>%e: d.ddde+XX, at least two exponent digits.</summary>
		static void AppendExponential(StringBuilder sb, double ad, int precision, bool alternate, char e)
		{
			int exponent;
			SignificantDigits(ad, precision, out exponent);

			sb.Append(t_Digits[0]);
			if (precision > 0 || alternate)
				sb.Append('.');
			sb.Append(t_Digits, 1, precision);
			AppendExponent(sb, e, exponent);
		}

		static void AppendExponent(StringBuilder sb, char e, int exponent)
		{
			sb.Append(e).Append(exponent < 0 ? '-' : '+');
			exponent = Math.Abs(exponent);
			if (exponent >= 100)
				sb.Append((char)('0' + exponent / 100));
			sb.Append((char)('0' + exponent / 10 % 10)).Append((char)('0' + exponent % 10));
		}

		/// <summary>
		/// %g: %e when the exponent X of the %e form is below -4 or not below the precision P, otherwise %f with
		/// P - 1 - X decimals; trailing zeros (and a trailing point) go unless '#'.
		/// </summary>
		static void AppendGeneral(StringBuilder sb, double ad, int precision, bool alternate, bool upper)
		{
			int exponent;
			SignificantDigits(ad, precision - 1, out exponent);
			int start = sb.Length;

			if (exponent < -4 || exponent >= precision)
			{
				sb.Append(t_Digits[0]);
				if (precision > 1 || alternate)
					sb.Append('.');
				sb.Append(t_Digits, 1, precision - 1);
				if (!alternate)
					TrimZeros(sb, start);
				AppendExponent(sb, upper ? 'E' : 'e', exponent);
			}
			else
			{
				// The same digits as the %e form: precision significant digits.
				AppendWithPoint(sb, precision, precision - 1 - exponent, alternate);
				if (!alternate)
					TrimZeros(sb, start);
			}
		}

		static void TrimZeros(StringBuilder sb, int start)
		{
			int point = -1;
			for (int k = start; k < sb.Length; k++)
				if (sb[k] == '.')
					point = k;

			if (point < 0)
				return;

			int end = sb.Length;
			while (end > point + 1 && sb[end - 1] == '0')
				end--;
			if (end == point + 1)
				end = point;
			sb.Length = end;
		}

		/// <summary>
		/// %a: 0x1.hhhp+d for normal numbers, 0x0.hhhp-1022 for subnormals; without a precision as many hex digits
		/// as the value needs, with one rounded half to even (the leading digit can become 2, as in glibc).
		/// </summary>
		static void AppendHexFloat(StringBuilder sb, double ad, int precision, bool alternate, bool upper)
		{
			long bits = BitConverter.DoubleToInt64Bits(ad);
			int biased = (int)(bits >> 52) & 0x7FF;
			ulong fraction = (ulong)bits & 0xFFFFFFFFFFFFFUL;
			ulong lead = biased == 0 ? 0UL : 1UL;
			int exponent = ad == 0 ? 0 : biased == 0 ? -1022 : biased - 1023;
			int digits = 13;

			if (precision < 0)
			{
				while (digits > 0 && (fraction & 0xF) == 0)
				{
					fraction >>= 4;
					digits--;
				}
			}
			else if (precision < 13)
			{
				int dropped = (13 - precision) * 4;
				ulong rest = fraction & ((1UL << dropped) - 1);
				ulong half = 1UL << (dropped - 1);
				fraction >>= dropped;
				digits = precision;

				if (rest > half || (rest == half && (((digits == 0 ? lead : fraction) & 1) == 1)))
				{
					fraction++;
					if (fraction >> (digits * 4) != 0)
					{
						fraction &= (1UL << (digits * 4)) - 1;
						lead++;
					}
				}
			}

			string hex = upper ? "0123456789ABCDEF" : "0123456789abcdef";
			sb.Append(hex[(int)lead]);

			if (digits > 0 || precision > 0 || alternate)
				sb.Append('.');

			for (int k = digits - 1; k >= 0; k--)
				sb.Append(hex[(int)((fraction >> (k * 4)) & 0xF)]);

			for (int k = digits; k < precision; k++)
				sb.Append('0');

			sb.Append(upper ? 'P' : 'p').Append(exponent < 0 ? '-' : '+').Append(Math.Abs(exponent).ToString(CultureInfo.InvariantCulture));
		}

		static char[] DigitBuffer(int length)
		{
			char[] buf = t_Digits;
			if (buf == null || buf.Length < length)
				t_Digits = buf = new char[Math.Max(length, 64)];
			return buf;
		}

		/// <summary>
		/// Writes the decimal digits of round(<paramref name="ad"/> / 10^<paramref name="k"/>), the exact value of
		/// the double rounded half to even ("0" for zero), into t_Digits and returns their count. A 128-bit path
		/// covers the common cases (up to 19 decimals of a number below about 10^19, and integers below 2^64);
		/// BigNatural does the rest.
		/// </summary>
		static int RoundedDigits(double ad, int k)
		{
			ulong q;
			BigNatural big;

			if (TryRounded(ad, k, out q, out big))
				return WriteDigits(q);

			return big.TakeDigits(DigitBuffer(big.DigitsAtMost));
		}

		/// <summary>
		/// round(<paramref name="ad"/> / 10^<paramref name="k"/>) as <see cref="RoundedDigits"/> rounds it, for a
		/// result that the caller knows to be below 2^64.
		/// </summary>
		internal static ulong Rounded(double ad, int k)
		{
			ulong q;
			BigNatural big;
			return TryRounded(ad, k, out q, out big) ? q : big.Low;
		}

		internal static ulong Pow10(int exponent)
		{
			return s_Pow10[exponent];
		}

		// The rounded quotient in q when 128 bits are enough for it, otherwise in big.
		static bool TryRounded(double ad, int k, out ulong q, out BigNatural big)
		{
			big = null;
			long bits = BitConverter.DoubleToInt64Bits(ad);
			int biased = (int)(bits >> 52) & 0x7FF;
			ulong m = (ulong)bits & 0xFFFFFFFFFFFFFUL;
			int e;

			if (biased == 0)
			{
				e = -1074;
			}
			else
			{
				m |= 1UL << 52;
				e = biased - 1075;
			}

			q = 0;

			if (m == 0)
				return true;

			while ((m & 1) == 0)
			{
				m >>= 1;
				e++;
			}

			if (TryRoundSmall(m, e, k, out q))
				return true;

			// Twice ad / 10^k, where ad = m * 2^e, without its fraction: the last bit is the half.
			big = new BigNatural(m << 1);
			bool more = false; // whether there was a fraction

			if (e > 0) big.ShiftLeft(e);

			if (k < 0) big.MultiplyByPowerOf10(-k);
			else more = big.DivideByPowerOf10(k);

			if (e < 0) more |= big.ShiftRight(-e);

			more |= (big.Low & 2) != 0; // a half goes to the even number
			bool half = big.ShiftRight(1);

			if (half && more)
				big.AddOne();

			return false;
		}

		static int WriteDigits(ulong v)
		{
			int count = 1;
			for (ulong t = v; t >= 10; t /= 10)
				count++;

			char[] buf = DigitBuffer(count);
			for (int k = count - 1; k >= 0; k--)
			{
				buf[k] = (char)('0' + (int)(v % 10));
				v /= 10;
			}

			return count;
		}

		static bool TryRoundSmall(ulong m, int e, int k, out ulong q)
		{
			q = 0;

			if (k > 0)
			{
				// An integer below 2^64 divided by 10^k.
				if (e < 0 || e > 11 || k >= s_Pow10.Length)
					return false;
				ulong n = m << e;
				if ((n >> e) != m)
					return false;
				ulong d = s_Pow10[k];
				q = n / d;
				ulong r = n - q * d;
				if (r > d - r || (r == d - r && (q & 1) == 1))
					q++;
				return true;
			}

			if (-k >= s_Pow10.Length)
				return false;

			// m * 10^-k as 128 bits; m < 2^53 and 10^19 < 2^64, so it fits.
			ulong hi, lo;
			Multiply(m, s_Pow10[-k], out hi, out lo);

			if (e >= 0)
			{
				if (hi != 0 || e >= 64 || (e > 0 && (lo >> (64 - e)) != 0))
					return false;
				q = lo << e;
				return true;
			}

			int s = -e;
			int cmp;

			if (s >= 128)
			{
				// Below 2^117 against half of 2^128 or more.
				return true;
			}
			else if (s < 64)
			{
				if ((hi >> s) != 0)
					return false;
				q = (lo >> s) | (hi << (64 - s));
				ulong rest = lo & ((1UL << s) - 1);
				cmp = rest.CompareTo(1UL << (s - 1));
			}
			else if (s == 64)
			{
				q = hi;
				cmp = lo.CompareTo(1UL << 63);
			}
			else
			{
				int t = s - 64;
				q = hi >> t;
				ulong restHi = hi & ((1UL << t) - 1);
				ulong halfHi = 1UL << (t - 1);
				cmp = restHi != halfHi ? restHi.CompareTo(halfHi) : (lo == 0 ? 0 : 1);
			}

			if (cmp > 0 || (cmp == 0 && (q & 1) == 1))
			{
				if (q == ulong.MaxValue)
					return false;
				q++;
			}

			return true;
		}

		static void Multiply(ulong a, ulong b, out ulong hi, out ulong lo)
		{
			ulong aLo = (uint)a, aHi = a >> 32, bLo = (uint)b, bHi = b >> 32;
			ulong ll = aLo * bLo, lh = aLo * bHi, hl = aHi * bLo, hh = aHi * bHi;
			ulong mid = (ll >> 32) + (uint)lh + (uint)hl;
			lo = (mid << 32) | (uint)ll;
			hi = hh + (lh >> 32) + (hl >> 32) + (mid >> 32);
		}

		// --------------------------------------------------------------------------------------------------------
		// Strings
		// --------------------------------------------------------------------------------------------------------

		/// <summary>%s takes any value, as Lua 5.2's luaL_tolstring: its __tostring, or tostring's text.</summary>
		static string ToLuaString(ScriptExecutionContext executionContext, CallbackArguments args, int arg)
		{
			LuaValue v = args.GetLuaValue(arg);
			if (v.Type == DataType.String)
				return (string)v.Object;

			DynValue value = args[arg];
			DynValue meta = executionContext.GetMetamethod(value, "__tostring");

			if (meta == null || meta.IsNil())
				return executionContext.ToPrintString(value);

			// It may call string.format, which must not clear the text written so far.
			t_Builder = null;
			DynValue r = executionContext.Call(meta, value).ToScalar();

			if (r.Type != DataType.String && r.Type != DataType.Number)
				throw new ScriptRuntimeException("'__tostring' must return a string");

			return executionContext.ToPrintString(r);
		}

		/// <summary>
		/// %s: a string of 100 characters or more without a precision goes in whole; otherwise it ends at its
		/// first '\0' (C's sprintf sees a C string), the precision cuts it, and spaces pad it to the width.
		/// </summary>
		static void AppendStringArg(StringBuilder sb, string s, Spec spec)
		{
			if (spec.Precision < 0 && s.Length >= 100)
			{
				LongText.Append(sb, s);
				return;
			}

			int most = spec.Precision >= 0 ? Math.Min(spec.Precision, s.Length) : s.Length;
			int len = s.IndexOf('\0', 0, most);
			if (len < 0)
				len = most;

			int pad = spec.Width - len;
			if (!spec.Left && pad > 0)
				sb.Append(' ', pad);
			sb.Append(s, 0, len);
			if (spec.Left && pad > 0)
				sb.Append(' ', pad);
		}

		/// <summary>
		/// %q as Lua 5.2's addquoted: '"', '\\' and a newline get a backslash, other control characters (0-31, 127)
		/// become \ddd (three digits when a digit follows), and flags, width and precision are ignored.
		/// </summary>
		static void AppendQuoted(ScriptExecutionContext executionContext, StringBuilder sb, string s)
		{
			sb.Append('"');
			for (int k = 0; k < s.Length; k++)
			{
				if ((k & 16383) == 16383)
				{
					Work(executionContext, sb, 2048);
					executionContext.CheckBuffer(sb.Length);
				}

				char c = s[k];
				if (c == '"' || c == '\\' || c == '\n')
				{
					sb.Append('\\').Append(c);
				}
				else if (c < 32 || c == 127)
				{
					sb.Append('\\');
					if (k + 1 < s.Length && IsDigit(s[k + 1]))
						sb.Append(((int)c).ToString("000", CultureInfo.InvariantCulture));
					else
						sb.Append(((int)c).ToString(CultureInfo.InvariantCulture));
				}
				else
				{
					sb.Append(c);
				}
			}
			sb.Append('"');
		}
	}
}
