using System;
using System.Diagnostics;

namespace JsEngine
{
	sealed partial class Runtime
	{
		// The state of Math.random (xorshift128+), never both 0.
		ulong m_Random0, m_Random1;

		// Math.random gives the same numbers again after the same seed.
		public long RandomSeed
		{
			set
			{
				m_Random0 = Mix((ulong)value);
				m_Random1 = Mix((ulong)value + 0x9E3779B97F4A7C15) | 1;
			}
		}

		static ulong Mix(ulong x)
		{
			x = (x ^ x >> 30) * 0xBF58476D1CE4E5B9;
			x = (x ^ x >> 27) * 0x94D049BB133111EB;
			return x ^ x >> 31;
		}

		void SetupMath()
		{
			var math = new PlainObject(ObjectShape);
			RandomSeed = Stopwatch.GetTimestamp() ^ DateTime.UtcNow.Ticks << 20;

			// (No array of pairs: that is 14 KB of machine code for their type.)
			string[] names = { "PI", "E", "LN2", "LN10", "LOG2E", "LOG10E", "SQRT2", "SQRT1_2" };
			double[] values = { Math.PI, Math.E, 0.6931471805599453, 2.302585092994046, 1.4426950408889634, 0.4342944819032518, 1.4142135623730951, 0.7071067811865476 };

			for (int k = 0; k < names.Length; k++)
				Define(math, NameOf(names[k], true), Flags.None, Value.Of(values[k]));

			Method(math, "floor", 1, (r, at, n, to) => { double d; return r.NumberArgument(at, n, 0, out d) && r.Return(to, Math.Floor(d)); });
			Method(math, "ceil", 1, (r, at, n, to) => { double d; return r.NumberArgument(at, n, 0, out d) && r.Return(to, Math.Ceiling(d)); });
			Method(math, "round", 1, (r, at, n, to) => { double d; return r.NumberArgument(at, n, 0, out d) && r.Return(to, Round(d)); });
			Method(math, "trunc", 1, (r, at, n, to) => { double d; return r.NumberArgument(at, n, 0, out d) && r.Return(to, d < 0 ? Math.Ceiling(d) : Math.Floor(d)); });
			Method(math, "abs", 1, (r, at, n, to) => { double d; return r.NumberArgument(at, n, 0, out d) && r.Return(to, Math.Abs(d)); });
			Method(math, "sign", 1, (r, at, n, to) => { double d; return r.NumberArgument(at, n, 0, out d) && r.Return(to, d > 0 ? 1 : d < 0 ? -1 : d); });
			Method(math, "sqrt", 1, (r, at, n, to) => { double d; return r.NumberArgument(at, n, 0, out d) && r.Return(to, Math.Sqrt(d)); });
			Method(math, "cbrt", 1, (r, at, n, to) => { double d; return r.NumberArgument(at, n, 0, out d) && r.Return(to, CubeRoot(d)); });
			Method(math, "exp", 1, (r, at, n, to) => { double d; return r.NumberArgument(at, n, 0, out d) && r.Return(to, Math.Exp(d)); });
			Method(math, "expm1", 1, (r, at, n, to) => { double d; return r.NumberArgument(at, n, 0, out d) && r.Return(to, ExpLess1(d)); });
			Method(math, "log", 1, (r, at, n, to) => { double d; return r.NumberArgument(at, n, 0, out d) && r.Return(to, Math.Log(d)); });
			Method(math, "log1p", 1, (r, at, n, to) => { double d; return r.NumberArgument(at, n, 0, out d) && r.Return(to, LogOf1And(d)); });
			Method(math, "log2", 1, (r, at, n, to) => { double d; return r.NumberArgument(at, n, 0, out d) && r.Return(to, Log2(d)); });
			Method(math, "log10", 1, (r, at, n, to) => { double d; return r.NumberArgument(at, n, 0, out d) && r.Return(to, Math.Log10(d)); });
			Method(math, "sin", 1, (r, at, n, to) => { double d; return r.NumberArgument(at, n, 0, out d) && r.Return(to, Math.Sin(d)); });
			Method(math, "cos", 1, (r, at, n, to) => { double d; return r.NumberArgument(at, n, 0, out d) && r.Return(to, Math.Cos(d)); });
			Method(math, "tan", 1, (r, at, n, to) => { double d; return r.NumberArgument(at, n, 0, out d) && r.Return(to, Math.Tan(d)); });
			Method(math, "asin", 1, (r, at, n, to) => { double d; return r.NumberArgument(at, n, 0, out d) && r.Return(to, Math.Asin(d)); });
			Method(math, "acos", 1, (r, at, n, to) => { double d; return r.NumberArgument(at, n, 0, out d) && r.Return(to, Math.Acos(d)); });
			Method(math, "atan", 1, (r, at, n, to) => { double d; return r.NumberArgument(at, n, 0, out d) && r.Return(to, Math.Atan(d)); });
			Method(math, "sinh", 1, (r, at, n, to) => { double d; return r.NumberArgument(at, n, 0, out d) && r.Return(to, Math.Sinh(d)); });
			Method(math, "cosh", 1, (r, at, n, to) => { double d; return r.NumberArgument(at, n, 0, out d) && r.Return(to, Math.Cosh(d)); });
			Method(math, "tanh", 1, (r, at, n, to) => { double d; return r.NumberArgument(at, n, 0, out d) && r.Return(to, Math.Tanh(d)); });
			Method(math, "asinh", 1, (r, at, n, to) => { double d; return r.NumberArgument(at, n, 0, out d) && r.Return(to, d == 0 ? d : Math.Asinh(d)); });
			Method(math, "acosh", 1, (r, at, n, to) => { double d; return r.NumberArgument(at, n, 0, out d) && r.Return(to, Math.Acosh(d)); });
			Method(math, "atanh", 1, (r, at, n, to) => { double d; return r.NumberArgument(at, n, 0, out d) && r.Return(to, d == 0 ? d : Math.Atanh(d)); });
			Method(math, "fround", 1, (r, at, n, to) => { double d; return r.NumberArgument(at, n, 0, out d) && r.Return(to, (float)d); });
			Method(math, "f16round", 1, (r, at, n, to) => { double d; return r.NumberArgument(at, n, 0, out d) && r.Return(to, ToHalf(d)); });
			Method(math, "clz32", 1, (r, at, n, to) =>
			{
				double d;

				if (!r.NumberArgument(at, n, 0, out d))
					return false;

				int zeros = 0;

				for (uint bits = (uint)ToInt32(d); zeros < 32 && bits >> 31 == 0; bits <<= 1)
					zeros++;

				return r.Return(to, zeros);
			});
			Method(math, "atan2", 2, (r, at, n, to) => { double y, x; return r.NumberArgument(at, n, 0, out y) && r.NumberArgument(at, n, 1, out x) && r.Return(to, Math.Atan2(y, x)); });
			Method(math, "pow", 2, (r, at, n, to) => { double x, y; return r.NumberArgument(at, n, 0, out x) && r.NumberArgument(at, n, 1, out y) && r.Return(to, r.Power(x, y)); });
			Method(math, "imul", 2, (r, at, n, to) => { double x, y; return r.NumberArgument(at, n, 0, out x) && r.NumberArgument(at, n, 1, out y) && r.Return(to, unchecked(ToInt32(x) * ToInt32(y))); });
			Method(math, "max", 2, (r, at, n, to) => r.Extreme(at, n, to, false));
			Method(math, "min", 2, (r, at, n, to) => r.Extreme(at, n, to, true));
			Method(math, "hypot", 2, Hypot);
			Method(math, "random", 0, (r, at, n, to) => r.Return(to, r.NextRandom()));
			NoteMath(math);
			Define(math, SymbolToStringTag, Flags.Configurable, Value.Of("Math"));
			Define(Global, NameOf("Math", true), Flags.Writable | Flags.Configurable, Value.Of(math));
		}

