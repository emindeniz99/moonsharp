using System;
using System.Threading;

namespace JsEngine
{
	// Numbers from text and to text, with whole numbers only: Mono and older IL2CPP builds misread and misprint some, so no runtime is asked.
	//
	// The shortest digits are found as Raffaello Giulietti's Schubfach does it ("The Schubfach way to render doubles", 2020), with powers of ten of 128 bits. The
	// same powers read a text: from below and from above, and where the two differ the digits are compared with the exact point between two doubles.
	static class Numerals
	{
		const int LeastPower = -343, MostPower = 324;
		// 10^k * 2^(127 - floor(log2(10^k))), rounded up; made when it is first asked for. The high half is written last: it is never 0.
		static readonly ulong[] s_High = new ulong[MostPower - LeastPower + 1], s_Low = new ulong[MostPower - LeastPower + 1];
		static readonly double[] s_Exact = { 1e0, 1e1, 1e2, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8, 1e9, 1e10, 1e11, 1e12, 1e13, 1e14, 1e15, 1e16, 1e17, 1e18, 1e19, 1e20, 1e21, 1e22 };
		static readonly uint[] s_Five = { 1, 5, 25, 125, 625, 3125, 15625, 78125, 390625, 1953125, 9765625, 48828125, 244140625, 1220703125 };

		// ---- to text ----

		// Number::toString(d, 10).
		public static string ToText(double d)
		{
			if (double.IsNaN(d))
				return "NaN";

			if (double.IsInfinity(d))
				return d > 0 ? "Infinity" : "-Infinity";

			Span<char> text = stackalloc char[Longest];
			// Not ToString of the span: it asks IL2CPP for the type of its characters, 600 instructions.
			return new string(text.Slice(0, Write(d, text)));
		}

		public const int Longest = 32;

		// The same of a finite number, for a caller with a buffer. Returns the length.
		public static int Write(double d, Span<char> text)
		{
			double size = Math.Abs(d);
			int at = 0;

			if (d < 0)
				text[at++] = '-';

			if (size < 1e15 && Math.Floor(size) == size)
			{
				int length = at + Length((ulong)size);
				Digits((ulong)size, text, at, length);
				return length;
			}

			Span<char> digits = stackalloc char[20];
			int point, count = Shortest(size, digits, out point);

			if (point > 21 || point < -5)
				return Scientific(digits, count, count, point - 1, text, at);

			return Plain(digits, count, point, Math.Max(0, count - point), text, at);
		}

		// How many decimal digits: 1 for 0.
		static int Length(ulong n)
		{
			int length = 1;

			for (ulong more = 10; more <= n; more *= 10)
				length++;

			return length;
		}

		// Fills the places from start to end with the last digits of a whole number, zeros before them.
		static void Digits(ulong n, Span<char> text, int start, int end)
		{
			while (end > start)
			{
				// Nine at a time: 32 bits are divided faster.
				ulong more = n / 1000000000;
				uint part = (uint)(n - more * 1000000000);

				for (int least = Math.Max(start, end - 9); end > least;)
				{
					uint next = part / 10;
					text[--end] = (char)('0' + (part - next * 10));
					part = next;
				}

				n = more;
			}
		}

		// The value is 0.ddd * 10^point; the digits end in no zero.
		static int Shortest(double d, Span<char> digits, out int point)
		{
			ulong n;
			int exponent = 0;
			double scaled = d * 1e6;

			// Fewer than 16 digits that are read as d are the only such ones: true of whole numbers and of most with a few decimals.
			if (d < 1e15 && Math.Floor(d) == d)
				n = (ulong)d;
			else if (scaled < 1e15 && Math.Floor(scaled) == scaled && scaled / 1e6 == d)
			{
				n = (ulong)scaled;
				exponent = -6;
			}
			else
				n = Schubfach(BitConverter.DoubleToInt64Bits(d), out exponent);

			for (; n % 10 == 0; n /= 10)
				exponent++;

			int count = Length(n);
			Digits(n, digits, 0, count);
			point = count + exponent;
			return count;
		}

