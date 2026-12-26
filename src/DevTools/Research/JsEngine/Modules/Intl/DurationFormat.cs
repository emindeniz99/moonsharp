using System;
using System.Collections.Generic;

namespace JsEngine
{
	// Intl.DurationFormat: "1 hr, 5 min", "1:05:00".
	sealed partial class IntlLibrary
	{
		// How each unit is written. The first three are widths, and Fractional is a part of the unit before: 7.008 seconds.
		enum UnitStyle { Long, Short, Narrow, Numeric, TwoDigit, Fractional }

		sealed class DurationFormat : IntlData
		{
			public string Locale, System, Colon;
			public LocaleData Data;
			public int Style, Digits = -1; // fractionalDigits
			public readonly UnitStyle[] Styles = new UnitStyle[UnitCount];
			public readonly bool[] Always = new bool[UnitCount];
			public readonly NumberFormatter[] Formatters = new NumberFormatter[UnitCount];
			public ListFormat List;
		}

		const int UnitCount = 10, Hours = 4, Minutes = 5, Seconds = 6, Milliseconds = 7;
		static readonly string[] s_DurationUnits = { "years", "months", "weeks", "days", "hours", "minutes", "seconds", "milliseconds", "microseconds", "nanoseconds" };
		static readonly string[] s_DurationStyles = { "long", "short", "narrow", "digital" }, s_UnitStyles = { "long", "short", "narrow", "numeric", "2-digit" };
		static readonly string[] s_WordStyles = { "long", "short", "narrow" }, s_FractionStyles = { "long", "short", "narrow", "numeric" }, s_Displays = { "auto", "always" };
		// The order in which the parts of a duration are read.
		static readonly int[] s_ByName = { 3, 4, 8, 7, 5, 1, 9, 6, 2, 0 };

		void SetupDurationFormat()
		{
			JsObject proto;
			Shape shape = null;
			JsObject owner = null;
			JsObject all = Class("DurationFormat", false, (r, at, n, to) =>
			{
				DurationFormat f;
				return r.ReadPrototype(owner) && NewDurationFormat(r.Argument(at, n, 0), r.Argument(at, n, 1), out f) && Give(to, shape, f, 700);
			}, out proto);
			shape = R.NewRoot(proto);
			owner = proto;
			SupportedLocalesOf(all);
			R.Method(proto, "format", 1, (r, at, n, to) => FormatDuration(at, n, "format") && GiveText(to, m_Output));
			R.Method(proto, "formatToParts", 1, (r, at, n, to) => FormatDuration(at, n, "formatToParts") && GiveParts(to, m_Output, false, "unit"));
			R.Method(proto, "resolvedOptions", 0, (r, at, n, to) =>
			{
				var self = DataOf<DurationFormat>(r.Stack[at]);

				if (self == null)
					return FailThis("DurationFormat.prototype.resolvedOptions", at);

				PlainObject o = NewObject();
				Put(o, "locale", self.Locale);
				Put(o, "numberingSystem", self.System);
				Put(o, "style", s_DurationStyles[self.Style]);

				for (int k = 0; k < UnitCount; k++)
				{
					Put(o, s_DurationUnits[k], s_UnitStyles[(int)(self.Styles[k] == UnitStyle.Fractional ? UnitStyle.Numeric : self.Styles[k])]);
					Put(o, s_DurationUnits[k] + "Display", s_Displays[self.Always[k] ? 1 : 0]);
				}

				if (self.Digits >= 0)
					Put(o, "fractionalDigits", Value.Of((double)self.Digits));

				return r.Return(to, o);
			});
		}