		double NextRandom()
		{
			ulong a = m_Random0, b = m_Random1;
			m_Random0 = b;
			a ^= a << 23;
			m_Random1 = a ^ b ^ a >> 17 ^ b >> 26;
			return (m_Random1 + b >> 11) * (1.0 / (1L << 53));
		}

		// Halves go up, also below zero, and what becomes 0 from below is -0.
		static double Round(double d)
		{
			double floor = Math.Floor(d), rounded = d - floor >= 0.5 ? floor + 1 : floor;
			return rounded == 0 && d < 0 ? -0.0 : rounded;
		}

		// x ** y. .NET says 1 for 1 ** NaN and 1 ** Infinity, where the language says NaN. Unity's IL2CPP says NaN for NaN ** 0, and 0 where -0 is right.
		double Power(double x, double y)
		{
			if (m_SameMath != null)
				return m_SameMath(5, x, y);

			if (y == 2)
				return x * x; // the same, and three times as fast

			if (y == 0)
				return 1;

			if (double.IsNaN(y) || Math.Abs(x) == 1 && double.IsInfinity(y))
				return double.NaN;

			double power = Math.Pow(x, y);
			return power == 0 && double.IsNegative(x) && Math.Abs(y % 2) == 1 ? -0.0 : power;
		}

		// The nearest number of 16 bits: 11 of them count, and the least one is 2^-24.
		static double ToHalf(double d)
		{
			int exponent = (int)(BitConverter.DoubleToInt64Bits(d) >> 52 & 2047) - 1023;

			if (d == 0)
				return d; // Math.Round of IL2CPP makes 0 of -0

			if (exponent > 15)
				return exponent == 1024 ? d : d > 0 ? double.PositiveInfinity : double.NegativeInfinity;

			double unit = BitConverter.Int64BitsToDouble((long)(Math.Max(exponent, -14) + 1013) << 52), rounded = Math.Round(d / unit) * unit;
			return Math.Abs(rounded) < 65536 ? rounded : d > 0 ? double.PositiveInfinity : double.NegativeInfinity;
		}