		static ulong Schubfach(long bits, out int exponent)
		{
			int biased = (int)(bits >> 52);
			ulong c = (ulong)bits & 0xFFFFFFFFFFFFF;
			bool closer = c == 0 && biased > 1; // the next double below is half as far away
			int q = biased == 0 ? -1074 : biased - 1075;

			if (biased != 0)
				c |= 1UL << 52;

			ulong odd = c & 1;
			int k = (q * 1262611 - (closer ? 524031 : 0)) >> 22, h = q + Log2OfPower(-k) + 1;
			ulong high, low = Power(-k, out high);
			ulong lower = Scale(high, low, 4 * c - (closer ? 1UL : 2UL) << h) + odd;
			ulong middle = Scale(high, low, 4 * c << h);
			ulong upper = Scale(high, low, 4 * c + 2 << h) - odd;
			ulong s = middle / 4;

			if (s >= 10)
			{
				ulong tenth = s / 10;
				bool below = lower <= 40 * tenth, above = 40 * tenth + 40 <= upper;

				if (below != above)
				{
					exponent = k + 1;
					return above ? tenth + 1 : tenth;
				}
			}

			exponent = k;
			bool under = lower <= 4 * s, over = 4 * s + 4 <= upper;

			if (under != over)
				return over ? s + 1 : s;

			ulong half = 4 * s + 2;
			return middle > half || middle == half && (s & 1) != 0 ? s + 1 : s;
		}

		// The highest 64 of 192 bits; the last of them is 1 if anything that counts follows.
		static ulong Scale(ulong high, ulong low, ulong by)
		{
			ulong middle, unused, top = Multiply(high, low, by, out middle, out unused);
			return middle > 1 ? top | 1 : top;
		}

		static ulong Multiply(ulong a, ulong b, out ulong low)
		{
			ulong a0 = (uint)a, a1 = a >> 32, b0 = (uint)b, b1 = b >> 32;
			ulong p00 = a0 * b0, p01 = a0 * b1, p10 = a1 * b0;
			ulong middle = (p00 >> 32) + (uint)p01 + (uint)p10;
			low = middle << 32 | (uint)p00;
			return a1 * b1 + (p01 >> 32) + (p10 >> 32) + (middle >> 32);
		}

		// The same with 128 bits, of which it gives the highest 64.
		static ulong Multiply(ulong high, ulong low, ulong by, out ulong middle, out ulong rest)
		{
			ulong more = Multiply(low, by, out rest), top = Multiply(high, by, out middle);
			middle += more;
			return middle < more ? top + 1 : top;
		}

		static int Log2OfPower(int k) { return (k * 1741647) >> 19; }

		static ulong Power(int k, out ulong high)
		{
			int at = k - LeastPower;
			high = Volatile.Read(ref s_High[at]);

			if (high != 0)
				return s_Low[at];

			// 5^k, or 2^n / 5^-k with a quotient of more than 128 bits. Its highest 128 bits are what is wanted.
			var words = new uint[36];
			int count = 1, more = Math.Abs(k);
			words[0] = 1;

			if (k < 0)
			{
				count = (more * 7 / 3 + 1 + 160) / 32 + 1;
				words[0] = 0;
				words[count - 1] = 1;
			}

			for (; more > 0; more -= 13)
			{
				uint by = s_Five[Math.Min(more, 13)];

				if (k > 0)
					Multiply(words, ref count, by);
				else
					Divide(words, ref count, by);
			}

			int shift = 0;

			while (words[count - 1] << shift >> 31 == 0)
				shift++;

			ulong low = 0;
			bool rest = k < 0;

			for (int n = 0; n < count || n < 4; n++)
			{
				uint word = n < count ? words[count - 1 - n] << shift : 0;

				if (shift > 0 && n + 1 < count)
					word |= words[count - 2 - n] >> 32 - shift;

				if (n < 2)
					high = high << 32 | word;
				else if (n < 4)
					low = low << 32 | word;
				else
					rest |= word != 0;
			}

			if (rest && ++low == 0)
				high++;

			s_Low[at] = low;
			Volatile.Write(ref s_High[at], high);
			return low;
		}

