using System;
using System.Collections.Generic;
using System.Text;

namespace JsEngine
{
	// The parts of a date that a pattern or a wish can have, in the order in which they count.
	enum DateField { Era, Year, Month, Weekday, Day, DayPeriod, Hour, Minute, Second, Fraction, Zone, Count }

	// Finds the pattern of a language for the parts of a date that a script asks for: a year, a long month and a day are "d MMMM y". The standard leaves open how, and other engines all
	// ask ICU, so this is the way of its DateTimePatternGenerator: the pattern whose parts are least different, with the widths that were asked for, and what no pattern has beside it.
	// A wish is a skeleton, letters of patterns without anything between them: https://unicode.org/reports/tr35/tr35-dates.html#Date_Field_Symbol_Table
	sealed class DatePatterns
	{
		sealed class Entry
		{
			public string Pattern;
			public Skeleton Skeleton;
			public bool IsNamed; // it comes from a skeleton of the data and not from a pattern
		}

		// For each part its letter, how often it is there, and a number whose difference from another one says how different the two are.
		sealed class Skeleton
		{
			public readonly char[] Letters = new char[(int)DateField.Count];
			public readonly int[] Lengths = new int[(int)DateField.Count], Types = new int[(int)DateField.Count];

			public int Mask
			{
				get
				{
					int mask = 0;

					for (int k = 0; k < Types.Length; k++)
						if (Types[k] != 0)
							mask |= 1 << k;

					return mask;
				}
			}
		}

		readonly CalendarData m_Data;

		public CalendarData Dates { get { return m_Data; } }
		readonly List<Entry> m_Entries = new List<Entry>();
		readonly Dictionary<string, string> m_Found = new Dictionary<string, string>();

		const int Numeric = 0x100, Narrow = -0x101, Short = -0x103, Long = -0x104, Delta = 0x10;
		const int DateMask = (1 << (int)DateField.DayPeriod) - 1, AllMask = (1 << (int)DateField.Count) - 1;
		static readonly string[] s_Appended = { "Era", "Year", "Month", "Day-Of-Week", "Day", "Dayperiod", "Hour", "Minute", "Second", "Fraction", "Timezone" };

		public DatePatterns(CalendarData data)
		{
			m_Data = data;

			foreach (string one in new[] { "G", "y", "M", "E", "d", "a", "H", "m", "s", "S", "v" })
				Add(one, null);

			string[] dates = data.Parts("date"), times = data.Parts("time");

			for (int k = 0; k < dates.Length; k++)
			{
				Add(dates[k], null);
				Add(times[k], null);
			}

			foreach (string skeleton in data.Keys("s."))
				Add(data.Find("s." + skeleton), skeleton);

			// The order in which ICU looks at them: by the first letter of what they have.
			for (int k = 1; k < m_Entries.Count; k++)
				for (int n = k; n > 0 && Rank(m_Entries[n]) < Rank(m_Entries[n - 1]); n--)
				{
					Entry e = m_Entries[n];
					m_Entries[n] = m_Entries[n - 1];
					m_Entries[n - 1] = e;
				}
		}

		static int Rank(Entry e)
		{
			int k = 0;

			while (e.Skeleton.Types[k] == 0)
				k++;

			return e.Skeleton.Letters[k];
		}

		void Add(string pattern, string named)
		{
			Skeleton skeleton = Read(named ?? pattern);

			for (int k = 0; k < m_Entries.Count; k++)
				if (Same(m_Entries[k].Skeleton, skeleton))
				{
					if (named != null && !m_Entries[k].IsNamed)
						m_Entries[k] = new Entry { Pattern = pattern, Skeleton = skeleton, IsNamed = true };

					return;
				}

			// Two standard patterns that differ only in the widths: the first one counts.
			if (named == null)
				foreach (Entry e in m_Entries)
					if (SameLetters(e.Skeleton, skeleton))
						return;

			m_Entries.Add(new Entry { Pattern = pattern, Skeleton = skeleton, IsNamed = named != null });
		}

		static bool Same(Skeleton a, Skeleton b)
		{
			for (int k = 0; k < a.Types.Length; k++)
				if (a.Types[k] != b.Types[k])
					return false;

			return true;
		}

