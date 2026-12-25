using System;
using System.Collections.Generic;

namespace JsEngine
{
	// Intl.NumberFormat, and toLocaleString of numbers.
	sealed partial class IntlLibrary
	{
		sealed class NumberFormat : IntlData
		{
			public IntlLibrary Library;
			public NumberFormatter Formatter;

			// The function that the getter format gives. It is one of this object, so that the meter finds the object behind it.
			public bool Format(Runtime r, int at, int n, int to) { return Library.ToNumeric(r.Argument(at, n, 0), Library.m_Digits) && Library.FormatNumber(Formatter, to); }
		}

		JsObject m_NumberFormatProto;
		Shape m_NumberFormats;

		static readonly string[] s_Styles = { "decimal", "percent", "currency", "unit" }, s_CurrencyDisplays = { "code", "symbol", "narrowSymbol", "name" }, s_CurrencySigns = { "standard", "accounting" };
		static readonly string[] s_Widths = { "short", "narrow", "long" }, s_Notations = { "standard", "scientific", "engineering", "compact" }, s_CompactDisplays = { "short", "long" };
		static readonly string[] s_Signs = { "auto", "never", "always", "exceptZero", "negative" }, s_Groupings = { "min2", "auto", "always", "true", "false" };
		static readonly string[] s_Modes = { "ceil", "floor", "expand", "trunc", "halfCeil", "halfFloor", "halfExpand", "halfTrunc", "halfEven" };
		static readonly string[] s_Priorities = { "auto", "morePrecision", "lessPrecision" }, s_ZeroDisplays = { "auto", "stripIfInteger" };
		static readonly int[] s_Increments = { 1, 2, 5, 10, 20, 25, 50, 100, 200, 250, 500, 1000, 2000, 2500, 5000 };

		const string Units = " acre bit byte celsius centimeter day degree fahrenheit fluid-ounce foot gallon gigabit gigabyte gram hectare hour inch kilobit kilobyte kilogram kilometer liter megabit megabyte meter microsecond " +
			"mile mile-scandinavian milliliter millimeter millisecond minute month nanosecond ounce percent petabyte pound second stone terabit terabyte week yard year ";

		void SetupNumberFormat()
		{
			JsObject all = Class("NumberFormat", true, (r, at, n, to) =>
			{
				NumberFormatter f;
				Value self = r.Stack[at];
				bool isNew = r.NewTarget != null;

				if (isNew && !r.ReadPrototype(m_NumberFormatProto) || !NewNumberFormatter(r.Argument(at, n, 0), r.Argument(at, n, 1), out f) || !Give(to, m_NumberFormats, new NumberFormat { Library = this, Formatter = f }, 1200))
					return false;

				return isNew || Chain(self, m_NumberFormatProto, to);
			}, out m_NumberFormatProto);
			JsObject proto = m_NumberFormatProto;
			m_NumberFormats = R.NewRoot(proto);
			SupportedLocalesOf(all);

			R.Getter(proto, "format", (r, at, n, to) =>
			{
				NumberFormat self;

				if (!ThisNumberFormat(at, "format", out self))
					return false;

				if (self.Bound == null)
				{
					r.Charge(JsFunction.Bytes + 64);
					self.Bound = new JsFunction { Name = "", Length = 1, Native = self.Format };
				}

				return r.Return(to, self.Bound);
			});
			R.Method(proto, "formatToParts", 1, (r, at, n, to) =>
			{
				NumberFormat self;

				if (!ThisNumberFormat(at, "formatToParts", out self) || !ToNumeric(r.Argument(at, n, 0), m_Digits) || !RoomFor(m_Digits))
					return false;

				m_Output.Clear();
				self.Formatter.Format(m_Digits, m_Output);
				return GiveParts(to, m_Output);
			});
			R.Method(proto, "formatRange", 2, (r, at, n, to) => NumberRange(at, n, "formatRange") && GiveText(to, m_Output));
			R.Method(proto, "formatRangeToParts", 2, (r, at, n, to) => NumberRange(at, n, "formatRangeToParts") && GiveParts(to, m_Output, true));
			R.Method(proto, "resolvedOptions", 0, (r, at, n, to) =>
			{
				NumberFormat self;
				return ThisNumberFormat(at, "resolvedOptions", out self) && r.Return(to, NumberOptions(self.Formatter));
			});
			R.Method(R.NumberProto, "toLocaleString", 0, (r, at, n, to) =>
			{
				NumberFormatter f;
				Value self = Runtime.Unbox(r.Stack[at]);

				if (!self.IsNumber)
					return r.FailType("Number.prototype.toLocaleString requires that 'this' be a Number");

				if (!LocaleNumber(at, n, out f))
					return false;

				m_Digits.Set(self.Number);
				return FormatNumber(f, to);
			});
		}

