using System;
using System.Globalization;

namespace JsEngine
{
	// Conversions and operators for what the loop does not do itself. false, or -1 where a truth is the result: Error is set. An object can call a script here,
	// and the stack can have moved after that.
	sealed partial class Runtime
	{
		const int MaxText = 1 << 28;

		public static string TypeOf(ref Value v)
		{
			switch (v.Type)
			{
				case Tag.Undefined: return "undefined";
				case Tag.Number: return "number";
				case Tag.Boolean: return "boolean";
				case Tag.String:
				case Tag.Rope: return "string";
				case Tag.Symbol: return "symbol";
				case Tag.Function: return "function";
				default: return "object";
			}
		}

		// The value of an object as something that is none: what its valueOf or toString gives.
		bool ToPrimitive(ref Value v, bool textFirst, out Value result, string hint = null)
		{
			result = v;

			if (!v.HasProperties)
				return true;

			Value self = v; // v can be in the old array after a call
			int own;

			if (!Spare(1, out own) || !Get(ref self, SymbolToPrimitive, own))
				return false;

			if (!Stack[own].IsNullish)
			{
				if (!Stack[own].IsFunction)
					return FailType("Symbol.toPrimitive is not a function");

				if (!CallWith((JsFunction)Stack[own].Object, self, 1, Value.Of(hint ?? (textFirst ? "string" : "number")), own))
					return false;

				result = Stack[own];
				return !result.HasProperties || FailType("Cannot convert object to primitive value");
			}

			for (int k = 0; k < 2; k++)
			{
				int at = Top();

				if (at + 2 > Stack.Length && !Grow(at + 2) || !Get(ref self, textFirst == (k == 0) ? NameToString : NameValueOf, at))
					return false;

				if (!Stack[at].IsFunction)
					continue;

				if (!CallWith((JsFunction)Stack[at].Object, self, 0, default(Value), at))
					return false;

				result = Stack[at];

				if (!result.HasProperties)
					return true;
			}

			return FailType("Cannot convert object to primitive value");
		}

		public bool ToNumber(ref Value v, out double d)
		{
			d = double.NaN;

			switch (v.Type)
			{
				case Tag.Number:
					d = v.Number;
					return true;
				case Tag.Boolean:
					d = v.IsTrue ? 1 : 0;
					return true;
				case Tag.Null:
					d = 0;
					return true;
				case Tag.Undefined:
					return true;
				case Tag.String:
				case Tag.Rope:
					d = ParseNumber(Rope.TextOf(v.Object));
					return true;
				case Tag.Symbol:
					return FailType("Cannot convert a Symbol value to a number");
				default:
					Value simple;
					return ToPrimitive(ref v, false, out simple) && ToNumber(ref simple, out d);
			}
		}

		// As Math.Pow but for two cases.
		static double Power(double x, double y) { return double.IsNaN(y) || Math.Abs(x) == 1 && double.IsInfinity(y) ? double.NaN : Math.Pow(x, y); }

		// StringToNumber.
		static double ParseNumber(string s)
		{
			int from = 0, to = s.Length;

			while (from < to && char.IsWhiteSpace(s[from])) from++;
			while (to > from && char.IsWhiteSpace(s[to - 1])) to--;

			if (from == to)
				return 0;

			int at = from, digits = 0;
			long whole = 0;

			if (to - from > 2 && s[from] == '0' && char.IsLetter(s[from + 1]))
			{
				char kind = char.ToLowerInvariant(s[from + 1]);
				int radix = kind == 'x' ? 16 : kind == 'o' ? 8 : kind == 'b' ? 2 : 0;
				double value = 0;

				for (int k = from + 2; k < to && radix > 0; k++)
				{
					int letter = s[k] | 0x20; // not Uri.FromHex: all of System.Uri would come into a player with it, 90 KB of a download
					int digit = s[k] >= '0' && s[k] <= '9' ? s[k] - '0' : letter >= 'a' && letter <= 'f' ? letter - 'a' + 10 : 99;

					if (digit >= radix)
						return double.NaN;

					value = radix * value + digit;
				}

				if (radix > 0)
					return value;
			}

			bool negative = s[at] == '-';

			if (s[at] == '-' || s[at] == '+')
				at++;

			int start = at;

			for (; at < to && s[at] >= '0' && s[at] <= '9'; at++, digits++)
				if (digits < 18)
					whole = 10 * whole + (s[at] - '0');

			if (at == to && digits > 0 && digits < 16)
				return negative ? -(double)whole : whole;

			if (to - start == 8 && string.CompareOrdinal(s, start, "Infinity", 0, 8) == 0)
				return negative ? double.NegativeInfinity : double.PositiveInfinity;

			if (at < to && s[at] == '.')
				for (at++; at < to && s[at] >= '0' && s[at] <= '9'; at++)
					digits++;

			if (digits == 0)
				return double.NaN;

			if (at < to && (s[at] == 'e' || s[at] == 'E'))
			{
				at++;

				if (at < to && (s[at] == '-' || s[at] == '+'))
					at++;

				if (at == to)
					return double.NaN;

				while (at < to && s[at] >= '0' && s[at] <= '9')
					at++;
			}

			return at < to ? double.NaN : double.Parse(from == 0 && to == s.Length ? s : s.Substring(from, to - from), NumberStyles.Float, CultureInfo.InvariantCulture);
		}

