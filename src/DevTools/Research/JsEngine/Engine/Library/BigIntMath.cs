using System;

namespace JsEngine
{
	sealed partial class Runtime
	{
		// Arithmetic with the digits of big integers, 32 bits each, the lowest first. null or false is a limit of the host, with Error set: the size of a result is asked of
		// the memory limit before it is made (Make), and each row of a long calculation counts for the time.
		sealed partial class BigIntLibrary
		{
			const int MostDigits = 1 << 25; // 2 ** 30 bits, as in V8
			const int Least = 48; // digits from which on Multiply takes numbers apart
			const uint Billion = 1000000000; // the nine decimal digits that fit into one here
			const string Characters = "0123456789abcdefghijklmnopqrstuvwxyz";

			// Digits for a result, all of them 0. There can be one more than the most: Finish sees whether it is used.
			uint[] Make(long length)
			{
				if (length > MostDigits + 1)
					return TooLarge();

				return R.Room(BigInt.BytesOf((int)length)) && R.Work((int)length >> 3) ? new uint[length] : null;
			}

			uint[] TooLarge()
			{
				R.Fail("RangeError", "Maximum BigInt size exceeded");
				return null;
			}

			uint[] Of(ulong n)
			{
				R.Charge(BigInt.BytesOf(2));
				return n == 0 ? m_Zero.Digits : n <= uint.MaxValue ? new[] { (uint)n } : new[] { (uint)n, (uint)(n >> 32) };
			}

			static uint[] Trim(uint[] digits)
			{
				int n = digits.Length;

				while (n > 0 && digits[n - 1] == 0)
					n--;

				if (n < digits.Length)
					Array.Resize(ref digits, n);

				return digits;
			}

			// The number with these digits, of which the highest can be 0.
			BigInt Finish(uint[] digits, bool isNegative)
			{
				if (digits == null)
					return null;

				digits = Trim(digits);

				if (digits.Length <= MostDigits)
					return new BigInt(R, digits, isNegative);

				TooLarge();
				return null;
			}

			// Without the zeros in front.
			static int BitsOf(uint n)
			{
				int bits = 0;

				for (int step = 16; step > 0; step >>= 1)
					if (n >> step != 0)
					{
						n >>= step;
						bits += step;
					}

				return bits + (int)n;
			}

			static int BitsOf(uint[] a) { return a.Length == 0 ? 0 : 32 * (a.Length - 1) + BitsOf(a[a.Length - 1]); }

			// Whether one of the lowest bits is set.
			bool HasBits(uint[] a, int count)
			{
				int k = 0;
				R.CountOnly(count >> 8);

				for (; k < count >> 5; k++)
					if (a[k] != 0)
						return true;

				return (count & 31) != 0 && a[k] << (32 - (count & 31)) != 0;
			}

			int Compare(uint[] a, uint[] b)
			{
				if (a.Length != b.Length)
					return a.Length < b.Length ? -1 : 1;

				int k = a.Length - 1;

				while (k >= 0 && a[k] == b[k])
					k--;

				R.CountOnly(a.Length - k >> 3);
				return k < 0 ? 0 : a[k] < b[k] ? -1 : 1;
			}

			// ---- sums ----

			// to[at ..] += the count digits of a from i on. Nothing goes beyond end: digits that would are 0.
			static void Add(uint[] to, int at, int end, uint[] a, int i, int count)
			{
				ulong sum = 0;
				count = Math.Min(count, end - at);

				for (int k = 0; k < count; k++)
				{
					sum += (ulong)to[at + k] + a[i + k];
					to[at + k] = (uint)sum;
					sum >>= 32;
				}

				for (at += count; sum != 0 && at < end; at++)
				{
					sum += to[at];
					to[at] = (uint)sum;
					sum >>= 32;
				}
			}

			// The same with -=, for a that is not larger.
			static void Subtract(uint[] to, int at, uint[] a, int i, int count)
			{
				long rest = 0;

				for (int k = 0; k < count; k++)
				{
					rest += (long)to[at + k] - a[i + k];
					to[at + k] = (uint)rest;
					rest >>= 32;
				}

				for (at += count; rest != 0; at++)
				{
					rest += to[at];
					to[at] = (uint)rest;
					rest >>= 32;
				}
			}