		bool NewDurationFormat(Value locales, Value options, out DurationFormat f)
		{
			List<string> requested;
			string matcher, system;
			f = new DurationFormat();

			if (!Locales(locales, out requested) || !CheckOptions(options) || !Option(options, "localeMatcher", s_Matchers, "best fit", out matcher) || !TypeOption(options, "numberingSystem", "nu", out system))
				return false;

			Resolved r = Resolve(requested, s_NumberKeys, new[] { system }, KnowsNumbers);
			f.Locale = r.Locale;
			f.Data = r.Data;
			f.System = r.Values[0];
			f.Colon = NumberFormatter.SymbolsOf(m_Languages, r.Data, f.System)[11];

			if (!Option(options, "style", s_DurationStyles, 1, out f.Style))
				return false;

			bool afterNumber = false, afterFraction = false;

			for (int k = 0; k < UnitCount; k++)
			{
				int style, display;
				string name = s_DurationUnits[k];

				if (!Option(options, name, k < Hours ? s_WordStyles : k < Milliseconds ? s_UnitStyles : s_FractionStyles, -1, out style))
					return false;

				bool always = true, isClock = k >= Hours && k <= Seconds;

				if (style < 0)
				{
					if (f.Style == 3)
					{
						style = k < Hours ? (int)UnitStyle.Short : (int)UnitStyle.Numeric;
						always = isClock;
					}
					else if (afterNumber)
					{
						style = (int)UnitStyle.Numeric;
						always = k == Minutes || k == Seconds;
					}
					else
					{
						style = f.Style;
						always = false;
					}
				}

				if (style == (int)UnitStyle.Numeric && k >= Milliseconds)
				{
					style = (int)UnitStyle.Fractional;
					always = false;
				}

				if (!Option(options, name + "Display", s_Displays, always ? 1 : 0, out display))
					return false;

				if (display == 1 && style == (int)UnitStyle.Fractional || afterFraction && style != (int)UnitStyle.Fractional || afterNumber && style < (int)UnitStyle.Numeric)
					return FailRange("The styles of " + name + " and of the unit before it do not fit together");

				if ((k == Minutes || k == Seconds) && afterNumber)
					style = (int)UnitStyle.TwoDigit;

				f.Styles[k] = (UnitStyle)style;
				f.Always[k] = display == 1;

				if (k >= Hours)
				{
					afterNumber = style >= (int)UnitStyle.Numeric;
					afterFraction = style == (int)UnitStyle.Fractional;
				}
			}

			if (!NumberOption(options, "fractionalDigits", 0, 9, -1, out f.Digits))
				return false;

			f.List = new ListFormat { Type = 2, Width = f.Style == 3 ? 1 : f.Style };
			SetPatterns(f.List, f.Data);
			return true;
		}

		// ---- a duration ----

		readonly double[] m_Duration = new double[UnitCount];

		bool FormatDuration(int at, int n, string name)
		{
			var self = DataOf<DurationFormat>(R.Stack[at]);

			if (self == null)
				return FailThis("DurationFormat.prototype." + name, at);

			if (!ToDuration(R.Argument(at, n, 0)))
				return false;

			Write(self);
			return true;
		}

		// ToDurationRecord.
		bool ToDuration(Value v)
		{
			if (v.IsText)
			{
				string text = R.ToText(ref v);
				return R.Work(text.Length) && (ReadDuration(text) || FailRange("Invalid time value: " + Runtime.Shortened(text))) && IsDuration();
			}

			var parts = DataOf<ITemporalDuration>(v);

			if (parts != null)
			{
				Array.Copy(parts.Parts, m_Duration, UnitCount);
				return true;
			}

			if (!v.HasProperties)
				return R.FailType("The duration must be an object or a text");

			bool hasAny = false;

			foreach (int k in s_ByName)
			{
				Value field;
				double d = 0;

				if (!Get(v, s_DurationUnits[k], out field))
					return false;

				if (!field.IsUndefined)
				{
					hasAny = true;

					if (!R.ToNumber(ref field, out d))
						return false;

					if (double.IsNaN(d) || double.IsInfinity(d) || Math.Floor(d) != d)
						return FailRange(s_DurationUnits[k] + " must be a whole number");
				}

				m_Duration[k] = d + 0.0;
			}

			return hasAny ? IsDuration() : R.FailType("The duration has none of the units, such as hours");
		}

