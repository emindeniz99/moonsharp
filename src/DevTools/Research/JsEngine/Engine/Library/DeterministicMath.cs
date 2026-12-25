using System;

// The functions of this file are fdlibm's (http://www.netlib.org/fdlibm), in the form of src/base/ieee754.cc of V8, with the same operations in the same order; only the last step of
// the power is another.
//
// ====================================================
// Copyright (C) 1993-2004 by Sun Microsystems, Inc. All rights reserved.
//
// Developed at SunSoft, a Sun Microsystems, Inc. business.
// Permission to use, copy, modify, and distribute this
// software is freely granted, provided that this notice
// is preserved.
// ====================================================

namespace JsEngine
{
	static partial class Library
	{
		public static class DeterministicMath
		{
			// Math.sin, Math.pow, ** and the 19 others whose last digit is each device's own: the same on every device, and V8's. For games that replay or run in lockstep.
			public static void Install(Runtime runtime) { runtime.InstallDeterministicMath(); }
		}
	}

	sealed partial class Runtime
	{
		delegate double PowerFunction(double x, double y);

		PowerFunction m_Power; // of Library.DeterministicMath, for Math.pow and **

		internal void InstallDeterministicMath()
		{
			m_Power = SameMath.Power;
			var math = (JsObject)Global.Slot(Global.Shape.Find(NameOf("Math", true))).Object;

			string[] names = "acos acosh asin asinh atan atanh cbrt cos cosh exp expm1 log log10 log1p log2 sin sinh tan tanh atan2".Split(' '); // as SameMath.Of counts them

			for (int k = 0; k < names.Length; k++)
			{
				int which = k;
				Method(math, names[k], k < SameMath.Atan2At ? 1 : 2, (r, at, n, to) =>
				{
					double x, y = 0;
					return r.NumberArgument(at, n, 0, out x) && (which < SameMath.Atan2At || r.NumberArgument(at, n, 1, out y)) && r.Return(to, SameMath.Of(which, x, y));
				});
			}
		}
	}

	// +, -, *, / and Math.Sqrt of doubles are exact to the last bit by IEEE 754 on every device, and so is all that is made of them alone. A compiler that joins a product and a
	// sum to one operation would break that: C#'s do not, and il2cpp writes each operation as a function of its own, over whose borders clang does not join.
	static class SameMath
	{
		public const int Atan2At = 19;

		public static double Of(int which, double x, double y)
		{
			switch (which)
			{
				case 0: return Acos(x);
				case 1: return Acosh(x);
				case 2: return Asin(x);
				case 3: return Asinh(x);
				case 4: return Atan(x);
				case 5: return Atanh(x);
				case 6: return CubeRoot(x);
				case 7: return Circle(x, 1);
				case 8: return Cosh(x);
				case 9: return Exp(x);
				case 10: return ExpLess1(x);
				case 11: return Log(x);
				case 12: return Log10(x);
				case 13: return LogOf1And(x);
				case 14: return Log2(x);
				case 15: return Circle(x, 0);
				case 16: return Sinh(x);
				case 17: return Tan(x);
				case 18: return Tanh(x);
				default: return Atan2(x, y);
			}
		}

		// ---- the bits of a double: the high half has the sign, 11 bits of exponent and 20 of the number ----

		const int Size = 0x7FFFFFFF, Infinite = 0x7FF00000, One = 0x3FF00000;

		const double Ln2 = 6.93147180559945286227e-01, Ln2High = 6.93147180369123816490e-01, Ln2Low = 1.90821492927058770002e-10, PerLn2 = 1.44269504088896338700e+00;
		const double HalfPi = 1.57079632679489655800e+00, HalfPiLow = 6.12323399573676603587e-17, QuarterPi = 7.85398163397448278999e-01;

		static long Bits(double x) { return BitConverter.DoubleToInt64Bits(x); }
		static double FromBits(long bits) { return BitConverter.Int64BitsToDouble(bits); }
		static int High(double x) { return (int)(Bits(x) >> 32); }
		static uint Low(double x) { return (uint)Bits(x); }
		static double Make(int high, uint low) { return FromBits((long)high << 32 | low); }
		static double Short(double x) { return FromBits(Bits(x) & -4294967296); } // without its low half

		// One place each for what makes IL2CPP ask whether the class of .NET is ready: that costs as much as a small function.
		static double Abs(double x) { return Make(High(x) & Size, Low(x)); }
		static double Root(double x) { return Math.Sqrt(x); }

		static double PowerOf2(int n) { return Make(1023 + n << 20, 0); }

		// Rounds once, also where the result has fewer digits.
		static double Scale(double x, int n) { return n < -1000 ? x * PowerOf2(n + 100) * PowerOf2(-100) : x * PowerOf2(n); }

		// ---- sin, cos, tan ----

