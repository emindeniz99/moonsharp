using System;
using System.Threading;
using MoonSharp.Interpreter.CoreLib.StringLib;

namespace MoonSharp.Interpreter
{
	/// <summary>
	/// Turns numbers into text the same way on every runtime. .NET Core 3.0 and later print the shortest
	/// text that parses back to the same double; .NET Framework, Mono and Unity (Mono and IL2CPP) stop at
	/// 15 significant digits and print "0" for negative zero, so the same script printed 9007199254740992
	/// on one host and 9.00719925474099E+15 on another. The digits here come from the exact value of the
	/// double by integer arithmetic (<see cref="LuaFormatter.Rounded"/>), and whether a text reads back as the
	/// number is decided the same way: no runtime formats or parses a number for them. Mono rounds the
	/// seventeenth digit of a tie away from zero and misreads numbers below 2.2e-308.
	/// </summary>
	internal static class NumberFormatting
	{
		const double TwoPow53 = 9007199254740992.0;

		// The powers of ten that a double holds exactly.
		static readonly double[] s_Exact =
		{
			1e0, 1e1, 1e2, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8, 1e9, 1e10, 1e11, 1e12, 1e13, 1e14, 1e15, 1e16, 1e17, 1e18, 1e19, 1e20, 1e21, 1e22,
		};

		/// <summary>10^<paramref name="k"/>, at most 10^22, which is exact.</summary>
		internal static double PowerOf10(int k)
		{
			return s_Exact[k];
		}

		// The texts of the whole numbers from 0 to 1023, each made when it is first asked for: a score, a level, an
		// index or a count is written again and again.
		static readonly string[] s_Small = new string[1024];

		// One buffer for the characters of a number. A thread takes it and puts it back; a second thread that
		// comes meanwhile makes its own.
		static char[] s_Buffer;

		// The longest text of a number has 24 characters: a sign, 17 digits, a point and "e-324".
		const int Longest = 24;

		// What a text may have for ".." to join it with a number in the buffer.
		const int JoinedText = 200;

		internal const int JoinBuffer = JoinedText + Longest;

		static char[] Rent()
		{
			return Interlocked.Exchange(ref s_Buffer, null) ?? new char[Longest];
		}

		static string Take(char[] buffer, int end)
		{
			string text = new string(buffer, 0, end);
			Volatile.Write(ref s_Buffer, buffer);
			return text;
		}

		/// <summary>
		/// The decimal digits of an integer, as C's "%lld".
		/// </summary>
		internal static string ToString(long i)
		{
			if ((ulong)i >= (ulong)s_Small.Length)
			{
				char[] buffer = Rent();
				return Take(buffer, Write(buffer, 0, i));
			}

			string small = s_Small[i];

			if (small == null)
			{
				char[] buffer = Rent();
				s_Small[i] = small = Take(buffer, Write(buffer, 0, i));
			}

			return small;
		}

		static int Write(char[] buffer, int at, long i)
		{
			ulong magnitude = (ulong)i;

			if (i < 0)
			{
				buffer[at++] = '-';
				magnitude = (ulong)(-i); // the least integer is its own negative, and 2^63 as ulong
			}

			if (magnitude <= uint.MaxValue)
			{
				// Ten digits at most, with the arithmetic of 32 bits, which a phone of 32 bits has.
				uint small = (uint)magnitude;
				int end = at + (small < 100000 ? (small < 100 ? (small < 10 ? 1 : 2) : small < 1000 ? 3 : small < 10000 ? 4 : 5)
					: small < 10000000 ? (small < 1000000 ? 6 : 7) : small < 100000000 ? 8 : small < 1000000000 ? 9 : 10);

				for (int k = end - 1; k >= at; k--)
				{
					uint tenth = small / 10;
					buffer[k] = (char)('0' + (small - tenth * 10));
					small = tenth;
				}

				return end;
			}

			int count = 10;

			while (count < 20 && magnitude >= LuaFormatter.Pow10(count))
				count++;

			Put(buffer, at, magnitude, count);
			return at + count;
		}

		static int Write(char[] buffer, int at, string text)
		{
			text.CopyTo(0, buffer, at, text.Length);
			return at + text.Length;
		}