		// A call without new gives the object that it was called on when that is a NumberFormat by its prototype, as in old code.
		bool Chain(Value self, JsObject proto, int to)
		{
			bool isOne;

			if (!self.HasProperties)
				return true;

			if (!Inherits(self, proto, out isOne))
				return false;

			if (!isOne)
				return true;

			bool done;
			var d = new Descriptor { Value = R.Stack[to], Has = Parts.Value | Parts.Writable | Parts.Enumerable | Parts.Configurable };
			return R.DefineOwn((JsObject)self.Object, -1, m_Fallback, ref d, true, out done) && R.Return(to, self);
		}

		bool Inherits(Value v, JsObject proto, out bool isOne)
		{
			var o = (JsObject)v.Object;
			isOne = false;

			while (true)
			{
				if (!R.PrototypeOf(o, out o) || !R.Work(4))
					return false;

				if (o == null)
					return true;

				if (o == proto)
				{
					isOne = true;
					return true;
				}
			}
		}

		bool ThisNumberFormat(int at, string name, out NumberFormat self)
		{
			Value v = R.Stack[at];
			bool isOne = false;
			self = DataOf<NumberFormat>(v);

			if (self != null)
				return true;

			if (v.HasProperties && !Inherits(v, m_NumberFormatProto, out isOne) || isOne && !Get(v, m_Fallback, out v))
				return false;

			self = DataOf<NumberFormat>(v);
			return self != null || FailThis("NumberFormat.prototype." + name, at);
		}

		// The last formatter of toLocaleString without options: a game writes many numbers in one language.
		NumberFormatter m_LastNumber;
		string m_LastNumberLocale;

		bool LocaleNumber(int at, int n, out NumberFormatter f)
		{
			Value locales = R.Argument(at, n, 0), options = R.Argument(at, n, 1);
			string name = locales.IsUndefined ? "" : locales.IsString ? (string)locales.Object : null;

			if (options.IsUndefined && name != null && m_LastNumber != null && m_LastNumberLocale == name)
			{
				f = m_LastNumber;
				return true;
			}

			if (!NewNumberFormatter(locales, options, out f))
				return false;

			if (options.IsUndefined && name != null)
			{
				m_LastNumber = f;
				m_LastNumberLocale = name;
			}

			return true;
		}

		// A text or a big integer can have any number of digits.
		bool RoomFor(Digits d) { return !d.IsFinite || R.Room(16L * (Math.Abs((long)d.Point) + d.Count)) && R.Work((int)Math.Min(8L * (Math.Abs((long)d.Point) + d.Count), int.MaxValue)); }

		bool FormatNumber(NumberFormatter f, int to)
		{
			if (!RoomFor(m_Digits))
				return false;

			m_Output.Clear();
			f.Format(m_Digits, m_Output);
			return GiveText(to, m_Output);
		}

		// ToIntlMathematicalValue.
		bool ToNumeric(Value v, Digits d)
		{
			double number;
			string text;

			if (v.IsNumber)
			{
				d.Set(v.Number);
				return true;
			}

			if (!R.ToPrimitive(ref v, false, out v))
				return false;

			if (v.Is(Tag.BigInt))
			{
				if ((text = R.ToText(ref v)) == null)
					return false;

				d.Clear(text[0] == '-');
				d.Read(text.AsSpan(d.IsNegative ? 1 : 0));
				return true;
			}

			if (v.IsText)
			{
				text = R.ToText(ref v);

				if (!R.Work(text.Length) || !R.Room(4L * text.Length))
					return false;

				int from = 0, end = text.Length;

				while (from < end && Numerals.IsSpace(text[from]))
					from++;

				while (end > from && Numerals.IsSpace(text[end - 1]))
					end--;

				if (IsDecimal(text, from, end))
				{
					bool hasSign = text[from] == '-' || text[from] == '+';
					d.Clear(text[from] == '-');
					d.Read(text.AsSpan(hasSign ? from + 1 : from, end - (hasSign ? from + 1 : from)));

					// Digits beyond those of a number count, but not a size beyond it.
					if (d.Point > 308 && double.IsInfinity(Numerals.ToNumber(text)) || d.Point < -MostPlaces)
					{
						bool isLarge = d.Point > 0;
						d.Clear(d.IsNegative);
						d.IsInfinite = isLarge;
					}

					return true;
				}
			}

			if (!R.ToNumber(ref v, out number))
				return false;

			d.Set(number);
			return true;
		}