		// sin of x and so many quarters of a turn.
		static double Circle(double x, int quarters)
		{
			int size = High(x) & Size;
			double y = 0;

			if (size >= Infinite)
				return double.NaN;

			bool isReduced = size > 0x3FE921FB;

			if (isReduced)
				quarters += Reduce(x, out x, out y);

			double d = (quarters & 1) == 0 ? KernelSin(x, y, isReduced) : KernelCos(x, y);
			return (quarters & 2) == 0 ? d : -d;
		}

		static double Tan(double x)
		{
			int size = High(x) & Size, quarters = 0;
			double y = 0;

			if (size >= Infinite)
				return double.NaN;

			if (size > 0x3FE921FB)
				quarters = Reduce(x, out x, out y);

			return KernelTan(x, y, (quarters & 1) != 0);
		}

		// x + y is between -pi/4 and pi/4, y the part that x has no room for.
		static double KernelSin(double x, double y, bool hasRest)
		{
			if ((High(x) & Size) < 0x3E400000)
				return x;

			double z = x * x, v = z * x;
			double r = 8.33333333332248946124e-03 + z * (-1.98412698298579493134e-04 + z * (2.75573137070700676789e-06 + z * (-2.50507602534068634195e-08 + z * 1.58969099521155010221e-10)));
			const double S1 = -1.66666666666666324348e-01;
			return hasRest ? x - (z * (0.5 * y - v * r) - y - v * S1) : x + v * (S1 + z * r);
		}

		static double KernelCos(double x, double y)
		{
			int size = High(x) & Size;

			if (size < 0x3E400000)
				return 1;

			double z = x * x;
			double r = z * (4.16666666666666019037e-02 + z * (-1.38888888888741095749e-03 + z * (2.48015872894767294178e-05 + z * (-2.75573143513906633035e-07 + z * (2.08757232129817482790e-09
				+ z * -1.13596475577881948265e-11)))));

			if (size < 0x3FD33333)
				return 1 - (0.5 * z - (z * r - x * y));

			double q = size > 0x3FE90000 ? 0.28125 : Make(size - 0x00200000, 0), half = 0.5 * z - q;
			return 1 - q - (half - (z * r - x * y));
		}

		// The tangent, or -1 by it.
		static double KernelTan(double x, double y, bool isTurned)
		{
			int high = High(x), size = high & Size;
			double w, r;

			if (size < 0x3E300000)
			{
				if (!isTurned)
					return x;

				w = x + y;
				r = y;
			}
			else
			{
				bool isLarge = size >= 0x3FE59428;

				if (isLarge)
				{
					if (high < 0)
					{
						x = -x;
						y = -y;
					}

					x = QuarterPi - x + (3.06161699786838301793e-17 - y);
					y = 0;
				}

				double z = x * x, zz = z * z;
				r = 1.33333333333201242699e-01 + zz * (2.18694882948595424599e-02 + zz * (3.59207910759131235356e-03 + zz * (5.88041240820264096874e-04 + zz * (7.81794442939557092300e-05
					+ zz * -1.85586374855275456654e-05))));
				double v = z * (5.39682539762260521377e-02 + zz * (8.86323982359930005737e-03 + zz * (1.45620945432529025516e-03 + zz * (2.46463134818469906812e-04 + zz * (7.14072491382608190305e-05
					+ zz * 2.59073051863633712884e-05)))));
				double s = z * x;
				r = y + z * (s * (r + v) + y);
				r += 3.33333333333334091986e-01 * s;
				w = x + r;

				if (isLarge)
				{
					double turn = isTurned ? -1 : 1;
					return (high < 0 ? -1 : 1) * (turn - 2.0 * (x - (w * w / (w + turn) - r)));
				}

				if (!isTurned)
					return w;
			}

			double head = Short(w), rest = r - (head - x), a = -1.0 / w, t = Short(a);
			return t + a * (1.0 + t * head + t * rest);
		}

		// x less so many quarters of a turn, which it gives: y0 + y1, between -pi/4 and pi/4.
		static int Reduce(double x, out double y0, out double y1)
		{
			const double Part1 = 1.57079632673412561417e+00, Rest1 = 6.07710050650619224932e-11, Part2 = 6.07710050630396597660e-11, Rest2 = 2.02226624879595063154e-21;
			const double Part3 = 2.02226624871116645580e-21, Rest3 = 8.47842766036889956997e-32;
			int size = High(x) & Size, n;
			double sign = x < 0 ? -1 : 1, t = Abs(x);

			if (size < 0x4002D97C)
			{
				double z = t - Part1, rest = Rest1;

				if (size == 0x3FF921FB)
				{
					z -= Part2;
					rest = Rest2;
				}

				n = 1;
				y0 = z - rest;
				y1 = z - y0 - rest;
			}
			else if (size <= 0x413921FB)
			{
				n = (int)(t * 6.36619772367581382433e-01 + 0.5);
				double f = n, r = t - f * Part1, w = f * Rest1;
				y0 = r - w;

				// How many digits went: near a multiple of pi/2 it takes more of pi.
				if ((n >= 32 || size == High(f * HalfPi)) && (size >> 20) - (High(y0) >> 20 & 0x7FF) > 16)
				{
					t = r;
					w = f * Part2;
					r = t - w;
					w = f * Rest2 - (t - r - w);
					y0 = r - w;

					if ((size >> 20) - (High(y0) >> 20 & 0x7FF) > 49)
					{
						t = r;
						w = f * Part3;
						r = t - w;
						w = f * Rest3 - (t - r - w);
						y0 = r - w;
					}
				}

				y1 = r - y0 - w;
			}
			else
				n = ReduceFar(t, out y0, out y1);

			y0 *= sign;
			y1 *= sign;
			return sign < 0 ? -n : n;
		}

