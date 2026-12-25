namespace JsEngine
{
	// The texts that a date or a time can be read from: the grammar of "RFC 9557 / ISO 8601 grammar" in the text of Temporal.
	sealed class IsoReader
	{
		// Which parts have to be there and which can. Several are tried in the order of these numbers.
		[System.Flags]
		public enum Goals
		{
			Zoned = 1, // with [Europe/Paris], and Z is allowed
			DateTime = 2,
			Instant = 4, // with Z or an offset
			Time = 8, // alone, or behind a date
			MonthDay = 16, // alone, or a whole date
			YearMonth = 32,
			Any = 63
		}

		public int Year, Month, Day; // Day 1 in a year and month alone
		public bool HasYear, HasDay, HasTime, IsUtc, HasOffset, HasSeconds; // IsUtc: with Z; HasSeconds: the offset
		public long Time; // nanoseconds since midnight
		public long Offset; // nanoseconds east of Greenwich
		public string OffsetText, Zone, Calendar; // null: not there

		readonly string m_Text;
		int m_At;

		public IsoReader(string text) { m_Text = text; }

		public bool Read(Goals goals)
		{
			for (int goal = 1; goal <= (int)Goals.YearMonth; goal <<= 1)
				if (((int)goals & goal) != 0 && ReadOne((Goals)goal))
					return true;

			return false;
		}

		bool ReadOne(Goals goal)
		{
			if (goal == Goals.Time)
			{
				Start();
				bool hasLetter = Skip('T') || Skip('t');

				if (ReadTime())
				{
					ReadOffset(true);

					if ((hasLetter || !IsDay(m_At)) && Annotations(false))
						return true;
				}
			}
			else if (goal == Goals.MonthDay || goal == Goals.YearMonth)
			{
				Start();

				if ((goal == Goals.MonthDay ? ReadMonthDay() : ReadYearMonth()) && Annotations(false) && (Calendar == null || IsIso(Calendar)))
					return true;
			}

			Start();

			if (!ReadDate())
				return false;

			if (Skip('T') || Skip('t') || Skip(' '))
			{
				if (!ReadTime())
					return false;

				if ((goal == Goals.Zoned || goal == Goals.Instant) && (Skip('Z') || Skip('z')))
					IsUtc = true;
				else
					ReadOffset(true);
			}

			return (HasTime || goal != Goals.Time) && (IsUtc || HasOffset || goal != Goals.Instant) && Annotations(goal == Goals.Zoned);
		}

		// Whether the text up to end, which was read as a time, is also a day or a month, such as 12-14 or 202112: then it is no time.
		bool IsDay(int end)
		{
			var other = new IsoReader(m_Text);
			return other.ReadMonthDay() && other.m_At == end || other.Start() && other.ReadYearMonth() && other.m_At == end;
		}

		bool Start()
		{
			m_At = 0;
			Year = Month = Day = 0;
			HasYear = HasDay = HasTime = IsUtc = HasOffset = HasSeconds = false;
			Time = Offset = 0;
			OffsetText = Zone = Calendar = null;
			return true;
		}

		public static bool IsIso(string calendar) { return string.Equals(calendar, "iso8601", System.StringComparison.OrdinalIgnoreCase); }

		// ---- characters ----

		char Next { get { return m_At < m_Text.Length ? m_Text[m_At] : '\0'; } }

		bool AtDigit { get { return IsDigit(Next); } }

		static bool IsDigit(char c) { return c >= '0' && c <= '9'; }

		static bool IsSmall(char c) { return c >= 'a' && c <= 'z'; }

		static bool IsLetter(char c) { return IsSmall((char)(c | 32)); }

		bool Skip(char c)
		{
			if (Next != c || m_At >= m_Text.Length)
				return false;

			m_At++;
			return true;
		}

		// Exactly so many digits, from least to most.
		bool Digits(int count, int least, int most, out int value)
		{
			value = 0;

			for (int k = 0; k < count; k++, m_At++)
			{
				if (!AtDigit)
					return false;

				value = 10 * value + (Next - '0');
			}

			return value >= least && value <= most;
		}

		// ---- parts ----

		bool ReadYear()
		{
			int year;
			bool isNegative = Next == '-';
			HasYear = true;

			if (!Skip('+') && !Skip('-'))
				return Digits(4, 0, 9999, out Year);

			if (!Digits(6, isNegative ? 1 : 0, 999999, out year)) // no -000000
				return false;

			Year = isNegative ? -year : year;
			return true;
		}

		bool ReadDay(int year)
		{
			HasDay = true;
			return Digits(2, 1, IsoDate.DaysInMonth(year, Month), out Day);
		}

		bool ReadDate()
		{
			if (!ReadYear())
				return false;

			bool isLong = Skip('-');
			return Digits(2, 1, 12, out Month) && Skip('-') == isLong && ReadDay(Year);
		}

		bool ReadYearMonth()
		{
			Day = 1;
			return ReadYear() && (Skip('-') || true) && Digits(2, 1, 12, out Month);
		}

		// 02-29 is a day.
		bool ReadMonthDay()
		{
			if (Skip('-') && !Skip('-'))
				return false;

			return Digits(2, 1, 12, out Month) && (Skip('-') || true) && ReadDay(1972);
		}

		// The parts of a time and of an offset. The numbers of the digits behind the seconds are at most nine.
		bool Clock(int mostSecond, out long time, out bool hasSeconds)
		{
			int hour, minute = 0, second = 0;
			long part = 0;
			time = 0;
			hasSeconds = false;

			if (!Digits(2, 0, 23, out hour))
				return false;

			bool isLong = Skip(':');

			if (isLong || AtDigit)
			{
				if (!Digits(2, 0, 59, out minute))
					return false;

				if (isLong ? Skip(':') : AtDigit)
				{
					hasSeconds = true;

					if (!Digits(2, 0, mostSecond, out second))
						return false;

					if (Next == '.' || Next == ',')
					{
						int digits = 0;
						m_At++;

						for (; digits < 9 && AtDigit; digits++, m_At++)
							part = 10 * part + (Next - '0');

						if (digits == 0)
							return false;

						for (; digits < 9; digits++)
							part *= 10;
					}
				}
			}

			time = ((hour * 60L + minute) * 60 + (second == 60 ? 59 : second)) * 1000000000 + part;
			return true;
		}

		bool ReadTime()
		{
			bool hasSeconds;
			HasTime = true;
			return Clock(60, out Time, out hasSeconds);
		}

		// False: there is none, or a wrong one, and then what follows is wrong for everybody who asks.
		bool ReadOffset(bool withSeconds)
		{
			int start = m_At;
			bool isNegative = Next == '-';

			if (!Skip('+') && !Skip('-') || !Clock(59, out Offset, out HasSeconds) || HasSeconds && !withSeconds)
			{
				m_At = start;
				return false;
			}

			if (isNegative)
				Offset = -Offset;

			HasOffset = true;
			OffsetText = m_Text.Substring(start, m_At - start);
			return true;
		}

		// An offset such as +01:30 and nothing else.
		public bool ReadOffsetAlone(bool withSeconds)
		{
			Start();
			return ReadOffset(withSeconds) && m_At == m_Text.Length;
		}

		// Europe/Paris or +01:30 and nothing else.
		public bool ReadZoneAlone()
		{
			Start();
			return ReadZone() && m_At == m_Text.Length;
		}

		// A calendar and nothing else: letters and digits in parts with - between.
		public bool ReadValueAlone()
		{
			Start();
			return ReadValue() && m_At == m_Text.Length;
		}

		bool ReadZone()
		{
			int start = m_At;

			if (Next == '+' || Next == '-')
			{
				// What the zone says is no offset of the time.
				long offset = Offset;
				bool hasOffset = HasOffset, hasSeconds = HasSeconds;
				string text = OffsetText;

				if (!ReadOffset(false))
					return false;

				Offset = offset;
				HasOffset = hasOffset;
				HasSeconds = hasSeconds;
				OffsetText = text;
			}
			else
				do
				{
					if (!IsLetter(Next) && Next != '.' && Next != '_')
						return false;

					while (IsLetter(Next) || AtDigit || Next == '.' || Next == '_' || Next == '-' || Next == '+')
						m_At++;
				}
				while (Skip('/'));

			Zone = m_Text.Substring(start, m_At - start);
			return true;
		}

		bool ReadValue()
		{
			do
			{
				if (!IsLetter(Next) && !AtDigit)
					return false;

				while (IsLetter(Next) || AtDigit)
					m_At++;
			}
			while (Skip('-'));

			return true;
		}

		// [Europe/Paris][u-ca=iso8601][!u-ca=iso8601] to the end of the text.
		bool Annotations(bool needsZone)
		{
			bool wasCritical = false;

			for (bool isFirst = true; Skip('['); isFirst = false)
			{
				bool isCritical = Skip('!');
				int start = m_At;

				if (isFirst && ReadZone() && Skip(']'))
					continue;

				if (isFirst)
					Zone = null;

				m_At = start;

				if (!IsSmall(Next) && Next != '_')
					return false;

				while (IsSmall(Next) || AtDigit || Next == '_' || Next == '-')
					m_At++;

				string key = m_Text.Substring(start, m_At - start);
				int value = m_At + 1;

				if (!Skip('=') || !ReadValue() || !Skip(']'))
					return false;

				if (key != "u-ca")
				{
					if (isCritical)
						return false;
				}
				else if (Calendar == null)
				{
					Calendar = m_Text.Substring(value, m_At - 1 - value);
					wasCritical = isCritical;
				}
				else if (isCritical || wasCritical)
					return false;
			}

			return m_At == m_Text.Length && (Zone != null || !needsZone);
		}
	}
}