		static bool SameLetters(Skeleton a, Skeleton b)
		{
			for (int k = 0; k < a.Types.Length; k++)
				if (a.Letters[k] != b.Letters[k] || Class(a.Types[k]) != Class(b.Types[k]))
					return false;

			return true;
		}

		// The width without how many digits a number has.
		static int Class(int type) { return type > 0 ? type & ~0xF : type; }

		// ---- letters ----

		public static bool FieldOf(char letter, out DateField field)
		{
			switch (letter)
			{
				case 'G': field = DateField.Era; return true;
				case 'y':
				case 'u':
				case 'r':
				case 'U': field = DateField.Year; return true;
				case 'M':
				case 'L': field = DateField.Month; return true;
				case 'E':
				case 'c': field = DateField.Weekday; return true;
				case 'd': field = DateField.Day; return true;
				case 'a':
				case 'b':
				case 'B': field = DateField.DayPeriod; return true;
				case 'h':
				case 'H':
				case 'K':
				case 'k': field = DateField.Hour; return true;
				case 'm': field = DateField.Minute; return true;
				case 's': field = DateField.Second; return true;
				case 'S': field = DateField.Fraction; return true;
				case 'z':
				case 'O':
				case 'v': field = DateField.Zone; return true;
				default: field = DateField.Count; return false;
			}
		}

		static int TypeOf(char letter, int length)
		{
			int word = length >= 5 ? Narrow : length == 4 ? Long : Short;

			switch (letter)
			{
				case 'G':
				case 'E':
				case 'a':
				case 'U':
				case 'z': return word;
				case 'M': return length < 3 ? Numeric + length : word;
				case 'L': return length < 3 ? Numeric + Delta + length : word - Delta;
				case 'c': return length < 3 ? Numeric + 2 * Delta + length : word - 2 * Delta;
				case 'b': return word - Delta;
				case 'B': return word - 3 * Delta;
				case 'v': return word - 2 * Delta;
				case 'O': return word - Delta;
				case 'u': return Numeric + 2 * Delta + length;
				case 'r': return Numeric + 3 * Delta + length;
				case 'H': return Numeric + 10 * Delta + length;
				case 'k': return Numeric + 11 * Delta + length;
				case 'K': return Numeric + Delta + length;
				default: return Numeric + length;
			}
		}

		// Of a pattern or a skeleton.
		static Skeleton Read(string text)
		{
			var s = new Skeleton();
			bool isQuoted = false;
			DateField field;

			for (int k = 0; k < text.Length;)
			{
				char c = text[k];
				int from = k++;

				if (c == '\'')
					isQuoted = !isQuoted;

				if (isQuoted || !FieldOf(c, out field))
					continue;

				while (k < text.Length && text[k] == c)
					k++;

				Set(s, field, c, k - from);
			}

			if (s.Types[(int)DateField.Minute] != 0 && s.Types[(int)DateField.Fraction] != 0 && s.Types[(int)DateField.Second] == 0)
				Set(s, DateField.Second, 's', 1);

			char hour = s.Letters[(int)DateField.Hour];

			if ((hour == 'h' || hour == 'K') && s.Types[(int)DateField.DayPeriod] == 0)
				Set(s, DateField.DayPeriod, 'a', 1);
			else if (hour == 'H' || hour == 'k')
			{
				s.Types[(int)DateField.DayPeriod] = s.Lengths[(int)DateField.DayPeriod] = 0;
				s.Letters[(int)DateField.DayPeriod] = '\0';
			}

			return s;
		}

		static void Set(Skeleton s, DateField field, char letter, int length)
		{
			s.Letters[(int)field] = letter;
			s.Lengths[(int)field] = length;
			s.Types[(int)field] = TypeOf(letter, length);
		}

		// ---- the best pattern ----

		// withHours: "hh" is two digits for the hour. Without it the pattern of the language says how many.
		public string Best(string skeleton, bool withHours = false)
		{
			string found, key = withHours ? "!" + skeleton : skeleton;
			m_WithHours = withHours;

			if (!m_Found.TryGetValue(key, out found))
				m_Found[key] = found = Find(Read(skeleton));

			return found;
		}

		bool m_WithHours;