		const int MostPlaces = 1000;

		// [+-] digits [. digits] [e [+-] digits]
		static bool IsDecimal(string s, int at, int end)
		{
			int digits = 0;

			if (at < end && (s[at] == '-' || s[at] == '+'))
				at++;

			for (; at < end && s[at] >= '0' && s[at] <= '9'; at++)
				digits++;

			if (at < end && s[at] == '.')
				for (at++; at < end && s[at] >= '0' && s[at] <= '9'; at++)
					digits++;

			if (digits == 0 || at == end)
				return digits > 0;

			if ((s[at++] | 32) != 'e')
				return false;

			if (at < end && (s[at] == '-' || s[at] == '+'))
				at++;

			int from = at;

			while (at < end && s[at] >= '0' && s[at] <= '9')
				at++;

			return at == end && at > from;
		}

		// ---- the options ----

		bool NewNumberFormatter(Value locales, Value given, out NumberFormatter f)
		{
			List<string> requested;
			Value options;
			string text, system, currency, unit;
			int style, display, sign, width, notation;
			f = null;

			if (!Locales(locales, out requested) || !CoerceOptions(given, out options) || !Option(options, "localeMatcher", s_Matchers, "best fit", out text) || !TypeOption(options, "numberingSystem", "nu", out system))
				return false;

			Resolved r = Resolve(requested, s_NumberKeys, new[] { system }, KnowsNumbers);

			// SetNumberFormatUnitOptions.
			if (!Option(options, "style", s_Styles, 0, out style) || !Option(options, "currency", null, null, out currency))
				return false;

			if (currency != null && !IsCurrency(currency))
				return FailRange("Invalid currency code : " + Runtime.Shortened(currency));

			if (currency == null && style == (int)Style.Currency)
				return R.FailType("Currency code is required with currency style.");

			if (!Option(options, "currencyDisplay", s_CurrencyDisplays, 1, out display) || !Option(options, "currencySign", s_CurrencySigns, 0, out sign) || !Option(options, "unit", null, null, out unit))
				return false;

			if (unit != null && !IsUnit(unit))
				return FailRange("Invalid unit argument for Intl.NumberFormat() '" + Runtime.Shortened(unit) + "'");

			if (unit == null && style == (int)Style.Unit)
				return R.FailType("Unit is required with unit style.");

			if (!Option(options, "unitDisplay", s_Widths, 0, out width) || !Option(options, "notation", s_Notations, 0, out notation))
				return false;

			f = new NumberFormatter(r.Data, RulesFor(r.Data, false)) { Locale = r.Locale, System = r.Values[0], Style = (Style)style, Notation = (Notation)notation };
			int least = 0, most = style == (int)Style.Percent ? 0 : 3;

			if (style == (int)Style.Currency)
			{
				f.Currency = currency.ToUpperInvariant();
				f.CurrencyDisplay = (CurrencyDisplay)display;
				f.IsAccounting = sign == 1;

				if (notation == 0)
				{
					string digits = m_Languages.GroupOf("digits.", f.Currency);
					least = most = digits == null ? 2 : digits[0] - '0';
				}
			}
			else if (style == (int)Style.Unit)
			{
				f.Unit = unit;
				f.UnitWidth = s_Widths[width][0];
			}

			int compact, grouping, signs;
			Value group = Value.Undefined;

			if (!SetDigitOptions(options, f, least, most) || !Option(options, "compactDisplay", s_CompactDisplays, 0, out compact) || !options.IsUndefined && !Get(options, "useGrouping", out group))
				return false;

			// GetBooleanOrStringNumberFormatOption.
			int usual = notation == (int)Notation.Compact ? (int)Grouping.Min2 : (int)Grouping.Auto;

			if (group.IsUndefined)
				grouping = usual;
			else if (group.IsBoolean && group.IsTrue)
				grouping = (int)Grouping.Always;
			else if (!group.Truthy)
				grouping = (int)Grouping.Never;
			else
			{
				if ((text = R.ToText(ref group)) == null)
					return false;

				if ((grouping = Array.IndexOf(s_Groupings, text)) < 0)
					return FailRange("Value " + Runtime.Shortened(text) + " out of range for Intl.NumberFormat options property useGrouping");

				if (grouping > 2)
					grouping = usual;
			}

			if (!Option(options, "signDisplay", s_Signs, 0, out signs))
				return false;

			f.IsLong = compact == 1;
			f.Grouping = (Grouping)grouping;
			f.Sign = (SignDisplay)signs;
			f.Prepare(m_Languages);
			return true;
		}

