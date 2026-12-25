using System;

namespace JsEngine
{
	// A whole number of 128 bits: nanoseconds since 1970 need 74 with the sign, those of the longest duration 84, and what a rounding multiplies them with some 20 more. A long has 64,
	// a double 53. Nothing here overflows for the numbers of Temporal, which are checked before they become one.
	readonly struct Wide
	{
		public readonly long High;
		public readonly ulong Low;

		public Wide(long high, ulong low)
		{
			High = high;
			Low = low;
		}

		public static Wide Zero { get { return default(Wide); } }

		public int Sign { get { return High < 0 ? -1 : High == 0 && Low == 0 ? 0 : 1; } }

		public static implicit operator Wide(long n) { return new Wide(n >> 63, unchecked((ulong)n)); }

		// Of a whole number of less than 2 ** 126.
		public static Wide Of(double d)
		{
			if (Math.Abs(d) < 9e18)
				return (long)d;

			long bits = BitConverter.DoubleToInt64Bits(d);
			var digits = new Wide(0, (ulong)(bits & 0xFFFFFFFFFFFFF | 0x10000000000000));
			digits = digits.Left((int)(bits >> 52 & 0x7FF) - 1075);
			return d < 0 ? -digits : digits;
		}

		public static Wide operator +(Wide a, Wide b)
		{
			ulong low = unchecked(a.Low + b.Low);
			return new Wide(unchecked(a.High + b.High + (low < a.Low ? 1 : 0)), low);
		}

		public static Wide operator -(Wide a) { return new Wide(unchecked(~a.High + (a.Low == 0 ? 1 : 0)), unchecked(0 - a.Low)); }
		public static Wide operator -(Wide a, Wide b) { return a + -b; }

		public static Wide operator *(Wide a, long by)
		{
			Wide size = a.Size;
			var b = (ulong)Math.Abs(by);
			ulong a0 = (uint)size.Low, a1 = size.Low >> 32, b0 = (uint)b, b1 = b >> 32, low = a0 * b0, left = a1 * b0, right = a0 * b1;
			ulong middle = (low >> 32) + (uint)left + (uint)right;
			ulong high = unchecked(a1 * b1 + (left >> 32) + (right >> 32) + (middle >> 32) + (ulong)size.High * b);
			var product = new Wide(unchecked((long)high), middle << 32 | (uint)low);
			return a.High < 0 != by < 0 ? -product : product;
		}

		public Wide Size { get { return High < 0 ? -this : this; } }

		public int CompareTo(Wide other) { return High != other.High ? High.CompareTo(other.High) : Low.CompareTo(other.Low); }

		Wide Left(int bits)
		{
			if (bits >= 64)
				return new Wide(unchecked((long)(Low << (bits - 64))), 0);

			return bits == 0 ? this : new Wide(unchecked(High << bits | (long)(Low >> (64 - bits))), Low << bits);
		}

		static int BitsOf(ulong n)
		{
			int bits = 0;

			for (int step = 32; step > 0; step >>= 1)
				if (n >> step != 0)
				{
					n >>= step;
					bits += step;
				}

			return bits + (int)n;
		}

		// Of a number that is not negative, without the zeros in front.
		int Bits { get { return High != 0 ? 64 + BitsOf((ulong)High) : BitsOf(Low); } }

		// Towards 0, and the rest has the sign of this. by is more than 0. A quotient of two ulong stands alone: IL2CPP cuts one inside a ? : to 32 bits.
		public Wide Divide(Wide by, out Wide rest)
		{
			Wide left = Size, count = Zero;

			if (left.High == 0 && by.High == 0)
			{
				ulong whole = left.Low / by.Low;
				count = new Wide(0, whole);
				left = new Wide(0, left.Low - whole * by.Low);
			}
			else
				for (int shift = left.Bits - by.Bits; shift >= 0; shift--)
				{
					Wide part = by.Left(shift);
					count = count.Left(1);

					if (left.CompareTo(part) < 0)
						continue;

					left -= part;
					count = new Wide(count.High, count.Low | 1);
				}

			rest = High < 0 ? -left : left;
			return High < 0 ? -count : count;
		}

		// Down to the next smaller whole number: the rest is from 0 to by.
		public Wide DivideDown(Wide by, out Wide rest)
		{
			Wide count = Divide(by, out rest);

			if (rest.High >= 0)
				return count;

			rest += by;
			return count - 1;
		}

		// RoundNumberToIncrement, and with asPositive RoundNumberToIncrementAsIfPositive: down is always towards the past then.
		public Wide Round(Wide step, Rounding mode, bool asPositive = false)
		{
			Wide rest, count = asPositive ? DivideDown(step, out rest) : Divide(step, out rest), up = count;
			bool isNegative = High < 0 && !asPositive;
			Wide size = rest.Size;

			if (size.Sign != 0 && TemporalLibrary.GoesUp(mode, isNegative, size.CompareTo(step - size), (count.Low & 1) != 0))
				count += isNegative ? -1 : 1;

			// count * step, with a step that can have more than 64 bits
			return this - rest + (count.CompareTo(up) == 0 ? Zero : isNegative ? -step : step);
		}

		// The nearest double, and of two the even one.
		public double ToDouble() { return Quotient(this, 1); }

		// a / b as the nearest double. b is not 0.
		public static double Quotient(Wide a, Wide b)
		{
			bool isNegative = a.High < 0 != b.High < 0;
			Wide rest, by = b.Size, whole = a.Size.Divide(by, out rest);
			int shift = 0;

			// 62 bits, so that a long holds them. The lowest one says whether anything is left: then no two doubles are equally near.
			while (whole.High == 0 && whole.Low < 1UL << 61 && rest.Sign != 0)
			{
				rest = rest.Left(1);
				whole = whole.Left(1);
				shift--;

				if (rest.CompareTo(by) < 0)
					continue;

				rest -= by;
				whole = new Wide(0, whole.Low | 1);
			}

			for (; whole.High != 0 || whole.Low >= 1UL << 62; shift++)
				whole = new Wide(whole.High >> 1, (ulong)whole.High << 63 | whole.Low >> 1 | whole.Low & 1);

			double d = (double)(long)(rest.Sign != 0 ? whole.Low | 1 : whole.Low) * BitConverter.Int64BitsToDouble((long)(1023 + shift) << 52);
			return isNegative ? 0 - d : d;
		}
	}
}