		static double CubeRoot(double d)
		{
			double root = Math.Cbrt(d);
			return d == 0 || !IsFinite(d) ? root : root - (root * root * root - d) / (3 * root * root); // the root of 27 is 3
		}

		// The rounding of 1 + d is in both the logarithm and the factor beside it, and goes away.
		static double LogOf1And(double d)
		{
			double sum = 1 + d;
			return sum == 1 || double.IsInfinity(d) && d > 0 ? d : Math.Log(sum) * (d / (sum - 1));
		}

		static double ExpLess1(double d)
		{
			double e = Math.Exp(d);

			if (e == 1)
				return d;

			return Math.Abs(d) > 1 ? e - 1 : (e - 1) * (d / Math.Log(e));
		}

		// Exact for the powers of two.
		static double Log2(double d)
		{
			if (!(d > 0) || double.IsInfinity(d))
				return Math.Log(d);

			int exponent = 0;

			if (d < 2.2250738585072014E-308)
			{
				d *= 1L << 54;
				exponent = -54;
			}

			long bits = BitConverter.DoubleToInt64Bits(d);
			exponent += (int)(bits >> 52) - 1023;
			double part = BitConverter.Int64BitsToDouble(bits & 0xFFFFFFFFFFFFF | 1023L << 52);

			// Just below 1 the two parts of the sum would take each other away.
			if (exponent == -1)
			{
				part /= 2;
				exponent++;
			}

			return exponent + Math.Log(part) * 1.4426950408889634;
		}

		bool Extreme(int at, int count, int to, bool least)
		{
			double best = least ? double.PositiveInfinity : double.NegativeInfinity;

			for (int k = 0; k < count; k++)
			{
				ref Value v = ref Stack[at + 1 + k];
				double d;

				if (v.IsNumber)
					d = v.Number;
				else if (!ToNumber(ref v, out d))
					return false;

				// NaN stays; -0 is less than 0.
				if (double.IsNaN(d) || (least ? d < best : d > best) || d == 0 && best == 0 && 1 / d < 0 == least)
					best = double.IsNaN(best) ? best : d;
			}

			return Return(to, best) && Work(count);
		}

		static bool Hypot(Runtime r, int at, int count, int to)
		{
			double most = 0;
			bool isNaN = false, isInfinite = false;

			for (int k = 0; k < count; k++)
			{
				double d;

				if (!r.NumberArgument(at, count, k, out d))
					return false;

				isNaN |= double.IsNaN(d);
				isInfinite |= double.IsInfinity(d);
				most = Math.Max(most, Math.Abs(d));
				r.Stack[at + 1 + k].SetNumber(d); // no script is asked twice
			}

			double sum = 0, lost = 0;

			// Kahan's sum, of parts of the largest one so that no square is too large.
			for (int k = 0; k < count && most > 0 && !isNaN && !isInfinite; k++)
			{
				double part = r.Stack[at + 1 + k].Number / most, next = part * part - lost, total = sum + next;
				lost = total - sum - next;
				sum = total;
			}

			return r.Return(to, isInfinite ? double.PositiveInfinity : isNaN ? double.NaN : Math.Sqrt(sum) * most) && r.Work(2 * count);
		}
	}
}
