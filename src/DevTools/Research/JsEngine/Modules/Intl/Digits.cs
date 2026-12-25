using System;

namespace JsEngine
{
	// A number as decimal digits, 0.ddd * 10^Point: exact for each number, big integer and text that a script can give. Zero has no digits.
	sealed class Digits
	{
		public char[] Items = new char[32];
		public int Count, Point;
		public bool IsNegative, IsNaN, IsInfinite;

		public bool IsZero { get { return Count == 0 && !IsNaN && !IsInfinite; } }
		public bool IsFinite { get { return !IsNaN && !IsInfinite; } }
		// The power of ten of the first digit: 2 for 123. 0 for zero.
		public int Magnitude { get { return Count == 0 ? 0 : Point - 1; } }

		public void Set(double d)
		{
			Clear(d < 0 || d == 0 && 1 / d < 0);
			IsNaN = double.IsNaN(d);
			IsInfinite = double.IsInfinity(d);

			if (!IsFinite || d == 0)
				return;

			// The digits that a script sees, as ICU takes them, and not all that the binary number has.
			Span<char> text = stackalloc char[Numerals.Longest];
			Read(text.Slice(0, Numerals.Write(Math.Abs(d), text)));
		}

		public long Bytes { get { return 2L * Items.Length; } }

		public void Clear(bool isNegative)
		{
			if (Items.Length > 4096)
				Items = new char[32];

			Count = Point = 0;
			IsNegative = isNegative;
			IsNaN = IsInfinite = false;
		}

		public void Set(Digits from)
		{
			Clear(from.IsNegative);
			IsNaN = from.IsNaN;
			IsInfinite = from.IsInfinite;
			Fit(from.Count);
			Array.Copy(from.Items, Items, from.Count);
			Count = from.Count;
			Point = from.Point;
		}

		// Digits with a point and an exponent, without a sign. An exponent beyond what an int holds stops there.
		public void Read(ReadOnlySpan<char> text)
		{
			int point = -1, exponent = 0, at = 0;
			Count = 0;
			Fit(text.Length);

			for (; at < text.Length && (text[at] | 32) != 'e'; at++)
				if (text[at] == '.')
					point = Count;
				else
					Items[Count++] = text[at];

			if (point < 0)
				point = Count;

			if (at < text.Length)
			{
				bool down = text[++at] == '-';

				if (down || text[at] == '+')
					at++;

				for (; at < text.Length; at++)
					exponent = Math.Min(10 * exponent + text[at] - '0', 100000000);

				if (down)
					exponent = -exponent;
			}

			Point = point + exponent;
			Trim();
		}

		void Fit(int count)
		{
			if (count > Items.Length)
				Items = new char[count + 16];
		}

		// No zeros at the ends.
		void Trim()
		{
			int from = 0;

			while (from < Count && Items[from] == '0')
				from++;

			if (from > 0)
			{
				Array.Copy(Items, from, Items, 0, Count - from);
				Count -= from;
				Point -= from;
			}

			while (Count > 0 && Items[Count - 1] == '0')
				Count--;

			if (Count == 0)
				Point = 0;
		}

		// Times 10^by.
		public void Shift(int by)
		{
			if (Count > 0)
				Point += by;
		}

		// The digit at 10^power.
		public char At(int power)
		{
			int k = Point - 1 - power;
			return k >= 0 && k < Count ? Items[k] : '0';
		}

		// To a multiple of increment * 10^power, where increment is 1, 2 or 5 with zeros, or 25 with them.
		public void Round(int power, int increment, RoundingMode mode)
		{
			for (; increment % 10 == 0; increment /= 10)
				power++;

			if (Count == 0 || !IsFinite)
				return;

			int keep = Point - power; // so many digits stay
			int over = 0, half; // what the last digits are above a multiple; half: the rest against half of a step

			if (increment != 1 && keep > 0)
			{
				int last = At(power) - '0' + (increment == 25 ? 10 * (At(power + 1) - '0') : 0);
				over = last % increment;
			}

			// The rest is over + 0.ddd of a step of increment.
			bool more = false;

			for (int k = Math.Max(keep, 0) + 1; k < Count; k++)
				more |= Items[k] != '0';

			int next = keep >= 0 && keep < Count ? Items[keep] - '0' : 0;
			bool beyond = keep < 0; // everything is below the first place after the last

			if (increment == 1)
				half = beyond ? -1 : next > 5 || next == 5 && more ? 1 : next == 5 ? 0 : -1;
			else
			{
				int twice = 2 * over;
				bool rest = beyond || next != 0 || more;
				// increment 5 and 25 have their half at .5 of the last digit; 2 at a whole one.
				if (increment == 2)
					half = twice > 2 ? 1 : twice == 2 ? (rest ? 1 : 0) : -1;
				else
				{
					int below = increment / 2; // 2 or 12
					half = over > below ? 1 : over < below ? -1 : beyond ? -1 : next > 5 || next == 5 && more ? 1 : next == 5 ? 0 : -1;
				}
			}

			bool isExact = over == 0 && !beyond && next == 0 && !more;

			if (isExact)
				return;

			bool isOdd = increment == 1 ? keep > 0 && ((At(power) - '0') & 1) != 0 : IsOddMultiple(power, increment, over);
			bool up = GoesUp(mode, IsNegative, half, isOdd);

			// Down to the multiple below, then one step more.
			if (keep <= 0)
				Count = 0;
			else
			{
				Count = Math.Min(Count, keep);
				Subtract(power, over);
			}

			if (up)
				Add(power, increment);

			Trim();
		}