		/// <summary>
		/// <paramref name="text"/> and a number as one string, as ".." joins them, with the string as the only
		/// allocation; null for a text too long for the buffer, or when <paramref name="number"/> is no number.
		/// <paramref name="buffer"/> is the caller's own, of <see cref="JoinBuffer"/> characters.
		/// </summary>
		internal static string Concat(char[] buffer, string text, ref Execution.VM.LuaValue number, bool numberFirst, bool lua55)
		{
			bool isFloat = number.Type == DataType.Number;
			double d = number.Number;

			// A small whole number is a text that is kept.
			if (isFloat ? !lua55 && d >= 0 && d < 1024 && Math.Floor(d) == d && (d != 0 || 1 / d > 0)
				: number.Type == Execution.VM.LuaValue.IntegerType && (ulong)number.Integer < 1024)
			{
				string small = ToString(isFloat ? (long)d : number.Integer);
				return numberFirst ? LongText.Concat(small, text) : LongText.Concat(text, small);
			}

			if (text.Length > JoinedText || (!isFloat && number.Type != Execution.VM.LuaValue.IntegerType))
				return null;

			int at = Append(buffer, numberFirst ? 0 : Write(buffer, 0, text), ref number, lua55);
			return new string(buffer, 0, numberFirst ? Write(buffer, at, text) : at);
		}

		/// <summary>
		/// Writes a text or a number after the first <paramref name="at"/> characters of the buffer that <see cref="Concat"/> uses. Returns
		/// where it ends, or -1 when the text does not fit or the value is neither.
		/// </summary>
		internal static int Append(char[] buffer, int at, ref Execution.VM.LuaValue value, bool lua55)
		{
			if (value.Type == DataType.String)
			{
				string text = (string)value.Object;
				return text != null && at + text.Length <= JoinedText ? Write(buffer, at, text) : -1;
			}

			return at > JoinedText ? -1
				: value.Type == Execution.VM.LuaValue.IntegerType ? Write(buffer, at, value.Integer)
				: value.Type != DataType.Number ? -1
				: lua55 ? WriteLua55(buffer, at, value.Number)
				: WriteLua52(buffer, at, value.Number);
		}

		/// <summary>
		/// .NET Core's shortest round-trip text in the invariant culture: the fewest significant digits that
		/// parse back to <paramref name="d"/>, written without an exponent when the decimal exponent is
		/// between -5 and 17 (exclusive), otherwise as 1.5e+17, with the small e of Lua. For example 0.30000000000000004,
		/// 10000000000000000, 1e+17, 1e-05, -0. Infinities and NaN are "inf", "-inf" and "nan", as in Lua, but
		/// without C's "-nan", whose sign depends on the processor.
		/// </summary>
		internal static string ToShortestString(double d)
		{
			if (d == 0)
				return (1 / d) < 0 ? "-0" : "0";

			if (double.IsNaN(d))
				return "nan";

			if (double.IsInfinity(d))
				return d > 0 ? "inf" : "-inf";

			if (d > -1e15 && d < 1e15 && Math.Floor(d) == d)
				return ToString((long)d);

			double ad = Math.Abs(d);
			int exponent, count;
			ulong digits = 0;

			// For normal numbers a 15-digit rounding already ends in zeros when fewer digits suffice; subnormals
			// carry fewer digits, so a 15-digit rounding can read back without being the shortest (5e-324).
			for (count = ad < SmallestNormal ? 1 : 15; ; count++)
			{
				digits = Digits(ad, count, out exponent);

				if (count == 17 || ReadsBack(digits, exponent - (count - 1), ad))
					break;
			}

			char[] buffer = Rent();
			return Take(buffer, Write(buffer, 0, d < 0, digits, count, exponent, exponent > -5 && exponent < 17, false));
		}

		const double SmallestNormal = 2.2250738585072014E-308;

		/// <summary>
		/// A number as a Lua 5.2 script writes it: C's "%.14g" (LUA_NUMBER_FMT), so 100 * 1.1 is "110" and 1 / 3 is
		/// "0.33333333333333". A whole number keeps all its digits up to 2^53, where Lua 5.2 goes to an exponent from
		/// 1e+15 on: no host that counts in doubles loses a digit of an id or an amount.
		/// </summary>
		internal static string ToLua52String(double d)
		{
			if (d >= 0 && d < 1024 && Math.Floor(d) == d && (d != 0 || 1 / d > 0))
				return ToString((long)d);

			char[] buffer = Rent();
			return Take(buffer, WriteLua52(buffer, 0, d));
		}

