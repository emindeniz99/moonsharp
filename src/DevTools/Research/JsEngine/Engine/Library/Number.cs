using System;

namespace JsEngine
{
	sealed partial class Runtime
	{
		void SetupNumber()
		{
			((PlainObject)NumberProto).Data = new Boxed { Value = Value.Of(0.0) }; // it is a number itself
			JsObject number = PropertiesOf(Constructor("Number", 1, NumberProto, (r, at, n, to) =>
			{
				double d = 0;

				bool boxed = r.NewTarget != null;

				if (n > 0)
				{
					Value v = r.Stack[at + 1];

					if (v.HasProperties && !r.ToPrimitive(ref r.Stack[at + 1], false, out v))
						return false;

					if (v.Is(Tag.BigInt))
						d = r.BigInts.ToNumber((BigInt)v.Object);
					else if (!r.ToNumber(ref v, out d))
						return false;
				}

				return boxed ? r.Room(PlainObject.Bytes + 40) && r.Return(to, Value.Of(r.Box(Value.Of(d), r.NumberProto))) : r.Return(to, Value.Of(d));
			}));
			NumberProto.Data = new Boxed { Value = Value.Of(0.0) }; // the prototype is itself the number 0
			const double MaxSafe = 9007199254740991;
			Define(number, NameOf("MAX_SAFE_INTEGER", true), Flags.None, Value.Of(MaxSafe));
			Define(number, NameOf("MIN_SAFE_INTEGER", true), Flags.None, Value.Of(-MaxSafe));
			Define(number, NameOf("MAX_VALUE", true), Flags.None, Value.Of(double.MaxValue));
			Define(number, NameOf("MIN_VALUE", true), Flags.None, Value.Of(double.Epsilon));
			Define(number, NameOf("EPSILON", true), Flags.None, Value.Of(1.0 / (1L << 52)));
			Define(number, NameOf("NaN", true), Flags.None, Value.Of(double.NaN));
			Define(number, NameOf("POSITIVE_INFINITY", true), Flags.None, Value.Of(double.PositiveInfinity));
			Define(number, NameOf("NEGATIVE_INFINITY", true), Flags.None, Value.Of(double.NegativeInfinity));

			// Those of Number look at numbers only, the global ones make a number first.
			Method(number, "isNaN", 1, (r, at, n, to) => r.Return(to, Value.Of(n > 0 && r.Stack[at + 1].IsNumber && double.IsNaN(r.Stack[at + 1].Number))));
			Method(number, "isFinite", 1, (r, at, n, to) => r.Return(to, Value.Of(n > 0 && r.Stack[at + 1].IsNumber && IsFinite(r.Stack[at + 1].Number))));
			Method(number, "isInteger", 1, (r, at, n, to) => r.Return(to, Value.Of(n > 0 && r.Stack[at + 1].IsNumber && IsWhole(r.Stack[at + 1].Number))));
			Method(number, "isSafeInteger", 1, (r, at, n, to) =>
				r.Return(to, Value.Of(n > 0 && r.Stack[at + 1].IsNumber && IsWhole(r.Stack[at + 1].Number) && Math.Abs(r.Stack[at + 1].Number) <= MaxSafe)));
			Method(Global, "isNaN", 1, (r, at, n, to) =>
			{
				double d;
				return r.NumberArgument(at, n, 0, out d) && r.Return(to, Value.Of(double.IsNaN(d)));
			});
			Method(Global, "isFinite", 1, (r, at, n, to) =>
			{
				double d;
				return r.NumberArgument(at, n, 0, out d) && r.Return(to, Value.Of(IsFinite(d)));
			});

			const Flags hidden = Flags.Writable | Flags.Configurable;
			Define(number, NameOf("parseFloat", true), hidden, Value.Of(Method(Global, "parseFloat", 1, ParseFloat)));
			Define(number, NameOf("parseInt", true), hidden, Value.Of(Method(Global, "parseInt", 2, ParseInt)));

			Method(NumberProto, "valueOf", 0, (r, at, n, to) => r.ThisNumber(at, "valueOf") && r.Return(to, r.Stack[at]));
			Method(NumberProto, "toString", 1, (r, at, n, to) =>
			{
				double radix = 10;

				if (!r.ThisNumber(at, "toString") || n > 0 && !r.Stack[at + 1].IsUndefined && !r.ToNumber(ref r.Stack[at + 1], out radix))
					return false;

				double d = r.Stack[at].Number;

				if (!(radix >= 2 && radix < 37))
					return r.Fail("RangeError", "toString() radix must be between 2 and 36");

				string text = (int)radix == 10 || !IsFinite(d) ? r.NumberText(d) : Numerals.InRadix(d, (int)radix);
				r.Charge(24 + 2 * text.Length);
				return r.Work(text.Length) && r.Return(to, Value.Of(text));
			});
			Method(NumberProto, "toFixed", 1, (r, at, n, to) =>
			{
				double digits = 0;

				if (!r.ThisNumber(at, "toFixed") || n > 0 && !r.ToNumber(ref r.Stack[at + 1], out digits))
					return false;

				if (digits <= -1 || digits >= 101)
					return r.Fail("RangeError", "toFixed() digits argument must be between 0 and 100");

				double d = r.Stack[at].Number;
				return r.ReturnDigits(to, Math.Abs(d) < 1e21 ? Numerals.Fixed(d, ToInt32(digits)) : r.NumberText(d));
			});
			Method(NumberProto, "toExponential", 1, (r, at, n, to) =>
			{
				double digits = 0;
				bool all = n == 0 || r.Stack[at + 1].IsUndefined;

				if (!r.ThisNumber(at, "toExponential") || !all && !r.ToNumber(ref r.Stack[at + 1], out digits))
					return false;

				double d = r.Stack[at].Number;

				if (!IsFinite(d))
					return r.Return(to, Value.Of(r.NumberText(d)));

				if (digits <= -1 || digits >= 101)
					return r.Fail("RangeError", "toExponential() argument must be between 0 and 100");

				return r.ReturnDigits(to, Numerals.Exponential(d, all ? -1 : ToInt32(digits)));
			});
			Method(NumberProto, "toPrecision", 1, (r, at, n, to) =>
			{
				double digits;

				if (!r.ThisNumber(at, "toPrecision"))
					return false;

				double d = r.Stack[at].Number;

				if (n == 0 || r.Stack[at + 1].IsUndefined)
					return r.Return(to, Value.Of(r.NumberText(d)));

				if (!r.ToNumber(ref r.Stack[at + 1], out digits))
					return false;

				if (!IsFinite(d))
					return r.Return(to, Value.Of(r.NumberText(d)));

				if (!(digits >= 1 && digits < 101))
					return r.Fail("RangeError", "toPrecision() argument must be between 1 and 100");

				return r.ReturnDigits(to, Numerals.Precision(d, (int)digits));
			});
			Method(NumberProto, "toLocaleString", 0, ToLocaleNumber);
		}