		// IsValidDuration.
		bool IsDuration()
		{
			int sign = 0;

			foreach (double d in m_Duration)
				if (d != 0)
				{
					if (sign != 0 && d < 0 != sign < 0)
						return FailRange("The units of a duration must all have the same sign");

					sign = d < 0 ? -1 : 1;
				}

			double seconds = 86400 * Math.Abs(m_Duration[3]) + 3600 * Math.Abs(m_Duration[Hours]) + 60 * Math.Abs(m_Duration[Minutes]), whole;
			long nanos;
			Combine(Seconds, out whole, out nanos);
			return Math.Abs(m_Duration[0]) < 4294967296 && Math.Abs(m_Duration[1]) < 4294967296 && Math.Abs(m_Duration[2]) < 4294967296 && seconds + whole < 9007199254740992 || FailRange("The duration is too long");
		}

		// The size of a unit with all smaller ones as its billionths: exact, though each of them can be larger than a long.
		void Combine(int unit, out double whole, out long nanos)
		{
			double in1 = 1;
			long left = 1000000000;
			whole = Math.Abs(m_Duration[unit]);
			nanos = 0;

			for (int k = unit + 1; k < UnitCount; k++)
			{
				in1 *= 1000;
				left /= 1000;
				double size = Math.Abs(m_Duration[k]), rest = size % in1;
				whole += (size - rest) / in1;
				nanos += (long)rest * left;
			}

			whole += nanos / 1000000000;
			nanos %= 1000000000;
		}

		// "P1Y2M3W4DT5H6M7.008009010S", also with a sign.
		bool ReadDuration(string s)
		{
			int at = 0, last = -1;
			bool isNegative = s.Length > 0 && s[0] == '-', isTime = false;
			Array.Clear(m_Duration, 0, UnitCount);

			if (isNegative || s.Length > 0 && s[0] == '+')
				at++;

			if (at >= s.Length || (s[at++] | 32) != 'p')
				return false;

			while (at < s.Length)
			{
				if ((s[at] | 32) == 't' && !isTime)
				{
					isTime = true;
					last = Math.Max(last, Hours - 1);

					if (++at == s.Length)
						return false;
				}

				double n = 0, part = 0;
				int from = at, digits = 0;

				for (; at < s.Length && s[at] >= '0' && s[at] <= '9'; at++)
					n = 10 * n + s[at] - '0';

				if (at == from)
					return false;

				if (at < s.Length && (s[at] == '.' || s[at] == ','))
				{
					for (at++; at < s.Length && s[at] >= '0' && s[at] <= '9'; at++, digits++)
						part = 10 * part + s[at] - '0';

					if (digits == 0 || digits > 9)
						return false;

					for (int k = digits; k < 9; k++)
						part *= 10;
				}

				if (at == s.Length)
					return false;

				int unit = isTime ? "hms".IndexOf((char)(s[at] | 32)) : "ymwd".IndexOf((char)(s[at] | 32));

				if (unit < 0 || (unit += isTime ? Hours : 0) <= last || digits > 0 && (!isTime || at + 1 != s.Length))
					return false;

				m_Duration[unit] = isNegative ? -n : n;
				at++;
				last = unit;

				// Billionths of this unit in the smaller ones.
				if (digits > 0)
					Spread(unit, (long)part, isNegative);
			}

			return last >= 0 && (!isTime || last >= Hours);
		}

		void Spread(int unit, long part, bool isNegative)
		{
			long nanos = unit == Hours ? part * 3600 : unit == Minutes ? part * 60 : part, sign = isNegative ? -1 : 1;
			long[] lengths = { 60000000000, 1000000000, 1000000, 1000, 1 };

			for (int k = Math.Max(unit + 1, Minutes); k < UnitCount; k++)
			{
				long length = lengths[k - Minutes];
				m_Duration[k] = sign * (nanos / length);
				nanos %= length;
			}
		}

		// ---- writing ----