		static void Multiply(uint[] words, ref int count, uint by)
		{
			ulong carry = 0;

			for (int k = 0; k < count; k++)
			{
				carry += (ulong)words[k] * by;
				words[k] = (uint)carry;
				carry >>= 32;
			}

			if (carry != 0)
				words[count++] = (uint)carry;
		}

		static uint Divide(uint[] words, ref int count, uint by)
		{
			ulong rest = 0;

			for (int k = count - 1; k >= 0; k--)
			{
				rest = rest << 32 | words[k];
				words[k] = (uint)(rest / by);
				rest %= by;
			}

			while (count > 0 && words[count - 1] == 0)
				count--;

			return (uint)rest;
		}

		// All digits of m * 2^q, which are 767 at most: the value is 0.ddd * 10^point.
		static char[] Expand(ulong m, int q, out int count, out int point)
		{
			for (; (m & 1) == 0; m >>= 1)
				q++;

			// m * 2^q, or m * 5^-q / 10^-q.
			var words = new uint[4 + (q > 0 ? q / 32 : -q * 7 / 96)];
			int length = m >> 32 == 0 ? 1 : 2, more = Math.Abs(q);
			words[0] = (uint)m;
			words[1] = (uint)(m >> 32);

			for (int step = q > 0 ? 31 : 13; more > 0; more -= step)
				Multiply(words, ref length, q > 0 ? 1u << Math.Min(more, 31) : s_Five[Math.Min(more, 13)]);

			var digits = new char[length * 10 + 9];
			int at = digits.Length;

			while (length > 0)
			{
				uint part = Divide(words, ref length, 1000000000);

				for (int k = 0; k < 9; k++, part /= 10)
					digits[--at] = (char)('0' + part % 10);
			}

			while (digits[at] == '0')
				at++;

			count = digits.Length - at;
			point = count + Math.Min(q, 0);
			Array.Copy(digits, at, digits, 0, count);
			return digits;
		}

		static char[] Expand(double d, out int count, out int point)
		{
			long bits = BitConverter.DoubleToInt64Bits(d) & long.MaxValue;
			int biased = (int)(bits >> 52);
			ulong m = (ulong)bits & 0xFFFFFFFFFFFFF;
			return Expand(biased == 0 ? m : m | 1UL << 52, biased == 0 ? -1074 : biased - 1075, out count, out point);
		}

		// Only the first keep digits; a 5 after them rounds up.
		static void Round(char[] digits, ref int count, ref int point, int keep)
		{
			if (keep >= count)
				return;

			bool up = keep >= 0 && digits[keep] >= '5';
			count = Math.Max(keep, 0);

			if (!up)
				return;

			while (count > 0 && digits[count - 1] == '9')
				count--;

			if (count > 0)
			{
				digits[count - 1]++;
				return;
			}

			digits[0] = '1';
			count = 1;
			point++;
		}

		// 123.4500 with so many decimals.
		static int Plain(Span<char> digits, int count, int point, int decimals, Span<char> text, int at)
		{
			if (point <= 0)
				text[at++] = '0';

			for (int k = 0; k < point; k++)
				text[at++] = k < count ? digits[k] : '0';

			if (decimals > 0)
				text[at++] = '.';

			for (int k = point; k < point + decimals; k++)
				text[at++] = k >= 0 && k < count ? digits[k] : '0';

			return at;
		}

		// 1.23e+45 with length digits.
		static int Scientific(Span<char> digits, int count, int length, int exponent, Span<char> text, int at)
		{
			for (int k = 0; k < length; k++)
			{
				if (k == 1)
					text[at++] = '.';

				text[at++] = k < count ? digits[k] : '0';
			}

			text[at++] = 'e';
			text[at++] = exponent < 0 ? '-' : '+';
			exponent = Math.Abs(exponent);

			for (int part = exponent >= 100 ? 100 : exponent >= 10 ? 10 : 1; part > 0; part /= 10)
				text[at++] = (char)('0' + exponent / part % 10);

			return at;
		}

