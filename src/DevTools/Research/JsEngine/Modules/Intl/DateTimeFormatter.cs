using System;
using System.Text;

namespace JsEngine
{
	// A time as text in one language, by a pattern such as "d MMM y HH:mm".
	sealed class DateTimeFormatter
	{
		// The parts of one time in one zone.
		struct Clock
		{
			public double Time;
			public int Year, Era, YearOfEra, Month, Day, Weekday, Hour, Minute, Second, Milli; // Month and Weekday from 0
			public int Offset; // seconds east of Greenwich
		}

		public LocaleData Data;
		public CalendarData Dates;
		public string Locale, System, Region; // Region: for the names of zones
		public DateZone Zone;
		public Func<string, DateZone> FindZone;
		public char HourLetter; // h, H, K or k, \0 when there is no hour
		public string Pattern, Skeleton;
		public string Asked; // the skeleton of what a script asked for, without what it gets when that is nothing
		public char Hour; // the letter that an hour would have
		public DateTimeFormatter[] ForKinds; // for values of Temporal, by kind; null until there is one
		public int DateStyle = -1, TimeStyle = -1;
		public string[] Symbols;
		public DatePatterns Patterns;
		string m_Digits;
		DatePatterns.Range m_Range;

		public void Prepare(Languages all)
		{
			Symbols = NumberFormatter.SymbolsOf(all, Data, System);
			m_Digits = NumberFormatter.DigitsOf(all, System);
		}

		// The same for values of Temporal of one kind. The pattern is to be set.
		public DateTimeFormatter For(DateZone zone)
		{
			var other = (DateTimeFormatter)MemberwiseClone();
			other.Zone = zone;
			other.m_Range = null;
			other.ForKinds = null;
			return other;
		}

		// ---- the calendar ----

		Clock ClockOf(double time)
		{
			var c = new Clock { Time = time, Offset = Zone.OffsetAt(time) };
			double local = time + 1000.0 * c.Offset, day = Math.Floor(local / 86400000);
			int rest = (int)(local - 86400000 * day);
			c.Milli = rest % 1000;
			c.Second = rest / 1000 % 60;
			c.Minute = rest / 60000 % 60;
			c.Hour = rest / 3600000;
			c.Weekday = (int)(((day + 4) % 7 + 7) % 7);
			// The days since 1 March of the year 0, in periods of 400 years: http://howardhinnant.github.io/date_algorithms.html
			long z = (long)day + 719468, period = (z >= 0 ? z : z - 146096) / 146097;
			int inPeriod = (int)(z - period * 146097), year = (inPeriod - inPeriod / 1460 + inPeriod / 36524 - inPeriod / 146096) / 365;
			int inYear = inPeriod - (365 * year + year / 4 - year / 100), month = (5 * inYear + 2) / 153;
			c.Day = inYear - (153 * month + 2) / 5 + 1;
			c.Month = month < 10 ? month + 2 : month - 10;
			c.Year = (int)(year + period * 400) + (month < 10 ? 0 : 1);
			c.YearOfEra = Dates.CountYear(c.Year, (int)day, out c.Era);
			return c;
		}

		// ---- writing ----

		public void Format(double time, Output to) { Write(Pattern, ClockOf(time), to); }

		void Write(string pattern, Clock c, Output to)
		{
			bool hasMinutes = false, hasSeconds = false, isQuoted = false, hasFirstYear = Dates.HasFirstYear(pattern);
			DateField field;

			foreach (char letter in pattern)
			{
				if (letter == '\'')
					isQuoted = !isQuoted;

				hasMinutes |= !isQuoted && letter == 'm';
				hasSeconds |= !isQuoted && letter == 's';
			}

			for (int k = 0; k < pattern.Length;)
			{
				char letter = pattern[k];
				int from = k++;

				if (letter == '\'')
				{
					// Two of them are one.
					if (k < pattern.Length && pattern[k] == '\'')
					{
						to.Add('\'', PartName.Literal);
						k++;
					}
					else
						isQuoted = !isQuoted;

					continue;
				}

				if (isQuoted || !DatePatterns.FieldOf(letter, out field))
				{
					to.Add(letter, PartName.Literal);
					continue;
				}

				while (k < pattern.Length && pattern[k] == letter)
					k++;

				Write(letter, k - from, field, c, hasMinutes, hasSeconds, hasFirstYear, to);
			}
		}