		// PartitionDurationFormatPattern. Each unit is an element of a list; hours, minutes and seconds as numbers are one: "4 days, 5:06:07".
		void Write(DurationFormat f)
		{
			bool isNegative = false, showsSign = true;

			foreach (double d in m_Duration)
				isNegative |= d < 0;

			var items = new List<Output>();

			for (int k = 0; k < UnitCount; k++)
			{
				if (f.Styles[k] >= UnitStyle.Numeric)
				{
					if (f.Styles[k] != UnitStyle.Fractional)
						WriteClock(f, k, isNegative, showsSign, items);

					break;
				}

				bool isLast = k >= Seconds && k + 1 < UnitCount && f.Styles[k + 1] == UnitStyle.Fractional;
				double whole = Math.Abs(m_Duration[k]);
				long nanos = 0;

				if (isLast)
					Combine(k, out whole, out nanos);

				if (whole != 0 || nanos != 0 || f.Always[k])
				{
					var item = new Output();
					WriteUnit(f, k, whole, nanos, isLast, isNegative && showsSign, item);
					items.Add(item);
					showsSign = false;
				}

				if (isLast)
					break;
			}

			m_Output.Clear();

			for (int k = 0; k < items.Count; k++)
			{
				if (k > 0)
					AddBetween(f.List, items.Count == 2 ? f.List.Two : k == 1 ? f.List.Start : k == items.Count - 1 ? f.List.End : f.List.Middle, "", m_Output);

				m_Output.Add(items[k]);
			}
		}

		void WriteUnit(DurationFormat f, int k, double whole, long nanos, bool hasFraction, bool isNegative, Output to)
		{
			NumberFormatter formatter = f.Formatters[k];

			if (formatter == null)
			{
				string name = s_DurationUnits[k];
				bool isWord = f.Styles[k] < UnitStyle.Numeric;
				f.Formatters[k] = formatter = new NumberFormatter(f.Data, RulesFor(f.Data, false)) { System = f.System };

				if (isWord)
				{
					formatter.Style = JsEngine.Style.Unit;
					formatter.Unit = name.Substring(0, name.Length - 1);
					formatter.UnitWidth = s_UnitStyles[(int)f.Styles[k]][0];
				}
				else
				{
					formatter.Grouping = Grouping.Never;
					formatter.LeastWhole = f.Styles[k] == UnitStyle.TwoDigit ? 2 : 1;
				}

				if (hasFraction)
				{
					formatter.LeastDecimals = Math.Max(f.Digits, 0);
					formatter.MostDecimals = f.Digits < 0 ? 9 : f.Digits;
					formatter.Mode = RoundingMode.Trunc;
				}

				formatter.Prepare(m_Languages);
				f.Bytes += 1000;
				R.Charge(1000);
			}

			string digits = nanos.ToString();
			m_Digits.Clear(isNegative);
			m_Digits.Read((R.NumberText(whole) + "." + new string('0', 9 - digits.Length) + digits).AsSpan());
			to.Unit = s_DurationUnits[k].Substring(0, s_DurationUnits[k].Length - 1);
			formatter.Format(m_Digits, to);
			to.Unit = null;
		}

		// FormatNumericUnits: from unit k on.
		void WriteClock(DurationFormat f, int k, bool isNegative, bool showsSign, List<Output> items)
		{
			double whole;
			long nanos;
			bool hasFraction = f.Styles[Milliseconds] == UnitStyle.Fractional;
			Combine(Seconds, out whole, out nanos);

			if (!hasFraction)
			{
				whole = Math.Abs(m_Duration[Seconds]);
				nanos = 0;
			}

			double hours = Math.Abs(m_Duration[Hours]), minutes = Math.Abs(m_Duration[Minutes]);
			bool hasHours = k == Hours && (hours != 0 || f.Always[Hours]), hasSeconds = whole != 0 || nanos != 0 || f.Always[Seconds];
			bool hasMinutes = k <= Minutes && (hasHours && hasSeconds || minutes != 0 || f.Always[Minutes]);

			if (!hasHours && !hasMinutes && !hasSeconds)
				return;

			var item = new Output();
			items.Add(item);
			isNegative &= showsSign;

			if (hasHours)
			{
				WriteUnit(f, Hours, hours, 0, false, isNegative, item);
				isNegative = false;
			}

			if (hasMinutes)
			{
				if (hasHours)
					item.Add(f.Colon, PartName.Literal);

				WriteUnit(f, Minutes, minutes, 0, false, isNegative, item);
				isNegative = false;
			}

			if (hasSeconds)
			{
				if (hasMinutes)
					item.Add(f.Colon, PartName.Literal);

				WriteUnit(f, Seconds, whole, nanos, hasFraction, isNegative, item);
			}
		}
	}
}
