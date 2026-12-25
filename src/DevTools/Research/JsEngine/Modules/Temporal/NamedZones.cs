using System;
using System.Collections.Generic;

namespace JsEngine
{
	// The zone with this name, whose capitals are right, or null.
	delegate Zone ZoneSource(string name);

	// The zones that the system knows. .NET rounds their offsets to minutes, which matters for some before 1972, and says when they change only in a form that is as long to read as to try.
	sealed class SystemZone : Zone
	{
		readonly TimeZoneInfo m_Zone;

		const long Day = 86400, Step = 5 * Day; // the shortest summer of a zone had six days and 23 hours, in Brazil in 2000
		const long First = -5364662400, Table = 4102444800; // 1800, before all changes, and 2100, from where on each year is as the one before
		const long Last = 221845392000, Again = 146097 * Day; // the year 9000, and 400 years, after which the calendar begins again

		SystemZone(string id, TimeZoneInfo zone) : base(id, 0) { m_Zone = zone; }

		public override string Primary { get { return Id; } }

		public static Zone Find(string name)
		{
			try
			{
				return new SystemZone(name, TimeZoneInfo.FindSystemTimeZoneById(name));
			}
			catch (TimeZoneNotFoundException) { return null; }
			catch (InvalidTimeZoneException) { return null; }
		}

		long OffsetAt(long second)
		{
			if (second > Last)
				second -= ((second - Last) / Again + 1) * Again;

			var time = new DateTime((Math.Max(second, First) + 62135596800) * TimeSpan.TicksPerSecond, DateTimeKind.Utc);
			return m_Zone.GetUtcOffset(time).Ticks * 100;
		}

		public override long OffsetAt(Wide epoch) { return OffsetAt(SecondOf(epoch)); }

		public override bool FindChange(Wide epoch, bool isNext, out Wide at)
		{
			long from = isNext ? SecondOf(epoch) : SecondOf(epoch - 1), to;
			at = Wide.Zero;

			if (isNext)
			{
				from = Math.Max(from, First);
				to = Math.Max(from, Table) + 800 * Day;
				return Search(from, to, Step, ref at);
			}

			// The years after the table are all the same: two of them are enough.
			if (from > Table)
			{
				if (Search(from, Math.Max(from - 800 * Day, Table), -Step, ref at))
					return true;

				from = Table;
			}

			return Search(from, First, -Step, ref at);
		}

		// The first change on the way.
		bool Search(long from, long to, long step, ref Wide at)
		{
			for (long offset = OffsetAt(from); from < to == step > 0 && from != to; from += step)
			{
				if (OffsetAt(from + step) == offset)
					continue;

				long before = Math.Min(from, from + step), after = before + Step, old = OffsetAt(before);

				while (after - before > 1)
				{
					long middle = before + (after - before) / 2;

					if (OffsetAt(middle) == old)
						before = middle;
					else
						after = middle;
				}

				at = (Wide)after * NsPerSecond;
				return true;
			}

			return false;
		}
	}

	// A zone from its file in the database of time zones, https://www.rfc-editor.org/rfc/rfc9636 : when the offset changed and to what, and a rule for the years after that.
	sealed class DataZone : Zone
	{
		// When one of the two times of a year begins, in local seconds.
		struct Change
		{
			public char Kind; // M: Month, Week and Day (0 is Sunday); J: Day from 1, without the 29th of February; D: Day from 0
			public int Month, Week, Day, Time;

			public long In(int year)
			{
				long day = new IsoDate(year, 1, 1).Days;

				if (Kind != 'M')
					return (day + Day - (Kind == 'J' && !(Day >= 60 && IsoDate.IsLeap(year)) ? 1 : 0)) * 86400 + Time;

				var first = new IsoDate(year, Month, 1);
				int inMonth = (Day - first.DayOfWeek % 7 + 7) % 7 + (Week - 1) * 7;
				return (first.Days + (inMonth >= IsoDate.DaysInMonth(year, Month) ? inMonth - 7 : inMonth)) * 86400 + Time;
			}
		}