		void Write(char letter, int length, DateField field, Clock c, bool hasMinutes, bool hasSeconds, bool hasFirstYear, Output to)
		{
			string width = length == 4 ? "4" : length == 5 ? "5" : "";

			switch (field)
			{
				case DateField.Era:
					to.Add(Dates.EraName(width, c.Era), PartName.Era);
					break;
				case DateField.Year:
					if (hasFirstYear)
						to.Add(c.YearOfEra == 1 ? "元" : c.YearOfEra.ToString(), PartName.Year);
					else
						Number(length == 2 ? c.YearOfEra % 100 : c.YearOfEra, length, PartName.Year, to);

					break;
				case DateField.Month:
					if (length < 3)
						Number(c.Month + 1, length, PartName.Month, to);
					else
						to.Add(Names('M', letter, length)[c.Month], PartName.Month);
					break;
				case DateField.Weekday:
					to.Add(Names('E', letter, Math.Max(length, 3))[c.Weekday], PartName.Weekday);
					break;
				case DateField.Day:
					Number(c.Day, length, PartName.Day, to);
					break;
				case DateField.DayPeriod:
					to.Add((letter == 'B' ? PartOfDay(c, width, hasMinutes, hasSeconds) : null) ?? Dates.Parts("a" + width)[c.Hour < 12 ? 0 : 1], PartName.DayPeriod);
					break;
				case DateField.Hour:
					Number(letter == 'H' ? c.Hour : letter == 'K' ? c.Hour % 12 : letter == 'k' ? c.Hour == 0 ? 24 : c.Hour : (c.Hour + 11) % 12 + 1, length, PartName.Hour, to);
					break;
				case DateField.Minute:
					Number(c.Minute, length, PartName.Minute, to);
					break;
				case DateField.Second:
					Number(c.Second, length, PartName.Second, to);
					break;
				case DateField.Fraction:
					Number(length == 1 ? c.Milli / 100 : length == 2 ? c.Milli / 10 : c.Milli, length, PartName.FractionalSecond, to);
					break;
				case DateField.Zone:
					to.Add(ZoneText(letter, length, c), PartName.TimeZoneName);
					break;
			}
		}

		// The names of months and weekdays: those that stand alone are often the same as those within a date.
		string[] Names(char usual, char letter, int length)
		{
			return (letter != usual ? Dates.Parts("" + new string(letter, length)) : null) ?? Dates.Parts("" + new string(usual, length));
		}

		void Number(int n, int least, PartName field, Output to)
		{
			int digits = 1;

			// Only before the first Buddhist year.
			if (n < 0)
			{
				to.Add('-', field);
				n = -n;
			}

			for (int rest = n; rest >= 10; rest /= 10)
				digits++;

			digits = Math.Max(digits, least);
			int step = 1;

			for (int k = 1; k < Math.Min(digits, 10); k++)
				step *= 10;

			for (int k = digits; k > 10; k--)
				NumberFormatter.WriteDigit(m_Digits, '0', to, field);

			for (; step > 0; step /= 10)
				NumberFormatter.WriteDigit(m_Digits, (char)('0' + n / step % 10), to, field);
		}

		// "in the afternoon": the parts of the day are others in each language. Null: morning or afternoon will do.
		string PartOfDay(Clock c, string width, bool hasMinutes, bool hasSeconds)
		{
			string rules = Data.Find("periods"), names = Dates.Find("B" + width);

			if (rules == null)
				return null;

			bool isSharp = (!hasMinutes || c.Minute == 0) && (!hasSeconds || c.Second == 0);

			if (isSharp && c.Hour == 12)
			{
				string name = LocaleData.Labelled(rules, "noon") != null ? LocaleData.Labelled(names, "noon") : null;

				if (name != null)
					return name;
			}

			foreach (string rule in rules.Split('|'))
			{
				int colon = rule.IndexOf(':'), dash = rule.IndexOf('-');

				if (dash < 0)
					continue;

				int from = int.Parse(rule.Substring(colon + 1, dash - colon - 1)), end = int.Parse(rule.Substring(dash + 1));

				if (from < end ? c.Hour >= from && c.Hour < end : c.Hour >= from || c.Hour < end)
					return LocaleData.Labelled(names, rule.Substring(0, colon));
			}

			return null;
		}

		string ZoneText(char letter, int length, Clock c)
		{
			bool isLong = length >= 4;

			if (letter == 'z' && Zone.IsUtc)
			{
				if (!isLong)
					return "UTC";

				string[] names = Data.Parts("zn.Etc/UTC");

				if (names != null && names[1].Length > 0)
					return names[1];
			}

			string name = letter == 'z' ? Zone.NameAt(c.Time, Data, isLong, FindZone) : letter == 'v' ? Zone.GenericNameAt(c.Time, Data, Region, isLong, FindZone) : null;
			return name ?? OffsetText(c.Offset, isLong, letter == 'z' && (Zone.IsUtc || !Zone.HasName));
		}

