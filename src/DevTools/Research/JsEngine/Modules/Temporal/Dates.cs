using System;

namespace JsEngine
{
	// PlainDate, PlainDateTime, PlainYearMonth and PlainMonthDay, and what they and ZonedDateTime share.
	sealed partial class TemporalLibrary
	{
		// ---- getters ----

		// What the parts of a date are, for all kinds that have it.
		static readonly string[] s_DateParts = { "era", "eraYear", "year", "month", "monthCode", "daysInYear", "daysInMonth", "monthsInYear", "inLeapYear",
			"day", "dayOfWeek", "dayOfYear", "weekOfYear", "yearOfWeek", "daysInWeek" };

		void DateGetters(JsObject proto, Kind kind)
		{
			Getter(proto, kind, "calendarId", (self, at, n, to) => R.Return(to, self.Calendar.Id));

			for (int k = 0; k < (kind == Kind.YearMonth ? 9 : s_DateParts.Length); k++)
			{
				int part = k;

				if (kind != Kind.MonthDay || k == 4 || k == 9)
					Getter(proto, kind, s_DateParts[k], (self, at, n, to) => Part(self.Date, self.Calendar, part, to));
			}
		}

		bool Part(IsoDate date, Calendar calendar, int part, int to)
		{
			int year, week;
			string era;

			switch (part)
			{
				case 0:
				case 1:
					if (!calendar.HasEras)
						return R.Return(to, Value.Undefined);

					era = calendar.EraOf(date, out year);
					return part == 0 ? R.Return(to, era) : R.Return(to, (double)year);
				case 2: return R.Return(to, (double)calendar.YearOf(date));
				case 3: return R.Return(to, (double)date.Month);
				case 4: return R.Return(to, date.Month < 10 ? "M0" + (char)('0' + date.Month) : "M1" + (char)('0' + date.Month - 10));
				case 5: return R.Return(to, IsoDate.IsLeap(date.Year) ? 366.0 : 365.0);
				case 6: return R.Return(to, (double)IsoDate.DaysInMonth(date.Year, date.Month));
				case 7: return R.Return(to, 12.0);
				case 8: return R.Return(to, IsoDate.IsLeap(date.Year));
				case 9: return R.Return(to, (double)date.Day);
				case 10: return R.Return(to, (double)date.DayOfWeek);
				case 11: return R.Return(to, (double)date.DayOfYear);
				case 14: return R.Return(to, 7.0);
				default:
					if (!calendar.IsIso)
						return R.Return(to, Value.Undefined);

					week = date.WeekOfYear(out year);
					return R.Return(to, (double)(part == 12 ? week : year));
			}
		}

		// ---- making ----

		bool GiveDate(int to, IsoDate date, Calendar calendar) { return (IsoDate.AreInRange(date.Days) || FailLimits()) && Give(to, new Moment(Kind.Date, calendar) { Date = date }); }

		bool GiveDateTime(int to, IsoDate date, long time, Calendar calendar) { return (date.IsInRange(time) || FailLimits()) && Give(to, new Moment(Kind.DateTime, calendar) { Date = date, Time = time }); }

		bool GiveTime(int to, long time) { return Give(to, new Moment(Kind.Time, null) { Time = time }); }

		// The first count arguments as whole numbers; one that is missing is as in parts already, or else no number, which is an error.
		bool WholeArguments(int at, int n, double[] parts, int needed)
		{
			for (int k = 0; k < parts.Length; k++)
				if (k < needed ? !Whole(R.Argument(at, n, k), out parts[k]) : !WholeArgument(at, n, k, parts[k], out parts[k]))
					return false;

			return true;
		}

		static double[] TimeOf(double[] parts, int first)
		{
			var time = new double[6];
			Array.Copy(parts, first, time, 0, 6);
			return time;
		}

		// ---- PlainDate ----