		string Find(Skeleton wanted)
		{
			int missing, extra;
			Entry best = Nearest(wanted, AllMask, out missing, out extra);

			if (missing == 0 && extra == 0)
				return Adjust(best.Pattern, best, wanted, false);

			int mask = wanted.Mask;
			string date = Appended(wanted, mask & DateMask), time = Appended(wanted, mask & ~DateMask);

			if (date == null || time == null)
				return date ?? time ?? "";

			int month = wanted.Lengths[(int)DateField.Month];
			int style = month == 4 ? wanted.Types[(int)DateField.Weekday] != 0 ? 0 : 1 : month == 3 ? 2 : 3;
			return Both(m_Data, style, date, time);
		}

		// A date and a time as one text. style: 0 for full to 3 for short.
		public static string Both(CalendarData data, int style, string date, string time)
		{
			return (data.Find("at") ?? data.Find("both")).Split('|')[style].Replace("{1}", date).Replace("{0}", time);
		}

		Entry Nearest(Skeleton wanted, int mask, out int missing, out int extra)
		{
			int least = int.MaxValue;
			Entry best = null;
			missing = -1;
			extra = 0;

			foreach (Entry e in m_Entries)
			{
				int distance = 0, isMissing = 0, isExtra = 0;

				for (int k = 0; k < wanted.Types.Length; k++)
				{
					int mine = (mask >> k & 1) != 0 ? wanted.Types[k] : 0, other = e.Skeleton.Types[k];

					if (mine == other)
						continue;

					if (mine == 0)
					{
						distance += 0x10000;
						isExtra |= 1 << k;
					}
					else if (other == 0)
					{
						distance += 0x1000;
						isMissing |= 1 << k;
					}
					else
						distance += Math.Abs(mine - other);
				}

				if (distance < least || distance == least && missing < isMissing)
				{
					least = distance;
					best = e;
					missing = isMissing;
					extra = isExtra;

					if (distance == 0)
						break;
				}
			}

			return best;
		}

		// The best pattern for some parts, and beside it what it does not have. Null for no parts. ICU adds only one pattern, so that a part of an odd choice can be missing: every
		// browser has it like that, and the ugly brackets too.
		string Appended(Skeleton wanted, int mask)
		{
			if (mask == 0)
				return null;

			int missing, extra;
			Entry e = Nearest(wanted, mask, out missing, out extra);
			string result = Adjust(e.Pattern, e, wanted, false);
			const int fraction = 1 << (int)DateField.Fraction, second = 1 << (int)DateField.Second;

			for (bool isOver = false; missing != 0 && !isOver;)
			{
				if ((missing & (second | fraction)) == fraction && (mask & (second | fraction)) == (second | fraction))
				{
					result = Adjust(result, e, wanted, true);
					missing &= ~fraction;
					continue;
				}

				int before = missing, found, top = 0;
				e = Nearest(wanted, missing, out missing, out extra);
				string more = Adjust(e.Pattern, e, wanted, false);
				found = before & ~missing;

				while (found >> top + 1 != 0)
					top++;

				string append = m_Data.Find("append." + s_Appended[top]) ?? "{0} ├{2}: {1}┤", name = LocaleData.Labelled(m_Data.Find("names"), s_Appended[top]) ?? "F14";
				result = append.Replace("{0}", result).Replace("{1}", more).Replace("{2}", "'" + name + "'");
				isOver = true;
			}

			return result;
		}

		// The pattern with the letters and widths that were asked for.
		string Adjust(string pattern, Entry entry, Skeleton wanted, bool withFraction)
		{
			var text = new StringBuilder();
			bool isQuoted = false;
			DateField field;

			for (int k = 0; k < pattern.Length;)
			{
				char c = pattern[k];
				int from = k++;

				if (c == '\'')
					isQuoted = !isQuoted;

				if (isQuoted || !FieldOf(c, out field))
				{
					text.Append(c);
					continue;
				}

				while (k < pattern.Length && pattern[k] == c)
					k++;

				int length = k - from, n = (int)field;

				if (withFraction && field == DateField.Second)
				{
					string point = (m_Data.Data.Parts("sym." + m_Data.Data.Parts("num")[0]) ?? m_Data.Data.Parts("sym.latn"))[0];
					text.Append(c, length).Append(point).Append('S', wanted.Lengths[(int)DateField.Fraction]);
					continue;
				}

				if (wanted.Types[n] == 0)
				{
					text.Append(c, length);
					continue;
				}

				char letter = wanted.Letters[n];
				int asked = letter == 'E' && wanted.Lengths[n] < 3 ? 3 : wanted.Lengths[n];

				if (field == DateField.Minute || field == DateField.Second || field == DateField.Hour && !m_WithHours)
					asked = length;
				else if (entry.IsNamed && letter != 'c')
				{
					int named = entry.Skeleton.Lengths[n];
					bool isNumber = TypeOf(c, length) > 0, namedNumber = entry.Skeleton.Types[n] > 0;

					if (named == asked || isNumber != namedNumber)
						asked = length;
				}

				if (field == DateField.Month || field == DateField.Weekday || field == DateField.Year)
					letter = c;

				text.Append(letter, asked);
			}

			return text.ToString();
		}

