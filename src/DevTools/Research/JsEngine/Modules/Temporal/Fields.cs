using System;

namespace JsEngine
{
	// The properties of an object that stands for a date or a time, in the order in which the language reads them: that of their names.
	[Flags]
	enum Field
	{
		Day = 1, Era = 2, EraYear = 4, Hour = 8, Micro = 16, Milli = 32, Minute = 64, Month = 128, MonthCode = 256, Nano = 512, Offset = 1024, Second = 2048, Zone = 4096, Year = 8192,
		Years = Era | EraYear | Year, // only a calendar with eras looks at the first two
		YearMonth = Year | Month | MonthCode,
		Date = YearMonth | Day,
		Time = Hour | Micro | Milli | Minute | Nano | Second
	}

	// The Calendar Fields Record.
	sealed class Fields
	{
		public readonly Calendar Calendar;
		public Field Has;
		public double Year, EraYear, Month, Day; // Year is that of the calendar until Resolve makes it one of ISO
		public string Era;
		public int MonthCode; // the number in it, and below 0 for one with an L at its end
		public double[] Time = new double[6]; // from the hour on
		public long Offset;
		public Zone Zone;

		public Fields(Calendar calendar) { Calendar = calendar; }
	}

	sealed partial class TemporalLibrary
	{
		static readonly string[] s_Fields = { "day", "era", "eraYear", "hour", "microsecond", "millisecond", "minute", "month", "monthCode", "nanosecond", "offset", "second", "timeZone", "year" };

		// PrepareCalendarFields. isPartial: one has to be there.
		bool ReadFields(Value o, Calendar calendar, Field wanted, Field required, bool isPartial, out Fields fields)
		{
			fields = new Fields(calendar);

			if ((wanted & Field.Year) != 0 && calendar.HasEras)
				wanted |= Field.Years;

			for (int k = 0; k < s_Fields.Length; k++)
			{
				var field = (Field)(1 << k);
				Value v;

				if ((wanted & field) == 0)
					continue;

				if (!Get(o, s_Fields[k], out v))
					return false;

				if (v.IsUndefined)
				{
					if ((required & field) != 0)
						return R.FailType("The property " + s_Fields[k] + " is missing");

					continue;
				}

				fields.Has |= field;

				if (!ReadField(fields, field, v))
					return false;
			}

			return !isPartial || fields.Has != 0 || R.FailType("The object has none of the properties that can be changed");
		}

		bool ReadField(Fields f, Field field, Value v)
		{
			double d;

			switch (field)
			{
				case Field.Zone: return ToZone(v, out f.Zone);
				case Field.Offset: return ReadOffset(v, out f.Offset);
				case Field.MonthCode: return ReadMonthCode(v, out f.MonthCode);
				case Field.Era: return (f.Era = R.ToText(ref v)) != null;
			}

			if (!Whole(v, out d))
				return false;

			switch (field)
			{
				case Field.Year:
					f.Year = d;
					return true;
				case Field.EraYear:
					f.EraYear = d;
					return true;
				case Field.Month:
				case Field.Day:
					if (field == Field.Month)
						f.Month = d;
					else
						f.Day = d;

					return d > 0 || FailRange("The " + (field == Field.Month ? "month" : "day") + " " + R.NumberText(d) + " is not more than 0");
				default:
					f.Time[UnitOf(field) - Unit.Hour] = d;
					return true;
			}
		}

		static Unit UnitOf(Field field)
		{
			switch (field)
			{
				case Field.Hour: return Unit.Hour;
				case Field.Minute: return Unit.Minute;
				case Field.Second: return Unit.Second;
				case Field.Milli: return Unit.Milli;
				case Field.Micro: return Unit.Micro;
				default: return Unit.Nano;
			}
		}

		// A value that only an object can make into a text, and that has to be one.
		bool ToTextOnly(Value v, string what, out string text)
		{
			Value simple;
			text = null;

			if (!R.ToPrimitive(ref v, true, out simple))
				return false;

			if (!simple.IsText)
				return R.FailType("The " + what + " must be a text");

			text = Rope.TextOf(simple.Object);
			return true;
		}