		// Number.prototype.toFixed of a finite number below 1e21, with 0 to 100 decimals.
		public static string Fixed(double d, int decimals)
		{
			Span<char> text = stackalloc char[128];
			int at = 0, count = 0, point = 0;
			char[] digits = null;
			ulong scaled;

			if (d < 0)
				text[at++] = '-';

			if (decimals <= 17 && Scaled(d, decimals, out scaled))
			{
				int end = at + Math.Max(Length(scaled) - decimals, 1);
				Digits(scaled / (ulong)s_Exact[decimals], text, at, end);

				if (decimals > 0)
				{
					text[end] = '.';
					Digits(scaled, text, end + 1, end + 1 + decimals);
					end += 1 + decimals;
				}

				return new string(text.Slice(0, end));
			}

			if (d != 0)
			{
				digits = Expand(d, out count, out point);
				Round(digits, ref count, ref point, point + decimals);
			}

			// Nothing is left: all places are zeros.
			if (count == 0)
				point = 0;

			return new string(text.Slice(0, Plain(digits, count, point, decimals, text, at)));
		}

		// 1,234.568 with least to most decimals (100 at most). The shortest digits are rounded, as ICU does it, and not the exact ones.
		public static string Grouped(double d, int least, int most)
		{
			var digits = new char[20];
			var text = new char[310 + 103 + 101];
			int count = 0, point = 0, at = 0;

			if (d != 0)
				count = Shortest(Math.Abs(d), digits, out point);

			Round(digits, ref count, ref point, point + most);

			// 1.0001 with three decimals is 1.
			while (count > 0 && digits[count - 1] == '0')
				count--;

			if (count == 0)
				point = 0;

			if (d < 0 || 1 / d < 0)
				text[at++] = '-';

			int start = at, whole = start + Math.Max(1, point);
			at = Plain(digits, count, point, Math.Max(least, count - point), text, at);

			for (int k = whole - 3; k > start; k -= 3)
			{
				Array.Copy(text, k, text, k + 1, at++ - k);
				text[k] = ',';
			}

			return new string(text, 0, at);
		}

		// Number.prototype.toExponential of a finite number, with 0 to 100 decimals, or -1: as many as the number has.
		public static string Exponential(double d, int decimals)
		{
			Span<char> text = stackalloc char[128], room = stackalloc char[20];
			int at = 0, count = 0, point = 1;

			if (d < 0)
				text[at++] = '-';

			if (decimals < 0 && d != 0)
			{
				count = Shortest(Math.Abs(d), room, out point);
				return new string(text.Slice(0, Scientific(room, count, count, point - 1, text, at)));
			}

			Span<char> digits = Rounded(d, decimals + 1, room, out count, out point);
			return new string(text.Slice(0, Scientific(digits, count, Math.Max(decimals, 0) + 1, point - 1, text, at)));
		}

		// |d| * 10^k as the nearest whole number, a half up. False where the 128 bits of the power do not tell, and if the number is large or d has fewer than 53 bits.
		static bool Scaled(double d, int k, out ulong n)
		{
			long bits = BitConverter.DoubleToInt64Bits(d) & long.MaxValue;
			int down = 1075 - (int)(bits >> 52), drop = down + 10 - Log2OfPower(k);
			n = 0;

			// |d| is m / 2^down, and m * 1000 fits.
			if (k >= 0 && k <= 3 && down > 0 && down < 64)
			{
				n = ((ulong)bits & 0xFFFFFFFFFFFFF | 1UL << 52) * (ulong)s_Exact[k] + (1UL << down - 1) >> down;
				return true;
			}

			if (bits >> 52 == 0 || drop < 1 || k < LeastPower || k > MostPower)
				return false;

			if (drop > 64)
				return true;

			ulong high, middle, unused, low = Power(k, out high), top = Multiply(high, low, (ulong)bits << 11 | 1UL << 63, out middle, out unused), rest = top << 64 - drop;
			n = drop == 64 ? 0 : top >> drop;

			// The power is rounded up, so what looks like a half can be less; 5^55 is the last one that 128 bits hold.
			if (rest == 1UL << 63 && middle == 0 && (k < 0 || k > 55))
				return false;

			if (rest >= 1UL << 63)
				n++;

			return true;
		}