			uint[] Add(uint[] a, uint[] b)
			{
				if (a.Length < b.Length)
				{
					uint[] c = a;
					a = b;
					b = c;
				}

				if (b.Length == 0)
					return a;

				// One digit more if the highest ones can be too much for theirs.
				int n = a.Length;
				uint[] sum = Make(n + ((ulong)a[n - 1] + (b.Length == n ? b[n - 1] : 0) + 1 >> 32 != 0 ? 1 : 0));

				if (sum == null)
					return null;

				ulong carry = 0;

				for (int k = 0; k < n; k++)
				{
					carry += (ulong)a[k] + (k < b.Length ? b[k] : 0);
					sum[k] = (uint)carry;
					carry >>= 32;
				}

				if (carry != 0)
					sum[n] = (uint)carry;

				return sum;
			}

			BigInt Sum(BigInt a, BigInt b, bool minus)
			{
				bool isNegative = b.IsNegative != minus;

				if (a.IsNegative == isNegative)
					return Finish(Add(a.Digits, b.Digits), isNegative);

				bool isLess = Compare(a.Digits, b.Digits) < 0;
				uint[] more = isLess ? b.Digits : a.Digits, less = isLess ? a.Digits : b.Digits, rest = Make(more.Length);

				if (rest == null)
					return null;

				long carry = 0;

				for (int k = 0; k < more.Length; k++)
				{
					carry += (long)more[k] - (k < less.Length ? less[k] : 0);
					rest[k] = (uint)carry;
					carry >>= 32;
				}

				return Finish(rest, isLess ? isNegative : a.IsNegative);
			}

			// ---- products ----

			uint[] Multiply(uint[] a, uint[] b)
			{
				if (a.Length < b.Length)
				{
					uint[] c = a;
					a = b;
					b = c;
				}

				if (b.Length == 0)
					return m_Zero.Digits;

				if (a.Length == 1)
					return Of((ulong)a[0] * b[0]);

				uint[] product = Make((long)BitsOf(a) + BitsOf(b) + 31 >> 5), space = null;

				if (product == null)
					return null;

				if (b.Length >= Least)
				{
					// Each level needs twice its digits and a few more, and the next one has half of them.
					int length = 4 * Math.Min(a.Length, 2 * b.Length) + 512;

					if (!R.Room(4L * length))
						return null;

					space = new uint[length];
				}

				return Multiply(product, 0, a, 0, a.Length, b, 0, b.Length, space, 0) ? product : null;
			}

			// to[at ..], which is 0 before, = the n digits of a from i on times the m digits of b from j on, n >= m. space is free from `free` on.
			bool Multiply(uint[] to, int at, uint[] a, int i, int n, uint[] b, int j, int m, uint[] space, int free)
			{
				if (m < Least)
				{
					for (int k = 0; k < m; k++)
					{
						ulong carry = 0, by = b[j + k];
						int row = at + k;

						for (int x = 0; x < n; x++)
						{
							carry += a[i + x] * by + to[row + x];
							to[row + x] = (uint)carry;
							carry >>= 32;
						}

						if (carry != 0)
							to[row + n] = (uint)carry;

						if (!R.Work((n >> 3) + 1))
							return false;
					}

					return true;
				}

				int half = n + 1 >> 1, end = Math.Min(at + n + m, to.Length);

				if (m <= half)
				{
					// a in pieces as long as b.
					for (int x = 0; x < n; x += m)
					{
						int count = Math.Min(m, n - x);
						Array.Clear(space, free, count + m);

						if (!Multiply(space, free, b, j, m, a, i + x, count, space, free + count + m))
							return false;

						Add(to, at + x, end, space, free, count + m);
					}

					return true;
				}

				// Karatsuba: (a1 h + a0) (b1 h + b0) = a1 b1 h h + ((a1 + a0) (b1 + b0) - a1 b1 - a0 b0) h + a0 b0, three products of half the length and not four.
				int s = free, t = s + half + 1, p = t + half + 1;
				free = p + 2 * half + 2;

				if (!Multiply(to, at, a, i, half, b, j, half, space, s) || !Multiply(to, at + 2 * half, a, i + half, n - half, b, j + half, m - half, space, s))
					return false;

				Array.Clear(space, s, free - s);
				Array.Copy(a, i, space, s, half);
				Add(space, s, t, a, i + half, n - half);
				Array.Copy(b, j, space, t, half);
				Add(space, t, p, b, j + half, m - half);

				if (!Multiply(space, p, space, s, half + 1, space, t, half + 1, space, free))
					return false;

				Subtract(space, p, to, at, 2 * half);
				Subtract(space, p, to, at + 2 * half, end - at - 2 * half);
				Add(to, at + half, end, space, p, 2 * half + 2);
				return true;
			}