		void SetupDate(JsObject temporal)
		{
			JsObject proto, all = Class(temporal, Kind.Date, 3, (r, at, n, to) =>
			{
				var parts = new double[3];
				IsoDate date;
				Calendar calendar;
				return WholeArguments(at, n, parts, 3) && CalendarArgument(at, n, 3, out calendar) && Regulate(parts[0], parts[1], parts[2], true, out date) && GiveDate(to, date, calendar);
			}, out proto);

			Shared(all, proto, Kind.Date, DateFrom, true);
			DateGetters(proto, Kind.Date);
			With(proto, Kind.Date, Field.Date);
			Method(proto, Kind.Date, "add", 1, (self, at, n, to) => AddToDate(self, at, n, to, false));
			Method(proto, Kind.Date, "subtract", 1, (self, at, n, to) => AddToDate(self, at, n, to, true));
			Differences(proto, Kind.Date, Unit.Year, Unit.Day, Unit.Day, Unit.Day);
			Method(proto, Kind.Date, "toPlainYearMonth", 0, (self, at, n, to) => Give(to, new Moment(Kind.YearMonth, self.Calendar) { Date = new IsoDate(self.Date.Year, self.Date.Month, 1) }));
			Method(proto, Kind.Date, "toPlainMonthDay", 0, (self, at, n, to) => Give(to, new Moment(Kind.MonthDay, self.Calendar) { Date = new IsoDate(LeapYear, self.Date.Month, self.Date.Day) }));
			Method(proto, Kind.Date, "toPlainDateTime", 0, (self, at, n, to) =>
			{
				long time = 0;
				return (R.Argument(at, n, 0).IsUndefined || ToTime(R.Argument(at, n, 0), Value.Undefined, out time)) && GiveDateTime(to, self.Date, time, self.Calendar);
			});
			Method(proto, Kind.Date, "toZonedDateTime", 1, (self, at, n, to) =>
			{
				Value given = R.Argument(at, n, 0), zoneLike = Value.Undefined, timeLike = Value.Undefined;
				Zone zone;
				long time;
				Wide epoch;

				if (given.HasProperties && !Get(given, "timeZone", out zoneLike) || !ToZone(zoneLike.IsUndefined ? given : zoneLike, out zone))
					return false;

				if (!zoneLike.IsUndefined && !Get(given, "plainTime", out timeLike))
					return false;

				if (timeLike.IsUndefined)
					return FirstOf(zone, self.Date, out epoch) && Give(to, InZone(epoch, zone, self.Calendar));

				if (!ToTime(timeLike, Value.Undefined, out time))
					return false;

				return (self.Date.IsInRange(time) || FailLimits()) && EpochOf(zone, self.Date, time, Disambiguation.Compatible, out epoch) && Give(to, InZone(epoch, zone, self.Calendar));
			});
		}

		bool DateFrom(Value v, Value options, out Moment made)
		{
			Moment m = MomentOf(v);
			IsoDate date;
			bool rejects;
			Calendar calendar;
			made = null;

			if (m != null && m.Kind <= Kind.Zoned && m.Kind != Kind.YearMonth && m.Kind != Kind.MonthDay)
			{
				made = m.Kind == Kind.Date ? m : new Moment(Kind.Date, m.Calendar) { Date = m.Date };
				return OverflowOption(options, out rejects);
			}

			if (v.HasProperties)
			{
				Fields f;

				if (!CalendarOf(v, out calendar) || !ReadFields(v, calendar, Field.Date, 0, false, out f) || !OverflowOption(options, out rejects) || !DateFrom(f, rejects, out date))
					return false;
			}
			else
			{
				IsoReader text;

				if (!Read(v, IsoReader.Goals.DateTime, "date", out text) || !CalendarIn(text, out calendar) || !OverflowOption(options, out rejects))
					return false;

				date = new IsoDate(text.Year, text.Month, text.Day);
			}

			made = new Moment(Kind.Date, calendar) { Date = date };
			return IsoDate.AreInRange(date.Days) || FailLimits();
		}

		bool AddToDate(Moment self, int at, int n, int to, bool subtracts)
		{
			DurationData d;
			bool rejects;
			IsoDate date;

			if (!ToDuration(R.Argument(at, n, 0), out d) || !OverflowOption(R.Argument(at, n, 1), out rejects))
				return false;

			Span s = SpanOf(subtracts ? d.Negated() : d, true);
			s.Days = (long)s.Time.Divide(NsPerDay, out _).Low;
			return Add(self.Date, ref s, rejects, out date) && GiveDate(to, date, self.Calendar);
		}