		// The letters of a pattern alone.
		public static string SkeletonOf(string pattern)
		{
			Skeleton s = Read(pattern);
			var text = new StringBuilder();

			for (int k = 0; k < s.Letters.Length; k++)
				if (s.Types[k] != 0)
					text.Append(s.Letters[k], s.Lengths[k]);

			return text.ToString();
		}

		// ---- from one date to another ----

		// A pattern for each part that can be the largest one that differs, or null for the usual way.
		public sealed class Range
		{
			public readonly string[] First = new string[(int)DateField.Count], Second = new string[(int)DateField.Count];
			public string Whole, Date, Time, Between; // Whole: for both dates when there is nothing better; Between: "{0} – {1}"
		}

		List<string> m_RangeSkeletons;

		public Range RangeFor(string skeleton)
		{
			var r = new Range { Between = m_Data.Find("i"), Whole = Best(skeleton) };
			string date, time, usualDate, usualTime, shortTime;
			Separate(skeleton, out date, out usualDate, out time, out usualTime, out shortTime);

			if (m_RangeSkeletons == null)
				m_RangeSkeletons = m_Data.Keys("i.");

			string wanted = time.Length > 0 ? usualTime : usualDate;
			int kind;
			string best = NearestRange(wanted, out kind);

			if (date.Length > 0)
				r.Date = Best(date);

			if (time.Length > 0)
				r.Time = Best(time);

			bool found = best != null && kind != -1;

			if (found && time.Length == 0)
			{
				bool isLonger = false;

				// When the month needs more than the skeleton, the larger parts need that and more: d, Md, yMd, GyMd. Otherwise each begins anew.
				foreach (DateField f in new[] { DateField.Day, DateField.Month, DateField.Year, DateField.Era })
				{
					string extended = null, extendedBest = null;

					if (SetRange(r, f, wanted, best, kind, ref extended, ref extendedBest) && (isLonger |= f == DateField.Month))
					{
						wanted = extended;
						best = extendedBest;
					}
				}

				return r;
			}

			// ICU takes the usual widths for a date and its times that stand beside each other.
			if (!found && time.Length > 0 && date.Length > 0)
			{
				r.Date = Best(usualDate);
				r.Time = Best(time.IndexOfAny(s_Hours) >= 0 ? usualTime.Replace("BBBBB", "5").Replace("BBBB", "B").Replace("5", "BBBBB") : usualTime);
			}

			if (found)
			{
				string none = null;
				SetRange(r, DateField.Minute, wanted, best, kind, ref none, ref none);
				SetRange(r, DateField.Hour, wanted, best, kind, ref none, ref none);
				SetRange(r, DateField.DayPeriod, wanted, best, kind, ref none, ref none);
			}

			if (time.Length > 0 && date.Length == 0)
			{
				string full = Best("yMd" + shortTime);

				for (DateField f = DateField.Era; f <= DateField.Day; f++)
					if (f != DateField.Weekday)
						SetWhole(r, f, f == DateField.Era ? Best("GyMd" + shortTime) : full);
			}
			else if (found)
			{
				// Another day, month or year: both dates with their times, and with that part.
				string whole = skeleton;

				if (date.IndexOf('d') < 0)
					SetWhole(r, DateField.Day, Best(whole = "d" + whole));

				// A month that stands alone, L, does not count as one.
				if (date.IndexOf('M') < 0)
					SetWhole(r, DateField.Month, Best(whole = "M" + whole));

				if (date.IndexOf('y') < 0)
					SetWhole(r, DateField.Year, Best(whole = "y" + whole));

				if (date.IndexOf('G') < 0)
					SetWhole(r, DateField.Era, Best("G" + whole));

				// The same day: the date once, then the times.
				string both = m_Data.Parts("both")[2];

				for (DateField f = DateField.DayPeriod; f <= DateField.Minute; f++)
					if (r.First[(int)f] != null)
					{
						string all = both.Replace("{0}", r.First[(int)f] + r.Second[(int)f]).Replace("{1}", r.Date);
						Split(all, out r.First[(int)f], out r.Second[(int)f]);
					}
			}

			return r;
		}

