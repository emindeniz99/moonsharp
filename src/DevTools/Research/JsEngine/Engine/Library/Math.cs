using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;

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
			Method(math, "sumPrecise", 1, (r, at, n, to) =>
			{
				int c, step;
				var sum = new ExactSum();

				if (!r.Reserve(3, out c))
					return false;

				r.Stack[c] = r.Argument(at, n, 0);

				if (!r.OpenIterator(c))
					return false;

				while ((step = r.StepIterator(c, c + 2)) > 0)
				{
					if (!r.Stack[c + 2].IsNumber)
						return r.FailType(r.ReceiverText(r.Stack[c + 2]) + " is not a number") || r.CloseIterator(c, true);

					sum.Add(r.Stack[c + 2].Number);

					if (!r.Work(1))
						return false;
				}

				return step == 0 && r.Return(to, sum.Result());
			});
			Define(math, SymbolToStringTag, Flags.Configurable, Value.Of("Math"));

			m_Math = math;

			for (int k = 0; k < m_MathFunctions.Length; k++)
				m_MathFunctions[k] = math.Slot(math.Shape.Find(NameOf(MathNames[k], true))).Object;

			Define(Global, NameOf("Math", true), Flags.Writable | Flags.Configurable, Value.Of(math));
		}

		// A sum of doubles without any rounding: one whole number over 2^-1074, in digits of 32 bits with 31 more for carries.
		sealed class ExactSum
		{
			readonly long[] m_Digits = new long[70];
			double m_Special; // the infinities, or NaN
			int m_Adds;
			bool m_HasSpecial, m_IsMinusZero = true;

			public void Add(double d)
			{
				if (double.IsNaN(d) || double.IsInfinity(d))
				{
					m_Special = m_HasSpecial ? m_Special + d : d;
					m_HasSpecial = true;
					return;
				}

				long bits = BitConverter.DoubleToInt64Bits(d);

				if (bits == long.MinValue)
					return;

				m_IsMinusZero = false;
				int exponent = (int)(bits >> 52) & 2047;
				long fraction = bits & (1L << 52) - 1;

				if (exponent > 0)
				{
					fraction |= 1L << 52;
					exponent--;
				}

				// fraction * 2^exponent, over three digits.
				int k = exponent >> 5, shift = exponent & 31;
				long low = (fraction & 0xFFFFFFFF) << shift, high = (fraction >> 32) << shift, sign = bits < 0 ? -1 : 1;
				m_Digits[k] += sign * (low & 0xFFFFFFFF);
				long middle = (low >> 32 & 0xFFFFFFFF) + (high & 0xFFFFFFFF);
				m_Digits[k + 1] += sign * middle;
				m_Digits[k + 2] += sign * (high >> 32);

				if (++m_Adds == 1 << 29)
					Carry();
			}

			// All digits but the last between 0 and 2^32.
			void Carry()
			{
				m_Adds = 1;

				for (int k = 0; k < m_Digits.Length - 1; k++)
				{
					long carry = m_Digits[k] >> 32;
					m_Digits[k] &= 0xFFFFFFFF;
					m_Digits[k + 1] += carry;
				}
			}

			public double Result()
			{
				if (m_HasSpecial)
					return m_Special;

				if (m_IsMinusZero)
					return -0.0;

				Carry();
				bool isNegative = m_Digits[m_Digits.Length - 1] < 0;

				if (isNegative)
				{
					for (int k = 0; k < m_Digits.Length; k++)
						m_Digits[k] = -m_Digits[k];

					Carry();
				}

				int top = m_Digits.Length - 1;

				while (top >= 0 && m_Digits[top] == 0)
					top--;

				if (top < 0)
					return 0;

				// The place of the highest bit, and the lowest one that a double keeps.
				int bit = 32 * top;

				for (long d = m_Digits[top] >> 1; d != 0; d >>= 1)
					bit++;

				int from = Math.Max(bit - 52, 0);
				long fraction = 0;

				for (int k = bit; k >= from; k--)
					fraction = fraction << 1 | BitAt(k);

				if (from > 0 && BitAt(from - 1) != 0)
				{
					bool isMore = (m_Digits[from - 1 >> 5] & (1L << (from - 1 & 31)) - 1) != 0;

					for (int k = (from - 1 >> 5) - 1; k >= 0 && !isMore; k--)
						isMore = m_Digits[k] != 0;

					// A half goes to the even one.
					if (isMore || (fraction & 1) != 0)
						fraction++;
				}

				// The bits of a double are such that a fraction that has become one longer raises the exponent.
				long bits = fraction + (from == 0 ? 0 : (long)from << 52);
				double result = bits >= 2047L << 52 ? double.PositiveInfinity : BitConverter.Int64BitsToDouble(bits);
				return isNegative ? -result : result;
			}

			long BitAt(int k) { return m_Digits[k >> 5] >> (k & 31) & 1; }
		}

		// Those that a game calls in each frame: with none, one and two arguments.
		public static readonly string[] MathNames =
		{
			"random", "floor", "ceil", "round", "trunc", "abs", "sign", "sqrt", "sin", "cos", "tan", "atan", "exp", "log", "fround", "min", "max", "pow", "atan2", "imul", "hypot",
		};

		const int FirstOfTwo = 15; // min

		readonly object[] m_MathFunctions = new object[MathNames.Length];

		public static int MathArguments(int math) { return math == 0 ? 0 : math < FirstOfTwo ? 1 : 2; }

		// Math and the global object as they were when somebody looked at them, and where they had Math and its functions then.
		Shape m_MathShape, m_MathGlobals;
		readonly int[] m_MathPlaces = new int[MathNames.Length];
		PlainObject m_Math;
		int m_MathPlace;
		bool m_IsMathHidden; // a script has a let, const or class of this name

		bool IsMath(int math)
		{
			return (Global.Shape == m_MathGlobals && m_Math.Shape == m_MathShape || LookAtMath())
				&& Global.At(m_MathPlace).Object == m_Math && m_Math.At(m_MathPlaces[math]).Object == m_MathFunctions[math];
		}

		// After a name was added somewhere. False: something is not where it was.
		bool LookAtMath()
		{
			m_MathGlobals = m_MathShape = null;

			if (m_IsMathHidden || (m_MathPlace = Global.Shape.Find(NameOf("Math", true))) < 0)
				return false;

			for (int k = 0; k < MathNames.Length; k++)
				if ((m_MathPlaces[k] = m_Math.Shape.Find(NameOf(MathNames[k], true))) < 0)
					return false;

			m_MathGlobals = Global.Shape;
			m_MathShape = m_Math.Shape;
			return true;
		}

		// Op.MathCall: how many instructions behind it are done with, or 0. They are the call as any other.
		[MethodImpl(MethodImplOptions.NoInlining)]
		int MathCall(ref Instr i, Instr[] code, Value[] K, int bp, int pc)
		{
			// (In the island of a debugger other ones follow.)
			if (code[pc].Op != Op.GetGlobal || !IsMath(i.N))
				return 0;

			double x = 0, y = 0;
			int count = i.N == 0 ? 0 : i.N < FirstOfTwo ? 1 : 2;

			if (count > 0)
			{
				ref Value a = ref (i.B >= 0 ? ref Stack[bp + i.B] : ref K[~i.B]);

				if (!a.IsNumber)
					return 0;

				x = a.Number;

				if (count > 1)
				{
					ref Value b = ref (i.C >= 0 ? ref Stack[bp + i.C] : ref K[~i.C]);

					if (!b.IsNumber)
						return 0;

					y = b.Number;
				}
			}

			Stack[bp + i.A].SetNumber(OfMath(i.N, x, y));
			return 3 + count;
		}

		int StartMath(ref Instr i, int bp, int pc)
		{
			if (!IsMath(i.N))
				return pc;

			Stack[bp + i.A].SetNumber(0);
			return i.Target;
		}
		// After arguments that can have changed Math: StartMath has looked before them. If the call is to do nevertheless, its function is here now.
		int EndMath(ref Instr i, int bp, int pc)
		{
			int f = bp + i.A;
			ref Value x = ref Stack[f + 2], y = ref Stack[i.N < FirstOfTwo ? f + 2 : f + 3];

			if (!Stack[f].IsNumber)
				return pc;

			if (x.IsNumber && y.IsNumber)
			{
				Stack[bp + i.B].SetNumber(OfMath(i.N, x.Number, y.Number));
				return i.Target;
			}

			Stack[f] = Value.Of((JsFunction)m_MathFunctions[i.N]);
			Stack[f + 1] = Value.Of(m_Math);
			return pc;
		}
		double OfMath(int math, double x, double y)
		{
			switch (math)
			{
				case 0: return NextRandom();
				case 1: return Math.Floor(x);
				case 2: return Math.Ceiling(x);
				case 3: return Round(x);
				case 4: return x < 0 ? Math.Ceiling(x) : Math.Floor(x);
				case 5: return Math.Abs(x);
				case 6: return x > 0 ? 1 : x < 0 ? -1 : x;
				case 7: return Math.Sqrt(x);
				case 8: return Math.Sin(x);
				case 9: return Math.Cos(x);
				case 10: return Math.Tan(x);
				case 11: return Math.Atan(x);
				case 12: return Math.Exp(x);
				case 13: return Math.Log(x);
				case 14: return (float)x;
				case 15: return x < y ? x : y < x ? y : x == y ? x == 0 && 1 / y < 0 ? y : x : double.NaN;
				case 16: return x > y ? x : y > x ? y : x == y ? x == 0 && 1 / x < 0 ? y : x : double.NaN;
				case 17: return Power(x, y);
				case 18: return Math.Atan2(x, y);
				case 19: return unchecked(ToInt32(x) * ToInt32(y));
				default: return Hypot(x, y);
			}
		}






		// What the function below does with two numbers.
		static double Hypot(double x, double y)
		{
			x = Math.Abs(x);
			y = Math.Abs(y);

			if (double.IsInfinity(x) || double.IsInfinity(y))
				return double.PositiveInfinity;

			double most = Math.Max(x, y);

			if (!(most > 0))
				return most;

			double part = x / most, sum = part * part;
			part = y / most;
			double next = part * part, total = sum + next;
			return Math.Sqrt(total) * most;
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

		// The module DeterministicMath puts its functions into Math. For ** it needs this.
		internal delegate double PowerFunction(double x, double y);
		PowerFunction m_Power;
		internal void SetPower(PowerFunction power) { m_Power = power; }

		// x ** y. .NET says 1 for 1 ** NaN and 1 ** Infinity, where the language says NaN. Unity's IL2CPP says NaN for NaN ** 0, and 0 where -0 is right.
		double Power(double x, double y)
		{
			if (m_Power != null)
				return m_Power(x, y);

			if (y == 2)
				return x * x; // the same, and three times as fast

			if (y == 0)
				return 1;

			// The nearest number, which Math.Pow misses at times.
			if (y == 2)
				return x * x;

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
			return d == 0 || !IsFinite(d) ? root : root - (root - d / (root * root)) / 3; // the root of 27 is 3. (Not by the cube, which is infinite for the largest number.)
		}

		// The rounding of 1 + d is in both the logarithm and the factor beside it, and goes away.
		static double LogOf1And(double d)
		{
			double sum = 1 + d;
			return sum == 1 || double.IsInfinity(d) && d > 0 ? d : Math.Log(sum) * (d / (sum - 1));
		}

		static double ExpLess1(double d)
		{
			if (!(Math.Abs(d) < 700))
				return Math.Exp(d) - 1;

			// d is times * ln 2 + part, with ln 2 in two pieces, and lost is what part lacks. e ** part - 1 is its series.
			double times = Math.Floor(d / 0.6931471805599453 + 0.5), high = d - times * 0.6931471803691238, low = times * 1.9082149292705877e-10;
			double part = high - low, lost = (high - part) - low, half = part * part / 2, rest = 0;

			for (int k = 15; k > 2; k--)
				rest = (rest + 1) * part / k;

			rest = rest * half + lost * (1 + part);

			if (times == 0)
				return d == 0 ? d : part + (half + rest);

			double power = BitConverter.Int64BitsToDouble((long)times + 1023 << 52), sum = part + half, over = half - (sum - part);
			double whole = power - 1, big = power * sum, all = whole + big, kept = all - whole;
			return all + (((whole - (all - kept)) + (big - kept)) + power * (over + rest));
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