		// The same for x from 2 ** 20 * pi/2 on: x times 2 / pi, of which only the digits around the point count. (__kernel_rem_pio2 of fdlibm with prec 2.)
		static int ReduceFar(double given, out double y0, out double y1)
		{
			const int Least = 4; // terms of the product at first
			const double Two24 = 16777216, By24 = 5.96046447753906250000e-08;
			double[] x = new double[3], q = new double[20], sums = new double[20]; // no Span: 5 KB more of code in a player
			var digits = new int[20];
			int exponent = (High(given) >> 20) - 1046, last = 2, known = 0, n, half;
			double z = Make(High(given) - (exponent << 20), Low(given)), w;

			for (int i = 0; i < 2; i++)
			{
				x[i] = (int)z;
				z = (z - x[i]) * Two24;
			}

			x[2] = z;

			while (x[last] == 0)
				last--;

			int skipped = Math.Max((exponent - 3) / 24, 0), shift = exponent - 24 * (skipped + 1), count = Least;

			while (true)
			{
				for (; known <= count; known++)
					for (int i = 0; i <= last && i <= skipped + known; i++)
						q[known] += x[i] * Tables.TwoByPi[skipped + known - i];

				z = q[count];

				for (int i = 0, j = count; j > 0; i++, j--)
				{
					w = (int)(By24 * z);
					digits[i] = (int)(z - Two24 * w);
					z = q[j - 1] + w;
				}

				z = Scale(z, shift);
				z -= 8.0 * (long)(z * 0.125);
				n = (int)z;
				z -= n;
				half = 0;

				if (shift > 0)
				{
					int more = digits[count - 1] >> 24 - shift;
					n += more;
					digits[count - 1] -= more << 24 - shift;
					half = digits[count - 1] >> 23 - shift;
				}
				else if (shift == 0)
					half = digits[count - 1] >> 23;
				else if (z >= 0.5)
					half = 2;

				// More than a half: 1 less it.
				if (half > 0)
				{
					int carry = 0;
					n++;

					for (int i = 0; i < count; i++)
					{
						int digit = digits[i];
						digits[i] = -digit - carry & 0xFFFFFF;

						if (digit != 0)
							carry = 1;
					}

					if (shift > 0)
						digits[count - 1] &= 0xFFFFFF >> shift;

					if (half == 2)
					{
						z = 1 - z;

						if (carry != 0)
							z -= Scale(1, shift);
					}
				}

				if (z != 0)
					break;

				int any = 0;

				for (int i = count - 1; i >= Least; i--)
					any |= digits[i];

				if (any != 0)
					break;

				// Nothing is left of the digits: more of 2 / pi.
				for (int i = Least - 1; digits[i] == 0; i--)
					count++;

				count++;
			}

			if (z == 0)
			{
				do
				{
					count--;
					shift -= 24;
				} while (digits[count] == 0);
			}
			else
			{
				z = Scale(z, -shift);

				if (z >= Two24)
				{
					w = (int)(By24 * z);
					digits[count++] = (int)(z - Two24 * w);
					shift += 24;
					digits[count] = (int)w;
				}
				else
					digits[count] = (int)z;
			}

			w = Scale(1, shift);

			for (int i = count; i >= 0; i--, w *= By24)
				q[i] = w * digits[i];

			// Times pi / 2.
			for (int i = count; i >= 0; i--)
			{
				w = 0;

				for (int k = 0; k <= Least && k <= count - i; k++)
					w += Tables.HalfPi[k] * q[i + k];

				sums[count - i] = w;
			}

			w = 0;

			for (int i = count; i >= 0; i--)
				w += sums[i];

			y0 = half == 0 ? w : -w;
			w = sums[0] - w;

			for (int i = 1; i <= count; i++)
				w += sums[i];

			y1 = half == 0 ? w : -w;
			return n & 7;
		}

		// ---- asin, acos, atan ----

		static double Arc(double z)
		{
			double p = z * (1.66666666666666657415e-01 + z * (-3.25565818622400915405e-01 + z * (2.01212532134862925881e-01 + z * (-4.00555345006794114027e-02 + z * (7.91534994289814532176e-04
				+ z * 3.47933107596021167570e-05)))));
			return p / (1 + z * (-2.40339491173441421878e+00 + z * (2.02094576023350569471e+00 + z * (-6.88283971605453293030e-01 + z * 7.70381505559019352791e-02))));
		}