		// ---- PlainDateTime ----

		void SetupDateTime(JsObject temporal)
		{
			JsObject proto, all = Class(temporal, Kind.DateTime, 3, (r, at, n, to) =>
			{
				var parts = new double[9];
				IsoDate date;
				Calendar calendar;
				long time;
				return WholeArguments(at, n, parts, 3) && CalendarArgument(at, n, 9, out calendar) && Regulate(parts[0], parts[1], parts[2], true, out date) && Regulate(TimeOf(parts, 3), true, out time) && GiveDateTime(to, date, time, calendar);
			}, out proto);

			Shared(all, proto, Kind.DateTime, DateTimeFrom, true);
			DateGetters(proto, Kind.DateTime);
			TimeGetters(proto, Kind.DateTime);
			With(proto, Kind.DateTime, Field.Date | Field.Time);
			Method(proto, Kind.DateTime, "add", 1, (self, at, n, to) => AddToDateTime(self, at, n, to, false));
			Method(proto, Kind.DateTime, "subtract", 1, (self, at, n, to) => AddToDateTime(self, at, n, to, true));
			Differences(proto, Kind.DateTime, Unit.Year, Unit.Nano, Unit.Nano, Unit.Day);
			Method(proto, Kind.DateTime, "round", 1, (self, at, n, to) =>
			{
				Settings how;
				return RoundOptions(at, n, true, out how) && RoundLocal(self, ref how, out IsoDate date, out long time) && GiveDateTime(to, date, time, self.Calendar);
			});
			Method(proto, Kind.DateTime, "withPlainTime", 0, (self, at, n, to) =>
			{
				long time = 0;
				return (R.Argument(at, n, 0).IsUndefined || ToTime(R.Argument(at, n, 0), Value.Undefined, out time)) && GiveDateTime(to, self.Date, time, self.Calendar);
			});
			Method(proto, Kind.DateTime, "toZonedDateTime", 1, (self, at, n, to) =>
			{
				Zone zone;
				int how;
				Wide epoch;
				Value options = R.Argument(at, n, 1);
				return ToZone(R.Argument(at, n, 0), out zone) && Options(options) && Option(options, "disambiguation", s_Disambiguation, 0, out how)
					&& EpochOf(zone, self.Date, self.Time, (Disambiguation)how, out epoch) && Give(to, InZone(epoch, zone, self.Calendar));
			});
			Method(proto, Kind.DateTime, "toPlainDate", 0, (self, at, n, to) => GiveDate(to, self.Date, self.Calendar));
			Method(proto, Kind.DateTime, "toPlainTime", 0, (self, at, n, to) => GiveTime(to, self.Time));
		}

		bool DateTimeFrom(Value v, Value options, out Moment made)
		{
			Moment m = MomentOf(v);
			IsoDate date;
			long time;
			bool rejects;
			Calendar calendar;
			made = null;

			if (m != null && m.Kind <= Kind.Zoned && m.Kind != Kind.YearMonth && m.Kind != Kind.MonthDay)
			{
				if (!OverflowOption(options, out rejects))
					return false;

				date = m.Date;
				time = m.Time;
				calendar = m.Calendar;
			}
			else if (v.HasProperties)
			{
				Fields f;

				if (!CalendarOf(v, out calendar) || !ReadFields(v, calendar, Field.Date | Field.Time, 0, false, out f) || !OverflowOption(options, out rejects) || !DateFrom(f, rejects, out date) || !Regulate(f.Time, rejects, out time))
					return false;
			}
			else
			{
				IsoReader text;

				if (!Read(v, IsoReader.Goals.DateTime, "date and time", out text) || !CalendarIn(text, out calendar) || !OverflowOption(options, out rejects))
					return false;

				date = new IsoDate(text.Year, text.Month, text.Day);
				time = text.Time;
			}

			made = new Moment(Kind.DateTime, calendar) { Date = date, Time = time };
			return date.IsInRange(time) || FailLimits();
		}