		static bool IsCurrency(string s)
		{
			if (s.Length != 3)
				return false;

			foreach (char c in s)
				if ((c | 32) < 'a' || (c | 32) > 'z')
					return false;

			return true;
		}

		static bool IsUnit(string s)
		{
			int per = s.IndexOf("-per-", StringComparison.Ordinal);
			return per < 0 ? IsOneUnit(s) : IsOneUnit(s.Substring(0, per)) && IsOneUnit(s.Substring(per + 5));
		}

		static bool IsOneUnit(string s) { return s.Length > 0 && s.IndexOf(' ') < 0 && Units.IndexOf(" " + s + " ", StringComparison.Ordinal) >= 0; }

		// SetNumberFormatDigitOptions.
		bool SetDigitOptions(Value options, DigitOptions o, int least, int most)
		{
			Value v = Value.Undefined;
			Value leastDecimals = v, mostDecimals = v, leastDigits = v, mostDigits = v;
			int increment, mode, priority, zeros;

			if (!NumberOption(options, "minimumIntegerDigits", 1, 21, 1, out o.LeastWhole))
				return false;

			if (!options.IsUndefined && (!Get(options, "minimumFractionDigits", out leastDecimals) || !Get(options, "maximumFractionDigits", out mostDecimals) || !Get(options, "minimumSignificantDigits", out leastDigits)
				|| !Get(options, "maximumSignificantDigits", out mostDigits)))
				return false;

			if (!NumberOption(options, "roundingIncrement", 1, 5000, 1, out increment))
				return false;

			if (Array.IndexOf(s_Increments, increment) < 0)
				return FailRange("roundingIncrement value is out of range.");

			if (!Option(options, "roundingMode", s_Modes, 6, out mode) || !Option(options, "roundingPriority", s_Priorities, 0, out priority) || !Option(options, "trailingZeroDisplay", s_ZeroDisplays, 0, out zeros))
				return false;

			if (increment != 1)
				most = least;

			o.Increment = increment;
			o.Mode = (RoundingMode)mode;
			o.StripsZeros = zeros == 1;
			bool hasDigits = !leastDigits.IsUndefined || !mostDigits.IsUndefined, hasDecimals = !leastDecimals.IsUndefined || !mostDecimals.IsUndefined;
			bool needsDigits = priority != 0 || hasDigits, needsDecimals = priority != 0 || !hasDigits && (hasDecimals || o.Notation != Notation.Compact);
			o.LeastDigits = 1;
			o.MostDigits = 21;

			if (needsDigits && hasDigits && (!Whole(leastDigits, "minimumSignificantDigits", 1, 21, 1, out o.LeastDigits) || !Whole(mostDigits, "maximumSignificantDigits", o.LeastDigits, 21, 21, out o.MostDigits)))
				return false;

			if (needsDecimals && hasDecimals)
			{
				int from, to;

				if (!Whole(leastDecimals, "minimumFractionDigits", 0, 100, -1, out from) || !Whole(mostDecimals, "maximumFractionDigits", 0, 100, -1, out to))
					return false;

				if (from < 0)
					from = Math.Min(least, to);
				else if (to < 0)
					to = Math.Max(most, from);
				else if (from > to)
					return FailRange("maximumFractionDigits value is out of range.");

				least = from;
				most = to;
			}

			o.LeastDecimals = least;
			o.MostDecimals = most;
			o.HasDecimals = needsDecimals;
			o.Priority = (Priority)priority;

			if (!needsDigits && !needsDecimals)
			{
				o.LeastDecimals = o.MostDecimals = 0;
				o.LeastDigits = 1;
				o.MostDigits = 2;
				o.HasDecimals = true;
				o.Priority = Priority.MorePrecision;
			}
			else if (!needsDigits)
				o.LeastDigits = 0;

			if (increment != 1)
			{
				if (o.LeastDigits != 0)
					return R.FailType("roundingIncrement value is invalid.");

				if (o.LeastDecimals != o.MostDecimals)
					return FailRange("roundingIncrement value is out of range.");
			}

			return true;
		}