		readonly byte[] m_Data;
		int m_Times, m_Count, m_Size; // where the times are, how many, and their bytes
		int m_Which, m_Types, m_TypeCount; // where the bytes are that say which type begins then, and where the types
		int m_At; // of the reader
		bool m_HasRule, m_HasSummer;
		int m_Usual, m_Summer; // offsets of the rule
		Change m_Start, m_End; // of the summer

		DataZone(string id, byte[] data) : base(id, 0) { m_Data = data; }

		public override string Primary { get { return Id; } }

		public override int Bytes { get { return 160 + m_Data.Length; } }

		// Null: this is no such file.
		public static Zone Read(string name, byte[] data)
		{
			var zone = new DataZone(name, (byte[])data.Clone());
			return zone.Read() ? zone : null;
		}

		// ---- the file ----

		bool Read()
		{
			// The numbers of 32 bits come first, for old readers, and those of 64 with their own header behind them.
			if (!ReadPart(4))
				return false;

			return m_Data[4] == 0 || ReadPart(8) && ReadRule();
		}

		bool ReadPart(int size)
		{
			int head = m_At;

			if (m_Data.Length - head < 44 || Int(head) != 0x545A6966) // TZif
				return false;

			int utc = Int(head + 20), standard = Int(head + 24), leaps = Int(head + 28), count = Int(head + 32), types = Int(head + 36), letters = Int(head + 40);

			if (((utc | standard | leaps | count | types | letters) & ~0xFFFFF) != 0 || types == 0)
				return false;

			m_Size = size;
			m_Count = count;
			m_TypeCount = types;
			m_Times = head + 44;
			m_Which = m_Times + count * size;
			m_Types = m_Which + count;
			m_At = m_Types + types * 6 + letters + leaps * (size + 4) + standard + utc;

			if (m_At > m_Data.Length)
				return false;

			for (int k = 0; k < count; k++)
				if (m_Data[m_Which + k] >= types || k > 0 && TimeOf(k) <= TimeOf(k - 1))
					return false;

			for (int k = 0; k < types; k++)
				if (!IsOffset(Int(m_Types + k * 6)))
					return false;

			return true;
		}

		static bool IsOffset(int seconds) { return seconds > -86400 && seconds < 86400; }

		int Int(int at) { return m_Data[at] << 24 | m_Data[at + 1] << 16 | m_Data[at + 2] << 8 | m_Data[at + 3]; }

		long TimeOf(int k)
		{
			int at = m_Times + k * m_Size;
			return m_Size == 4 ? Int(at) : (long)Int(at) << 32 | (uint)Int(at + 4);
		}

		// The offset from the time k on, and with -1 before all of them.
		int OffsetOf(int k) { return Int(m_Types + (k < 0 ? 0 : m_Data[m_Which + k]) * 6); }

		// ---- the rule: CET-1CEST,M3.5.0,M10.5.0/3 between two new lines ----

		char Next { get { return m_At < m_Data.Length ? (char)m_Data[m_At] : '\0'; } }

		bool Skip(char c)
		{
			if (Next != c)
				return false;

			m_At++;
			return true;
		}

		bool ReadRule()
		{
			if (!Skip('\n'))
				return false;

			if (Skip('\n'))
				return true;

			m_HasRule = true;

			if (!SkipName() || !ReadTime(out m_Usual))
				return false;

			m_Usual = -m_Usual; // a rule counts to the west

			if (Next != '\n')
			{
				m_HasSummer = true;
				m_Summer = m_Usual + 3600;

				if (!SkipName())
					return false;

				if (Next != ',')
				{
					if (!ReadTime(out m_Summer))
						return false;

					m_Summer = -m_Summer;
				}

				if (!ReadChange(out m_Start) || !ReadChange(out m_End))
					return false;
			}

			return Skip('\n') && IsOffset(m_Usual) && IsOffset(m_Summer);
		}