		bool AddToDateTime(Moment self, int at, int n, int to, bool subtracts)
		{
			DurationData d;
			bool rejects;
			IsoDate date;
			Wide rest;

			if (!ToDuration(R.Argument(at, n, 0), out d) || !OverflowOption(R.Argument(at, n, 1), out rejects))
				return false;

			Span s = SpanOf(subtracts ? d.Negated() : d, true);
			s.Days = (long)(s.Time + self.Time).DivideDown(NsPerDay, out rest).Low;
			return Add(self.Date, ref s, rejects, out date) && GiveDateTime(to, date, (long)rest.Low, self.Calendar);
		}

		// RoundISODateTime.
		static bool RoundLocal(Moment m, ref Settings how, out IsoDate date, out long time)
		{
			time = RoundTime(m.Time, (long)how.Increment, how.Smallest, how.Mode);
			date = time >= NsPerDay ? m.Date.AddDays(1) : m.Date;
			time %= NsPerDay;
			return true;
		}

		// The argument of round for a time.
		bool RoundOptions(int at, int n, bool canBeDay, out Settings how)
		{
			Value options;
			how = new Settings();

			if (!OptionsOrUnit(R.Argument(at, n, 0), "smallestUnit", out options) || !IncrementOption(options, out how.Increment) || !ModeOption(options, Rounding.HalfExpand, out how.Mode)
				|| !UnitOption(options, "smallestUnit", out how.Smallest))
				return false;

			if (how.Smallest == Unit.Unset)
				return FailRange("smallestUnit is needed");

			return IsUnit(how.Smallest, "smallestUnit", canBeDay ? Unit.Day : Unit.Hour, Unit.Nano) && IsIncrement(how.Increment, how.Smallest == Unit.Day ? 1 : s_Increments[(int)how.Smallest], how.Smallest == Unit.Day);
		}

		// ---- PlainYearMonth ----

		void SetupYearMonth(JsObject temporal)
		{
			JsObject proto, all = Class(temporal, Kind.YearMonth, 2, (r, at, n, to) =>
			{
				double year, month, day;
				IsoDate date;
				Calendar calendar;
				return Whole(R.Argument(at, n, 0), out year) && Whole(R.Argument(at, n, 1), out month) && CalendarArgument(at, n, 2, out calendar) && WholeArgument(at, n, 3, 1, out day)
					&& Regulate(year, month, day, true, out date) && (IsMonthInRange(date) || FailLimits()) && Give(to, new Moment(Kind.YearMonth, calendar) { Date = date });
			}, out proto);

			Shared(all, proto, Kind.YearMonth, YearMonthFrom, true);
			DateGetters(proto, Kind.YearMonth);
			With(proto, Kind.YearMonth, Field.YearMonth);
			Method(proto, Kind.YearMonth, "add", 1, (self, at, n, to) => AddToYearMonth(self, at, n, to, false));
			Method(proto, Kind.YearMonth, "subtract", 1, (self, at, n, to) => AddToYearMonth(self, at, n, to, true));
			Differences(proto, Kind.YearMonth, Unit.Year, Unit.Month, Unit.Month, Unit.Year);
			Method(proto, Kind.YearMonth, "toPlainDate", 1, (self, at, n, to) => ToDate(self, Field.Year | Field.MonthCode, Field.Day, at, n, to));
		}

		// With the day or the year that an object gives.
		bool ToDate(Moment self, Field has, Field wanted, int at, int n, int to)
		{
			Value v = R.Argument(at, n, 0);
			Fields all = FieldsOf(self, has), more;
			IsoDate date;

			if (!v.HasProperties)
				return R.FailType("An object with the " + (wanted == Field.Day ? "day" : "year") + " is needed");

			if (!ReadFields(v, self.Calendar, wanted, 0, false, out more))
				return false;

			Merge(all, more);
			return DateFrom(all, false, out date) && GiveDate(to, date, self.Calendar);
		}