		static double Acos(double x)
		{
			int high = High(x), size = high & Size;

			if (size >= One)
				return x == 1 ? 0 : x == -1 ? Math.PI : double.NaN;

			if (size <= 0x3C600000)
				return HalfPi;

			if (size < 0x3FE00000)
				return HalfPi - (x - (HalfPiLow - x * Arc(x * x)));

			double z = (1 - Abs(x)) * 0.5, s = Root(z), r = Arc(z);

			if (high < 0)
				return Math.PI - 2.0 * (s + (r * s - HalfPiLow));

			double head = Short(s), rest = (z - head * head) / (s + head);
			return 2.0 * (head + (r * s + rest));
		}

		static double Asin(double x)
		{
			int high = High(x), size = high & Size;

			if (size >= One)
				return Abs(x) == 1 ? x * HalfPi + x * HalfPiLow : double.NaN;

			if (size < 0x3E400000)
				return x;

			if (size < 0x3FE00000)
				return x + x * Arc(x * x);

			double t = (1 - Abs(x)) * 0.5, r = Arc(t), s = Root(t);

			if (size >= 0x3FEF3333)
				t = HalfPi - (2.0 * (s + s * r) - HalfPiLow);
			else
			{
				double head = Short(s), rest = (t - head * head) / (s + head);
				double p = 2.0 * s * r - (HalfPiLow - 2.0 * rest), q = QuarterPi - 2.0 * head;
				t = QuarterPi - (p - q);
			}

			return high > 0 ? t : -t;
		}

		static double Atan(double x)
		{
			int high = High(x), size = high & Size;
			double of = 0, rest = 0; // the angle that x is turned back by

			if (double.IsNaN(x))
				return x;

			if (size >= 0x44100000)
				return high > 0 ? HalfPi : -HalfPi;

			if (size < 0x3E400000)
				return x;

			bool isTurned = size >= 0x3FDC0000;

			if (isTurned)
			{
				x = Abs(x);

				if (size < 0x3FE60000)
				{
					of = 4.63647609000806093515e-01;
					rest = 2.26987774529616870924e-17;
					x = (2.0 * x - 1) / (2.0 + x);
				}
				else if (size < 0x3FF30000)
				{
					of = QuarterPi;
					rest = 3.06161699786838301793e-17;
					x = (x - 1) / (x + 1);
				}
				else if (size < 0x40038000)
				{
					of = 9.82793723247329054082e-01;
					rest = 1.39033110312309984516e-17;
					x = (x - 1.5) / (1 + 1.5 * x);
				}
				else
				{
					of = HalfPi;
					rest = HalfPiLow;
					x = -1.0 / x;
				}
			}

			double z = x * x, w = z * z;
			double s1 = z * (3.33333333333329318027e-01 + w * (1.42857142725034663711e-01 + w * (9.09088713343650656196e-02 + w * (6.66107313738753120669e-02 + w * (4.97687799461593236017e-02
				+ w * 1.62858201153657823623e-02)))));
			double s2 = w * (-1.99999999998764832476e-01 + w * (-1.11111104054623557880e-01 + w * (-7.69187620504482999495e-02 + w * (-5.83357013379057348645e-02 + w * -3.65315727442169155270e-02))));

			if (!isTurned)
				return x - x * (s1 + s2);

			z = of - (x * (s1 + s2) - rest - x);
			return high < 0 ? -z : z;
		}

		static double Atan2(double y, double x)
		{
			const double PiLow = 1.2246467991473531772e-16;

			if (double.IsNaN(x) || double.IsNaN(y))
				return double.NaN;

			if (x == 1)
				return Atan(y);

			bool isLeft = High(x) < 0, isBelow = High(y) < 0;
			int size = High(x) & Size, high = High(y) & Size, k = high - size >> 20;
			double z;

			if (y == 0)
				return isLeft ? isBelow ? -Math.PI : Math.PI : y;

			if (size == Infinite)
				z = high == Infinite ? isLeft ? 3.0 * QuarterPi : QuarterPi : isLeft ? Math.PI : 0;
			else if (x == 0 || high == Infinite)
				z = HalfPi;
			else if (k > 60)
				z = HalfPi + 0.5 * PiLow;
			else
			{
				z = isLeft && k < -60 ? 0 : Atan(Abs(y / x));

				if (isLeft)
					return isBelow ? z - PiLow - Math.PI : Math.PI - (z - PiLow);
			}

			return isBelow ? -z : z;
		}

		// ---- exp, log and what is made of them ----

		static double Exp(double x)
		{
			int size = High(x) & Size, k = 0;
			double high = 0, low = 0;

			if (size >= 0x40862E42)
			{
				if (double.IsNaN(x))
					return x;

				if (x > 7.09782712893383973096e+02)
					return double.PositiveInfinity;

				if (x < -7.45133219101941108420e+02)
					return 0;
			}

			if (size > 0x3FD62E42)
			{
				if (x == 1)
					return Math.E;

				k = size < 0x3FF0A2B2 ? x < 0 ? -1 : 1 : (int)(PerLn2 * x + (x < 0 ? -0.5 : 0.5));
				high = x - k * Ln2High;
				low = k * Ln2Low;
				x = high - low;
			}
			else if (size < 0x3E300000)
				return 1 + x;

			double t = x * x, c = x - t * PowerSeries(t);

			if (k == 0)
				return 1 - (x * c / (c - 2.0) - x);

			double y = 1 - (low - x * c / (2.0 - c) - high);
			return k == 1024 ? y * 2.0 * PowerOf2(1023) : k >= -1021 ? y * PowerOf2(k) : y * PowerOf2(k + 1000) * 9.33263618503218878990e-302;
		}