		static bool IsFinite(double d) { return d - d == 0; }

		static bool IsWhole(double d) { return IsFinite(d) && Math.Floor(d) == d; }

		bool ThisNumber(int at, string name)
		{
			Value v = Unbox(Stack[at]);

			if (v.IsNumber)
				Stack[at].Set(ref v);

			return v.IsNumber || FailType("Number.prototype." + name + " requires that 'this' be a Number");
		}

		bool ReturnDigits(int to, string text)
		{
			Charge(24 + 2 * text.Length);
			return Work(text.Length) && Return(to, Value.Of(text));
		}

		static bool ParseFloat(Runtime r, int at, int n, int to)
		{
			string s = "undefined";

			if (n > 0 && r.Stack[at + 1].IsNumber)
				return r.Return(to, Value.Of(r.Stack[at + 1].Number + 0)); // "-0" is read from no number

			if (n > 0 && !r.ToText(ref r.Stack[at + 1], out s))
				return false;

			int from = 0, end;

			while (from < s.Length && Numerals.IsSpace(s[from]))
				from++;

			double d = Numerals.Read(s, from, s.Length, out end);
			return r.Work(end >> 2) && r.Return(to, Value.Of(d));
		}

		static bool ParseInt(Runtime r, int at, int n, int to)
		{
			string s = "undefined";
			double given = 0;

			if (n > 0 && !r.ToText(ref r.Stack[at + 1], out s) || n > 1 && !r.ToNumber(ref r.Stack[at + 2], out given))
				return false;

			int from = 0, end, radix = ToInt32(given);

			while (from < s.Length && Numerals.IsSpace(s[from]))
				from++;

			bool negative = from < s.Length && s[from] == '-';

			if (from < s.Length && (s[from] == '-' || s[from] == '+'))
				from++;

			if ((radix == 0 || radix == 16) && from + 1 < s.Length && s[from] == '0' && (s[from + 1] | 32) == 'x')
			{
				from += 2;
				radix = 16;
			}

			if (radix == 0)
				radix = 10;

			if (radix < 2 || radix > 36)
				return r.Work(from >> 2) && r.Return(to, Value.Of(double.NaN));

			double d = Numerals.Whole(s, from, s.Length, radix, out end);
			return r.Work(end >> 2) && r.Return(to, Value.Of(negative ? -d : d));
		}

		// As American English writes it, 1,234.568, whatever language is asked for: there is no Intl. Of the options minimumFractionDigits and maximumFractionDigits count.
		static bool ToLocaleNumber(Runtime r, int at, int n, int to)
		{
			double least = 0, most = 3;
			int own;

			if (!r.ThisNumber(at, "toLocaleString") || !r.Reserve(2, out own))
				return false;

			if (n > 1 && !r.Stack[at + 2].IsUndefined)
			{
				if (!r.Get(ref r.Stack[at + 2], r.NameOf("minimumFractionDigits", true), own) || !r.Get(ref r.Stack[at + 2], r.NameOf("maximumFractionDigits", true), own + 1))
					return false;

				bool hasLeast = !r.Stack[own].IsUndefined, hasMost = !r.Stack[own + 1].IsUndefined;

				if (hasLeast && !r.ToNumber(ref r.Stack[own], out least) || hasMost && !r.ToNumber(ref r.Stack[own + 1], out most))
					return false;

				if (!hasMost)
					most = Math.Max(most, least);
				else if (!hasLeast)
					least = Math.Min(least, most);

				if (!(least >= 0 && least <= 100 && most >= 0 && most <= 100) || Math.Floor(least) > Math.Floor(most))
					return r.Fail("RangeError", (hasMost ? "maximumFractionDigits" : "minimumFractionDigits") + " value is out of range.");
			}

			double d = r.Stack[at].Number;

			if (!IsFinite(d))
				return r.Return(to, Value.Of(double.IsNaN(d) ? "NaN" : d > 0 ? "∞" : "-∞"));

			return r.ReturnDigits(to, Numerals.Grouped(d, (int)least, (int)most));
		}
	}
}