		// GMT+3 or GMT+03:00.
		string OffsetText(int offset, bool isLong, bool canBeZero)
		{
			string[] parts = Data.Parts("zone"); // + and - with hours and minutes, "GMT{0}", "GMT"

			if (offset == 0 && canBeZero)
				return parts[3];

			string pattern = parts[offset < 0 ? 1 : 0];
			int size = Math.Abs(offset), hours = size / 3600, minutes = size / 60 % 60, seconds = size % 60;
			var text = new StringBuilder();
			int colon = pattern.IndexOf('m') - 1;

			for (int k = 0; k < pattern.Length; k++)
			{
				char ch = pattern[k];

				if (ch == 'H')
				{
					Two(hours, isLong, text);

					while (k + 1 < pattern.Length && pattern[k + 1] == 'H')
						k++;
				}
				else if (k == colon)
				{
					if (isLong || minutes > 0 || seconds > 0)
					{
						text.Append(ch);
						Two(minutes, true, text);
					}

					if (seconds > 0)
					{
						text.Append(ch);
						Two(seconds, true, text);
					}
				}
				else if (ch != 'm')
					text.Append(ch);
			}

			return parts[2].Replace("{0}", text.ToString());
		}

		void Two(int n, bool isPadded, StringBuilder text)
		{
			var digits = new Output();
			Number(n, isPadded ? 2 : 1, PartName.Literal, digits);
			text.Append(digits.Text, 0, digits.Length);
		}

		// ---- from one time to another ----

		public void FormatRange(double from, double end, Output to)
		{
			Clock a = ClockOf(from), b = ClockOf(end);
			DateField largest = a.Era != b.Era ? DateField.Era : a.Year != b.Year ? DateField.Year : a.Month != b.Month ? DateField.Month : a.Day != b.Day ? DateField.Day : a.Hour / 12 != b.Hour / 12 ? DateField.DayPeriod
				: a.Hour != b.Hour ? DateField.Hour : a.Minute != b.Minute ? DateField.Minute : a.Second != b.Second ? DateField.Second : a.Milli != b.Milli ? DateField.Fraction : DateField.Count;

			if (m_Range == null)
				m_Range = Patterns.RangeFor(Skeleton);

			string first = largest == DateField.Count ? null : m_Range.First[(int)largest], second = first == null ? null : m_Range.Second[(int)largest];

			if (first == null && (largest == DateField.Count || DatePatterns.IsIgnored(Pattern, largest)))
			{
				Write(Pattern, a, to);
				return;
			}

			if (first == null)
			{
				// The date once and then two times, or two of everything.
				if (largest >= DateField.DayPeriod && m_Range.Date != null && m_Range.Time != null)
				{
					string both = Dates.Parts("both")[2];
					int time = both.IndexOf("{0}", StringComparison.Ordinal), date = both.IndexOf("{1}", StringComparison.Ordinal);

					for (int k = 0; k < both.Length; k++)
						if (k == time)
						{
							Between(m_Range.Time, a, b, to);
							k += 2;
						}
						else if (k == date)
						{
							Write(m_Range.Date, a, to);
							k += 2;
						}
						else
							to.Add(both[k], PartName.Literal);
				}
				else
					Between(m_Range.Whole, a, b, to);
			}
			else if (first.Length == 0)
				Between(second, a, b, to);
			else
			{
				Write(first, a, to);
				Write(second, b, to);
			}

			SetSources(to);
		}

		void Between(string pattern, Clock a, Clock b, Output to)
		{
			string between = m_Range.Between;
			int first = between.IndexOf("{0}", StringComparison.Ordinal), second = between.IndexOf("{1}", StringComparison.Ordinal);

			for (int k = 0; k < between.Length; k++)
				if (k == first || k == second)
				{
					Write(pattern, k == first ? a : b, to);
					k += 2;
				}
				else
					to.Add(between[k], PartName.Literal);
		}

		// What is there twice belongs to one of the two times, with everything between such parts.
		static void SetSources(Output o)
		{
			int from1 = int.MaxValue, to1 = 0, from2 = int.MaxValue, to2 = 0, count = o.Marks.Count;
			Mark[] marks = o.Marks.Items;

			for (int k = 0; k < count; k++)
				for (int n = k + 1; n < count && marks[k].PartName != PartName.Literal; n++)
					if (marks[k].PartName == marks[n].PartName)
					{
						from1 = Math.Min(from1, k);
						to1 = Math.Max(to1, k);
						from2 = Math.Min(from2, n);
						to2 = Math.Max(to2, n);
						break;
					}

			for (int k = 0; k < count; k++)
				marks[k].Source = k >= from1 && k <= to1 ? 1 : k >= from2 && k <= to2 ? 2 : 0;
		}
	}
}