		// The options of resolvedOptions that DigitOptions gives.
		void PutDigits(JsObject o, DigitOptions d)
		{
			Put(o, "minimumIntegerDigits", Value.Of((double)d.LeastWhole));

			if (d.HasDecimals)
			{
				Put(o, "minimumFractionDigits", Value.Of((double)d.LeastDecimals));
				Put(o, "maximumFractionDigits", Value.Of((double)d.MostDecimals));
			}

			if (d.LeastDigits > 0)
			{
				Put(o, "minimumSignificantDigits", Value.Of((double)d.LeastDigits));
				Put(o, "maximumSignificantDigits", Value.Of((double)d.MostDigits));
			}
		}

		void PutRounding(JsObject o, DigitOptions d)
		{
			Put(o, "roundingIncrement", Value.Of((double)d.Increment));
			Put(o, "roundingMode", s_Modes[(int)d.Mode]);
			Put(o, "roundingPriority", s_Priorities[(int)d.Priority]);
			Put(o, "trailingZeroDisplay", s_ZeroDisplays[d.StripsZeros ? 1 : 0]);
		}

		JsObject NumberOptions(NumberFormatter f)
		{
			PlainObject o = NewObject();
			Put(o, "locale", f.Locale);
			Put(o, "numberingSystem", f.System);
			Put(o, "style", s_Styles[(int)f.Style]);

			if (f.Style == Style.Currency)
			{
				Put(o, "currency", f.Currency);
				Put(o, "currencyDisplay", s_CurrencyDisplays[(int)f.CurrencyDisplay]);
				Put(o, "currencySign", s_CurrencySigns[f.IsAccounting ? 1 : 0]);
			}
			else if (f.Style == Style.Unit)
			{
				Put(o, "unit", f.Unit);
				Put(o, "unitDisplay", f.UnitWidth == 's' ? "short" : f.UnitWidth == 'n' ? "narrow" : "long");
			}

			PutDigits(o, f);

			if (f.Grouping == Grouping.Never)
				Put(o, "useGrouping", Value.Of(false));
			else
				Put(o, "useGrouping", s_Groupings[(int)f.Grouping]);

			Put(o, "notation", s_Notations[(int)f.Notation]);

			if (f.Notation == Notation.Compact)
				Put(o, "compactDisplay", s_CompactDisplays[f.IsLong ? 1 : 0]);

			Put(o, "signDisplay", s_Signs[(int)f.Sign]);
			PutRounding(o, f);
			return o;
		}

		// ---- from one number to another ----

		bool NumberRange(int at, int n, string name)
		{
			NumberFormat self;

			if (!ThisNumberFormat(at, name, out self))
				return false;

			Value from = R.Argument(at, n, 0), to = R.Argument(at, n, 1);

			if (from.IsUndefined || to.IsUndefined)
				return R.FailType((from.IsUndefined ? "start" : "end") + " is undefined");

			if (!ToNumeric(from, m_Digits) || !ToNumeric(to, m_End) || !RoomFor(m_Digits) || !RoomFor(m_End))
				return false;

			if (m_Digits.IsNaN || m_End.IsNaN)
				return FailRange("Invalid argument: a range has no NaN");

			m_Output.Clear();
			self.Formatter.FormatRange(m_Digits, m_End, m_Output);
			return true;
		}
	}
}
