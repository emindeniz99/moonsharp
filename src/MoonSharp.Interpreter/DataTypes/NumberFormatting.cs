using System;
using System.Globalization;
using System.Text;

namespace MoonSharp.Interpreter
{
	/// <summary>
	/// Turns numbers into text the same way on every runtime. .NET Core 3.0 and later print the shortest
	/// text that parses back to the same double; .NET Framework, Mono and Unity (Mono and IL2CPP) stop at
	/// 15 significant digits and print "0" for negative zero, so the same script printed 9007199254740992
	/// on one host and 9.00719925474099E+15 on another. This gives .NET Core's digits everywhere.
	/// </summary>
	internal static class NumberFormatting
	{
		const double SmallestNormal = 2.2250738585072014E-308;
		const double TwoPow53 = 9007199254740992.0;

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
				return ((long)d).ToString(CultureInfo.InvariantCulture);

			// Scientific text with the shortest precision, for example -7.598786874487429E+016.
			string sci = Scientific(d, ShortestPrecision(d));
			int ePos = sci.IndexOf('E');
			int start = sci[0] == '-' ? 1 : 0;
			string digits = sci.Substring(start, ePos - start).Replace(".", "").TrimEnd('0');
			int exponent = int.Parse(sci.Substring(ePos + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

			StringBuilder sb = new StringBuilder(digits.Length + 8);
			if (start == 1)
				sb.Append('-');

			if (exponent > -5 && exponent < 17)
			{
				if (exponent < 0)
				{
					sb.Append("0.").Append('0', -exponent - 1).Append(digits);
				}
				else if (digits.Length <= exponent + 1)
				{
					sb.Append(digits).Append('0', exponent + 1 - digits.Length);
				}
				else
				{
					sb.Append(digits, 0, exponent + 1).Append('.').Append(digits, exponent + 1, digits.Length - exponent - 1);
				}
			}
			else
			{
				sb.Append(digits[0]);
				if (digits.Length > 1)
					sb.Append('.').Append(digits, 1, digits.Length - 1);
				sb.Append('e').Append(exponent < 0 ? '-' : '+').Append(Math.Abs(exponent).ToString("00", CultureInfo.InvariantCulture));
			}

			return sb.ToString();
		}

		/// <summary>
		/// A number as a Lua 5.2 script writes it: C's "%.14g" (LUA_NUMBER_FMT), so 100 * 1.1 is "110" and 1 / 3 is
		/// "0.33333333333333". A whole number keeps all its digits up to 2^53, where Lua 5.2 goes to an exponent from
		/// 1e+15 on: no host that counts in doubles loses a digit of an id or an amount.
		/// </summary>
		internal static string ToLua52String(double d)
		{
			if (d >= -TwoPow53 && d <= TwoPow53 && Math.Floor(d) == d)
				return d == 0 && (1 / d) < 0 ? "-0" : ((long)d).ToString(CultureInfo.InvariantCulture);

			if (double.IsNaN(d))
				return "nan";

			if (double.IsInfinity(d))
				return d > 0 ? "inf" : "-inf";

			return CoreLib.StringLib.LuaFormatter.General(d, 14);
		}

		/// <summary>
		/// A float as Lua 5.5 writes it (tostringbuffFloat in lobject.c): C's "%.15g", or "%.17g" when 15
		/// digits do not read back as <paramref name="d"/>, and ".0" after a text that looks like an integer.
		/// </summary>
		internal static string ToLua55String(double d)
		{
			if (double.IsNaN(d))
				return "nan";

			if (double.IsInfinity(d))
				return d > 0 ? "inf" : "-inf";

			if (d == 0)
				return (1 / d) < 0 ? "-0.0" : "0.0";

			// At most six decimals and below 1e9, which is most of what a script prints: the quotient of an
			// integer of fewer than 16 digits and 1e6 is the double nearest to it, so those digits are "%.15g".
			double scaled = d * 1e6;

			if (scaled > -1e15 && scaled < 1e15 && Math.Floor(scaled) == scaled && scaled / 1e6 == d && (d >= 1e-4 || d <= -1e-4))
			{
				// The digits from the last one back; a format string and its pieces cost several times as much.
				long m = Math.Abs((long)scaled);
				long whole = m / 1000000;
				int fraction = (int)(m % 1000000);
				int decimals = 6;
				char[] text = new char[18]; // a sign, nine digits, the point, six decimals
				int at = text.Length;

				for (; decimals > 1 && fraction % 10 == 0; decimals--)
					fraction /= 10;

				for (; decimals > 0; decimals--, fraction /= 10)
					text[--at] = (char)('0' + fraction % 10);

				text[--at] = '.';

				do
				{
					text[--at] = (char)('0' + whole % 10);
					whole /= 10;
				}
				while (whole != 0);

				if (d < 0)
					text[--at] = '-';

				return new string(text, at, text.Length - at);
			}

			int precision = RoundTrips(Scientific(d, 15), d) ? 15 : 17;
			string sci = Scientific(d, precision);
			int ePos = sci.IndexOf('E');
			int start = sci[0] == '-' ? 1 : 0;
			string digits = sci.Substring(start, ePos - start).Replace(".", "").TrimEnd('0');
			int exponent = int.Parse(sci.Substring(ePos + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

			StringBuilder sb = new StringBuilder(digits.Length + 8);
			if (start == 1)
				sb.Append('-');

			if (exponent < -4 || exponent >= precision)
			{
				sb.Append(digits[0]);
				if (digits.Length > 1)
					sb.Append('.').Append(digits, 1, digits.Length - 1);
				sb.Append('e').Append(exponent < 0 ? '-' : '+').Append(Math.Abs(exponent).ToString("00", CultureInfo.InvariantCulture));
			}
			else if (exponent < 0)
			{
				sb.Append("0.").Append('0', -exponent - 1).Append(digits);
			}
			else if (digits.Length <= exponent + 1)
			{
				sb.Append(digits).Append('0', exponent + 1 - digits.Length).Append(".0");
			}
			else
			{
				sb.Append(digits, 0, exponent + 1).Append('.').Append(digits, exponent + 1, digits.Length - exponent - 1);
			}

			return sb.ToString();
		}

		// The fewest significant digits whose rounding reads back as d. For normal numbers a 15-digit
		// rounding already ends in zeros when fewer digits suffice; subnormals carry fewer digits, so a
		// 15-digit rounding can round-trip without being the shortest (5E-324).
		static int ShortestPrecision(double d)
		{
			int from = (d > -SmallestNormal && d < SmallestNormal) ? 1 : 15;

			for (int precision = from; precision < 17; precision++)
			{
				if (RoundTrips(Scientific(d, precision), d))
					return precision;
			}

			return 17;
		}

		static string Scientific(double d, int precision)
		{
			return d.ToString("E" + (precision - 1).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
		}

		// TryParse, not Parse: Mono and .NET Framework throw on a rounding above double.MaxValue
		// (1.79769313486232E+308) where .NET Core returns infinity.
		static bool RoundTrips(string s, double d)
		{
			double r;
			return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out r) && r == d;
		}
	}
}