		static double PowerSeries(double t)
		{
			return 1.66666666666666019037e-01 + t * (-2.77777777770155933842e-03 + t * (6.61375632143793436117e-05 + t * (-1.65339022054652515390e-06 + t * 4.13813679705723846039e-08)));
		}

		static double ExpLess1(double x)
		{
			int size = High(x) & Size, k = 0;
			double c = 0, y;

			if (double.IsNaN(x))
				return x;

			if (size >= 0x4043687A)
			{
				if (x > 7.09782712893383973096e+02)
					return double.PositiveInfinity;

				if (x < 0)
					return -1;
			}

			if (size > 0x3FD62E42)
			{
				k = size < 0x3FF0A2B2 ? x < 0 ? -1 : 1 : (int)(PerLn2 * x + (x < 0 ? -0.5 : 0.5));
				double high = x - k * Ln2High, low = k * Ln2Low;
				x = high - low;
				c = high - x - low;
			}
			else if (size < 0x3C900000)
				return x;

			double half = 0.5 * x, square = x * half;
			double r = 1 + square * (-3.33333333333331316428e-02 + square * (1.58730158725481460165e-03 + square * (-7.93650757867487942473e-05 + square * (4.00821782732936239552e-06
				+ square * -2.01099218183624371326e-07))));
			double t = 3.0 - r * half, e = square * ((r - t) / (6.0 - x * t));

			if (k == 0)
				return x - (x * e - square);

			e = x * (e - c) - c;
			e -= square;

			if (k == -1)
				return 0.5 * (x - e) - 0.5;

			if (k == 1)
				return x < -0.25 ? -2.0 * (e - (x + 0.5)) : 1 + 2.0 * (x - e);

			if (k <= -2 || k > 56)
			{
				y = 1 - (e - x);
				return (k == 1024 ? y * 2.0 * PowerOf2(1023) : y * PowerOf2(k)) - 1;
			}

			if (k < 20)
				return (1 - PowerOf2(-k) - (e - x)) * PowerOf2(k);

			y = x - (e + PowerOf2(-k));
			y += 1;
			return y * PowerOf2(k);
		}

		// Takes the power of two out of a positive x: what stays is between sqrt(1/2) and sqrt(2).
		static int Split(ref double x)
		{
			int k = 0, high = High(x);

			if (high < 0x00100000)
			{
				k = -54;
				x *= 18014398509481984;
				high = High(x);
			}

			k += (high >> 20) - 1023;
			high &= 0x000FFFFF;
			int next = high + 0x95F64 & 0x100000;
			x = Make(high | next ^ One, Low(x));
			return k + (next >> 20);
		}

		// Whether log(x) has a simple answer.
		static bool HasNoLog(double x, out double log)
		{
			log = x > 0 ? x : x == 0 ? double.NegativeInfinity : double.NaN;
			return !(x > 0) || double.IsInfinity(x);
		}

		static double LogSeries(double s)
		{
			double z = s * s, w = z * z, t1 = w * (3.999999999940941908e-01 + w * (2.222219843214978396e-01 + w * 1.531383769920937332e-01));
			return z * (6.666666666666735130e-01 + w * (2.857142874366239149e-01 + w * (1.818357216161805012e-01 + w * 1.479819860511658591e-01))) + t1;
		}

		static double Log(double x)
		{
			double simple;

			if (HasNoLog(x, out simple))
				return simple;

			int k = Split(ref x), high = High(x) & 0x000FFFFF;
			double f = x - 1.0, dk = k, r;

			if ((0x000FFFFF & 2 + high) < 3)
			{
				if (f == 0)
					return k == 0 ? 0 : dk * Ln2High + dk * Ln2Low;

				r = f * f * (0.5 - 0.33333333333333333 * f);
				return k == 0 ? f - r : dk * Ln2High - (r - dk * Ln2Low - f);
			}

			double s = f / (2.0 + f);
			r = LogSeries(s);

			if ((high - 0x6147A | 0x6B851 - high) > 0)
			{
				double half = 0.5 * f * f;
				return k == 0 ? f - (half - s * (half + r)) : dk * Ln2High - (half - (s * (half + r) + dk * Ln2Low) - f);
			}

			return k == 0 ? f - s * (f - r) : dk * Ln2High - (s * (f - r) - dk * Ln2Low - f);
		}