		bool YearMonthFrom(Value v, Value options, out Moment made)
		{
			Moment m = MomentOf(v, Kind.YearMonth);
			IsoDate date;
			bool rejects;
			Calendar calendar;
			made = m;

			if (m != null)
				return OverflowOption(options, out rejects);

			if (v.HasProperties)
			{
				Fields f;

				if (!CalendarOf(v, out calendar) || !ReadFields(v, calendar, Field.YearMonth, 0, false, out f) || !OverflowOption(options, out rejects) || !YearMonthFrom(f, rejects, out date))
					return false;
			}
			else
			{
				IsoReader text;

				if (!Read(v, IsoReader.Goals.YearMonth, "year and month", out text) || !CalendarIn(text, out calendar) || !OverflowOption(options, out rejects))
					return false;

				date = new IsoDate(text.Year, text.Month, 1);
			}

			made = new Moment(Kind.YearMonth, calendar) { Date = date };
			return IsMonthInRange(date) || FailLimits();
		}

		bool AddToYearMonth(Moment self, int at, int n, int to, bool subtracts)
		{
			DurationData d;
			bool rejects;
			IsoDate date = new IsoDate(self.Date.Year, self.Date.Month, 1);

			if (!ToDuration(R.Argument(at, n, 0), out d) || !OverflowOption(R.Argument(at, n, 1), out rejects))
				return false;

			if (d.Largest > Unit.Month && d.Sign != 0)
				return FailRange("Only years and months can be added to a PlainYearMonth");

			Span s = SpanOf(subtracts ? d.Negated() : d, false);

			if (s.Weeks != 0 || s.Days != 0 || s.Time.Sign != 0)
				return FailRange("Only years and months can be added to a PlainYearMonth");

			return (IsoDate.AreInRange(date.Days) || FailLimits()) && Add(date, ref s, rejects, out date) && Give(to, new Moment(Kind.YearMonth, self.Calendar) { Date = date });
		}

		// ---- PlainMonthDay ----

		void SetupMonthDay(JsObject temporal)
		{
			JsObject proto, all = Class(temporal, Kind.MonthDay, 2, (r, at, n, to) =>
			{
				double month, day, year;
				IsoDate date;
				Calendar calendar;
				return Whole(R.Argument(at, n, 0), out month) && Whole(R.Argument(at, n, 1), out day) && CalendarArgument(at, n, 2, out calendar) && WholeArgument(at, n, 3, LeapYear, out year)
					&& Regulate(year, month, day, true, out date) && (IsoDate.AreInRange(date.Days) || FailLimits()) && Give(to, new Moment(Kind.MonthDay, calendar) { Date = date });
			}, out proto);

			Shared(all, proto, Kind.MonthDay, MonthDayFrom, false);
			DateGetters(proto, Kind.MonthDay);
			With(proto, Kind.MonthDay, Field.Date);
			Method(proto, Kind.MonthDay, "toPlainDate", 1, (self, at, n, to) => ToDate(self, Field.Day | Field.MonthCode, Field.Year, at, n, to));
		}

		bool MonthDayFrom(Value v, Value options, out Moment made)
		{
			Moment m = MomentOf(v, Kind.MonthDay);
			IsoDate date;
			bool rejects;
			Calendar calendar;
			made = m;

			if (m != null)
				return OverflowOption(options, out rejects);

			if (v.HasProperties)
			{
				Fields f;

				if (!CalendarOf(v, out calendar) || !ReadFields(v, calendar, Field.Date, 0, false, out f) || !OverflowOption(options, out rejects) || !MonthDayFrom(f, rejects, out date))
					return false;
			}
			else
			{
				IsoReader text;

				if (!Read(v, IsoReader.Goals.MonthDay, "month and day", out text) || !CalendarIn(text, out calendar) || !OverflowOption(options, out rejects))
					return false;

				if (!calendar.IsIso && !IsoDate.AreInRange(new IsoDate(text.Year, text.Month, text.Day).Days))
					return FailLimits();

				date = new IsoDate(LeapYear, text.Month, text.Day);
			}

			made = new Moment(Kind.MonthDay, calendar) { Date = date };
			return true;
		}

		// ---- what most kinds have ----

		delegate bool Reader(Value v, Value options, out Moment made);