		// CET or <+03>
		bool SkipName()
		{
			int start = m_At;

			if (!Skip('<'))
			{
				while ((Next | 32) >= 'a' && (Next | 32) <= 'z')
					m_At++;

				return m_At > start;
			}

			while (Next > ' ' && Next != '>')
				m_At++;

			return Skip('>');
		}

		bool ReadNumber(int most, out int n)
		{
			int start = m_At;

			for (n = 0; Next >= '0' && Next <= '9' && n <= most; m_At++)
				n = n * 10 + Next - '0';

			return m_At > start && n <= most;
		}

		// -5:30:00 as seconds. Changes can be up to a week before or after their day.
		bool ReadTime(out int seconds)
		{
			int minute = 0, second = 0;
			bool isNegative = Skip('-');

			if (!isNegative)
				Skip('+');

			if (!ReadNumber(167, out seconds) || Skip(':') && (!ReadNumber(59, out minute) || Skip(':') && !ReadNumber(59, out second)))
				return false;

			seconds = seconds * 3600 + minute * 60 + second;
			seconds = isNegative ? -seconds : seconds;
			return true;
		}

		// ,M3.5.0/2 or ,J60 or ,59
		bool ReadChange(out Change c)
		{
			c = new Change { Time = 7200 };

			if (!Skip(','))
				return false;

			c.Kind = Skip('M') ? 'M' : Skip('J') ? 'J' : 'D';

			if (c.Kind == 'M' && !(ReadNumber(12, out c.Month) && c.Month > 0 && Skip('.') && ReadNumber(5, out c.Week) && c.Week > 0 && Skip('.')))
				return false;

			return ReadNumber(c.Kind == 'M' ? 6 : 365, out c.Day) && (c.Kind != 'J' || c.Day > 0) && (!Skip('/') || ReadTime(out c.Time));
		}

		// ---- offsets ----

		// How many of the times are not after this second.
		int CountTo(long second)
		{
			int from = 0, to = m_Count;

			while (from < to)
			{
				int middle = (from + to) / 2;

				if (TimeOf(middle) <= second)
					from = middle + 1;
				else
					to = middle;
			}

			return from;
		}

		int YearOf(long second) { return IsoDate.FromDays((second + m_Usual) / 86400).Year; } // towards 1970 in place of down: at most a day, and nobody changes the clock at New Year

		long StartIn(int year) { return m_Start.In(year) - m_Usual; }
		long EndIn(int year) { return m_End.In(year) - m_Summer; }

		int OffsetAt(long second)
		{
			int count = CountTo(second);

			if (count < m_Count || !m_HasRule)
				return OffsetOf(count - 1);

			if (!m_HasSummer)
				return m_Usual;

			int year = YearOf(second);
			long start = StartIn(year), end = EndIn(year);
			return (start < end ? second >= start && second < end : second >= start || second < end) ? m_Summer : m_Usual;
		}

		public override long OffsetAt(Wide epoch) { return OffsetAt(SecondOf(epoch)) * NsPerSecond; }

		public override bool FindChange(Wide epoch, bool isNext, out Wide at)
		{
			long second = isNext ? SecondOf(epoch) : SecondOf(epoch - 1), found;
			int count = CountTo(second);
			at = Wide.Zero;

			if (!isNext && count == m_Count && ByRule(second, false, out found))
			{
				at = (Wide)found * NsPerSecond;
				return true;
			}

			// A time can also change only the name of the offset.
			for (int k = isNext ? count : count - 1; k >= 0 && k < m_Count; k += isNext ? 1 : -1)
				if (OffsetOf(k) != OffsetOf(k - 1))
				{
					at = (Wide)TimeOf(k) * NsPerSecond;
					return true;
				}

			if (!isNext || !ByRule(m_Count > 0 ? Math.Max(second, TimeOf(m_Count - 1)) : second, true, out found))
				return false;

			at = (Wide)found * NsPerSecond;
			return true;
		}