		static double LogOf1And(double x)
		{
			int high = High(x), size = high & Size, k = 1, part = 1;
			double f = x, c = 0;

			if (!(x > -1) || double.IsInfinity(x))
				return x == -1 ? double.NegativeInfinity : x > 0 ? x : double.NaN;

			if (size < 0x3E200000)
				return size < 0x3C900000 ? x : x - x * x * 0.5;

			if (high < 0x3FDA827A && (high > 0 || high <= unchecked((int)0xBFD2BEC4)))
				k = 0;

			if (k != 0)
			{
				double u = high < 0x43400000 ? 1.0 + x : x;
				part = High(u);
				k = (part >> 20) - 1023;

				if (high < 0x43400000)
					c = (k > 0 ? 1.0 - (u - x) : x - (u - 1.0)) / u;

				part &= 0x000FFFFF;

				if (part < 0x6A09E)
					u = Make(part | One, Low(u));
				else
				{
					k++;
					u = Make(part | 0x3FE00000, Low(u));
					part = 0x00100000 - part >> 2;
				}

				f = u - 1.0;
			}

			double half = 0.5 * f * f, r;

			if (part == 0)
			{
				if (f == 0)
					return k == 0 ? 0 : k * Ln2High + (c + k * Ln2Low);

				r = half * (1.0 - 0.66666666666666666 * f);
				return k == 0 ? f - r : k * Ln2High - (r - (k * Ln2Low + c) - f);
			}

			double s = f / (2.0 + f), z = s * s;
			r = z * (6.666666666666735130e-01 + z * (3.999999999940941908e-01 + z * (2.857142874366239149e-01 + z * (2.222219843214978396e-01 + z * (1.818357216161805012e-01
				+ z * (1.531383769920937332e-01 + z * 1.479819860511658591e-01))))));
			return k == 0 ? f - (half - s * (half + r)) : k * Ln2High - (half - (s * (half + r) + (k * Ln2Low + c)) - f);
		}

		static double Log2(double x)
		{
			const double PerLn2High = 1.44269504072144627571e+00, PerLn2Low = 1.67517131648865118353e-10;
			double simple;

			if (HasNoLog(x, out simple))
				return simple;

			double y = Split(ref x), f = x - 1.0, half = 0.5 * f * f, s = f / (2.0 + f), r = s * (half + LogSeries(s));
			double high = Short(f - half), low = f - high - half + r, first = high * PerLn2High, second = (low + high) * PerLn2Low + low * PerLn2High, w = y + first;
			second += y - w + first;
			return second + w;
		}

		static double Log10(double x)
		{
			double simple;

			if (HasNoLog(x, out simple))
				return simple;

			int k = 0;

			if (High(x) < 0x00100000)
			{
				k = -54;
				x *= 18014398509481984;
			}

			k += (High(x) >> 20) - 1023;
			int up = k < 0 ? 1 : 0;
			double y = k + up, z = y * 3.69423907715893078616e-13 + 4.34294481903251816668e-01 * Log(Make(High(x) & 0x000FFFFF | 0x3FF - up << 20, Low(x)));
			return z + y * 3.01029995663611771306e-01;
		}

		static double Sinh(double x)
		{
			double half = x < 0 ? -0.5 : 0.5, size = Abs(x);

			if (size < 22)
			{
				if (size < 3.725290298461914e-9)
					return x;

				double t = ExpLess1(size);
				return size < 1 ? half * (2 * t - t * t / (t + 1)) : half * (t + t / (t + 1));
			}

			if (size < 709.7822265625)
				return half * Exp(size);

			if (!(size <= 710.4758600739439))
				return x * 1.0e307;

			double w = Exp(0.5 * size);
			return half * w * w;
		}

		static double Cosh(double x)
		{
			double size = Abs(x), t;
			int high = High(size);

			if (high < 0x3FD62E43)
			{
				t = ExpLess1(size);
				double w = 1 + t;
				return high < 0x3C800000 ? w : 1 + t * t / (w + w);
			}

			if (high < 0x40862E42)
			{
				t = Exp(size);
				return 0.5 * t + 0.5 / t;
			}

			if (!(size <= 710.4758600739439))
				return x * x * 1.0e303;

			t = Exp(0.5 * size);
			return 0.5 * t * t;
		}

		static double Tanh(double x)
		{
			double size = Abs(x), z = 1;

			if (double.IsNaN(x) || size < 3.725290298461914e-9)
				return x;

			if (size < 22)
			{
				double t = ExpLess1(size >= 1 ? 2.0 * size : -2.0 * size);
				z = size >= 1 ? 1 - 2.0 / (t + 2.0) : -t / (t + 2.0);
			}

			return x < 0 ? -z : z;
		}

		static double Asinh(double x)
		{
			int high = High(x), size = high & Size;
			double t = Abs(x), w;

			if (size >= Infinite || size < 0x3E300000)
				return x;

			if (size > 0x41B00000)
				w = Log(t) + Ln2;
			else if (size > 0x40000000)
				w = Log(2.0 * t + 1 / (Root(x * x + 1) + t));
			else
				w = LogOf1And(t + x * x / (1 + Root(1 + x * x)));

			return high > 0 ? w : -w;
		}