		public bool ToText(ref Value v, out string text)
		{
			switch (v.Type)
			{
				case Tag.String:
					text = (string)v.Object;
					return true;
				case Tag.Rope:
					text = ((Rope)v.Object).Text;
					v.SetObject(Tag.String, text);
					return true;
				case Tag.Number:
					text = NumberText(v.Number);
					return true;
				case Tag.Boolean:
					text = v.IsTrue ? "true" : "false";
					return true;
				case Tag.Undefined:
					text = "undefined";
					return true;
				case Tag.Null:
					text = "null";
					return true;
				case Tag.Symbol:
					text = null;
					return FailType("Cannot convert a Symbol value to a string");
				default:
					Value simple;
					text = null;
					return ToPrimitive(ref v, true, out simple) && ToText(ref simple, out text);
			}
		}

		public string NumberText(double d)
		{
			int n = (int)d;

			if (n == d)
			{
				if ((uint)n >= (uint)m_Numbers.Length)
					return n.ToString(CultureInfo.InvariantCulture);

				return m_Numbers[n] ?? (m_Numbers[n] = n.ToString(CultureInfo.InvariantCulture));
			}

			return NumberToText(d);
		}

		public static string NumberToText(double d)
		{
			if ((int)d == d)
				return ((int)d).ToString(CultureInfo.InvariantCulture);

			if (double.IsNaN(d))
				return "NaN";

			if (double.IsInfinity(d))
				return d > 0 ? "Infinity" : "-Infinity";

			// The shortest digits that give the number again, then the form that Number::toString wants.
			string e = Shortest(d);
			bool negative = e[0] == '-';
			int mark = e.IndexOf('E');
			string digits = e.Substring(negative ? 1 : 0, mark - (negative ? 1 : 0)).Replace(".", "").TrimEnd('0');
			int point = int.Parse(e.Substring(mark + 1), CultureInfo.InvariantCulture) + 1;
			string text;

			if (point > 0 && point <= 21)
				text = digits.Length <= point ? digits.PadRight(point, '0') : digits.Substring(0, point) + "." + digits.Substring(point);
			else if (point > -6 && point <= 0)
				text = "0." + new string('0', -point) + digits;
			else
				text = digits.Substring(0, 1) + (digits.Length > 1 ? "." + digits.Substring(1) : "") + "e" + (point > 0 ? "+" : "-") + Math.Abs(point - 1);

			return negative ? "-" + text : text;
		}

		static string Shortest(double d)
		{
			// Numbers near zero have fewer digits: the least one is 5e-324.
			for (int k = Math.Abs(d) < 1e-300 ? 0 : 14; k < 16; k++)
			{
				string s = d.ToString("E" + k, CultureInfo.InvariantCulture);

				if (double.Parse(s, CultureInfo.InvariantCulture) == d)
					return s;
			}

			return d.ToString("E16", CultureInfo.InvariantCulture);
		}

		static int ToInt32(double d)
		{
			if (d > -9e18 && d < 9e18)
				return unchecked((int)(long)d);

			return double.IsNaN(d) || double.IsInfinity(d) ? 0 : unchecked((int)(long)Math.IEEERemainder(d, 4294967296.0));
		}

		static double Remainder(double x, double y)
		{
			if (y == 1 && x >= 0 && x < 4503599627370496)
				return x - Math.Floor(x);

			return x % y;
		}

		string Character(char c)
		{
			return c < m_Characters.Length ? m_Characters[c] ?? (m_Characters[c] = c.ToString()) : c.ToString();
		}

		// l op r: + - * / % then & | ^ << >> >>> and **, for operands that are not both numbers.
		bool Arithmetic(int op, ref Value l, ref Value r, int to)
		{
			Value a, b;
			double x, y;

			if (!ToPrimitive(ref l, false, out a, op == 0 ? "default" : null) || !ToPrimitive(ref r, false, out b, op == 0 ? "default" : null))
				return false;

			if (op == 0 && (a.IsText || b.IsText))
				return Join(ref a, ref b, to);

			if (!ToNumber(ref a, out x) || !ToNumber(ref b, out y))
				return false;

			switch (op)
			{
				case 0: x = x + y; break;
				case 1: x = x - y; break;
				case 2: x = x * y; break;
				case 3: x = x / y; break;
				case 4: x = Remainder(x, y); break;
				case 5: x = ToInt32(x) & ToInt32(y); break;
				case 6: x = ToInt32(x) | ToInt32(y); break;
				case 7: x = ToInt32(x) ^ ToInt32(y); break;
				case 8: x = ToInt32(x) << (ToInt32(y) & 31); break;
				case 9: x = ToInt32(x) >> (ToInt32(y) & 31); break;
				case 11: x = Power(x, y); break;
				default: x = (uint)ToInt32(x) >> (ToInt32(y) & 31); break;
			}

			Stack[to].SetNumber(x);
			return true;
		}