			BigInt Power(BigInt x, BigInt exponent)
			{
				if (exponent.IsNegative)
				{
					R.Fail("RangeError", "Exponent must be non-negative");
					return null;
				}

				if (exponent.Digits.Length == 0)
					return m_One;

				uint[] a = x.Digits, result = a;
				uint times = exponent.Digits[0];
				bool isNegative = x.IsNegative && (times & 1) != 0;

				if (a.Length == 0 || a.Length == 1 && a[0] == 1)
					return x.IsNegative == isNegative ? x : m_One;

				// The bits of the result, a hair less than its logarithm.
				int size = BitsOf(a);
				double bits = (size - 64 + Math.Log(Top(a, size), 2)) * times * (1 - 1e-12);

				if (exponent.Digits.Length > 1 || bits >= 32.0 * MostDigits)
					return Finish(TooLarge(), false);

				if (!HasBits(a, size - 1))
					return Finish(ShiftLeft(m_One.Digits, (size - 1L) * times), isNegative);

				if (!R.Room(BigInt.BytesOf((int)(bits / 32))))
					return null;

				for (int k = BitsOf(times) - 2; k >= 0 && result != null; k--)
				{
					result = Multiply(result, result);

					if (result != null && (times >> k & 1) != 0)
						result = Multiply(Trim(result), a);

					if (result != null)
						result = Trim(result);
				}

				return Finish(result, isNegative);
			}

			// ---- quotients ----

			static ulong Low(uint[] a) { return a.Length == 0 ? 0 : a.Length == 1 ? a[0] : (ulong)a[1] << 32 | a[0]; }

			// a / b, or what is left. b is not 0.
			uint[] Divide(uint[] a, uint[] b, bool wantsRest)
			{
				int n = a.Length, m = b.Length;

				if (Compare(a, b) < 0)
					return wantsRest ? a : m_Zero.Digits;

				// Not as one ? : with both. IL2CPP keeps a quotient of ulong that waits in it in 32 bits; il2cpp.sh looks for more of them.
				if (n <= 2 && wantsRest)
					return Of(Low(a) % Low(b));

				if (n <= 2)
					return Of(Low(a) / Low(b));

				uint[] quotient = wantsRest ? m_Zero.Digits : Make(n - m + 1);

				if (quotient == null)
					return null;

				if (m == 1)
				{
					ulong left = 0, by = b[0];

					for (int k = n - 1; k >= 0; k--)
					{
						left = left << 32 | a[k];
						ulong q = left / by;
						left -= q * by;

						if (!wantsRest)
							quotient[k] = (uint)q;
					}

					return !R.Work(n) ? null : wantsRest ? Of(left) : quotient;
				}

				// Knuth, The Art of Computer Programming, 4.3.1, algorithm D: the highest bit of v is set, so the first two digits of what is left and the first of v give a
				// digit of the quotient that is at most two too large, and with one digit more of each almost never one.
				int shift = 32 - BitsOf(b[m - 1]);
				uint[] u = Make(n + 1), v = u != null ? Make(m) : null;

				if (v == null)
					return null;

				ShiftInto(u, a, shift);
				ShiftInto(v, b, shift);
				ulong first = v[m - 1], second = v[m - 2];

				for (int j = n - m; j >= 0; j--)
				{
					ulong head = (ulong)u[j + m] << 32 | u[j + m - 1], q = head / first, left = head - q * first, carry = 0;

					while (q > uint.MaxValue || q * second > (left << 32 | u[j + m - 2]))
					{
						q--;
						left += first;

						if (left > uint.MaxValue)
							break;
					}

					for (int k = 0; k < m; k++)
					{
						carry += q * v[k];
						uint low = (uint)carry, digit = u[j + k];
						carry = (carry >> 32) + (digit < low ? 1u : 0);
						u[j + k] = digit - low;
					}

					bool isTooMuch = u[j + m] < carry;
					u[j + m] -= (uint)carry;

					if (isTooMuch)
					{
						q--;
						// The digit above goes over from -1 to 0.
						Add(u, j, j + m + 1, v, 0, m);
					}

					if (!wantsRest)
						quotient[j] = (uint)q;

					if (!R.Work((m >> 3) + 4))
						return null;
				}

				return wantsRest ? ShiftRight(Trim(u), shift) : quotient;
			}