		static double Acosh(double x)
		{
			int high = High(x);

			if (!(x >= 1))
				return double.NaN;

			if (high >= 0x41B00000)
				return Log(x) + Ln2;

			if (high > 0x40000000)
				return Log(2.0 * x - 1 / (x + Root(x * x - 1)));

			double t = x - 1;
			return LogOf1And(t + Root(2.0 * t + t * t));
		}

		static double Atanh(double x)
		{
			double size = Abs(x), t = size + size;

			if (!(size < 1))
				return size == 1 ? x / 0.0 : double.NaN;

			if (size < 3.725290298461914e-9)
				return x;

			t = 0.5 * LogOf1And(size < 0.5 ? t + t * size / (1 - size) : t / (1 - size));
			return x < 0 ? -t : t;
		}

		static double CubeRoot(double x)
		{
			int high = High(x);
			uint size = (uint)high & Size;
			double t;

			if (size >= Infinite || x == 0)
				return x;

			// A third of the exponent is right in 5 bits.
			if (size < 0x00100000)
				t = Make((int)(((uint)High(18014398509481984 * x) & Size) / 3 + 696219795) | high & int.MinValue, 0);
			else
				t = Make((int)(size / 3 + 715094163) | high & int.MinValue, 0);

			double r = t * t * (t / x);
			t *= 1.87595182427177009643 + r * (-1.88497979543377169875 + r * 1.621429720105354466140) + r * r * r * (-0.758397934778766047437 + r * 0.145996192886612446982);

			// 23 bits, so that the square is exact.
			t = FromBits((long)((ulong)Bits(t) + 0x80000000 & 0xFFFFFFFFC0000000));
			r = x / (t * t);
			return t + t * ((r - t) / (t + t + r));
		}

		// x ** y, with the language's answers for 1 ** Infinity and NaN ** 0.
		public static double Power(double x, double y)
		{
			const double PerLn2Head = 1.44269502162933349609e+00, PerLn2Tail = 1.92596299112661746887e-08; // 24 bits and the rest
			const double C = 9.61796693925975554329e-01, CHead = 9.61796700954437255859e-01, CTail = -7.02846165095275826516e-09; // 2 / (3 ln 2)
			int hx = High(x), hy = High(y), ix = hx & Size, iy = hy & Size, n = 0;
			uint lx = Low(x), ly = Low(y);

			if (y == 0)
				return 1;

			if (double.IsNaN(x) || double.IsNaN(y))
				return double.NaN;

			// Of a negative x: is y whole, and odd? Doubles from 2 ** 53 on are even.
			bool isWhole = hx < 0 && (iy >= 0x43400000 || (long)y == y), isOdd = isWhole && iy < 0x43400000 && ((long)y & 1) != 0;

			if (ly == 0)
			{
				if (iy == Infinite)
					return ix == One && lx == 0 ? double.NaN : ix >= One == hy >= 0 ? double.PositiveInfinity : 0;

				if (iy == One)
					return hy < 0 ? 1 / x : x;

				if (hy == 0x40000000)
					return x * x;

				if (hy == 0x3FE00000 && hx >= 0)
					return Root(x);
			}

			double ax = Abs(x), t1, t2, t, u, v, w, r, s;

			if (lx == 0 && (ix == Infinite || ix == 0 || ix == One))
			{
				double z0 = hy < 0 ? 1 / ax : ax;
				return hx >= 0 ? z0 : ix == One && !isWhole ? double.NaN : isOdd ? -z0 : z0;
			}

			if (hx < 0 && !isWhole)
				return double.NaN;

			double sign = isOdd ? -1 : 1, large = sign * double.PositiveInfinity, small = sign * 0.0;

			// t1 + t2 is log2(ax).
			if (iy > 0x41E00000)
			{
				// y is huge, so there is a number only for an x next to 1.
				if (iy > 0x43F00000)
					return ix < One == hy < 0 ? double.PositiveInfinity : 0;

				if (ix < 0x3FEFFFFF)
					return hy < 0 ? large : small;

				if (ix > One)
					return hy > 0 ? large : small;

				t = ax - 1;
				w = t * t * (0.5 - t * (0.3333333333333333333333 - t * 0.25));
				u = PerLn2Head * t;
				v = t * PerLn2Tail - w * PerLn2;
				t1 = Short(u + v);
				t2 = v - (t1 - u);
			}
			else
			{
				if (ix < 0x00100000)
				{
					ax *= 9007199254740992;
					n = -53;
					ix = High(ax);
				}

				n += (ix >> 20) - 0x3FF;
				int j = ix & 0x000FFFFF;
				ix = j | One;
				bool isAbove = j > 0x3988E && j < 0xBB67A; // between sqrt(3/2) and sqrt(3): then it is for x / 1.5

				if (j >= 0xBB67A)
				{
					n++;
					ix -= 0x00100000;
				}

				ax = Make(ix, Low(ax));
				double by = isAbove ? 1.5 : 1.0;
				u = ax - by;
				v = 1 / (ax + by);
				double ss = u * v, head = Short(ss), high = Make((ix >> 1 | 0x20000000) + 0x00080000 + (isAbove ? 1 << 18 : 0), 0), low = ax - (high - by);
				double tail = v * (u - head * high - head * low), s2 = ss * ss;
				r = s2 * s2 * (5.99999999999994648725e-01 + s2 * (4.28571428578550184252e-01 + s2 * (3.33333329818377432918e-01 + s2 * (2.72728123808534006489e-01 + s2 * (2.30660745775561754067e-01
					+ s2 * 2.06975017800338417784e-01)))));
				r += tail * (head + ss);
				s2 = head * head;
				high = Short(3.0 + s2 + r);
				low = r - (high - 3.0 - s2);
				u = head * high;
				v = tail * high + low * ss;
				double ph = Short(u + v), pl = v - (ph - u), zh = CHead * ph, zl = CTail * ph + pl * C + (isAbove ? 1.35003920212974897128e-08 : 0), dh = isAbove ? 5.84962487220764160156e-01 : 0;
				t = n;
				t1 = Short(zh + zl + dh + t);
				t2 = zl - (t1 - t - dh - zh);
			}

			// y in two parts, times both.
			double y1 = Short(y), rest = (y - y1) * t1 + y * t2, whole = y1 * t1, z = rest + whole;
			int hz = High(z);

			if (hz >= 0x40900000)
			{
				if (z > 1024 || rest + 8.0085662595372944372e-0017 > z - whole)
					return large;
			}
			else if ((hz & Size) >= 0x4090CC00 && (z < -1075 || rest <= z - whole))
				return small;

			// 2 ** (whole + rest).
			n = 0;

			if ((hz & Size) > 0x3FE00000)
			{
				int k = ((hz & Size) >> 20) - 0x3FF;
				n = hz + (0x00100000 >> k + 1);
				k = ((n & Size) >> 20) - 0x3FF;
				t = Make(n & ~(0x000FFFFF >> k), 0);
				n = (n & 0x000FFFFF | 0x00100000) >> 20 - k;

				if (hz < 0)
					n = -n;

				whole -= t;
			}

			t = Short(rest + whole);
			u = t * 6.93147182464599609375e-01;
			v = (rest - (t - whole)) * Ln2 + t * -1.90465429995776804525e-09;
			z = u + v;
			w = v - (z - u);

			// 1 + z + z * z / 2 + r with what each sum loses. fdlibm adds these at once, and then one result in 12 is not the nearest double, 10 ** -5 among them; so it is one in 500.
			t = z * z;
			t2 = z * PowerSeries(t);
			t1 = z - z * t2;
			u = Short(z);
			v = 0.5 * u * u;
			r = 0.5 * t * (t1 - 2.0 * t2) / (2.0 - t1) + 0.5 * (z - u) * (z + u) + (w + z * w);
			s = 1 + z;
			t = s + v;
			z = t + (z - (s - 1) + (v - (t - s)) + r);
			s = High(z) + (n << 20) >> 20 <= 0 ? Scale(z, n) : Make(High(z) + (n << 20), Low(z));
			return sign * s;
		}