		// l < r or l <= r: 1, 0, or -1 for an error.
		int Compare(ref Value l, ref Value r, bool orEqual)
		{
			Value a, b;
			double x, y;

			if (!ToPrimitive(ref l, false, out a) || !ToPrimitive(ref r, false, out b))
				return -1;

			if (a.IsText && b.IsText)
			{
				int c = string.CompareOrdinal(Rope.TextOf(a.Object), Rope.TextOf(b.Object));
				return (orEqual ? c <= 0 : c < 0) ? 1 : 0;
			}

			if (!ToNumber(ref a, out x) || !ToNumber(ref b, out y))
				return -1;

			return (orEqual ? x <= y : x < y) ? 1 : 0;
		}

		int LooseEquals(ref Value l, ref Value r)
		{
			if (l.Type == r.Type || l.IsText && r.IsText || l.HasProperties && r.HasProperties)
				return Value.StrictEquals(ref l, ref r) ? 1 : 0;

			if (l.IsNullish || r.IsNullish)
				return l.IsNullish && r.IsNullish ? 1 : 0;

			Value a, b;
			double x, y;

			if (!ToPrimitive(ref l, false, out a, "default") || !ToPrimitive(ref r, false, out b, "default"))
				return -1;

			if (a.IsText && b.IsText || a.Is(Tag.Symbol) || b.Is(Tag.Symbol))
				return Value.StrictEquals(ref a, ref b) ? 1 : 0;

			return !ToNumber(ref a, out x) || !ToNumber(ref b, out y) ? -1 : x == y ? 1 : 0;
		}

		// ---- texts ----

		// Before a text of so many characters is made.
		bool RoomForText(long length)
		{
			return length > MaxText ? Fail("RangeError", "Invalid string length") : Room(24 + 2 * length);
		}

		// Two values that are no objects, of which one is a text.
		bool Join(ref Value l, ref Value r, int to)
		{
			string a, b;

			if (l.IsText && r.IsText || l.Is(Tag.Rope))
			{
				object right = r.Object;

				if (!r.IsText)
				{
					if (!ToText(ref r, out b))
						return false;

					right = b;
				}

				long length = (long)Rope.LengthOf(l.Object) + Rope.LengthOf(right);

				if (length >= Rope.Least)
				{
					// The text itself is charged when somebody reads it; one that could never be made is an error now.
					if (length > MaxText)
						return Fail("RangeError", "Invalid string length");

					if (2 * length > m_MemoryLimit)
						return Stop("RangeError", "out of memory");

					Charge(Rope.Bytes);
					Stack[to].SetObject(Tag.Rope, new Rope(this, l.Object, right, (int)length));
					return true;
				}
			}

			if (!ToText(ref l, out a) || !ToText(ref r, out b) || !RoomForText((long)a.Length + b.Length))
				return false;

			Stack[to].SetObject(Tag.String, string.Concat(a, b));
			return true;
		}

		bool Concat(int at, int count, int to, bool textFirst)
		{
			// What is an object becomes a text or a number first, and then nothing here can call a script. The first two are a sum of their own when neither is a
			// text: (1 + 2) + "x" is not compiled to this instruction.
			long length = 0;

			for (int k = 0; k < count; k++)
			{
				if (Stack[at + k].HasProperties)
				{
					Value simple;

					if (!ToPrimitive(ref Stack[at + k], textFirst, out simple, textFirst ? null : "default"))
						return false;

					Stack[at + k].Set(ref simple);
				}

				length += Stack[at + k].IsText ? Rope.LengthOf(Stack[at + k].Object) : 0;
			}

			if (length >= Rope.Least)
			{
				// A long text on the left stays as it is, and only what comes after it is joined now.
				for (int k = 2; k < count; k++)
					if (!Join(ref Stack[at + 1], ref Stack[at + k], at + 1))
						return false;

				return Join(ref Stack[at], ref Stack[at + 1], to);
			}

			string a, b, c, s;

			if (!ToText(ref Stack[at], out a) || !ToText(ref Stack[at + 1], out b))
				return false;

			if (count == 2)
			{
				s = string.Concat(a, b);
			}
			else if (count == 3)
			{
				if (!ToText(ref Stack[at + 2], out c))
					return false;

				s = string.Concat(a, b, c);
			}
			else
			{
				var parts = new string[count];

				for (int k = 0; k < count; k++)
					if (!ToText(ref Stack[at + k], out parts[k]))
						return false;

				s = string.Concat(parts);
			}

			Charge(24 + 2 * s.Length);
			Stack[to].SetObject(Tag.String, s);
			return true;
		}
	}
}
