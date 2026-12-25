#if !JSENGINE_NO_BIG_INTEGERS || JSENGINE_TEMPORAL // a tick of a Unity game: LeftOut.cs
using System.Globalization;

namespace JsEngine
{
	sealed partial class Runtime
	{
		// Up to 128 bits, in the two halves of a BigInt and without an array: most programs stay within 64, and what they cut to 64 bits is at most 128 before. What does not
		// fit goes to BigIntMath.cs.
		sealed partial class BigIntLibrary
		{
			const ulong Exact = 1UL << 53; // below it a double has every whole number

			BigInt Make(ulong high, ulong low, bool isNegative)
			{
				if (high == 0 && low < (ulong)m_Small.Length && !isNegative)
					return m_Small[(int)low] ?? (m_Small[(int)low] = new BigInt(0, low, false));

				R.Charge(BigInt.Bytes);
				return new BigInt(high, low, isNegative);
			}

			static void Negate(ref ulong high, ref ulong low)
			{
				low = 0 - low;
				high = low == 0 ? 0 - high : ~high;
			}

			static int BitsOf(ulong n) { return n >> 32 != 0 ? 32 + BitsOf((uint)(n >> 32)) : BitsOf((uint)n); }

			BigInt Sum(BigInt a, BigInt b, bool minus)
			{
				bool isNegative = b.IsNegative != minus;

				if (a.Long != null || b.Long != null)
					return LongSum(a, b, isNegative);

				if (a.IsNegative != isNegative)
				{
					bool isLess = a.High != b.High ? a.High < b.High : a.Low < b.Low;
					BigInt more = isLess ? b : a, less = isLess ? a : b;
					return Make(more.High - less.High - (more.Low < less.Low ? 1u : 0), more.Low - less.Low, isLess ? isNegative : a.IsNegative);
				}

				ulong low = a.Low + b.Low, high = a.High + b.High, sum = high + (low < a.Low ? 1u : 0);
				return high < a.High || sum < high ? LongSum(a, b, isNegative) : Make(sum, low, isNegative);
			}

			static ulong Multiply(ulong a, ulong b, out ulong high)
			{
				ulong a0 = (uint)a, a1 = a >> 32, b0 = (uint)b, b1 = b >> 32, low = a0 * b0, left = a1 * b0, right = a0 * b1;
				ulong middle = (low >> 32) + (uint)left + (uint)right;
				high = a1 * b1 + (left >> 32) + (right >> 32) + (middle >> 32);
				return middle << 32 | (uint)low;
			}

			BigInt Product(BigInt a, BigInt b)
			{
				bool isNegative = a.IsNegative != b.IsNegative;

				if (a.Long != null || b.Long != null || (a.High | b.High) != 0)
					return Finish(Multiply(DigitsOf(a), DigitsOf(b)), isNegative);

				ulong high, low = Multiply(a.Low, b.Low, out high);
				return Make(high, low, isNegative);
			}

			// a / b, or what is left. b is not 0. No quotient of ulong may stand in a ? :, since IL2CPP keeps it in 32 bits there; il2cpp.sh looks for them.
			BigInt Divide(BigInt a, BigInt b, bool wantsRest)
			{
				bool isNegative = wantsRest ? a.IsNegative : a.IsNegative != b.IsNegative;

				if (a.Long != null || b.Long != null || b.High != 0)
					return Finish(Divide(DigitsOf(a), DigitsOf(b), wantsRest), isNegative);

				ulong high = a.High, low = a.Low, by = b.Low;

				if (high == 0)
				{
					if (wantsRest)
						low %= by;
					else
						low /= by;

					return Make(0, low, isNegative);
				}

				ulong above = high / by, rest = high - above * by;
				low = Divide(rest, low, by, out rest);
				return wantsRest ? Make(0, rest, isNegative) : Make(above, low, isNegative);
			}

			// 128 bits by 64, for a quotient of 64: high is less than by. The way of algorithm D in BigIntMath.cs with two digits.
			static ulong Divide(ulong high, ulong low, ulong by, out ulong rest)
			{
				int shift = 64 - BitsOf(by);
				by <<= shift;
				rest = shift == 0 ? high : high << shift | low >> (64 - shift);
				low <<= shift;
				ulong first = Digit(ref rest, low >> 32, by), second = Digit(ref rest, (uint)low, by);
				rest >>= shift;
				return first << 32 | second;
			}

			// The next 32 bits of a quotient: of rest and the digit that follows it, by a number whose highest bit is set.
			static ulong Digit(ref ulong rest, ulong next, ulong by)
			{
				ulong top = by >> 32, q = rest / top, left = rest - q * top;

				// q is at most two too large, and never more than 2 ** 32 + 1: the product fits, and one of 33 bits is always too large.
				while (q * (uint)by > (left << 32 | next))
				{
					q--;
					left += top;

					if (left > uint.MaxValue)
						break;
				}

				rest = (rest << 32 | next) - q * by;
				return q;
			}

