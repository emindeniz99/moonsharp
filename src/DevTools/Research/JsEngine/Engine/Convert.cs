using System;
using System.Globalization;

namespace JsEngine
{
	// Conversions and operators for what the loop does not do itself. false, or -1 where a truth is the result: Error is set. An object can call a script here,
	// and the stack can have moved after that.
	sealed partial class Runtime
	{
		const int MaxText = 1 << 28;

		public BigIntRules BigInts;
#pragma warning disable 0649 // a game can leave big integers out
		JsObject m_BigIntProto;
#pragma warning restore 0649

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
				case Tag.BigInt: return "bigint";
				case Tag.Function: return "function";
				default: return "object";
			}
		}

		// The value of an object as something that is none: what its valueOf or toString gives.
		internal bool ToPrimitive(ref Value v, bool textFirst, out Value result, string hint = null)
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

			return AskForPrimitive(self, textFirst, out result);
		}

		// The same without Symbol.toPrimitive: toString and valueOf.
		bool AskForPrimitive(Value self, bool textFirst, out Value result)
		{
			result = self;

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
				case Tag.Hole: // only damaged bytecode has it in a register; below it would never end
					return true;
				case Tag.String:
				case Tag.Rope:
					{
						string s = Rope.TextOf(v.Object);

						if (s.Length > LongText && !Work(s.Length >> 2))
							return false;

						d = Numerals.ToNumber(s);
						return true;
					}
				case Tag.Symbol:
					return FailType("Cannot convert a Symbol value to a number");
				case Tag.BigInt:
					return FailType("Cannot convert a BigInt value to a number");
				default:
					Value simple;
					return ToPrimitive(ref v, false, out simple) && ToNumber(ref simple, out d);
			}
		}

		// The same, but a big integer stays one.
		bool ToNumeric(ref Value v, out Value result)
		{
			double d;
			result = v;

			if (v.IsNumber)
				return true;

			if (v.HasProperties && !ToPrimitive(ref v, false, out result))
				return false;

			if (result.Is(Tag.BigInt))
				return true;

			if (!ToNumber(ref result, out d))
				return false;

			result = Value.Of(d);
			return true;
		}

		// null: the error is there. (No out: IL2CPP makes a write barrier for each reference that goes through one.)
		public string ToText(ref Value v)
		{
			string text;

			switch (v.Type)
			{
				case Tag.String: return (string)v.Object;
				case Tag.Rope:
					text = ((Rope)v.Object).Text;
					v.SetObject(Tag.String, text);
					return text;
				case Tag.Number: return NumberText(v.Number);
				case Tag.Boolean: return v.IsTrue ? "true" : "false";
				case Tag.Undefined: return "undefined";
				case Tag.Null: return "null";
				case Tag.Symbol:
					FailType("Cannot convert a Symbol value to a string");
					return null;
				case Tag.Hole: return "undefined"; // the element that is not there
				case Tag.BigInt: return BigInts.ToText((BigInt)v.Object, 10, out text) ? text : null;
				default:
					Value simple;
					return ToPrimitive(ref v, true, out simple) ? ToText(ref simple) : null;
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

			return Numerals.ToText(d);
		}

		internal static int ToInt32(double d)
		{
			if (d > -9e18 && d < 9e18)
				return unchecked((int)(long)d);

			return double.IsNaN(d) || double.IsInfinity(d) ? 0 : unchecked((int)(long)Math.IEEERemainder(d, 4294967296.0));
		}

		static double Remainder(double x, double y)
		{
			if (y == 1 && x > 0 && x < 4503599627370496)
				return x - Math.Floor(x);

			return x % y;
		}

		string Character(char c)
		{
			return c < m_Characters.Length ? m_Characters[c] ?? (m_Characters[c] = c.ToString()) : c.ToString();
		}

		bool BitsSlowly(ref Instr i, int bp)
		{
			Value by = Value.Of(i.N == 0 ? (ushort)i.C : i.C);
			return Arithmetic(5 + i.N, ref Stack[bp + i.B], ref by, bp + i.A);
		}

		// l op r: + - * / % then & | ^ << >> >>> and **, for operands that are not both numbers.
		bool Arithmetic(int op, ref Value l, ref Value r, int to)
		{
			Value a, b;
			double x, y;

			if (l.Is(Tag.BigInt) && r.Is(Tag.BigInt))
				return BigInts.Arithmetic(op, ref l, ref r, to);

			if (op != 0)
			{
				Value right = r;

				if (!ToNumeric(ref l, out a) || !ToNumeric(ref right, out b))
					return false;
			}
			else
			{
				if (l.IsText && r.IsNumber || l.IsNumber && r.IsText)
					return Join(ref l, ref r, to);

				if (!ToPrimitive(ref l, false, out a, "default") || !ToPrimitive(ref r, false, out b, "default"))
					return false;

				if (a.IsText || b.IsText)
					return Join(ref a, ref b, to);

				if (!ToNumeric(ref a, out a) || !ToNumeric(ref b, out b))
					return false;
			}

			if (!a.IsNumber || !b.IsNumber)
				return BigInts.Arithmetic(op, ref a, ref b, to);

			x = a.Number;
			y = b.Number;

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

		// What one instruction does with a text of a million characters is as much as thousands of others: it counts, and the next jump back looks at the time.
		// In a loop of the library CountedOut does.
		const int LongText = 1024;

		// As Value.StrictEquals.
		bool AreSame(ref Value a, ref Value b)
		{
			if (a.IsString && b.IsString)
			{
				if (ReferenceEquals(a.Object, b.Object))
					return true;

				var text = (string)a.Object;

				if (text.Length > LongText)
					CountText(text.Length >> 6);

				return string.Equals(text, (string)b.Object);
			}

			return a.Is(Tag.Rope) || b.Is(Tag.Rope) ? AreSameTexts(ref a, ref b) : Value.StrictEquals(ref a, ref b);
		}

		bool AreSameTexts(ref Value a, ref Value b)
		{
			if (a.IsText)
				CountText(Rope.LengthOf(a.Object) >> 6);

			return Value.StrictEquals(ref a, ref b);
		}

		public void CountText(int units) { m_Countdown -= units; }

		// After AreSame or a search in a table, in a loop: whether a limit ends it.
		bool CountedOut() { return m_Countdown <= 0 && !Interrupt(); }

		// The instructions Neg and ToNumber, for what is no number. ToNumber with N = 1 is the value of x++, which can be a big integer; +x cannot. That one goes
		// into the register R(B) that it comes from too, so that the step after it does not ask an object again.
		bool Unary(Op op, int n, ref Value v, int to)
		{
			Value a;
			double d;

			if (!ToNumeric(ref v, out a))
				return false;

			// i++: what is one more next is this number, and not the object again.
			if (n != 0)
				v = a;

			if (!a.IsNumber && op == Op.Neg)
				return BigInts.Arithmetic(BigIntRules.Negative, ref a, ref a, to);

			if (!a.IsNumber && n != 0)
				return Return(to, a);

			if (!ToNumber(ref a, out d))
				return false;

			Stack[to].SetNumber(op == Op.Neg ? -d : d);
			return true;
		}

		// v + 1 or v - 1.
		bool Step(ref Value v, int by, int to)
		{
			Value a;

			if (!ToNumeric(ref v, out a))
				return false;

			if (!a.IsNumber)
				return BigInts.Arithmetic(by > 0 ? BigIntRules.OneMore : BigIntRules.OneLess, ref a, ref a, to);

			Stack[to].SetNumber(a.Number + by);
			return true;
		}

		// l < r or l <= r: 1, 0, or -1 for an error.
		// swapped: the script has r < l, and what l and r do when they become numbers comes in that order.
		int Compare(ref Value l, ref Value r, bool orEqual, bool swapped)
		{
			Value a, b;
			double x, y;

			if (swapped)
			{
				if (!ToPrimitive(ref r, false, out b) || !ToPrimitive(ref l, false, out a))
					return -1;
			}
			else if (!ToPrimitive(ref l, false, out a) || !ToPrimitive(ref r, false, out b))
				return -1;

			if (a.IsText && b.IsText)
			{
				string left = Rope.TextOf(a.Object), right = Rope.TextOf(b.Object);
				CountText(Math.Min(left.Length, right.Length) >> 6);
				int c = string.CompareOrdinal(left, right);
				return (orEqual ? c <= 0 : c < 0) ? 1 : 0;
			}

			if (a.Is(Tag.BigInt) || b.Is(Tag.BigInt))
			{
				int order;
				return !BigInts.Order(ref a, ref b, out order) ? -1 : (orEqual ? order <= 0 : order < 0) ? 1 : 0;
			}

			if (!ToNumber(ref a, out x) || !ToNumber(ref b, out y))
				return -1;

			return (orEqual ? x <= y : x < y) ? 1 : 0;
		}

		int LooseEquals(ref Value l, ref Value r)
		{
			if (l.Type == r.Type || l.IsText && r.IsText || l.HasProperties && r.HasProperties)
				return AreSame(ref l, ref r) ? 1 : 0;

			if (l.IsNullish || r.IsNullish)
				return l.IsNullish && r.IsNullish ? 1 : 0;

			Value a, b;
			double x, y;

			if (!ToPrimitive(ref l, false, out a, "default") || !ToPrimitive(ref r, false, out b, "default"))
				return -1;

			// Null of an object is no number.
			if (a.IsNullish || b.IsNullish || a.IsText && b.IsText || a.Is(Tag.Symbol) || b.Is(Tag.Symbol))
				return a.IsNullish && b.IsNullish ? 1 : AreSame(ref a, ref b) ? 1 : 0;

			if (a.Is(Tag.BigInt) || b.Is(Tag.BigInt))
			{
				int order;
				return !BigInts.Order(ref a, ref b, out order) ? -1 : order == 0 ? 1 : 0;
			}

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
			string a = null, b = null;

			if (!l.IsText && (a = ToText(ref l)) == null || !r.IsText && (b = ToText(ref r)) == null)
				return false;

			object left = a ?? l.Object, right = b ?? r.Object;
			long length = (long)Rope.LengthOf(left) + Rope.LengthOf(right);

			if (length >= Rope.Least)
			{
				// The text itself is charged when somebody reads it; one that could never be made is an error now.
				if (length > MaxText)
					return Fail("RangeError", "Invalid string length");

				if (2 * length > m_MemoryLimit)
					return Stop("RangeError", "out of memory");

				Charge(Rope.Bytes);
				Stack[to].SetObject(Tag.Rope, new Rope(this, left, right, (int)length));
				return true;
			}

			if (!RoomForText(length))
				return false;

			// Shorter than a Rope, so both are strings or have been read.
			Stack[to].SetObject(Tag.String, string.Concat(Rope.TextOf(left), Rope.TextOf(right)));
			return true;
		}

		char[] m_Joined = new char[Rope.Least]; // of Concat

		bool Concat(int at, int count, int to, bool textFirst)
		{
			if (count == 2 && !Stack[at].HasProperties && !Stack[at + 1].HasProperties)
				return Join(ref Stack[at], ref Stack[at + 1], to);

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

				if (Stack[at + k].IsText)
					length += Rope.LengthOf(Stack[at + k].Object);
				else if (Stack[at + k].Is(Tag.BigInt))
				{
					string digits;

					if ((digits = ToText(ref Stack[at + k])) == null)
						return false;

					Stack[at + k].SetObject(Tag.String, digits); // it can be a long one
					length += digits.Length;
				}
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

			if ((a = ToText(ref Stack[at])) == null || (b = ToText(ref Stack[at + 1])) == null)
				return false;

			if (count == 2)
				s = string.Concat(a, b);
			else if (count == 3)
			{
				if ((c = ToText(ref Stack[at + 2])) == null)
					return false;

				s = string.Concat(a, b, c);
			}
			else
			{
				// Shorter than a rope but for the numbers in it.
				int end = 0;

				for (int k = 0; k < count; k++)
				{
					if ((c = ToText(ref Stack[at + k])) == null)
						return false;

					if (end + c.Length > m_Joined.Length)
						Array.Resize(ref m_Joined, 2 * (end + c.Length));

					c.CopyTo(0, m_Joined, end, c.Length);
					end += c.Length;
				}

				s = new string(m_Joined, 0, end);
			}

			Charge(24 + 2 * s.Length);
			Stack[to].SetObject(Tag.String, s);
			return true;
		}
	}
}