		static int WriteLua52(char[] buffer, int at, double d)
		{
			if (d >= -TwoPow53 && d <= TwoPow53 && Math.Floor(d) == d)
				return d == 0 && (1 / d) < 0 ? Write(buffer, at, "-0") : Write(buffer, at, (long)d);

			if (double.IsNaN(d))
				return Write(buffer, at, "nan");

			if (double.IsInfinity(d))
				return Write(buffer, at, d > 0 ? "inf" : "-inf");

			int exponent;
			ulong digits = Digits(Math.Abs(d), 14, out exponent);
			return Write(buffer, at, d < 0, digits, 14, exponent, exponent >= -4 && exponent < 14, false);
		}

		/// <summary>
		/// A float as Lua 5.5 writes it (tostringbuffFloat in lobject.c): C's "%.15g", or "%.17g" when 15
		/// digits do not read back as <paramref name="d"/>, and ".0" after a text that looks like an integer.
		/// </summary>
		internal static string ToLua55String(double d)
		{
			char[] buffer = Rent();
			return Take(buffer, WriteLua55(buffer, 0, d));
		}

		static int WriteLua55(char[] buffer, int at, double d)
		{
			if (double.IsNaN(d))
				return Write(buffer, at, "nan");

			if (double.IsInfinity(d))
				return Write(buffer, at, d > 0 ? "inf" : "-inf");

			if (d == 0)
				return Write(buffer, at, (1 / d) < 0 ? "-0.0" : "0.0");

			// At most six decimals and below 1e9, which is most of what a script prints: the quotient of an
			// integer of fewer than 16 digits and 1e6 is the double nearest to it, so those digits are "%.15g".
			double scaled = d * 1e6;

			if (scaled > -1e15 && scaled < 1e15 && Math.Floor(scaled) == scaled && scaled / 1e6 == d && (d >= 1e-4 || d <= -1e-4))
			{
				long m = (long)scaled;

				if (m < 0)
				{
					buffer[at++] = '-';
					m = -m;
				}

				long whole = m / 1000000;
				int fraction = (int)(m - whole * 1000000);
				int decimals = 6;

				for (; decimals > 1 && fraction % 10 == 0; decimals--)
					fraction /= 10;

				at = Write(buffer, at, whole);
				buffer[at++] = '.';
				Put(buffer, at, (ulong)fraction, decimals);
				return at + decimals;
			}

			double ad = Math.Abs(d);
			int exponent, count = 15;
			ulong digits = Digits(ad, 15, out exponent);

			if (!ReadsBack(digits, exponent - 14, ad))
				digits = Digits(ad, count = 17, out exponent);

			return Write(buffer, at, d < 0, digits, count, exponent, exponent >= -4 && exponent < count, true);
		}

		/// <summary>
		/// The <paramref name="count"/> significant digits (1 to 17) of <paramref name="ad"/>, a finite number above
		/// zero, rounded half to even from its exact value, and the decimal exponent of the first of them.
		/// </summary>
		static ulong Digits(double ad, int count, out int exponent)
		{
			long bits = BitConverter.DoubleToInt64Bits(ad);
			int binary = (int)(bits >> 52) - 1023;

			if (binary == -1023)
			{
				// A subnormal: the place of its highest bit.
				binary = -1075;

				for (long m = bits; m != 0; m >>= 1)
					binary++;
			}

			// log10(2) is a little more than 1233/4096: an estimate that is at most one too low or too high for the
			// power of two below the number, whose own exponent is that or one more. The count of digits settles it.
			exponent = (binary * 1233) >> 12;

			while (true)
			{
				ulong digits = LuaFormatter.Rounded(ad, exponent - (count - 1));

				if (digits >= LuaFormatter.Pow10(count))
				{
					exponent++;
				}
				else if (digits < LuaFormatter.Pow10(count - 1))
				{
					exponent--;
				}
				else if (digits == LuaFormatter.Pow10(count - 1))
				{
					// 1000...: the number itself, or a number just below it with an exponent that was estimated one
					// too high, so that it was rounded up one digit too early (9.999999999999998e-206 with 16 digits).
					ulong lower = LuaFormatter.Rounded(ad, exponent - count);

					if (lower >= LuaFormatter.Pow10(count))
						return digits;

					exponent--;
					return lower;
				}
				else
				{
					return digits;
				}
			}
		}