			// 5 &, 6 |, 7 ^, as if negative ones were written as two's complement with no end.
			BigInt Bitwise(int op, BigInt a, BigInt b)
			{
				if (a.Long != null || b.Long != null)
					return LongBitwise(op, a, b);

				bool p = a.IsNegative, q = b.IsNegative, isNegative = op == 5 ? p && q : op == 6 ? p || q : p != q;
				ulong high = a.High, low = a.Low, right = b.High, below = b.Low;

				if (p)
					Negate(ref high, ref low);

				if (q)
					Negate(ref right, ref below);

				if (op == 5)
				{
					high &= right;
					low &= below;
				}
				else if (op == 6)
				{
					high |= right;
					low |= below;
				}
				else
				{
					high ^= right;
					low ^= below;
				}

				if (isNegative)
				{
					// -(2 ** 128) has 129 bits.
					if ((high | low) == 0)
						return LongBitwise(op, a, b);

					Negate(ref high, ref low);
				}

				return Make(high, low, isNegative);
			}

			BigInt Shift(BigInt a, BigInt count, bool isLeft)
			{
				ulong high = a.High, low = a.Low;
				int by = (int)count.Low;

				if (a.Long != null || count.Long != null || count.High != 0 || count.Low >= 128)
					return LongShift(a, count, isLeft);

				if (by == 0 || (high | low) == 0)
					return a;

				if (isLeft != count.IsNegative)
				{
					if (by < 64 ? high >> (64 - by) != 0 : high != 0 || by > 64 && low >> (128 - by) != 0)
						return LongShift(a, count, isLeft);

					return by < 64 ? Make(high << by | low >> (64 - by), low << by, a.IsNegative) : Make(low << (by - 64), 0, a.IsNegative);
				}

				bool isLost = by >= 64 ? low != 0 || by > 64 && high << (128 - by) != 0 : low << (64 - by) != 0;
				low = by >= 64 ? high >> (by - 64) : low >> by | high << (64 - by);
				high = by >= 64 ? 0 : high >> by;

				// Down to the next one, also below 0.
				if (a.IsNegative && isLost && ++low == 0)
					high++;

				return Make(high, low, a.IsNegative);
			}

			// x modulo 2 ** bits for 1 to 64 bits, from 0 on or, with isSigned, from -(2 ** (bits - 1)) on. The lowest 64 bits are enough for it, however long x is.
			BigInt Wrap(int bits, BigInt x, bool isSigned)
			{
				ulong all = ulong.MaxValue >> (64 - bits), low = (ulong)x.Bits & all;
				bool isNegative = isSigned && low >> (bits - 1) != 0;

				if (isNegative)
					low = 0 - low & all;

				return x.Long == null && x.High == 0 && x.Low == low && x.IsNegative == isNegative ? x : Make(0, low, isNegative);
			}

			// What is in an element of 64 bits.
			public override BigInt FromBits(long bits, bool isSigned) { return isSigned && bits < 0 ? Make(0, 0 - (ulong)bits, true) : Make(0, (ulong)bits, false); }

			// The nearest number, of two the even one: from the 64 bits from the highest one on, how many bits there are, and whether one after those 64 is set.
			static double Nearest(ulong top, int bits, bool hasMore)
			{
				// A double has room for 53 bits.
				ulong whole = top >> 11, rest = top & 0x7FF;

				if (rest > 0x400 || rest == 0x400 && ((whole & 1) != 0 || hasMore))
					whole++;

				return (long)whole * System.BitConverter.Int64BitsToDouble(bits - 53L + 1023 << 52);
			}

			public override double ToNumber(BigInt n)
			{
				double d;

				if (n.Long != null)
					d = LongToNumber(n.Long.Items);
				else if (n.High != 0)
				{
					int shift = 64 - BitsOf(n.High);
					d = Nearest(shift == 0 ? n.High : n.High << shift | n.Low >> (64 - shift), 128 - shift, n.Low << shift != 0);
				}
				else if (n.Low >> 63 == 0)
					d = (long)n.Low;
				else
					d = 2.0 * (long)(n.Low >> 1 | n.Low & 1); // the lowest bit stays, for a half that is more than one

				return n.IsNegative ? -d : d;
			}

			int Compare(BigInt a, BigInt b)
			{
				if (a.IsNegative != b.IsNegative)
					return a.IsNegative ? -1 : 1;

				int order = a.Long != null || b.Long != null ? Compare(DigitsOf(a), DigitsOf(b)) : a.High != b.High ? a.High < b.High ? -1 : 1 : a.Low == b.Low ? 0 : a.Low < b.Low ? -1 : 1;
				return a.IsNegative ? -order : order;
			}

			// n against d, which is not NaN.
			int Compare(BigInt n, double d)
			{
				if (n.Long != null || n.High != 0)
					return LongCompare(n, d);

				if (n.Low < Exact)
				{
					double own = n.IsNegative ? -(long)n.Low : (long)n.Low;
					return own < d ? -1 : own > d ? 1 : 0;
				}

				const double Half = 9223372036854775808;
				int sign = n.IsNegative ? -1 : 1;
				d *= sign;

				if (!(d >= Exact && d < 2 * Half))
					return d < Exact ? sign : -sign;

				// A double as large as this is whole. IL2CPP and Mono do not agree on what (ulong)d is from Half on.
				ulong other = d < Half ? (ulong)(long)d : (ulong)(long)(d - Half) + (1UL << 63);
				return n.Low == other ? 0 : n.Low > other ? sign : -sign;
			}

			public override bool ToText(BigInt n, int radix, out string text)
			{
				if (radix != 10 || n.High != 0 || n.Long != null)
					return LongToText(n, radix, out text);

				text = n.Low.ToString(CultureInfo.InvariantCulture);

				if (n.IsNegative)
					text = "-" + text;

				R.Charge(24 + 2 * text.Length);
				return true;
			}
		}
	}
}
#endif
