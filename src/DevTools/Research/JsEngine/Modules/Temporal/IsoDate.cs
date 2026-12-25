namespace JsEngine
{
	// A day of the calendar of ISO 8601, which is that of today for all years, also before and after 0.
	readonly struct IsoDate
	{
		public readonly int Year, Month, Day;

		public IsoDate(int year, int month, int day)
		{
			Year = year;
			Month = month;
			Day = day;
		}

		public static int DaysInMonth(int year, int month)
		{
			if (month == 2)
				return IsLeap(year) ? 29 : 28;

			return month == 4 || month == 6 || month == 9 || month == 11 ? 30 : 31;
		}

		public static bool IsLeap(int year) { return (year & 3) == 0 && (year % 100 != 0 || year % 400 == 0); }

		// Days since 1970-01-01. Years that begin in March, in groups of 400: then the leap day is the last day of one.
		public long Days
		{
			get
			{
				long year = Month > 2 ? Year : Year - 1, group = (year >= 0 ? year : year - 399) / 400, inGroup = year - group * 400;
				return group * 146097 + inGroup * 365 + inGroup / 4 - inGroup / 100 + (153 * ((Month + 9) % 12) + 2) / 5 + Day - 719469;
			}
		}

		// The other way round, for days whose year fits.
		public static IsoDate FromDays(long days)
		{
			days += 719468;
			long group = (days >= 0 ? days : days - 146096) / 146097;
			int inGroup = (int)(days - group * 146097), year = (inGroup - inGroup / 1460 + inGroup / 36524 - inGroup / 146096) / 365;
			int inYear = inGroup - (365 * year + year / 4 - year / 100), month = (5 * inYear + 2) / 153;
			return new IsoDate((int)(year + group * 400) + (month >= 10 ? 1 : 0), month < 10 ? month + 3 : month - 9, inYear - (153 * month + 2) / 5 + 1);
		}

		public IsoDate AddDays(long days) { return FromDays(Days + days); }

		public int CompareTo(IsoDate other) { return Year != other.Year ? Year.CompareTo(other.Year) : Month != other.Month ? Month.CompareTo(other.Month) : Day.CompareTo(other.Day); }

		public int DayOfYear { get { return (int)(Days - new IsoDate(Year, 1, 1).Days) + 1; } }

		// 1 is Monday.
		public int DayOfWeek
		{
			get
			{
				var day = (int)((Days + 3) % 7);
				return (day < 0 ? day + 7 : day) + 1;
			}
		}

		// Week 1 is that of the first Thursday of a year. year is the one that the week belongs to.
		public int WeekOfYear(out int year)
		{
			IsoDate thursday = AddDays(4 - DayOfWeek);
			year = thursday.Year;
			return (thursday.DayOfYear + 6) / 7;
		}

		// ---- the range of Temporal: a hundred million days before and after 1970, and one more on both sides for local times ----

		public const long MostDays = 100000000;

		// ISODateWithinLimits.
		public static bool AreInRange(long days) { return days >= -MostDays - 1 && days <= MostDays; }

		// ISODateTimeWithinLimits: the first day has no midnight.
		public bool IsInRange(long time)
		{
			long days = Days;
			return AreInRange(days) && (days >= -MostDays || time > 0);
		}

		// IsValidEpochNanoseconds.
		public static bool IsEpoch(Wide nanoseconds) { return nanoseconds.Size.CompareTo((Wide)MostDays * TemporalLibrary.NsPerDay) <= 0; }

		// GetUTCEpochNanoseconds.
		public Wide At(long time) { return (Wide)Days * TemporalLibrary.NsPerDay + time; }

		// The day and the time of day of so many nanoseconds.
		public static IsoDate FromEpoch(Wide nanoseconds, out long time)
		{
			Wide rest, days = nanoseconds.DivideDown(TemporalLibrary.NsPerDay, out rest);
			time = (long)rest.Low;
			return FromDays((long)days.Low);
		}
	}
}
