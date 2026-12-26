#if !JSENGINE_NO_BIG_INTEGERS || JSENGINE_TEMPORAL // a tick of a Unity game: LeftOut.cs
using System;

namespace JsEngine
{
	static partial class Library
	{
		public static class BigInts
		{
			// BigInt, and literals such as 5n. Without the call such a literal is a syntax error, and nothing else can make one.
			public const string Missing = "BigInt is not available"; // nobody has called Install
			public static void Install(Runtime runtime)
			{
				if (runtime.BigInts == null)
					runtime.InstallBigInts();
			}
		}
	}

	sealed partial class Runtime
	{
		internal void InstallBigInts()
		{
			new BigIntLibrary(this).Setup();
			m_WhenBig?.Invoke();
			m_WhenBig = null;
		}

		Action m_WhenBig; // of the typed arrays, which can come before the big integers. No call from here, or a program without them would have their code.

		// What the core asks about big integers, and the functions of BigInt. The arithmetic is in BigIntMath.cs.
		sealed partial class BigIntLibrary : BigIntRules
		{
			readonly Runtime R;
			readonly BigInt m_One, m_MinusOne;
			readonly BigInt[] m_Small = new BigInt[256]; // 0 and the next ones, made when they come up first: counters and bytes

			public BigIntLibrary(Runtime runtime)
			{
				R = runtime;
				m_One = Make(0, 1, false);
				m_MinusOne = Make(0, 1, true);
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
				return IsThis(at, name) && ToText((BigInt)Unbox(R.Stack[at]).Object, radix, out text) && R.Return(to, text);
			}

			bool Wrapped(int at, int n, int to, bool isSigned)
			{
				double bits;
				BigInt x;

				// As nearly every program calls it.
				if (n > 1 && R.Stack[at + 1].IsNumber && R.Stack[at + 2].Is(Tag.BigInt))
				{
					bits = R.Stack[at + 1].Number;

					if (bits >= 1 && bits <= 64 && bits == (int)bits)
						return Give(to, Wrap((int)bits, (BigInt)R.Stack[at + 2].Object, isSigned));
				}

				if (!R.WholeArgument(at, n, 0, out bits))
					return false;

				if (!(bits >= 0 && bits <= 9007199254740991))
					return R.Fail("RangeError", "Invalid value: not (convertible to) a safe integer");

				return ToBigInt(R.Argument(at, n, 1), out x) && Give(to, bits > 64 ? LongWrap(bits, x, isSigned) : bits > 0 ? Wrap((int)bits, x, isSigned) : Make(0, 0, false));
			}

			bool FromNumber(double d, out BigInt n)
			{
				n = null;

				if (!IsWhole(d))
					return R.Fail("RangeError", "The number " + R.NumberText(d) + " cannot be converted to a BigInt because it is not an integer");

				n = FromWhole(Math.Abs(d), d < 0);
				return n != null;
			}

			// Where the language wants a big integer: a number is none.
			public override bool ToBigInt(Value given, out BigInt n)
			{
				Value v;
				n = null;

				if (!R.ToPrimitive(ref given, false, out v))
					return false;

				if (v.Is(Tag.BigInt))
					n = (BigInt)v.Object;
				else if (v.IsBoolean)
					n = Make(0, v.IsTrue ? 1u : 0, false);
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
					case 2: return Give(to, Product(x, y));
					case 3:
					case 4: return y.IsZero ? R.Fail("RangeError", "Division by zero") : Give(to, Divide(x, y, op == 4));
					case 5:
					case 6:
					case 7: return Give(to, Bitwise(op, x, y));
					case 8:
					case 9: return Give(to, Shift(x, y, op == 8));
					case 10: return R.FailType("BigInts have no unsigned right shift, use >> instead");
					case 11: return Give(to, Power(x, y));
					case Negative:
						R.Charge(BigInt.Bytes);
						return Give(to, x.Long != null ? new BigInt(R, x.Long, !x.IsNegative) : new BigInt(x.High, x.Low, !x.IsNegative));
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
					order = Compare(x, y);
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
#else // left out
using System;

namespace JsEngine
{
	static partial class Library
	{
		public static class BigInts
		{
			public static readonly string Missing = LeftOut.Why("a big integer such as 10n", LeftOut.BigIntegers);
			public static void Install(Runtime runtime) { }
		}
	}

	sealed partial class Runtime
	{
#pragma warning disable 0414
		Action m_WhenBig = null; // the typed arrays say what comes with the big integers, which never come
#pragma warning restore 0414
	}
}
#endif