		// from, compare, equals, withCalendar and the texts.
		void Shared(JsObject all, JsObject proto, Kind kind, Reader from, bool hasOrder)
		{
			R.Method(all, "from", 1, (r, at, n, to) => { Moment m; return from(r.Argument(at, n, 0), r.Argument(at, n, 1), out m) && Give(to, m); });

			if (hasOrder)
				R.Method(all, "compare", 2, (r, at, n, to) =>
				{
					Moment one, two;
					return from(r.Argument(at, n, 0), Value.Undefined, out one) && from(r.Argument(at, n, 1), Value.Undefined, out two) && r.Return(to, (double)Order(one, two));
				});

			Method(proto, kind, "equals", 1, (self, at, n, to) =>
			{
				Moment other;
				return from(R.Argument(at, n, 0), Value.Undefined, out other) && R.Return(to, Order(self, other) == 0 && self.Calendar == other.Calendar && (self.Zone == null || self.Zone.Primary == other.Zone.Primary));
			});

			if (kind != Kind.YearMonth && kind != Kind.MonthDay && kind <= Kind.Zoned)
				Method(proto, kind, "withCalendar", 1, (self, at, n, to) =>
				{
					Calendar calendar;
					return ToCalendar(R.Argument(at, n, 0), out calendar) && Give(to, new Moment(kind, calendar) { Date = self.Date, Time = self.Time, Epoch = self.Epoch, Zone = self.Zone, Offset = self.Offset });
				});

			Method(proto, kind, "toString", 0, (self, at, n, to) => ToText(self, R.Argument(at, n, 0), to));
			Method(proto, kind, "toJSON", 0, (self, at, n, to) => ToText(self, Value.Undefined, to));
			Method(proto, kind, "toLocaleString", 0, (self, at, n, to) => ToText(self, Value.Undefined, to));
		}

		static int Order(Moment a, Moment b)
		{
			if (a.Kind == Kind.Zoned || a.Kind == Kind.Instant)
				return a.Epoch.CompareTo(b.Epoch);

			int order = a.Date.CompareTo(b.Date);
			return order != 0 ? order : a.Time.CompareTo(b.Time);
		}

		void With(JsObject proto, Kind kind, Field fields)
		{
			Method(proto, kind, "with", 1, (self, at, n, to) =>
			{
				Value v = R.Argument(at, n, 0), options = R.Argument(at, n, 1);
				Fields all = FieldsOf(self, (kind == Kind.MonthDay ? fields & ~Field.Year : fields) & ~Field.Month), changes;
				bool rejects;
				IsoDate date;
				long time;

				if (!IsPartial(v) || !ReadFields(v, self.Calendar, fields, 0, true, out changes))
					return false;

				Merge(all, changes);

				if (!OverflowOption(options, out rejects))
					return false;

				switch (kind)
				{
					case Kind.Date: return DateFrom(all, rejects, out date) && GiveDate(to, date, self.Calendar);
					case Kind.DateTime: return DateFrom(all, rejects, out date) && Regulate(all.Time, rejects, out time) && GiveDateTime(to, date, time, self.Calendar);
					case Kind.YearMonth: return YearMonthFrom(all, rejects, out date) && Give(to, new Moment(kind, self.Calendar) { Date = date });
					default: return MonthDayFrom(all, rejects, out date) && Give(to, new Moment(kind, self.Calendar) { Date = date });
				}
			});
		}

		bool IsSameCalendar(Moment a, Moment b)
		{
			return a.Calendar == b.Calendar || FailRange("The calendars " + a.Calendar.Id + " and " + b.Calendar.Id + " have no difference in common: use withCalendar");
		}