		bool ReadOffset(Value v, out long offset)
		{
			string text;
			offset = 0;

			if (!ToTextOnly(v, "offset", out text))
				return false;

			var reader = new IsoReader(text);

			if (!R.Work(text.Length) || !reader.ReadOffsetAlone(true))
				return FailRange("'" + Runtime.Shortened(text) + "' is not an offset such as +01:00");

			offset = reader.Offset;
			return true;
		}

		// M01 or M05L.
		bool ReadMonthCode(Value v, out int code)
		{
			string s;
			code = 0;

			if (!ToTextOnly(v, "monthCode", out s))
				return false;

			bool isLeap = s.Length == 4 && s[3] == 'L';

			if (s.Length != 3 && !isLeap || s[0] != 'M' || (uint)(s[1] - '0') > 9 || (uint)(s[2] - '0') > 9 || s == "M00")
				return FailRange("'" + Runtime.Shortened(s) + "' is not a month code");

			code = 10 * (s[1] - '0') + (s[2] - '0');

			if (isLeap)
				code = -1 - code;

			return true;
		}

		// ISODateToFields and the time.
		static Fields FieldsOf(Moment m, Field has)
		{
			var f = new Fields(m.Calendar) { Has = has, Year = m.Calendar.YearOf(m.Date), MonthCode = m.Date.Month, Day = m.Date.Day, Offset = m.Offset };

			if ((has & Field.Time) != 0)
				f.Time = TimeParts(m.Time);

			return f;
		}

		// CalendarMergeFields: into `to` comes what changes has.
		static void Merge(Fields to, Fields changes)
		{
			if ((changes.Has & (Field.Month | Field.MonthCode)) != 0)
			{
				to.Has &= ~(Field.Month | Field.MonthCode);
				to.Month = changes.Month;
				to.MonthCode = changes.MonthCode;
			}

			if ((changes.Has & Field.Years) != 0)
			{
				to.Has &= ~Field.Years;
				to.Year = changes.Year;
				to.Era = changes.Era;
				to.EraYear = changes.EraYear;
			}

			to.Has |= changes.Has;
			if ((changes.Has & Field.Day) != 0) to.Day = changes.Day;
			if ((changes.Has & Field.Offset) != 0) to.Offset = changes.Offset;

			for (Field field = Field.Hour; field <= Field.Second; field = (Field)((int)field << 1))
				if ((changes.Has & Field.Time & field) != 0)
					to.Time[UnitOf(field) - Unit.Hour] = changes.Time[UnitOf(field) - Unit.Hour];
		}

		// CalendarResolveFields: afterwards the month is a number, and the year one of ISO.
		bool Resolve(Fields f, Field needed)
		{
			bool hasEra = (f.Has & Field.Era) != 0;
			double year = 0;

			if (hasEra != ((f.Has & Field.EraYear) != 0))
				return R.FailType("era and eraYear are needed together");

			// The number of a month can be that of another one each year in some calendars, so all but ISO's ask for the year then.
			if (needed == Field.Day && !f.Calendar.IsIso && (f.Has & (Field.Month | Field.MonthCode)) != Field.MonthCode)
				needed |= Field.Year;

			if (hasEra)
				needed &= ~Field.Year;

			if ((needed & Field.Year & ~f.Has) != 0)
				return R.FailType("The property year is missing");

			if ((needed & Field.Day & ~f.Has) != 0)
				return R.FailType("The property day is missing");

			if ((f.Has & (Field.Month | Field.MonthCode)) == 0)
				return R.FailType("The property month or monthCode is missing");

			if (hasEra)
			{
				if (!f.Calendar.YearIn(f.Era, f.EraYear, out year))
					return FailRange("The calendar " + f.Calendar.Id + " has no era '" + Runtime.Shortened(f.Era) + "'");

				if ((f.Has & Field.Year) != 0 && f.Year != year)
					return FailRange("year and eraYear are not the same year");

				f.Year = year;
				f.Has |= Field.Year;
			}

			f.Year = f.Calendar.IsoYear(f.Year);

			if ((f.Has & Field.MonthCode) == 0)
				return true;

			if (f.MonthCode < 0 || f.MonthCode > 12)
				return FailRange("This calendar has no such monthCode");

			if ((f.Has & Field.Month) != 0 && f.Month != f.MonthCode)
				return FailRange("month and monthCode are not the same month");

			f.Month = f.MonthCode;
			return true;
		}