		// The first keep digits of |d|, in room if they fit.
		static Span<char> Rounded(double d, int keep, Span<char> room, out int count, out int point)
		{
			count = 0;
			point = 1;

			if (d == 0)
				return room;

			if (keep <= 17)
			{
				ulong n;
				int least = ((int)(BitConverter.DoubleToInt64Bits(d) >> 52 & 2047) - 1023) * 1262611 >> 22; // 10^least is not more than |d|

				for (; Scaled(d, keep - 1 - least, out n); least++)
					if (n < (ulong)s_Exact[keep])
					{
						count = keep;
						point = least + 1;
						Digits(n, room, 0, keep);
						return room;
					}
			}

			char[] digits = Expand(d, out count, out point);
			Round(digits, ref count, ref point, keep);
			return digits;
		}

		// Number.prototype.toPrecision of a finite number, with 1 to 100 digits.
		public static string Precision(double d, int length)
		{
			Span<char> text = stackalloc char[128], room = stackalloc char[20], digits = Rounded(d, length, room, out int count, out int point);
			int at = 0;

			if (d < 0)
				text[at++] = '-';

			at = point < -5 || point > length ? Scientific(digits, count, length, point - 1, text, at) : Plain(digits, count, point, length - point, text, at);
			return new string(text.Slice(0, at));
		}

		// Number.prototype.toString(radix) of a finite number. The language leaves the digits after the point open; these are V8's: as many as tell the number
		// from its neighbours.
		public static string InRadix(double d, int radix)
		{
			// In base 2 there are 1074 places after the point and 1024 before it; if the number is neither large nor small, 72 and 53.
			const double Large = 9007199254740992;
			double value = Math.Abs(d);
			bool isUsual = value < Large && (value > 1e-6 || value == 0);
			Span<char> text = isUsual ? stackalloc char[160] : new char[2200];
			int middle = isUsual ? 60 : 1100, end = middle, start = middle;
			double whole = value < Large ? (long)value : value, part = value - whole;

			if (part > 0)
			{
				double near = Math.Max(double.Epsilon, 0.5 * (BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(value) + 1) - value));
				text[end++] = '.';

				do
				{
					part *= radix;
					near *= radix;
					int digit = (int)part;
					text[end++] = Letter((uint)digit);
					part -= digit;

					if ((part > 0.5 || part == 0.5 && (digit & 1) != 0) && part + near > 1)
					{
						// Up, with the carry.
						while (--end > middle && DigitOf(text[end]) == radix - 1) { }

						if (end == middle)
							whole++;
						else
						{
							text[end] = Letter((uint)DigitOf(text[end]) + 1);
							end++;
						}

						break;
					}
				} while (part >= near);
			}

			// Places that the number does not have are zeros.
			for (; whole / radix >= Large; whole /= radix)
				text[--start] = '0';

			for (; whole >= Large; whole = (whole - whole % radix) / radix)
				text[--start] = Letter((uint)(whole % radix));

			// A division takes as long as all the rest: none for 16, 2 and their like, and no % beside it.
			uint by = (uint)radix;
			ulong left = (ulong)whole;
			int shift = 0;

			for (; radix > 1 && (radix & 1) == 0; radix >>= 1)
				shift++;

			for (ulong next; left > uint.MaxValue; left = next)
			{
				next = left / by;
				text[--start] = Letter((uint)(left - next * by));
			}

			for (uint rest = (uint)left, next; rest > 0 || start == middle; rest = next)
			{
				next = radix == 1 ? rest >> shift : rest / by;
				text[--start] = Letter(rest - next * by);
			}

			if (d < 0)
				text[--start] = '-';

			return new string(text.Slice(start, end - start));
		}

		// ---- from text ----

		// What JavaScript takes for space, line ends too.
		public static bool IsSpace(char c)
		{
			return c == ' ' || c >= 9 && c <= 13 || c >= 0xA0 && (c == 0xA0 || c == 0xFEFF || c == 0x1680 || c >= 0x2000 && c <= 0x200A || c == 0x2028 || c == 0x2029 || c == 0x202F
				|| c == 0x205F || c == 0x3000);
		}

