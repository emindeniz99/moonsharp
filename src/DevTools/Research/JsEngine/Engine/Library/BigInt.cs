using System;

namespace JsEngine
{
	static partial class Library
	{
		public static class BigInts
		{
			// BigInt, and literals such as 5n. Without the call the compiler refuses such a literal, and nothing else can make one.
			public static void Install(Runtime runtime) { runtime.InstallBigInts(); }
		}
	}

	sealed partial class Runtime
	{
		internal void InstallBigInts() { new BigIntLibrary(this).Setup(); }

		// What the core asks about big integers, and the functions of BigInt. The arithmetic is in BigIntMath.cs.
		sealed partial class BigIntLibrary : BigIntRules
		{
			readonly Runtime R;
			readonly BigInt m_Zero, m_One, m_MinusOne;

			public BigIntLibrary(Runtime runtime)
			{
				R = runtime;
				m_Zero = new BigInt(R, new uint[0], false);
				m_One = new BigInt(R, new uint[] { 1 }, false);
				m_MinusOne = new BigInt(R, new uint[] { 1 }, true);
			}

			public void Setup()
			{
				JsObject proto = R.m_BigIntProto = R.NewProto();
				R.BigInts = this;

				JsObject all = R.PropertiesOf(R.Constructor("BigInt", 1, proto, (r, at, n, to) =>
				{
					Value given = r.Argument(at, n, 0), v;
					BigInt made;

					if (r.NewTarget != null)
						return r.FailType("BigInt is not a constructor");

					return r.ToPrimitive(ref given, false, out v) && (v.IsNumber ? FromNumber(v.Number, out made) : ToBigInt(v, out made)) && Give(to, made);
				}));

				R.Method(all, "asUintN", 2, (r, at, n, to) => Wrapped(at, n, to, false));
				R.Method(all, "asIntN", 2, (r, at, n, to) => Wrapped(at, n, to, true));

				// Groups of three digits would be another text for each language; this one is the same everywhere.
				R.Method(proto, "toLocaleString", 0, (r, at, n, to) => Text(at, "toLocaleString", 10, to));
				R.Method(proto, "toString", 0, (r, at, n, to) =>
				{
					double radix = 10;

					if (!IsThis(at, "toString") || n > 0 && !r.Stack[at + 1].IsUndefined && !r.WholeArgument(at, n, 0, out radix))
						return false;

					return radix >= 2 && radix <= 36 ? Text(at, "toString", (int)radix, to) : r.Fail("RangeError", "toString() radix argument must be between 2 and 36");
				});
				R.Method(proto, "valueOf", 0, (r, at, n, to) => IsThis(at, "valueOf") && r.Return(to, Unbox(r.Stack[at])));
				R.Define(proto, R.SymbolToStringTag, Flags.Configurable, Value.Of("BigInt"));
			}

			bool Give(int to, BigInt n)
			{
				if (n != null)
					R.Stack[to].SetObject(Tag.BigInt, n);

				return n != null;
			}

			bool IsThis(int at, string name) { return Unbox(R.Stack[at]).Is(Tag.BigInt) || R.FailType("BigInt.prototype." + name + " requires that 'this' be a BigInt"); }

			bool Text(int at, string name, int radix, int to)
			{
				string text;
				return IsThis(at, name) && ToText((BigInt)Unbox(R.Stack[at]).Object, radix, out text) && R.Return(to, Value.Of(text));
			}

			bool Wrapped(int at, int n, int to, bool isSigned)
			{
				double bits;
				BigInt x;

				if (!R.WholeArgument(at, n, 0, out bits))
					return false;

				if (!(bits >= 0 && bits <= 9007199254740991))
					return R.Fail("RangeError", "Invalid value: not (convertible to) a safe integer");

				return ToBigInt(R.Argument(at, n, 1), out x) && Give(to, Wrap(bits, x, isSigned));
			}

			bool FromNumber(double d, out BigInt n)
			{
				n = null;

				if (!IsWhole(d))
					return R.Fail("RangeError", "The number " + R.NumberText(d) + " cannot be converted to a BigInt because it is not an integer");

				n = Finish(DigitsOf(Math.Abs(d)), d < 0);
				return n != null;
			}

			// Where the language wants a big integer: a number is none.
			bool ToBigInt(Value given, out BigInt n)
			{
				Value v;
				n = null;

				if (!R.ToPrimitive(ref given, false, out v))
					return false;

				if (v.Is(Tag.BigInt))
					n = (BigInt)v.Object;
				else if (v.IsBoolean)
					n = v.IsTrue ? m_One : m_Zero;
				else if (!v.IsText)
					return R.FailType("Cannot convert " + (v.Is(Tag.Symbol) ? v.Object.ToString() : R.TextOf(v)) + " to a BigInt");
				else
				{
					string text = Rope.TextOf(v.Object);
					return Parse(text, out n) && (n != null || R.Fail("SyntaxError", "Cannot convert " + Shortened(text) + " to a BigInt"));
				}

				return true;
			}

			// ---- for the core ----

			public override BigInt Read(string literal)
			{
				BigInt n;
				Parse(literal, out n);
				return n;
			}

			public override bool Arithmetic(int op, ref Value a, ref Value b, int to)
			{
				var x = a.Object as BigInt;
				// ~x: see Compiler.Unary.
				BigInt y = op == 7 && b.IsNumber && b.Object != null ? m_MinusOne : b.Object as BigInt;

				if (x == null || y == null)
					return R.FailType("Cannot mix BigInt and other types, use explicit conversions");

				switch (op)
				{
					case 0: return Give(to, Sum(x, y, false));
					case 1: return Give(to, Sum(x, y, true));
					case 2: return Give(to, Finish(Multiply(x.Digits, y.Digits), x.IsNegative != y.IsNegative));
					case 3:
					case 4:
						if (y.Digits.Length == 0)
							return R.Fail("RangeError", "Division by zero");

						return Give(to, Finish(Divide(x.Digits, y.Digits, op == 4), op == 4 ? x.IsNegative : x.IsNegative != y.IsNegative));
					case 5:
					case 6:
					case 7: return Give(to, Bitwise(op, x, y));
					case 8:
					case 9: return Give(to, Shift(x, y, op == 8));
					case 10: return R.FailType("BigInts have no unsigned right shift, use >> instead");
					case 11: return Give(to, Power(x, y));
					case Negative:
						R.Charge(BigInt.BytesOf(0));
						return Give(to, new BigInt(R, x.Digits, !x.IsNegative));
					default: return Give(to, Sum(x, m_One, op == OneLess));
				}
			}

			public override bool Order(ref Value a, ref Value b, out int order)
			{
				var x = a.Object as BigInt;
				var y = b.Object as BigInt;
				double d;
				order = None;

				if (x == null)
				{
					if (!Order(ref b, ref a, out order))
						return false;

					order = order == None ? None : -order;
					return true;
				}

				if (b.IsText)
				{
					if (!Parse(Rope.TextOf(b.Object), out y))
						return false;

					if (y == null)
						return true;
				}

				if (y != null)
				{
					order = x.IsNegative != y.IsNegative ? x.IsNegative ? -1 : 1 : x.IsNegative ? Compare(y.Digits, x.Digits) : Compare(x.Digits, y.Digits);
					return true;
				}

				if (!R.ToNumber(ref b, out d))
					return false;

				if (!double.IsNaN(d))
					order = Compare(x, d);

				return true;
			}
		}
	}
}