		// RegulateISODate. A year that is far out of range becomes another one that is.
		bool Regulate(double year, double month, double day, bool rejects, out IsoDate date)
		{
			date = default(IsoDate);

			if (month < 1 || month > 12)
			{
				if (rejects)
					return FailRange("The month " + R.NumberText(month) + " is not from 1 to 12");

				month = month < 1 ? 1 : 12;
			}

			int days = IsoDate.DaysInMonth((int)(year % 400), (int)month);

			if (day < 1 || day > days)
			{
				if (rejects)
					return FailRange("The day " + R.NumberText(day) + " is not from 1 to " + days);

				day = day < 1 ? 1 : days;
			}

			date = new IsoDate((int)Math.Min(Math.Max(year, -999999), 999999), (int)month, (int)day);
			return true;
		}

		bool FailLimits() { return FailRange("The date is outside of the range of Temporal, -271821-04-19 to +275760-09-13"); }

		// ISOYearMonthWithinLimits: April -271821 to September 275760, which have days in the range.
		static bool IsMonthInRange(IsoDate date)
		{
			long months = 12L * date.Year + date.Month;
			return months >= 12 * -271821 + 4 && months <= 12 * 275760 + 9;
		}

		// CalendarDateFromFields.
		bool DateFrom(Fields f, bool rejects, out IsoDate date)
		{
			date = default(IsoDate);
			return Resolve(f, Field.Year | Field.Day) && Regulate(f.Year, f.Month, f.Day, rejects, out date) && (IsoDate.AreInRange(date.Days) || FailLimits());
		}

		// CalendarYearMonthFromFields.
		bool YearMonthFrom(Fields f, bool rejects, out IsoDate date)
		{
			date = default(IsoDate);
			return Resolve(f, Field.Year) && Regulate(f.Year, f.Month, 1, rejects, out date) && (IsMonthInRange(date) || FailLimits());
		}

		// CalendarMonthDayFromFields: the year says only whether there is a leap day.
		bool MonthDayFrom(Fields f, bool rejects, out IsoDate date)
		{
			date = default(IsoDate);

			if (!Resolve(f, Field.Day) || !Regulate((f.Has & Field.Year) != 0 ? f.Year : LeapYear, f.Month, f.Day, rejects, out date))
				return false;

			if (!f.Calendar.IsIso && (f.Has & Field.Year) != 0 && (f.Year < -271821 || f.Year > 275760))
				return FailLimits();

			date = new IsoDate(LeapYear, date.Month, date.Day);
			return true;
		}

		const int LeapYear = 1972; // the year of a month and day: the first one after 1970 with a leap day

		// ---- the calendar ----

		// CanonicalizeCalendar.
		bool FindCalendar(string id, out Calendar calendar)
		{
			calendar = Calendar.Find(id);
			return calendar != null || FailRange("The calendar '" + Runtime.Shortened(id) + "' is not there, only iso8601, gregory, buddhist, japanese and roc");
		}

		// The calendar behind a text, which without one is ISO's.
		bool CalendarIn(IsoReader text, out Calendar calendar)
		{
			calendar = Calendar.Iso;
			return text.Calendar == null || FindCalendar(text.Calendar, out calendar);
		}

		// The calendar as the last argument of a constructor.
		bool CalendarArgument(int at, int n, int k, out Calendar calendar)
		{
			Value v = R.Argument(at, n, k);
			calendar = Calendar.Iso;
			return v.IsUndefined || (v.IsText ? FindCalendar(Rope.TextOf(v.Object), out calendar) : R.FailType("The calendar must be a text"));
		}

		// ToTemporalCalendarIdentifier.
		bool ToCalendar(Value v, out Calendar calendar)
		{
			Moment m = MomentOf(v);
			calendar = m != null && m.Kind <= Kind.Zoned ? m.Calendar : null;

			if (calendar != null)
				return true;

			if (!v.IsText)
				return R.FailType("The calendar must be a text or a Temporal object that has one");

			string s = Rope.TextOf(v.Object);
			var reader = new IsoReader(s);

			if (!R.Work(s.Length))
				return false;

			if (reader.Read(IsoReader.Goals.Any))
				return CalendarIn(reader, out calendar);

			return reader.ReadValueAlone() ? FindCalendar(s, out calendar) : FailRange("Cannot read a calendar from '" + Runtime.Shortened(s) + "'");
		}