		// StringToNumber.
		public static double ToNumber(string text)
		{
			ReadOnlySpan<char> s = text; // the indexer of a string is a call in IL2CPP code
			int from = 0, to = s.Length, end;

			while (from < to && IsSpace(s[from])) from++;
			while (to > from && IsSpace(s[to - 1])) to--;

			if (from == to)
				return 0;

			if (to - from > 2 && s[from] == '0')
			{
				int kind = s[from + 1] | 32, radix = kind == 'x' ? 16 : kind == 'o' ? 8 : kind == 'b' ? 2 : 0;

				if (radix > 0)
				{
					double whole = Whole(text, from + 2, to, radix, out end);
					return end == to ? whole : double.NaN;
				}
			}

			double d = Read(text, from, to, out end);
			return end == to ? d : double.NaN;
		}

		// The longest decimal number at from. If there is none end is from, and the result NaN.
		public static double Read(string text, int from, int to, out int end)
		{
			ReadOnlySpan<char> s = text;
			int at = from;
			bool negative = at < to && s[at] == '-';

			if (at < to && (s[at] == '-' || s[at] == '+'))
				at++;

			if (at < to && s[at] == 'I' && string.CompareOrdinal(text, at, "Infinity", 0, 8) == 0 && at + 8 <= to)
			{
				end = at + 8;
				return negative ? double.NegativeInfinity : double.PositiveInfinity;
			}

			// The first 19 digits that count, as n * 10^exponent.
			ulong n = 0;
			int used = 0, start = at, digits = 0;
			long exponent = 0;
			bool more = false, afterPoint = false;

			for (; at < to; at++)
			{
				int digit = s[at] - '0';

				if (digit == '.' - '0' && !afterPoint)
				{
					afterPoint = true;
					continue;
				}

				if ((uint)digit > 9)
					break;

				digits++;

				if (used < 19)
				{
					n = 10 * n + (uint)digit;
					used += n > 0 ? 1 : 0;
					exponent -= afterPoint ? 1 : 0;
				}
				else
				{
					more |= digit > 0;
					exponent += afterPoint ? 0 : 1;
				}
			}

			end = at;

			if (digits == 0)
			{
				end = from;
				return double.NaN;
			}

			if (at < to && (s[at] | 32) == 'e')
			{
				int place = at + 1;
				bool down = place < to && s[place] == '-';

				if (place < to && (s[place] == '-' || s[place] == '+'))
					place++;

				long given = 0;

				for (int first = place; place < to && (uint)(s[place] - '0') <= 9; place++)
				{
					// A text is not long enough to make up for more than this.
					given = Math.Min(10 * given + (s[place] - '0'), 1L << 40);
					end = place + 1;
				}

				exponent += down ? -given : given;
			}

			double d = Nearest(n, exponent, more, text, start);
			return negative ? -d : d;
		}

		static double Nearest(ulong n, long exponent, bool more, string s, int start)
		{
			if (n == 0 || exponent < LeastPower)
				return 0;

			if (exponent > 308)
				return double.PositiveInfinity;

			int k = (int)exponent;

			// Both are exact, so there is one rounding.
			if (!more && n <= 1UL << 53 && k >= -22 && k <= 22)
				return k < 0 ? n / s_Exact[-k] : n * s_Exact[k];

			double below = Product(n, k, true), above = Product(more ? n + 1 : n, k, false);

			if (below == above)
				return below;

			// They are neighbours: on which side of the middle is the text?
			long bits = BitConverter.DoubleToInt64Bits(below);
			int biased = (int)(bits >> 52), count, point;
			ulong m = (ulong)bits & 0xFFFFFFFFFFFFF;

			if (biased != 0)
				m |= 1UL << 52;

			char[] middle = Expand(2 * m + 1, (biased == 0 ? -1074 : biased - 1075) - 1, out count, out point);
			int order = 0, at = start;

			while (s[at] == '0' || s[at] == '.')
				at++;

			// How many digits n has says where the point of the text is.
			order = (Length(n) + k).CompareTo(point);

			for (int place = 0; order == 0; at++)
			{
				char c = at < s.Length ? s[at] : 'e';

				if (c == '.')
					continue;

				bool digit = (uint)(c - '0') <= 9;

				if (!digit && place >= count)
					break;

				order = (digit ? c : '0') - (place < count ? middle[place] : '0');
				place++;

				if (!digit)
					at--;
			}

			return order < 0 || order == 0 && (m & 1) == 0 ? below : above;
		}