		// Whether the multiple of increment below is an odd one.
		bool IsOddMultiple(int power, int increment, int over)
		{
			int last = 0;

			for (int k = 3; k >= 0; k--)
				last = 10 * last + At(power + k) - '0';

			return ((last - over) / increment & 1) != 0;
		}

		void Subtract(int power, int over)
		{
			if (over == 0)
				return;

			int k = Point - 1 - power;

			while (Count <= k)
				Items[Count++] = '0';

			// over is at most what the last one or two digits are.
			int last = Items[k] - '0' - over % 10;

			if (last < 0)
				last += 10;

			int borrowed = Items[k] - '0' < over % 10 ? 1 : 0;
			Items[k] = (char)('0' + last);

			if (over / 10 + borrowed > 0)
				Items[k - 1] = (char)(Items[k - 1] - over / 10 - borrowed);
		}

		void Add(int power, int step)
		{
			if (Count == 0)
			{
				Items[0] = '0';
				Count = 1;
				Point = power + 1;
			}

			int k = Point - 1 - power;

			// The last place can be before the first digit.
			if (k < 0)
			{
				Array.Clear(Items, 0, Count);
				Items[0] = '0';
				Count = 1;
				Point = power + 1;
				k = 0;
			}

			Fit(k + 2, true);

			while (Count <= k)
				Items[Count++] = '0';

			int carry = step;

			for (; carry > 0; k--)
			{
				if (k < 0)
				{
					Fit(Count + 1, true);
					Array.Copy(Items, 0, Items, 1, Count);
					Items[0] = '0';
					Count++;
					Point++;
					k = 0;
				}

				int sum = Items[k] - '0' + carry % 10;
				carry = carry / 10 + sum / 10;
				Items[k] = (char)('0' + sum % 10);
			}
		}

		void Fit(int count, bool keep)
		{
			if (count > Items.Length)
				Array.Resize(ref Items, count + 16);
		}

		// Whether the size of a number between two steps goes to the larger one. half: what is left against half of a step. isOdd: the smaller step.
		static bool GoesUp(RoundingMode mode, bool isNegative, int half, bool isOdd)
		{
			switch (mode)
			{
				case RoundingMode.Ceil: return !isNegative;
				case RoundingMode.Floor: return isNegative;
				case RoundingMode.Expand: return true;
				case RoundingMode.Trunc: return false;
			}

			if (half != 0)
				return half > 0;

			switch (mode)
			{
				case RoundingMode.HalfCeil: return !isNegative;
				case RoundingMode.HalfFloor: return isNegative;
				case RoundingMode.HalfExpand: return true;
				case RoundingMode.HalfTrunc: return false;
				default: return isOdd;
			}
		}

		public static bool Same(Digits a, Digits b)
		{
			if (a.IsNegative != b.IsNegative || a.IsNaN != b.IsNaN || a.IsInfinite != b.IsInfinite || a.Count != b.Count || a.Point != b.Point)
				return false;

			for (int k = 0; k < a.Count; k++)
				if (a.Items[k] != b.Items[k])
					return false;

			return true;
		}

		// What a plural rule asks, when so many decimals are written behind the point and the number is this times 10^exponent.
		public Operands Operands(int decimals, int exponent)
		{
			var o = new Operands { V = Math.Max(0, decimals - exponent), E = Math.Max(0, exponent) };

			// No rule looks at more than the last six digits, but it can ask whether the number is a small one. (ICU forgets that: 1e21 is "0 days" there.)
			for (int power = Math.Min(Point + exponent, 15) - 1; power >= 0; power--)
				o.I = 10 * o.I + At(power - exponent) - '0';

			if (Point + exponent > 15 && Count > 0)
				o.I += 1e15;

			for (int k = 1; k <= o.V; k++)
			{
				int digit = At(-k - exponent) - '0';
				o.F = 10 * o.F + digit;

				if (digit != 0)
				{
					o.T = o.F;
					o.W = k;
				}
			}

			o.N = o.W == 0 ? o.I : o.I + 0.5; // only whether it is whole counts beside I
			return o;
		}
	}

	// The names are in NumberOptions.
	enum RoundingMode { Ceil, Floor, Expand, Trunc, HalfCeil, HalfFloor, HalfExpand, HalfTrunc, HalfEven }
}