		// until and since, with units from first to last, where smallest is the one without an option, and least the largest one then at least.
		void Differences(JsObject proto, Kind kind, Unit first, Unit last, Unit smallest, Unit least)
		{
			foreach (bool one in new[] { false, true })
			{
				bool isSince = one;
				Method(proto, kind, isSince ? "since" : "until", 1, (self, at, n, to) =>
				{
					Moment other;
					Settings how;
					Span s;
					Value v = R.Argument(at, n, 0);

					if (!(kind == Kind.Date ? DateFrom(v, Value.Undefined, out other) : kind == Kind.DateTime ? DateTimeFrom(v, Value.Undefined, out other) : YearMonthFrom(v, Value.Undefined, out other)) || !IsSameCalendar(self, other)
						|| !DifferenceOptions(R.Argument(at, n, 1), first, last, smallest, least, isSince, out how))
						return false;

					IsoDate date = self.Date, end = other.Date;

					if (kind == Kind.YearMonth && date.CompareTo(end) != 0)
					{
						date = new IsoDate(date.Year, date.Month, 1);
						end = new IsoDate(end.Year, end.Month, 1);

						if (!IsoDate.AreInRange(date.Days) || !IsoDate.AreInRange(end.Days))
							return FailLimits();
					}

					if (kind == Kind.DateTime)
						return Difference(date, self.Time, end, other.Time, ref how, out s) && Give(to, ref s, how.Largest, isSince);

					s = Until(date, end, how.Largest);

					if (date.CompareTo(end) != 0 && (how.Smallest != smallest || how.Increment != 1))
					{
						var o = new Stretch { Start = date.At(0), End = end.At(0), Date = date };

						if (!Round(ref s, ref o, ref how))
							return false;
					}

					return Give(to, ref s, Unit.Day, isSince);
				});
			}
		}

		// ---- to text ----

		// The options of a text with a time: the digits behind the seconds, and the nanoseconds to round to.
		bool PrecisionOptions(Value options, out int digits, out long step, out Rounding mode)
		{
			Unit unit;
			step = 0;
			mode = Rounding.Trunc;

			if (!DigitsOption(options, out digits) || !ModeOption(options, Rounding.Trunc, out mode) || !UnitOption(options, "smallestUnit", out unit) || !IsUnit(unit, "smallestUnit", Unit.Minute, Unit.Nano))
				return false;

			step = Precision(unit, ref digits);
			return true;
		}

		static void PutDate(Span<char> text, ref int at, IsoDate date, bool hasYear, bool hasDay)
		{
			if (hasYear)
			{
				if (date.Year < 0 || date.Year > 9999)
					text[at++] = date.Year < 0 ? '-' : '+';

				Put(text, ref at, Math.Abs(date.Year), date.Year < 0 || date.Year > 9999 ? 6 : 4);
				text[at++] = '-';
			}

			Put(text, ref at, date.Month, 2);

			if (hasDay)
			{
				text[at++] = '-';
				Put(text, ref at, date.Day, 2);
			}
		}

		// 2024-12-24T12:30:05.123 and what comes behind it.
		string DateTimeText(IsoDate date, long time, int digits, string more)
		{
			Span<char> text = stackalloc char[48];
			int at = 0;
			PutDate(text, ref at, date, true, true);
			text[at++] = 'T';
			PutTime(text, ref at, time, digits);
			return Text(text.Slice(0, at)) + more;
		}

		bool ToText(Moment m, Value options, int to)
		{
			string calendar;
			int digits;
			long step;
			Rounding mode;

			if (!Options(options))
				return false;

			if (m.Kind == Kind.Zoned)
				return ZonedText(m, options, to);

			if (m.Kind == Kind.Instant)
				return InstantText(m, options, to);

			if (!CalendarNameOption(options, m.Calendar, out calendar))
				return false;

			if (m.Kind == Kind.DateTime)
			{
				if (!PrecisionOptions(options, out digits, out step, out mode))
					return false;

				long time = Round(m.Time, step, mode);
				IsoDate date = time >= NsPerDay ? m.Date.AddDays(1) : m.Date;
				time %= NsPerDay;
				return (date.IsInRange(time) || FailLimits()) && R.Return(to, DateTimeText(date, time, digits, calendar));
			}

			Span<char> text = stackalloc char[16];
			int at = 0;
			bool isWhole = calendar.Length > 0 || !m.Calendar.IsIso;
			PutDate(text, ref at, m.Date, m.Kind != Kind.MonthDay || isWhole, m.Kind != Kind.YearMonth || isWhole);
			return R.Return(to, Text(text.Slice(0, at)) + calendar);
		}
	}
}