		// First "" and second a pattern: both dates with that one.
		static void SetWhole(Range r, DateField field, string pattern)
		{
			r.First[(int)field] = "";
			r.Second[(int)field] = pattern;
		}

		static readonly string[] s_RangeLetters = { "G", "y", "M", null, "d", "a", "h", "m" };

		string RangePattern(string skeleton, DateField field)
		{
			string all = m_Data.FindPattern("i." + skeleton);

			// "At night to in the evening" counts more than "AM to PM" where a language has both.
			string found = all == null ? null : field == DateField.DayPeriod ? LocaleData.Labelled(all, "B") : field == DateField.Hour ? LocaleData.Labelled(all, "H") : null;
			return found ?? (all == null ? null : LocaleData.Labelled(all, s_RangeLetters[(int)field]));
		}

		// True when another skeleton was needed, one with the year or the month too, which then counts for the next larger parts.
		bool SetRange(Range r, DateField field, string wanted, string best, int kind, ref string extended, ref string extendedBest)
		{
			string pattern = RangePattern(best, field);

			if (pattern == null)
			{
				if (IsIgnored(best, field))
					return false;

				// With 24 hours there is no pattern for morning to afternoon: it is that for another hour.
				if (field == DateField.DayPeriod)
				{
					if ((pattern = RangePattern(best, DateField.Hour)) != null)
						SetSplit(r, field, kind != 0 ? Widened(wanted, best, pattern, kind) : pattern);

					return false;
				}

				if (field > DateField.Day)
					return false;

				extended = s_RangeLetters[(int)field] + wanted;
				extendedBest = s_RangeLetters[(int)field] + best;
				pattern = RangePattern(extendedBest, field);

				if (pattern == null && kind == 0)
				{
					string other = NearestRange(extendedBest, out kind);

					if (other != null && kind != -1)
					{
						pattern = RangePattern(other, field);
						best = other;
					}
				}
			}

			if (pattern == null)
				return false;

			SetSplit(r, field, kind != 0 ? Widened(wanted, best, pattern, kind) : pattern);
			return !string.IsNullOrEmpty(extended);
		}

		void SetSplit(Range r, DateField field, string pattern) { Split(pattern, out r.First[(int)field], out r.Second[(int)field]); }

		// "d–d MMM" into "d–" and "d MMM": the second date begins where a part comes the second time.
		static void Split(string pattern, out string first, out string second)
		{
			int seen = 0;
			bool isQuoted = false;
			DateField field;

			for (int k = 0; k < pattern.Length;)
			{
				char c = pattern[k];
				int from = k++;

				if (c == '\'')
					isQuoted = !isQuoted;

				if (isQuoted || !FieldOf(c, out field))
					continue;

				while (k < pattern.Length && pattern[k] == c)
					k++;

				if ((seen >> (int)field & 1) != 0)
				{
					first = pattern.Substring(0, from);
					second = pattern.Substring(from);
					return;
				}

				seen |= 1 << (int)field;
			}

			first = pattern;
			second = "";
		}

		// Whether all parts of a pattern are larger than this one. A part of the day, "at night", does not count for ICU.
		public static bool IsIgnored(string pattern, DateField field)
		{
			Skeleton s = Read(pattern);

			for (int k = (int)field; k < s.Types.Length; k++)
				if (s.Types[k] != 0 && k != (int)DateField.Zone && s.Letters[k] != 'B')
					return false;

			// A weekday changes with the day.
			return field != DateField.Day || s.Types[(int)DateField.Weekday] == 0;
		}

