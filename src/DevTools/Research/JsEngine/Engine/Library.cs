using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace JsEngine
{
	// What the loop does not do itself: conversions, property access without a cache hit, and the part of the standard library that the nine
	// games use.
	sealed partial class Runtime
	{
		public readonly JsObject ObjectProto, FunctionProto, ArrayProto, StringProto, NumberProto, BooleanProto, RegExpProto;
		public readonly JsObject Global;
		readonly Shape ObjectShape, ArrayShape, RegExpShape, MatchShape;
		readonly List<JsObject> m_Joining = new List<JsObject>();
		readonly string[] m_Numbers = new string[1024];
		readonly string[] m_Characters = new string[128];

		public Runtime()
		{
			ObjectProto = new JsObject(new Shape(null)) { IsProto = true };
			ObjectShape = new Shape(ObjectProto);
			FunctionProto = NewProto();
			ArrayProto = NewProto();
			StringProto = NewProto();
			NumberProto = NewProto();
			BooleanProto = NewProto();
			RegExpProto = NewProto();
			ArrayShape = new Shape(ArrayProto);
			RegExpShape = new Shape(RegExpProto).With("lastIndex");
			MatchShape = ArrayShape.With("index").With("input").With("groups");
			Global = new JsObject(ObjectShape);

			var math = new JsObject(ObjectShape);
			Define(math, "floor", (r, at, n) => Value.Of(Math.Floor(r.NumberArgument(at, n, 0))));
			Put(math, "PI", Value.Of(Math.PI));
			Put(Global, "Math", Value.Of(math));
			Put(Global, "NaN", Value.Of(double.NaN));
			Put(Global, "Infinity", Value.Of(double.PositiveInfinity));

			JsFunction number = Define(Global, "Number", (r, at, n) => Value.Of(n == 0 ? 0 : r.NumberArgument(at, n, 0)));
			Define(PropertiesOf(number), "isNaN", (r, at, n) => Value.Of(n > 0 && r.Stack[at + 1].IsNumber && double.IsNaN(r.Stack[at + 1].Number)));
			Define(Global, "String", (r, at, n) => Value.Of(n == 0 ? "" : r.ToText(ref r.Stack[at + 1])));

			Define(ArrayProto, "push", (r, at, n) =>
			{
				JsObject o = r.ThisArray(at);

				for (int k = 1; k <= n; k++)
					o.SetItem(o.Length, ref r.Stack[at + k]);

				return Value.Of((double)o.Length);
			});
			Define(ArrayProto, "join", Join);

			Define(StringProto, "substring", (r, at, n) =>
			{
				string s = r.ThisText(at);
				int from = r.Index(at, n, 0, 0, s.Length), to = r.Index(at, n, 1, s.Length, s.Length);
				return Value.Of(from == 0 && to == 1 ? r.Character(s[0]) : from <= to ? s.Substring(from, to - from) : s.Substring(to, from - to));
			});
			Define(StringProto, "toUpperCase", (r, at, n) => Value.Of(r.ThisText(at).ToUpperInvariant()));
			Define(RegExpProto, "exec", Exec);
		}

		public void Define(string name, Native native) { Define(Global, name, native); }

		public Value Evaluate(string source) { return Call(new JsFunction { Code = Compiler.Compile(source) }, Value.Undefined); }

		JsObject NewProto() { return new JsObject(ObjectShape) { IsProto = true }; }

		JsFunction Define(JsObject o, string name, Native native)
		{
			var f = new JsFunction { Native = native, Name = name };
			Put(o, name, Value.Of(f));
			return f;
		}

		void Put(JsObject o, string name, Value value)
		{
			name = string.Intern(name);
			int slot = o.Shape.Find(name);

			if (slot >= 0)
				o.Slots[slot].Set(ref value);
			else
				AddProperty(o, name, ref value);
		}

		void AddProperty(JsObject o, string name, ref Value value)
		{
			o.AddSlot(o.Shape.With(name), ref value);

			if (o.IsProto)
				Epoch++;
		}

		public JsObject PropertiesOf(JsFunction f)
		{
			if (f.Properties == null)
			{
				f.Properties = new JsObject(new Shape(FunctionProto));

				if (f.Code != null)
				{
					JsObject proto = NewProto();
					Put(f.Properties, "prototype", Value.Of(proto));
					Put(proto, "constructor", Value.Of(f));
				}
			}

			return f.Properties;
		}

		Shape MakeInstance(JsFunction f)
		{
			JsObject properties = PropertiesOf(f);
			JsObject proto = (JsObject)properties.Slots[properties.Shape.Find("prototype")].Object;
			return f.Instance = new Shape(proto);
		}

		JsFunction MakeClosure(FunctionCode code, int bp, Cell[] cells)
		{
			var f = new JsFunction { Code = code, Name = code.Name };
			Capture[] captures = code.Captures;

			if (captures.Length > 0)
			{
				var own = new Cell[captures.Length];

				for (int k = 0; k < own.Length; k++)
					own[k] = captures[k].FromParent ? (Cell)Stack[bp + captures[k].Index].Object : cells[captures[k].Index];

				f.Cells = own;
			}

			return f;
		}

		JsFunction MakeClass(FunctionCode function, ClassCode c, int bp, Cell[] cells)
		{
			JsFunction f = MakeClosure(function.Functions[c.Constructor], bp, cells);
			f.Name = c.Name;
			f.IsClass = true;
			JsObject properties = PropertiesOf(f);
			JsObject proto = (JsObject)properties.Slots[properties.Shape.Find("prototype")].Object;

			for (int k = 0; k < c.Names.Length; k++)
				Put(c.Statics[k] ? properties : proto, c.Names[k], Value.Of(MakeClosure(function.Functions[c.Functions[k]], bp, cells)));

			return f;
		}

		Shape MakeLiteral(ObjectLiteral literal)
		{
			Shape s = ObjectShape;

			foreach (string key in literal.Keys)
				s = s.With(key);

			return literal.Shape = s;
		}

		JsObject MakeRegExp(RegExpProgram program)
		{
			var o = new JsObject(RegExpShape) { Slots = new Value[1], Data = program };
			o.Slots[0].SetNumber(0);
			return o;
		}

		int SpreadItems(int a)
		{
			if (!Stack[a].IsArray)
				throw new JsError("this trial spreads arrays only");

			JsObject o = (JsObject)Stack[a].Object;

			if (a + o.Length + 1 > Stack.Length)
				Grow(a + o.Length + 1);

			for (int k = 0; k < o.Length; k++)
			{
				ref Value item = ref o.Items[k];

				if (item.IsHole)
					Stack[a + k].SetEmpty(Tag.Undefined);
				else
					Stack[a + k].Set(ref item);
			}

			m_Used = Math.Max(m_Used, a + o.Length);
			return a + o.Length;
		}

		// ---- properties ----

		void ReadGlobal(ref PropertyCache c, string name, ref Value result)
		{
			int slot = Global.Shape.Find(name);

			if (slot < 0)
				throw new JsError("ReferenceError: " + name + " is not defined");

			c.Shape = Global.Shape;
			c.Slot = slot;
			result.Set(ref Global.Slots[slot]);
		}

		// The object where the search for a property of a value begins.
		JsObject Holder(ref Value v, string name)
		{
			switch (v.Type)
			{
				case Tag.Object:
				case Tag.Array:
					return (JsObject)v.Object;
				case Tag.Function:
					return PropertiesOf((JsFunction)v.Object);
				case Tag.String:
				case Tag.Rope:
					return StringProto;
				case Tag.Number:
					return NumberProto;
				case Tag.Boolean:
					return BooleanProto;
				default:
					throw new JsError("TypeError: Cannot read properties of " + (v.Is(Tag.Null) ? "null" : "undefined") + " (reading '" + name + "')");
			}
		}

		void ReadField(ref Value v, ref PropertyCache c, string name, ref Value result)
		{
			JsObject start = Holder(ref v, name);

			// The cache of a method of a string or a function: the loop looks at objects only.
			if (start.Shape == c.Shape && c.Epoch == Epoch && c.Slot >= 0)
			{
				result.Set(ref (c.Holder ?? start).Slots[c.Slot]);
				return;
			}

			if (name == "length" && v.IsArray)
			{
				result.SetNumber(start.Length);
				return;
			}

			for (JsObject o = start; o != null; o = o.Shape.Proto)
			{
				int slot = o.Shape.Find(name);

				if (slot >= 0)
				{
					Remember(ref c, start.Shape, o == start ? null : o, slot, null);
					result.Set(ref o.Slots[slot]);
					return;
				}
			}

			Remember(ref c, start.Shape, null, -1, null);
			result.SetEmpty(Tag.Undefined);
		}

		void Remember(ref PropertyCache c, Shape shape, JsObject holder, int slot, Shape next)
		{
			c.Shape = shape;
			c.Holder = holder;
			c.Slot = slot;
			c.Next = next;
			c.Epoch = Epoch;
		}

		void WriteField(ref Value v, ref PropertyCache c, string name, ref Value value)
		{
			if (!v.HasProperties)
				throw new JsError("TypeError: Cannot set properties of " + v.Type + " (setting '" + name + "')");

			if (name == "length" && v.IsArray)
				throw new JsError("this trial does not set the length of an array");

			JsObject o = Holder(ref v, name);
			int slot = o.Shape.Find(name);

			if (slot >= 0)
			{
				if (!v.IsFunction)
					Remember(ref c, o.Shape, null, slot, null);
				else if (name == "prototype")
					((JsFunction)v.Object).Instance = null;

				o.Slots[slot].Set(ref value);
				return;
			}

			Shape before = o.Shape;
			AddProperty(o, name, ref value);

			if (!v.IsFunction)
				Remember(ref c, before, null, before.Count, o.Shape);
		}

		// "12" is the same key as 12.
		static int IndexOf(string key)
		{
			if (key.Length == 0 || key.Length > 9 || key[0] < '0' || key[0] > '9' || (key[0] == '0' && key.Length > 1))
				return -1;

			int n = 0;

			foreach (char c in key)
			{
				if (c < '0' || c > '9')
					return -1;

				n = 10 * n + (c - '0');
			}

			return n;
		}

		void ReadElement(ref Value v, ref Value key, ref Value result)
		{
			string name = null;
			int at = -1;

			if (key.IsNumber && (int)key.Number == key.Number)
				at = (int)key.Number;
			else
				at = IndexOf(name = ToText(ref key));

			if (at >= 0)
			{
				if (v.IsText)
				{
					string s = ToText(ref v);

					if (at < s.Length)
						result.SetObject(Tag.String, Character(s[at]));
					else
						result.SetEmpty(Tag.Undefined);

					return;
				}

				if (v.HasItems)
				{
					var o = (JsObject)v.Object;
					Value far;

					if (at < o.Length && !o.Items[at].IsHole)
						result.Set(ref o.Items[at]);
					else if (o.Data is Dictionary<int, Value> && ((Dictionary<int, Value>)o.Data).TryGetValue(at, out far))
						result.Set(ref far);
					else
						result.SetEmpty(Tag.Undefined); // no prototype has elements in this trial

					return;
				}
			}

			if (v.IsText && name == "length")
			{
				result.SetNumber(Rope.LengthOf(v.Object));
				return;
			}

			name = name ?? ToText(ref key);

			if (v.IsArray && name == "length")
			{
				result.SetNumber(((JsObject)v.Object).Length);
				return;
			}

			for (JsObject o = Holder(ref v, name); o != null; o = o.Shape.Proto)
			{
				int slot = o.Shape.Find(name);

				if (slot >= 0)
				{
					result.Set(ref o.Slots[slot]);
					return;
				}
			}

			result.SetEmpty(Tag.Undefined);
		}

		void WriteElement(ref Value v, ref Value key, ref Value value)
		{
			string name = null;
			int at = -1;

			if (key.IsNumber && (int)key.Number == key.Number)
				at = (int)key.Number;
			else
				at = IndexOf(name = ToText(ref key));

			if (at >= 0 && v.HasItems)
			{
				var o = (JsObject)v.Object;

				if (o.SetItem(at, ref value))
					return;

				if (v.IsArray)
					throw new JsError("this trial has no arrays with elements so far apart");

				((Dictionary<int, Value>)(o.Data ?? (o.Data = new Dictionary<int, Value>())))[at] = value;
				return;
			}

			var cache = default(PropertyCache);
			WriteField(ref v, ref cache, name ?? ToText(ref key), ref value);
		}

		// ---- conversions ----

		public double ToNumber(ref Value v)
		{
			switch (v.Type)
			{
				case Tag.Number:
					return v.Number;
				case Tag.Boolean:
					return v.IsTrue ? 1 : 0;
				case Tag.Null:
					return 0;
				case Tag.String:
				case Tag.Rope:
					return ParseNumber(ToText(ref v));
				case Tag.Undefined:
					return double.NaN;
				default:
					return ParseNumber(ToText(ref v));
			}
		}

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
					int digit = Uri.IsHexDigit(s[k]) ? Uri.FromHex(s[k]) : 99;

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

		public string ToText(ref Value v)
		{
			switch (v.Type)
			{
				case Tag.String:
					return (string)v.Object;
				case Tag.Rope:
					{
						string joined = ((Rope)v.Object).Text;
						v.SetObject(Tag.String, joined);
						return joined;
					}
				case Tag.Number:
					return NumberText(v.Number);
				case Tag.Boolean:
					return v.IsTrue ? "true" : "false";
				case Tag.Undefined:
					return "undefined";
				case Tag.Null:
					return "null";
				case Tag.Array:
					return JoinItems((JsObject)v.Object, ",");
				case Tag.Object:
					return "[object Object]";
				default:
					return "function " + ((JsFunction)v.Object).Name + "() { [code] }";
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

		bool Less(ref Value l, ref Value r, bool orEqual)
		{
			if (l.IsTextOrMore && r.IsTextOrMore)
			{
				int c = string.CompareOrdinal(ToText(ref l), ToText(ref r));
				return orEqual ? c <= 0 : c < 0;
			}

			double a = ToNumber(ref l), b = ToNumber(ref r);
			return orEqual ? a <= b : a < b;
		}

		bool LooseEquals(ref Value a, ref Value b)
		{
			if (a.Type == b.Type || a.IsText && b.IsText)
				return Value.StrictEquals(ref a, ref b);

			if (a.IsNullish || b.IsNullish)
				return a.IsNullish && b.IsNullish;

			if (a.HasProperties && b.HasProperties)
				return false;

			if (a.IsTextOrMore && b.IsTextOrMore)
				return ToText(ref a) == ToText(ref b);

			return ToNumber(ref a) == ToNumber(ref b);
		}

		void Add(ref Value l, ref Value r, ref Value result)
		{
			if (l.IsTextOrMore || r.IsTextOrMore)
				Join(ref l, ref r, ref result);
			else
				result.SetNumber(ToNumber(ref l) + ToNumber(ref r));
		}

		// Two values of which one is a text or becomes one.
		void Join(ref Value l, ref Value r, ref Value result)
		{
			if (l.IsText && r.IsText || l.Is(Tag.Rope))
			{
				object right = r.IsText ? r.Object : ToText(ref r);
				int length = Rope.LengthOf(l.Object) + Rope.LengthOf(right);

				if (length >= Rope.Least)
				{
					result.SetObject(Tag.Rope, new Rope(l.Object, right, length));
					return;
				}
			}

			result.SetObject(Tag.String, string.Concat(ToText(ref l), ToText(ref r)));
		}

		void Concat(int at, int count, ref Value result)
		{
			// A long text on the left stays as it is, and only what comes after it is joined now.
			if (Stack[at].IsText && Rope.LengthOf(Stack[at].Object) >= Rope.Least)
			{
				for (int k = 2; k < count; k++)
					Join(ref Stack[at + 1], ref Stack[at + k], ref Stack[at + 1]);

				Join(ref Stack[at], ref Stack[at + 1], ref result);
				return;
			}

			string a = ToText(ref Stack[at]), b = ToText(ref Stack[at + 1]), s;

			if (count == 2)
			{
				s = string.Concat(a, b);
			}
			else if (count == 3)
			{
				s = string.Concat(a, b, ToText(ref Stack[at + 2]));
			}
			else
			{
				var parts = new string[count];

				for (int k = 0; k < count; k++)
					parts[k] = ToText(ref Stack[at + k]);

				s = string.Concat(parts);
			}

			result.SetObject(Tag.String, s);
		}

		string Character(char c)
		{
			return c < m_Characters.Length ? m_Characters[c] ?? (m_Characters[c] = c.ToString()) : c.ToString();
		}

		// ---- library ----

		double NumberArgument(int at, int count, int k) { return k < count ? ToNumber(ref Stack[at + 1 + k]) : double.NaN; }

		int Index(int at, int count, int k, int missing, int length)
		{
			if (k >= count || Stack[at + 1 + k].IsUndefined)
				return missing;

			double d = ToNumber(ref Stack[at + 1 + k]);
			return d >= length ? length : d > 0 ? (int)d : 0;
		}

		JsObject ThisArray(int at)
		{
			if (!Stack[at].IsArray)
				throw new JsError("this trial has the methods of arrays for arrays only");

			return (JsObject)Stack[at].Object;
		}

		string ThisText(int at)
		{
			if (Stack[at].IsNullish)
				throw new JsError("TypeError: String.prototype method called on null or undefined");

			return ToText(ref Stack[at]);
		}

		static Value Join(Runtime r, int at, int count)
		{
			return Value.Of(r.JoinItems(r.ThisArray(at), count == 0 || r.Stack[at + 1].IsUndefined ? "," : r.ToText(ref r.Stack[at + 1])));
		}

		string JoinItems(JsObject o, string separator)
		{
			// An array inside itself is empty there.
			if (m_Joining.Contains(o))
				return "";

			m_Joining.Add(o);
			var parts = new string[o.Length];

			for (int k = 0; k < parts.Length; k++)
				parts[k] = o.Items[k].IsNullish || o.Items[k].IsHole ? "" : ToText(ref o.Items[k]);

			m_Joining.Remove(o);
			return string.Join(separator, parts);
		}

		static Value Exec(Runtime r, int at, int count)
		{
			JsObject o = r.Stack[at].Object as JsObject;
			RegExpProgram program = o != null ? o.Data as RegExpProgram : null;

			if (program == null)
				throw new JsError("TypeError: RegExp.prototype.exec called on something else");

			string s = count == 0 ? "undefined" : r.ToText(ref r.Stack[at + 1]);
			double last = program.Global ? r.ToNumber(ref o.Slots[0]) : 0;
			int from = last > 0 ? last > s.Length ? s.Length + 1 : (int)last : 0;
			int[] places = from <= s.Length ? program.Match(s, from) : null;

			if (places == null)
			{
				o.Slots[0].SetNumber(0);
				return Value.Null;
			}

			if (program.Global)
				o.Slots[0].SetNumber(places[1]);

			var items = new Value[program.Groups];

			for (int k = 0; k < items.Length; k++)
				if (places[2 * k + 1] >= 0)
					items[k].SetObject(Tag.String, s.Substring(places[2 * k], places[2 * k + 1] - places[2 * k]));
				else
					items[k].SetEmpty(Tag.Undefined);

			var result = new JsObject(r.MatchShape, items, items.Length) { Slots = new Value[3] };
			result.Slots[0].SetNumber(places[0]);
			result.Slots[1].SetObject(Tag.String, s);
			result.Slots[2].SetEmpty(Tag.Undefined);
			return Value.Of(result);
		}
	}
}