			// ---- bits ----

			// to = a << by, for less than 32 bits. A digit that does not fit is 0.
			static void ShiftInto(uint[] to, uint[] a, int by, int at = 0)
			{
				ulong carry = 0;

				for (int k = 0; k < a.Length; k++)
				{
					carry |= (ulong)a[k] << by;
					to[at + k] = (uint)carry;
					carry >>= 32;
				}

				if (carry != 0)
					to[at + a.Length] = (uint)carry;
			}

			uint[] ShiftLeft(uint[] a, long by)
			{
				uint[] to = Make(BitsOf(a) + by + 31 >> 5);

				if (to != null)
					ShiftInto(to, a, (int)by & 31, (int)(by >> 5));

				return to;
			}

			uint[] ShiftRight(uint[] a, int by)
			{
				uint[] to = Make(BitsOf(a) - by + 31 >> 5);

				for (int k = 0, from = by >> 5; to != null && k < to.Length; k++, from++)
					to[k] = (uint)((a[from] | (from + 1 < a.Length ? (ulong)a[from + 1] << 32 : 0)) >> (by & 31));

				return to;
			}

			BigInt Shift(BigInt a, BigInt count, bool isLeft)
			{
				uint[] by = count.Digits;

				if (a.Digits.Length == 0 || by.Length == 0)
					return a;

				bool isFar = by.Length > 1 || by[0] > 32u * MostDigits;

				if (isLeft != count.IsNegative)
					return Finish(isFar ? TooLarge() : ShiftLeft(a.Digits, by[0]), a.IsNegative);

				if (isFar || by[0] >= BitsOf(a.Digits))
					return a.IsNegative ? m_MinusOne : m_Zero;

				// Down to the next one, also below 0.
				uint[] rest = ShiftRight(a.Digits, (int)by[0]);
				return Finish(rest != null && a.IsNegative && HasBits(a.Digits, (int)by[0]) ? Add(rest, m_One.Digits) : rest, a.IsNegative);
			}

			// 5 &, 6 |, 7 ^, as if negative ones were written as two's complement with no end.
			BigInt Bitwise(int op, BigInt a, BigInt b)
			{
				uint[] x = a.Digits, y = b.Digits;
				bool p = a.IsNegative, q = b.IsNegative, isNegative = op == 5 ? p && q : op == 6 ? p || q : p != q;
				uint[] to = Make(op != 5 || p && q ? Math.Max(x.Length, y.Length) : p ? y.Length : q ? x.Length : Math.Min(x.Length, y.Length));

				if (to == null)
					return null;

				uint flipX = p ? uint.MaxValue : 0, flipY = q ? uint.MaxValue : 0, flip = isNegative ? uint.MaxValue : 0;
				ulong carryX = flipX & 1, carryY = flipY & 1, carry = flip & 1;

				for (int k = 0; k < to.Length; k++)
				{
					carryX += (k < x.Length ? x[k] : 0) ^ flipX;
					carryY += (k < y.Length ? y[k] : 0) ^ flipY;
					uint l = (uint)carryX, r = (uint)carryY;
					carry += (op == 5 ? l & r : op == 6 ? l | r : l ^ r) ^ flip;
					to[k] = (uint)carry;
					carryX >>= 32;
					carryY >>= 32;
					carry >>= 32;
				}

				// -4 & -4294967295 is -4294967296.
				if (carry != 0)
				{
					Array.Resize(ref to, to.Length + 1);
					to[to.Length - 1] = 1;
				}

				return Finish(to, isNegative);
			}