		// The date and the time of a skeleton, and both in the form that the data has them in.
		static void Separate(string skeleton, out string date, out string usualDate, out string time, out string usualTime, out string shortTime)
		{
			var d = new StringBuilder();
			var t = new StringBuilder();
			var ud = new StringBuilder();
			var ut = new StringBuilder();
			var st = new StringBuilder(); // with the names as long as they are, and one letter for the hour and the minute
			Skeleton s = Read(skeleton);

			for (int k = 0; k < s.Types.Length; k++)
			{
				char c = s.Letters[k];
				int n = s.Lengths[k];

				if (n == 0)
					continue;

				switch ((DateField)k)
				{
					case DateField.Era: d.Append(c, n); ud.Append(c, n); break;
					case DateField.Year: d.Append(c, n); ud.Append(c, n); break;
					case DateField.Month: d.Append(c, n); ud.Append(c, n < 3 && c == 'M' ? 1 : n); break;
					case DateField.Weekday: d.Append(c, n); ud.Append(c, n <= 3 && c == 'E' ? 1 : n); break;
					case DateField.Day: d.Append(c, n); ud.Append(c); break;
					case DateField.DayPeriod:
						if (skeleton.IndexOf(c) >= 0)
							t.Append(c, n);

						if (c != 'a')
						{
							ut.Append(c, n);
							st.Append(c, n);
						}

						break;
					case DateField.Fraction:
					case DateField.Second: t.Append(c, n); ut.Append(c, n); st.Append(c, n); break;
					case DateField.Zone:
						if (c == 'O')
							break;

						t.Append(c, n);
						ut.Append(c);
						st.Append(c, n);
						break;
					default: t.Append(c, n); ut.Append(c); st.Append(c); break;
				}
			}

			date = d.ToString();
			usualDate = ud.ToString();
			time = t.ToString();
			usualTime = ut.ToString();
			shortTime = st.ToString();
		}

		static readonly char[] s_Hours = { 'h', 'H', 'K', 'k' };

		static void Widths(string skeleton, int[] widths)
		{
			Array.Clear(widths, 0, widths.Length);

			foreach (char c in skeleton)
				widths[c - 'A']++;
		}

		// kind: 0 the same, 1 other widths, 2 only another letter for the zone or the hour, -1 other parts.
		string NearestRange(string wanted, out int kind)
		{
			string plain = wanted.Replace('z', 'v').Replace('k', 'H').Replace('K', 'h').Replace("a", "").Replace("b", "");
			int[] mine = new int[58], others = new int[58];
			int least = int.MaxValue;
			string best = null;
			kind = 0;
			Widths(plain, mine);

			foreach (string skeleton in m_RangeSkeletons)
			{
				Widths(skeleton, others);
				int distance = 0, difference = 1;

				for (int k = 0; k < mine.Length; k++)
				{
					if (mine[k] == others[k])
						continue;

					if (mine[k] == 0 || others[k] == 0)
					{
						difference = -1;
						distance += 0x1000;
					}
					else if (k == 'M' - 'A' && mine[k] <= 2 != others[k] <= 2)
						distance += 0x100;
					else
						distance += Math.Abs(mine[k] - others[k]);
				}

				if (distance < least)
				{
					best = skeleton;
					least = distance;
					kind = difference;
				}

				if (distance == 0)
				{
					kind = 0;
					break;
				}
			}

			if (plain != wanted && kind != -1)
				kind = 2;

			return best;
		}

		static string Widened(string wanted, string best, string pattern, int kind)
		{
			int[] mine = new int[58], others = new int[58];
			Widths(wanted, mine);
			Widths(best, others);
			var text = new StringBuilder();
			bool isQuoted = false;

			if (others['a' - 'A'] == 0)
				others['a' - 'A'] = 1;

			for (int k = 0; k < pattern.Length;)
			{
				char c = pattern[k];
				int from = k++;
				DateField field;

				if (c == '\'')
					isQuoted = !isQuoted;

				if (isQuoted || !FieldOf(c, out field))
				{
					text.Append(c);
					continue;
				}

				while (k < pattern.Length && pattern[k] == c)
					k++;

				int length = k - from, at = (c == 'L' ? 'M' : c) - 'A', asked = mine[at];

				if (kind == 2)
				{
					if (c == 'v' && mine['z' - 'A'] > 0)
					{
						c = 'z';
						asked = mine['z' - 'A'];
					}
					else if (c == 'h' && mine['K' - 'A'] > 0)
						c = 'K';
					else if (c == 'H' && mine['k' - 'A'] > 0)
						c = 'k';
				}

				text.Append(c, others[at] == length && asked > length ? asked : length);
			}

			return text.ToString();
		}
	}
}