		// n * 10^k with the power rounded down or up, as a double.
		static double Product(ulong n, int k, bool down)
		{
			ulong high, low = Power(k, out high);

			// 5^55 is the last one that 128 bits hold.
			if (down && (k < 0 || k > 55) && low-- == 0)
				high--;

			int shift = 0;

			while (n >> 63 == 0)
			{
				n <<= 1;
				shift++;
			}

			ulong p0, p1, p2 = Multiply(high, low, n, out p1, out p0);
			int exponent = Log2OfPower(k) + 1 - shift;

			if (p2 >> 63 == 0)
			{
				p2 = p2 << 1 | p1 >> 63;
				p1 <<= 1;
				exponent--;
			}

			return Rounded(p2, (p1 | p0) != 0, exponent);
		}

		// The double nearest to top * 2^exponent and, if rest, a little more; the highest bit of top is set.
		static double Rounded(ulong top, bool rest, int exponent)
		{
			int drop = Math.Max(11, -1074 - exponent);

			if (drop > 64)
				return 0;

			ulong m = drop == 64 ? 0 : top >> drop, lost = drop == 64 ? top : top << 64 - drop;

			if (lost > 1UL << 63 || lost == 1UL << 63 && (rest || (m & 1) != 0))
				m++;

			// A mantissa that became 2^53, or no longer is below the normal ones, carries into the exponent.
			int biased = exponent + drop + 1074;
			ulong bits = biased > 2046 ? 0x7FF0000000000000 : ((ulong)biased << 52) + m;
			return BitConverter.Int64BitsToDouble((long)Math.Min(bits, 0x7FF0000000000000));
		}

		static char Letter(uint digit) { return (char)(digit < 10 ? '0' + digit : 'a' - 10 + digit); }

		public static int DigitOf(char c)
		{
			return c >= '0' && c <= '9' ? c - '0' : (c | 32) >= 'a' && (c | 32) <= 'z' ? (c | 32) - 'a' + 10 : 99;
		}

		// The digits from from on in a base from 2 to 36. If there are none end is from, and the result NaN.
		public static double Whole(string s, int from, int to, int radix, out int end)
		{
			for (end = from; end < to && DigitOf(s[end]) < radix; end++) { }

			if (end == from)
				return double.NaN;

			if (radix == 10)
				return Read(s, from, end, out end);

			double value = 0;

			if ((radix & radix - 1) == 0)
			{
				// The first 64 bits, and whether anything follows.
				ulong top = 0;
				bool rest = false;
				long exponent = 0;

				for (int k = from; k < end; k++)
					for (int digit = DigitOf(s[k]), bit = radix >> 1; bit > 0; bit >>= 1)
					{
						bool set = (digit & bit) != 0;

						if (top >> 63 == 0)
							top = top << 1 | (set ? 1UL : 0);
						else
						{
							rest |= set;
							exponent++;
						}
					}

				return top >> 63 == 0 ? top : exponent > 1000 ? double.PositiveInfinity : Rounded(top, rest, (int)exponent);
			}

			while (from < end && s[from] == '0')
				from++;

			// The language wants 20 digits to be right here; these are V8's roundings.
			for (int k = from; k < end;)
			{
				uint part = 0, by = 1;

				for (; k < end && by * (uint)radix <= uint.MaxValue / 36; k++, by *= (uint)radix)
					part = part * (uint)radix + (uint)DigitOf(s[k]);

				value = value * by + part;
			}

			return value;
		}
	}
}