		// In a class of its own, since IL2CPP asks in each method of a class with static fields whether they are there.
		public static class Tables
		{
			// 2 / pi, 24 bits each: enough for the largest double.
			public static readonly int[] TwoByPi =
			{
				0xA2F983, 0x6E4E44, 0x1529FC, 0x2757D1, 0xF534DD, 0xC0DB62, 0x95993C, 0x439041, 0xFE5163, 0xABDEBB, 0xC561B7, 0x246E3A, 0x424DD2, 0xE00649, 0x2EEA09, 0xD1921C, 0xFE1DEB, 0x1CB129,
				0xA73EE8, 0x8235F5, 0x2EBB44, 0x84E99C, 0x7026B4, 0x5F7E41, 0x3991D6, 0x398353, 0x39F49C, 0x845F8B, 0xBDF928, 0x3B1FF8, 0x97FFDE, 0x05980F, 0xEF2F11, 0x8B5A0A, 0x6D1F6D, 0x367ECF,
				0x27CB09, 0xB74F46, 0x3F669E, 0x5FEA2D, 0x7527BA, 0xC7EBE5, 0xF17B3D, 0x0739F7, 0x8A5292, 0xEA6BFB, 0x5FB11F, 0x8D5D08, 0x560330, 0x46FC7B, 0x6BABF0, 0xCFBC20, 0x9AF436, 0x1DA9E3,
				0x91615E, 0xE61B08, 0x659985, 0x5F14A0, 0x68408D, 0xFFD880, 0x4D7327, 0x310606, 0x1556CA, 0x73A8C9, 0x60E27B, 0xC08C6B
			};

			public static readonly double[] HalfPi =
			{
				1.57079625129699707031e+00, 7.54978941586159635335e-08, 5.39030252995776476554e-15, 3.28200341580791294123e-22, 1.27065575308067607349e-29
			};
		}
	}
}
