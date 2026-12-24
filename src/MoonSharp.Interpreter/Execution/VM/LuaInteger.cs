using System;
using System.Globalization;

namespace MoonSharp.Interpreter.Execution.VM
{
	/// <summary>
	/// The rules of the integer subtype of Lua 5.3 and later (manual 3.4.1 to 3.4.4), without the VM: exact
	/// conversions and comparisons between integers and floats, floor division, modulo, shifts and numerals.
	/// </summary>
	internal static class LuaInteger
	{
		const double TwoPow63 = 9223372036854775808.0;
		const long TwoPow53 = 1L << 53;

		/// <summary>
		/// The integer with the value of <paramref name="d"/>, if there is one.
		/// </summary>
		public static bool TryFromDouble(double d, out long i)
		{
			if (d >= -TwoPow63 && d < TwoPow63)
			{
				i = (long)d;
				return i == d;
			}

			i = 0;
			return false;
		}

		/// <summary>
		/// Whether the double nearest to <paramref name="i"/> has the value of <paramref name="i"/>.
		/// </summary>
		public static bool FitsDouble(long i)
		{
			double d = i;
			return d < TwoPow63 && (long)d == i;
		}

		public static bool Equals(long i, double f)
		{
			long j;
			return TryFromDouble(f, out j) && j == i;
		}

		// As LTintfloat and its siblings in lvm.c: an integer below 2^53 compares as a float; else the float is
		// rounded to an integer, towards the side that keeps the answer.
		public static bool Less(long i, double f)
		{
			if (i > -TwoPow53 && i < TwoPow53) return i < f;
			if (f >= TwoPow63) return true;
			if (f > -TwoPow63) return i < (long)Math.Ceiling(f);
			return false;
		}

		public static bool LessEq(long i, double f)
		{
			if (i > -TwoPow53 && i < TwoPow53) return i <= f;
			if (f >= TwoPow63) return true;
			if (f >= -TwoPow63) return i <= (long)Math.Floor(f);
			return false;
		}

		public static bool Less(double f, long i)
		{
			if (i > -TwoPow53 && i < TwoPow53) return f < i;
			if (f >= TwoPow63) return false;
			if (f >= -TwoPow63) return (long)Math.Floor(f) < i;
			return f < 0;
		}

		public static bool LessEq(double f, long i)
		{
			if (i > -TwoPow53 && i < TwoPow53) return f <= i;
			if (f >= TwoPow63) return false;
			if (f > -TwoPow63) return (long)Math.Ceiling(f) <= i;
			return f < 0;
		}

		/// <summary>
		/// a // b for b other than 0: the quotient rounded towards minus infinity.
		/// </summary>
		public static long FloorDivide(long a, long b)
		{
			if (b == -1)
				return unchecked(-a);

			long q = a / b;

			if ((a ^ b) < 0 && q * b != a)
				q--;

			return q;
		}

		/// <summary>
		/// a % b for b other than 0: the remainder of <see cref="FloorDivide"/>, with the sign of b.
		/// </summary>
		public static long Modulo(long a, long b)
		{
			if (b == -1)
				return 0;

			long m = a % b;

			if (m != 0 && (m ^ b) < 0)
				m += b;

			return m;
		}

		/// <summary>
		/// a % b on floats as Lua 5.4 computes it (luai_nummod): 5 % math.huge is 5, where Lua 5.2 gives nan.
		/// </summary>
		public static double Modulo(double a, double b)
		{
			double m = a % b;

			if (m > 0 ? b < 0 : (m < 0 && b > 0))
				m += b;

			return m;
		}

		/// <summary>
		/// x &lt;&lt; n: zeros come in, a count of 64 or more gives 0 and a negative count shifts right.
		/// </summary>
		public static long ShiftLeft(long x, long n)
		{
			if (n <= -64 || n >= 64)
				return 0;

			return n >= 0 ? (long)((ulong)x << (int)n) : (long)((ulong)x >> (int)-n);
		}

		public static long ShiftRight(long x, long n)
		{
			if (n <= -64 || n >= 64)
				return 0;

			return n >= 0 ? (long)((ulong)x >> (int)n) : (long)((ulong)x << (int)-n);
		}

		public static string ToString(long i)
		{
			return i.ToString(CultureInfo.InvariantCulture);
		}

		/// <summary>
		/// Reads <paramref name="s"/> as an integer numeral (l_str2int): decimal digits that fit 64 bits, or
		/// hexadecimal digits, which wrap around; with an optional sign and surrounding whitespace.
		/// </summary>
		public static bool TryParse(string s, out long result)
		{
			result = 0;
			int i = 0, n = s.Length;

			// c is the character at i, or 0 at the end, and is read once: il2cpp calls a method for it.
			char c = n > 0 ? s[0] : '\0';

			while (CoreLib.BasicModule.IsLuaSpace(c)) c = ++i < n ? s[i] : '\0';

			bool neg = c == '-';

			if (neg || c == '+')
				c = ++i < n ? s[i] : '\0';

			ulong a = 0;
			bool any = false;
			char x = c == '0' && i + 1 < n ? s[i + 1] : '\0';

			if (x == 'x' || x == 'X')
			{
				for (i += 2; ; i++)
				{
					c = i < n ? s[i] : '\0';
					int digit;

					if (c >= '0' && c <= '9') digit = c - '0';
					else if (c >= 'a' && c <= 'f') digit = c - 'a' + 10;
					else if (c >= 'A' && c <= 'F') digit = c - 'A' + 10;
					else break;

					a = unchecked(a * 16 + (ulong)digit);
					any = true;
				}
			}
			else
			{
				for (; c >= '0' && c <= '9'; c = ++i < n ? s[i] : '\0')
				{
					ulong digit = (ulong)(c - '0');

					// More than 2^63 (or 2^63 itself without a minus sign) is not an integer: the numeral is a float.
					if (a > (ulong)long.MaxValue / 10 || (a == (ulong)long.MaxValue / 10 && digit > (ulong)(long.MaxValue % 10) + (neg ? 1UL : 0UL)))
						return false;

					a = a * 10 + digit;
					any = true;
				}
			}

			while (CoreLib.BasicModule.IsLuaSpace(c)) c = ++i < n ? s[i] : '\0';

			if (!any || i != n)
				return false;

			result = unchecked(neg ? (long)(0UL - a) : (long)a);
			return true;
		}

		/// <summary>
		/// Reads <paramref name="s"/> as a numeral of Lua 5.5: an integer where it is one, else a float.
		/// </summary>
		public static bool TryParseNumber(string s, out LuaValue value)
		{
			long i;
			double d;

			if (TryParse(s, out i))
			{
				value = LuaValue.FromInteger(i);
				return true;
			}

			if (CoreLib.BasicModule.TryParseLuaNumber(s, out d))
			{
				value = LuaValue.FromNumber(d);
				return true;
			}

			value = LuaValue.Nil;
			return false;
		}
	}
}