		// GetTemporalCalendarIdentifierWithISODefault.
		bool CalendarOf(Value o, out Calendar calendar)
		{
			Moment m = MomentOf(o);
			Value v;
			calendar = m != null && m.Kind <= Kind.Zoned ? m.Calendar : Calendar.Iso;
			return m != null && m.Kind <= Kind.Zoned || Get(o, "calendar", out v) && (v.IsUndefined || ToCalendar(v, out calendar));
		}

		static readonly string[] s_CalendarName = { "auto", "always", "never", "critical" };

		// What comes behind a text by the option calendarName: "" for ISO's calendar unless somebody wants it.
		bool CalendarNameOption(Value options, Calendar calendar, out string text)
		{
			int which;
			bool ok = Option(options, "calendarName", s_CalendarName, 0, out which);
			text = which == 2 || which == 0 && calendar.IsIso ? "" : (which == 3 ? "[!u-ca=" : "[u-ca=") + calendar.Id + "]";
			return ok;
		}

		// ---- days and spans ----

		// Numbers as an Internal Duration Record has them: calendar units and a time.
		struct Span
		{
			public long Years, Months, Weeks, Days;
			public Wide Time;

			// Of the first unit that is not 0. All others have the same or are 0.
			public int DateSign { get { return Math.Sign(Years != 0 ? Years : Months != 0 ? Months : Weeks != 0 ? Weeks : Days); } }
			public int Sign { get { return DateSign != 0 ? DateSign : Time.Sign; } }
		}

		const long MostUnits = 4294967295; // years, months or weeks of a duration
		const long MostSeconds = 1L << 53; // of its days and times together, and one more

		// CreateDateDurationRecord: whether these can be in a duration.
		bool IsSpan(ref Span s)
		{
			bool isSame = Math.Min(Math.Min(s.Years, s.Months), Math.Min(s.Weeks, s.Days)) >= 0 || Math.Max(Math.Max(s.Years, s.Months), Math.Max(s.Weeks, s.Days)) <= 0;
			return isSame && Math.Abs(s.Years) <= MostUnits && Math.Abs(s.Months) <= MostUnits && Math.Abs(s.Weeks) <= MostUnits && Math.Abs(s.Days) <= MostSeconds / 86400 || FailDuration();
		}

		bool FailDuration() { return FailRange("The duration is too long, or has parts with different signs"); }

		// CalendarDateAdd.
		bool Add(IsoDate date, ref Span s, bool rejects, out IsoDate sum)
		{
			long months = date.Month - 1 + s.Months, years = months >= 0 ? months / 12 : (months - 11) / 12;
			sum = default(IsoDate);

			if (!Regulate(date.Year + s.Years + years, months - 12 * years + 1, date.Day, rejects, out sum))
				return false;

			long days = sum.Days + s.Days + 7 * s.Weeks;

			if (!IsoDate.AreInRange(days))
				return FailLimits();

			sum = IsoDate.FromDays(days);
			return true;
		}

		// CalendarDateUntil. A day that a month does not have counts here: the 31st of February is after the 28th.
		static Span Until(IsoDate one, IsoDate two, Unit largest)
		{
			var s = new Span();
			int sign = two.CompareTo(one);

			if (sign == 0)
				return s;

			if (largest <= Unit.Month)
			{
				long months = 12L * (two.Year - one.Year) + two.Month - one.Month;

				if (sign * one.Day > sign * two.Day)
					months -= sign;

				s.Years = largest == Unit.Year ? months / 12 : 0;
				s.Months = months - 12 * s.Years;
				months += one.Month - 1;
				long years = months >= 0 ? months / 12 : (months - 11) / 12;
				int year = (int)(one.Year + years), month = (int)(months - 12 * years) + 1;
				one = new IsoDate(year, month, Math.Min(one.Day, IsoDate.DaysInMonth(year, month)));
			}

			s.Days = two.Days - one.Days;

			if (largest == Unit.Week)
			{
				s.Weeks = s.Days / 7;
				s.Days %= 7;
			}

			return s;
		}
	}
}