		/// <summary>
		/// Whether the decimal <paramref name="digits"/> * 10^<paramref name="scale"/> is read as
		/// <paramref name="ad"/>: whether no other double is nearer to it (and at the middle between two, whether
		/// <paramref name="ad"/> is the one with the even mantissa).
		/// </summary>
		static bool ReadsBack(ulong digits, int scale, double ad)
		{
			// Both operands are exact, so the one multiplication or division rounds as a reader of the text must.
			if (digits <= (ulong)TwoPow53 && scale >= -22 && scale <= 22)
				return (scale >= 0 ? (long)digits * s_Exact[scale] : (long)digits / s_Exact[-scale]) == ad;

			long bits = BitConverter.DoubleToInt64Bits(ad);
			int biased = (int)(bits >> 52);
			long mantissa = bits & 0xFFFFFFFFFFFFFL;
			int binary = biased == 0 ? -1074 : biased - 1075;

			if (biased != 0)
				mantissa |= 1L << 52;

			// The decimal, the number and the distance to the next double, all times 10^-scale and 2^-binary
			// where those are fractions.
			BigNatural text = new BigNatural(digits), number = new BigNatural((ulong)mantissa), step = new BigNatural(1);

			if (scale >= 0) text.MultiplyByPowerOf10(scale);
			else { number.MultiplyByPowerOf10(-scale); step.MultiplyByPowerOf10(-scale); }

			if (binary >= 0) { number.ShiftLeft(binary); step.ShiftLeft(binary); }
			else text.ShiftLeft(-binary);

			int order = text.CompareTo(number);

			if (order == 0)
				return true;

			BigNatural off = order > 0 ? text : number;
			off.Subtract(order > 0 ? number : text);
			off.ShiftLeft(1);

			// Below a power of two the doubles are half as far apart.
			if (order < 0 && mantissa == 1L << 52 && biased > 1)
			{
				off.ShiftLeft(1);
				return off.CompareTo(step) <= 0;
			}

			int side = off.CompareTo(step);
			return side < 0 || (side == 0 && (mantissa & 1) == 0);
		}

		/// <summary>
		/// Writes <paramref name="digits"/>, which has <paramref name="count"/> digits and whose first digit stands
		/// for 10^<paramref name="exponent"/>, without the zeros at its end: as C's "%g" writes it, with a point
		/// inside (<paramref name="plain"/>) or as 1.5e+17. <paramref name="float55"/> adds the ".0" of Lua 5.5 to
		/// a text that would look like an integer. Returns the length.
		/// </summary>
		static int Write(char[] buffer, int at, bool negative, ulong digits, int count, int exponent, bool plain, bool float55)
		{
			if (negative)
				buffer[at++] = '-';

			while (count > 1 && digits % 10 == 0)
			{
				digits /= 10;
				count--;
			}

			if (!plain)
			{
				// d.ddde+XX: the digits one place to the right, then the first of them before the point.
				Put(buffer, at + 1, digits, count);
				buffer[at] = buffer[at + 1];

				if (count > 1)
				{
					buffer[at + 1] = '.';
					at += count + 1;
				}
				else
				{
					at++;
				}

				buffer[at++] = 'e';
				buffer[at++] = exponent < 0 ? '-' : '+';

				int e = Math.Abs(exponent);

				if (e >= 100)
					buffer[at++] = (char)('0' + e / 100);

				buffer[at++] = (char)('0' + e / 10 % 10);
				buffer[at++] = (char)('0' + e % 10);
				return at;
			}

			if (exponent < 0)
			{
				buffer[at++] = '0';
				buffer[at++] = '.';

				for (int zeros = -exponent - 1; zeros > 0; zeros--)
					buffer[at++] = '0';

				Put(buffer, at, digits, count);
				return at + count;
			}

			if (count <= exponent + 1)
			{
				Put(buffer, at, digits, count);
				at += count;

				for (int zeros = exponent + 1 - count; zeros > 0; zeros--)
					buffer[at++] = '0';

				if (float55)
				{
					buffer[at++] = '.';
					buffer[at++] = '0';
				}

				return at;
			}

			// The digits one place to the right, then those before the point back by one.
			Put(buffer, at + 1, digits, count);

			for (int k = 0; k <= exponent; k++)
				buffer[at + k] = buffer[at + k + 1];

			buffer[at + exponent + 1] = '.';
			return at + count + 1;
		}

		static void Put(char[] buffer, int at, ulong digits, int count)
		{
			for (int k = at + count - 1; k >= at; k--)
			{
				ulong tenth = digits / 10;
				buffer[k] = (char)('0' + (int)(digits - tenth * 10));
				digits = tenth;
			}
		}
	}
}