		// The next change of the rule after this second, or the last one that is not after it.
		bool ByRule(long second, bool isNext, out long found)
		{
			found = isNext ? long.MaxValue : long.MinValue;

			if (!m_HasSummer)
				return false;

			int year = YearOf(second);

			for (int k = 0; k < 6; k++)
			{
				long change = k % 2 == 0 ? StartIn(year - 1 + k / 2) : EndIn(year - 1 + k / 2);

				if ((isNext ? change > second && change < found : change <= second && change > found) && (m_Count == 0 || change > TimeOf(m_Count - 1)) && OffsetAt(change) != OffsetAt(change - 1))
					found = change;
			}

			return found != long.MaxValue && found != long.MinValue;
		}
	}

	sealed partial class TemporalLibrary
	{
		readonly ZoneSource m_Source;
		readonly Dictionary<string, Zone> m_Zones = new Dictionary<string, Zone>(StringComparer.OrdinalIgnoreCase); // those that were found: some hundred names at most

		// For the memory limit, which finds this object as the target of its functions: a host can have a zone for every name that a script makes up.
		public void Visit(MemoryMeter meter)
		{
			foreach (Zone zone in m_Zones.Values)
				meter.Count(zone.Bytes + 48);
		}

		// The words in names of zones that are not written like Paris. A - or _ or / is between two of them, and digits belong to none.
		const string OddWords = " of au es GMT UTC UCT GB NZ CHAT PRC ROC ROK US ACT NSW LHI IN SU EST EDT CST CDT MST MDT PST PDT HST EET CET MET WET McMurdo DumontDUrville ComodRivadavia DeNoronha EasterIsland BajaNorte BajaSur ";
		static readonly string[] s_UtcNames = { "UTC", "GMT", "UCT", "Universal", "Zulu", "Greenwich", "GMT0", "GMT+0", "GMT-0" };

		// europe/PARIS as Europe/Paris: the files of the database have their names in one form, and a script can write another one.
		static string NameOf(string name)
		{
			char[] text = name.ToLowerInvariant().ToCharArray();

			for (int k = 0; k < text.Length; k++)
			{
				int start = k;

				while (k < text.Length && text[k] >= 'a' && text[k] <= 'z')
					k++;

				if (k == start)
					continue;

				int odd = OddWords.IndexOf(" " + new string(text, start, k - start) + " ", StringComparison.OrdinalIgnoreCase);

				if (odd >= 0)
					OddWords.CopyTo(odd + 1, text, start, k - start);
				else
					text[start] -= (char)32;
			}

			return new string(text);
		}

		// GetAvailableNamedTimeZoneIdentifier. UTC and its other names are always there.
		bool FindNamed(string name, out Zone zone)
		{
			if (m_Zones.TryGetValue(name, out zone))
				return true;

			// No zone has a dot in its name, and one with .. in it could be a file somewhere else.
			if (name.Length <= 64 && name.IndexOf('.') < 0)
			{
				string id = NameOf(name), rest = id.StartsWith("Etc/", StringComparison.Ordinal) ? id.Substring(4) : id;

				if (!R.Work(1000))
					return false;

				if (Array.IndexOf(s_UtcNames, rest) >= 0)
					zone = new Zone(id, 0);
				else
				{
					try
					{
						zone = m_Source(id);
					}
					catch (Exception e)
					{
						return R.FailFor(e);
					}
				}
			}

			if (zone == null)
				return FailRange("The time zone '" + Runtime.Shortened(name) + "' is not known here. The game can give time zones with JsTemporal.With");

			R.Charge(zone.Bytes);
			m_Zones[name] = zone;
			return true;
		}
	}
}