			// x modulo 2 ** bits, from 0 on or, with isSigned, from -(2 ** (bits - 1)) on.
			BigInt Wrap(double bits, BigInt x, bool isSigned)
			{
				int own = BitsOf(x.Digits);

				if (own == 0 || (isSigned ? bits > own : bits >= own && !x.IsNegative))
					return x;

				if (bits == 0)
					return m_Zero;

				long length = (long)bits + 31 >> 5;
				uint[] low = Make(Math.Min(length, x.Digits.Length));

				if (low == null)
					return null;

				uint most = ((long)bits & 31) == 0 ? uint.MaxValue : (1u << ((int)bits & 31)) - 1;
				Array.Copy(x.Digits, low, low.Length);

				if (low.Length == length)
					low[low.Length - 1] &= most;

				low = Trim(low);
				bool isUpper = isSigned && BitsOf(low) == bits && (!x.IsNegative || HasBits(low, (int)bits - 1));

				if (low.Length == 0 || !(isSigned ? isUpper : x.IsNegative))
					return Finish(low, x.IsNegative);

				// 2 ** bits - low
				uint[] other = Make(length);

				if (other == null)
					return null;

				ulong carry = 1;

				for (int k = 0; k < other.Length; k++)
				{
					carry += ~(k < low.Length ? low[k] : 0);
					other[k] = (uint)carry;
					carry >>= 32;
				}

				other[other.Length - 1] &= most;
				return Finish(other, isSigned && !x.IsNegative);
			}

			// ---- numbers ----

			// 64 bits from the highest one on, of a number that is not 0.
			static ulong Top(uint[] a, int bits)
			{
				int last = a.Length - 1, shift = 32 * a.Length - bits;
				ulong top = ((ulong)a[last] << 32 | (last > 0 ? a[last - 1] : 0)) << shift;
				return last > 1 && shift > 0 ? top | a[last - 2] >> (32 - shift) : top;
			}

			// The nearest one, of two the even one.
			public override double ToNumber(BigInt n)
			{
				uint[] a = n.Digits;
				int bits = BitsOf(a);

				if (bits > 1024)
					return n.IsNegative ? double.NegativeInfinity : double.PositiveInfinity;

				if (bits == 0)
					return 0;

				// A double has room for 53 bits.
				ulong top = Top(a, bits), whole = top >> 11, rest = top & 0x7FF;

				if (rest > 0x400 || rest == 0x400 && ((whole & 1) != 0 || bits > 64 && HasBits(a, bits - 64)))
					whole++;

				double d = (long)whole * BitConverter.Int64BitsToDouble(bits - 53L + 1023 << 52);
				return n.IsNegative ? -d : d;
			}

			// The digits of a whole number that is neither negative nor too large to be one.
			uint[] DigitsOf(double d)
			{
				if (d < 9223372036854775808.0)
					return Of((ulong)(long)d);

				long bits = BitConverter.DoubleToInt64Bits(d);
				return ShiftLeft(Of((ulong)(bits & (1L << 52) - 1 | 1L << 52)), (bits >> 52) - 1075);
			}

			// n against d, which is not NaN: -1, 0 or 1.
			int Compare(BigInt n, double d)
			{
				int sign = n.IsNegative ? -1 : 1, bits = BitsOf(n.Digits);

				if (bits <= 53)
					return ToNumber(n).CompareTo(d);

				d *= sign;

				if (d < 9007199254740992 || double.IsInfinity(d))
					return d < 0 || !double.IsInfinity(d) ? sign : -sign;

				// From here on d is whole: first how many bits each has, then the bits.
				long parts = BitConverter.DoubleToInt64Bits(d);
				int others = (int)(parts >> 52) - 1022;

				if (bits != others)
					return bits < others ? -sign : sign;

				ulong top = Top(n.Digits, bits), other = (ulong)(parts & (1L << 52) - 1 | 1L << 52) << 11;
				return top != other ? top < other ? -sign : sign : bits > 64 && HasBits(n.Digits, bits - 64) ? sign : 0;
			}

			// ---- texts ----

