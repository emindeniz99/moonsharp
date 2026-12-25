using System;

namespace JsEngine
{
	// A zone of zones.txt, whose form Tool/zones.py says: when the offset changed and to what, and a rule for the years after that. It counts first and has no List: those of long and byte
	// and Array.BinarySearch would be 34 KB of machine code with IL2CPP.
	sealed class FileZone : ZoneRules
	{
		// When one of the two times of a year begins, in local seconds.
		struct Change
		{
			public char Kind; // M: Month, Week and Day (0 is Sunday); J: Day from 1, without the 29th of February; D: Day from 0
			public int Month, Week, Day, Time;

			public long In(int year)
			{
				long day = DaysTo(year, 1);

				if (Kind != 'M')
					return (day + Day - (Kind == 'J' && !(Day >= 60 && IsLeap(year)) ? 1 : 0)) * 86400 + Time;

				long first = DaysTo(year, Month), next = Month < 12 ? DaysTo(year, Month + 1) : DaysTo(year + 1, 1), weekday = ((first + 4) % 7 + 7) % 7;
				long at = first + (Day - weekday + 7) % 7 + (Week - 1) * 7;
				return (at >= next ? at - 7 : at) * 86400 + Time;
			}
		}

		const string Digits = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz-_";
		readonly string m_Text; // the line, while it is read
		int m_At;
		readonly int[] m_Offsets;
		readonly long[] m_Times;
		readonly byte[] m_Which; // the offset from each time on; the first one is that before all of them
		readonly bool m_HasSummer;
		readonly int m_Usual, m_Summer; // offsets of the rule
		readonly Change m_Start, m_End; // of the summer

		// from: where the data of the zone begin in the text of all.
		public FileZone(string id, string primary, string text, int from) : base(id, primary)
		{
			m_Text = text;
			m_At = from;
			int count = 1;

			for (int k = from; text[k] != ' '; k++)
				if (text[k] == ',')
					count++;

			m_Offsets = new int[count];

			for (int k = 0; k < count; k++, m_At++)
				m_Offsets[k] = (int)Signed();

			m_At--;
			m_At++;
			m_Usual = -Time(); // a rule counts to the west

			if (Next != ' ')
			{
				m_HasSummer = true;
				m_Summer = -Time(-m_Usual - 3600);
				m_Start = NextChange();
				m_End = NextChange();
			}

			m_At++;
			from = m_At;

			for (count = 0; Next != '\n'; count++)
				NextTime(0, out _);

			m_At = from;
			m_Times = new long[count];
			m_Which = new byte[count];
			long last = int.MinValue;

			for (int k = 0; k < count; k++)
				last = m_Times[k] = NextTime(last, out m_Which[k]);

			m_Text = null;
		}

		// 1abc: the offset 1, and three digits for the quarters of an hour since the last change; or 1!-12345 and a space: in seconds.
		long NextTime(long last, out byte which)
		{
			which = (byte)Digit();

			if (!Skip('!'))
				return last + (Digit() << 12 | Digit() << 6 | Digit()) * 900;

			last += Signed();
			m_At++;
			return last;
		}

		public override int Bytes { get { return 250 + 9 * m_Times.Length + 4 * m_Offsets.Length; } }

		// ---- the line. The file has a sum, so nothing here is wrong ----

		char Next { get { return m_Text[m_At]; } }

		bool Skip(char c)
		{
			if (Next != c)
				return false;

			m_At++;
			return true;
		}

		int Digit() { return Digits.IndexOf(m_Text[m_At++]); }

		long Number()
		{
			long n = 0;

			for (; Next >= '0' && Next <= '9'; m_At++)
				n = n * 10 + (Next - '0');

			return n;
		}

		long Signed() { return Skip('-') ? -Number() : Number(); }

		// CET-1 or <+0330>-3:30 of a rule, in seconds.
		int Time(int missing = 0)
		{
			if (Skip('<'))
				m_At = m_Text.IndexOf('>', m_At) + 1;
			else
				while (char.IsLetter(Next))
					m_At++;

			return Next == ',' ? missing : Clock();
		}

		// -5:30:00 as seconds.
		int Clock()
		{
			bool isNegative = Skip('-');
			var seconds = (int)Number() * 3600;

			if (Skip(':')) seconds += (int)Number() * 60;
			if (Skip(':')) seconds += (int)Number();

			return isNegative ? -seconds : seconds;
		}

		// ,M3.5.0/2 or ,J60 or ,59
		Change NextChange()
		{
			var c = new Change { Time = 7200 };
			m_At++;
			c.Kind = Skip('M') ? 'M' : Skip('J') ? 'J' : 'D';

			if (c.Kind == 'M')
			{
				c.Month = (int)Number();
				m_At++;
				c.Week = (int)Number();
				m_At++;
			}

			c.Day = (int)Number();

			if (Skip('/'))
				c.Time = Clock();

			return c;
		}

		// ---- days ----

		static bool IsLeap(int year) { return (year & 3) == 0 && (year % 100 != 0 || year % 400 == 0); }

		// Days from 1970 to the first of a month. Years that begin in March: then the leap day is the last one.
		static long DaysTo(int year, int month)
		{
			long y = month > 2 ? year : year - 1L, group = (y >= 0 ? y : y - 399) / 400, inGroup = y - group * 400;
			return group * 146097 + inGroup * 365 + inGroup / 4 - inGroup / 100 + (153 * ((month + 9) % 12) + 2) / 5 - 719468;
		}

		int YearOf(long second)
		{
			long days = (second + m_Usual) / 86400;
			var year = (int)(1970 + days * 400 / 146097);

			while (DaysTo(year, 1) > days) year--;
			while (DaysTo(year + 1, 1) <= days) year++;

			return year;
		}

		// ---- offsets ----

		// How many of the times are not after this second.
		int CountTo(long second)
		{
			int from = 0, to = m_Times.Length;

			while (from < to)
			{
				int middle = (from + to) >> 1;

				if (m_Times[middle] <= second)
					from = middle + 1;
				else
					to = middle;
			}

			return from;
		}

		int OffsetOf(int k) { return m_Offsets[k < 0 ? 0 : m_Which[k]]; } // from the time k on

		long StartIn(int year) { return m_Start.In(year) - m_Usual; }
		long EndIn(int year) { return m_End.In(year) - m_Summer; }

		public override int OffsetAt(long second)
		{
			int count = CountTo(second);

			if (count < m_Times.Length)
				return OffsetOf(count - 1);

			if (!m_HasSummer)
				return m_Usual;

			int year = YearOf(second);
			long start = StartIn(year), end = EndIn(year);
			return (start < end ? second >= start && second < end : second >= start || second < end) ? m_Summer : m_Usual;
		}

		public override bool FindChange(long second, bool isNext, out long at)
		{
			int count = CountTo(second);

			if (isNext && count < m_Times.Length)
			{
				at = m_Times[count];
				return true;
			}

			if ((isNext || count == m_Times.Length) && ByRule(second, isNext, out at))
				return true;

			at = !isNext && count > 0 ? m_Times[count - 1] : 0;
			return !isNext && count > 0;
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

				if ((isNext ? change > second && change < found : change <= second && change > found) && (m_Times.Length == 0 || change > m_Times[m_Times.Length - 1]) && OffsetAt(change) != OffsetAt(change - 1))
					found = change;
			}

			return found != long.MaxValue && found != long.MinValue;
		}
	}
}