			public override bool ToText(BigInt n, int radix, out string text)
			{
				uint[] a = n.Digits;
				int bits = BitsOf(a), step = BitsOf((uint)radix) - 1;
				text = "0";

				if (bits == 0)
					return true;

				// At most so many characters, with the sign.
				long most = (long)(bits / Math.Log(radix, 2)) + 3;
				text = null;

				if (!R.RoomForText(most) || !R.RoomForText(most))
					return false;

				var characters = new char[most];
				int at = characters.Length;

				if (1 << step == radix)
				{
					for (int bit = 0; bit < bits; bit += step)
					{
						int k = bit >> 5;
						ulong pair = a[k] | (k + 1 < a.Length ? (ulong)a[k + 1] << 32 : 0);
						characters[--at] = Characters[(int)(pair >> (bit & 31)) & radix - 1];
					}

					if (!R.Work(characters.Length >> 2))
						return false;
				}
				else
				{
					uint[] left = Make(a.Length);

					if (left == null)
						return false;

					Array.Copy(a, left, a.Length);
					// As many characters at a time as one digit has room for.
					uint by = (uint)radix;
					int count = 1;

					for (; (ulong)by * (uint)radix <= uint.MaxValue; count++)
						by *= (uint)radix;

					for (int length = a.Length; length > 0;)
					{
						uint rest = by == Billion ? ByBillion(left, length) : By(left, length, by);

						if (left[length - 1] == 0)
							length--;

						for (int k = 0; k < count && (rest != 0 || length > 0); k++, rest /= (uint)radix)
							characters[--at] = Characters[(int)(rest % (uint)radix)];

						if (!R.Work((length >> 1) + count))
							return false;
					}
				}

				if (n.IsNegative)
					characters[--at] = '-';

				text = new string(characters, at, characters.Length - at);
				return true;
			}

			// a /= by; what is left.
			static uint By(uint[] a, int length, uint by)
			{
				ulong left = 0;

				for (int k = length - 1; k >= 0; k--)
				{
					left = left << 32 | a[k];
					ulong q = left / by;
					a[k] = (uint)q;
					left -= q * by;
				}

				return (uint)left;
			}

			// The same for the common one: a compiler divides by a constant with a multiplication, which takes a third of the time.
			static uint ByBillion(uint[] a, int length)
			{
				ulong left = 0;

				for (int k = length - 1; k >= 0; k--)
				{
					left = left << 32 | a[k];
					ulong q = left / Billion;
					a[k] = (uint)q;
					left -= q * Billion;
				}

				return (uint)left;
			}

			static int DigitOf(char c) { return c >= '0' && c <= '9' ? c - '0' : (c | 32) >= 'a' && (c | 32) <= 'z' && c < 128 ? (c | 32) - 'a' + 10 : 99; }

			// A text as BigInt(..) reads it: spaces around the number, and a sign or 0x, 0o, 0b before it. n is null if it is no whole number; false: a limit.
			bool Parse(string s, out BigInt n)
			{
				int from = 0, end = s.Length, step = 0;
				bool isNegative = false;
				n = null;

				while (from < end && Numerals.IsSpace(s[from]))
					from++;

				while (end > from && Numerals.IsSpace(s[end - 1]))
					end--;

				if (from == end)
				{
					n = m_Zero;
					return R.Work(s.Length >> 2);
				}

				if (s[from] == '0' && end - from > 2)
				{
					int prefix = s[from + 1] | 32;
					step = prefix == 'x' ? 4 : prefix == 'o' ? 3 : prefix == 'b' ? 1 : 0;
					from += step > 0 ? 2 : 0;
				}
				else if ((s[from] == '-' || s[from] == '+') && end - from > 1)
					isNegative = s[from++] == '-';

				for (int k = from; k < end; k++)
					if (DigitOf(s[k]) >= (step > 0 ? 1 << step : 10))
						return R.Work(k >> 2);

				while (from < end && s[from] == '0')
					from++;

				int count = end - from, length = 0;
				uint[] digits = Make(step > 0 ? (long)count * step + 31 >> 5 : (long)(count * 0.10381025296523007) + 1); // a 32nd of the logarithm of 10

				if (digits == null || !R.Work(s.Length >> 2))
					return false;

				for (int k = end - 1, bit = 0; step > 0 && k >= from; k--, bit += step)
				{
					ulong digit = (ulong)DigitOf(s[k]) << (bit & 31);
					digits[bit >> 5] |= (uint)digit;

					if (digit > uint.MaxValue)
						digits[(bit >> 5) + 1] = (uint)(digit >> 32);
				}

				// Nine at a time, the first ones fewer.
				for (int k = from, next = from + (count + 8) % 9 + 1; step == 0 && k < end; next += 9)
				{
					ulong carry = 0;

					for (; k < next; k++)
						carry = carry * 10 + (uint)(s[k] - '0');

					for (int x = 0; x < length; x++)
					{
						carry += (ulong)digits[x] * Billion;
						digits[x] = (uint)carry;
						carry >>= 32;
					}

					if (carry != 0)
						digits[length++] = (uint)carry;

					if (!R.Work((length >> 3) + 1))
						return false;
				}

				n = Finish(digits, isNegative);
				return n != null;
			}
		}
	}
}
