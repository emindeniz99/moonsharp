namespace JsEngine
{
	// Differences between two dates or times, rounded: what a year or a day is depends on where one starts.
	sealed partial class TemporalLibrary
	{
		// The options of until, since and round.
		struct Settings
		{
			public Unit Largest, Smallest;
			public Rounding Mode;
			public double Increment;

			public bool IsExact { get { return Smallest == Unit.Nano && Increment == 1; } }
			public Wide Step { get { return (Wide)s_Lengths[(int)Smallest] * (long)Increment; } }
		}

		// GetDifferenceSettings. The units have to be from first to last; for is what the smallest one is without an option, and least the largest one then at least.
		bool DifferenceOptions(Value options, Unit first, Unit last, Unit smallest, Unit least, bool isSince, out Settings how)
		{
			how = new Settings();

			if (!Options(options) || !UnitOption(options, "largestUnit", out how.Largest) || !IncrementOption(options, out how.Increment) || !ModeOption(options, Rounding.Trunc, out how.Mode)
				|| !UnitOption(options, "smallestUnit", out how.Smallest))
				return false;

			if (how.Largest != Unit.Auto && !IsUnit(how.Largest, "largestUnit", first, last) || !IsUnit(how.Smallest, "smallestUnit", first, last))
				return false;

			if (how.Smallest == Unit.Unset)
				how.Smallest = smallest;

			if (how.Largest >= Unit.Auto)
				how.Largest = least < how.Smallest ? least : how.Smallest;

			// What is taken away is rounded the other way.
			if (isSince)
				how.Mode = Negated(how.Mode);

			return AreUnits(ref how);
		}

		static Rounding Negated(Rounding mode)
		{
			switch (mode)
			{
				case Rounding.Ceil: return Rounding.Floor;
				case Rounding.Floor: return Rounding.Ceil;
				case Rounding.HalfCeil: return Rounding.HalfFloor;
				case Rounding.HalfFloor: return Rounding.HalfCeil;
				default: return mode;
			}
		}

		bool AreUnits(ref Settings how)
		{
			if (how.Largest > how.Smallest)
				return FailRange("largestUnit " + s_Units[(int)how.Largest] + " is smaller than smallestUnit " + s_Units[(int)how.Smallest]);

			return how.Smallest <= Unit.Day || IsIncrement(how.Increment, s_Increments[(int)how.Smallest], false);
		}

		// From where to where, for a calculation in calendar units: Zone is null for local times without one.
		struct Stretch
		{
			public Wide Start, End;
			public IsoDate Date; // of the start
			public long Time;
			public Zone Zone;
		}

		// Date and the time of the start as nanoseconds.
		bool At(ref Stretch o, IsoDate date, out Wide epoch)
		{
			epoch = date.At(o.Time);
			return o.Zone == null || EpochOf(o.Zone, date, o.Time, Disambiguation.Compatible, out epoch);
		}

		// Where a span of calendar units that starts there ends.
		bool Reach(ref Stretch o, ref Span s, out Wide epoch)
		{
			IsoDate date;
			epoch = Wide.Zero;
			return IsSpan(ref s) && Add(o.Date, ref s, false, out date) && At(ref o, date, out epoch);
		}

		// ComputeNudgeWindow: the two spans of whole steps around s, and where they end. first: the number of units in the smaller one.
		bool Window(int sign, ref Span s, ref Stretch o, Unit unit, long step, bool shifted, out long first, out Span less, out Span more, out Wide start, out Wide end)
		{
			less = new Span { Years = s.Years };
			end = Wide.Zero;

			if (unit >= Unit.Month) less.Months = s.Months;
			if (unit >= Unit.Week) less.Weeks = s.Weeks;
			if (unit >= Unit.Day) less.Days = s.Days;

			first = unit == Unit.Year ? s.Years : unit == Unit.Month ? s.Months : unit == Unit.Week ? s.Weeks + s.Days / 7 : s.Days;
			first = first / step * step + (shifted && unit <= Unit.Month ? sign * step : 0);
			more = less;
			SetUnit(ref less, unit, first);
			SetUnit(ref more, unit, first + sign * step);
			start = o.Start;
			// The text of the standard asks for first == 0. With a month and no week that is the wrong start, and test262 wants the right one (exact-multiple-of-larger-unit.js).
			return (less.DateSign == 0 || Reach(ref o, ref less, out start)) && Reach(ref o, ref more, out end);
		}

		static void SetUnit(ref Span s, Unit unit, long count)
		{
			switch (unit)
			{
				case Unit.Year: s.Years = count; break;
				case Unit.Month: s.Months = count; break;
				case Unit.Week: s.Weeks = count; break;
				default: s.Days = count; break;
			}
		}

		// NudgeToCalendarUnit: s becomes one of the spans around it, which ends at nudged. total: s as so many units.
		bool NudgeCalendar(int sign, ref Span s, ref Stretch o, Unit unit, long step, Rounding mode, out Wide nudged, out bool expanded, out double total)
		{
			long first;
			Span less, more;
			Wide start, end;
			nudged = Wide.Zero;
			total = 0;
			expanded = false;

			if (!Window(sign, ref s, ref o, unit, step, false, out first, out less, out more, out start, out end))
				return false;

			if (sign * o.End.CompareTo(start) < 0 || sign * o.End.CompareTo(end) > 0)
			{
				expanded = true;

				if (!Window(sign, ref s, ref o, unit, step, true, out first, out less, out more, out start, out end))
					return false;
			}

			Wide done = o.End - start, all = end - start;
			total = Wide.Quotient(all * first + done * (sign * step), all);
			bool isUp = done.CompareTo(all) == 0 || done.Sign != 0 && GoesUp(mode, sign < 0, done.Size.CompareTo((all - done).Size), (first / step & 1) != 0);
			expanded |= isUp;
			s = isUp ? more : less;
			nudged = isUp ? end : start;
			return true;
		}

		// NudgeToZonedTime: a rounded time that is longer than its day goes on in the next one.
		bool NudgeZoned(int sign, ref Span s, ref Stretch o, ref Settings how, out Wide nudged, out bool expanded)
		{
			IsoDate date;
			Wide start, end;
			var whole = new Span { Years = s.Years, Months = s.Months, Weeks = s.Weeks, Days = s.Days };
			nudged = Wide.Zero;
			expanded = false;

			if (!Add(o.Date, ref whole, false, out date) || !At(ref o, date, out start) || !At(ref o, date.AddDays(sign), out end))
				return false;

			Wide time = s.Time.Round(how.Step, how.Mode), beyond = time - (end - start);

			if (beyond.Sign != -sign)
			{
				expanded = true;
				s.Days += sign;
				time = beyond.Round(how.Step, how.Mode);
				start = end;
			}

			s.Time = time;
			nudged = start + time;
			return true;
		}

		// NudgeToDayOrTime.
		bool NudgeTime(ref Span s, ref Stretch o, ref Settings how, out Wide nudged, out bool expanded)
		{
			Wide left, time = s.Time + (Wide)s.Days * NsPerDay, rounded = time.Round(how.Step, how.Mode);
			Wide days = rounded.Divide(NsPerDay, out left), before = time.Divide(NsPerDay, out _);
			nudged = o.End + (rounded - time);
			expanded = (days - before).Sign == time.Sign;

			if (!IsTime(rounded))
				return false;

			s.Days = how.Largest <= Unit.Day ? (long)days.Low : 0;
			s.Time = how.Largest <= Unit.Day ? left : rounded;
			return true;
		}

		// BubbleRelativeDuration: twelve months that a rounding made are a year.
		bool Bubble(int sign, ref Span s, ref Stretch o, Wide nudged, Unit largest, Unit smallest)
		{
			for (Unit unit = smallest - 1; unit >= largest; unit--)
			{
				if (unit == Unit.Week && largest != Unit.Week)
					continue;

				var more = new Span { Years = s.Years };
				Wide end;

				if (unit >= Unit.Month) more.Months = s.Months;
				if (unit >= Unit.Week) more.Weeks = s.Weeks;

				SetUnit(ref more, unit, (unit == Unit.Year ? s.Years : unit == Unit.Month ? s.Months : s.Weeks) + sign);

				if (!Reach(ref o, ref more, out end))
					return false;

				if ((nudged - end).Sign == -sign)
					break;

				s = more;
			}

			return true;
		}

		// RoundRelativeDuration.
		bool Round(ref Span s, ref Stretch o, ref Settings how)
		{
			int sign = s.Sign < 0 ? -1 : 1;
			Wide nudged;
			bool expanded;

			if (how.Smallest < Unit.Day || o.Zone != null && how.Smallest == Unit.Day)
			{
				if (!NudgeCalendar(sign, ref s, ref o, how.Smallest, (long)how.Increment, how.Mode, out nudged, out expanded, out _))
					return false;
			}
			else if (!(o.Zone != null ? NudgeZoned(sign, ref s, ref o, ref how, out nudged, out expanded) : NudgeTime(ref s, ref o, ref how, out nudged, out expanded)))
				return false;

			return !expanded || how.Smallest == Unit.Week || Bubble(sign, ref s, ref o, nudged, how.Largest, how.Smallest < Unit.Day ? how.Smallest : Unit.Day);
		}

		// TotalRelativeDuration.
		bool Total(ref Span s, ref Stretch o, Unit unit, out double total)
		{
			if (unit < Unit.Day || o.Zone != null && unit == Unit.Day)
				return NudgeCalendar(s.Sign < 0 ? -1 : 1, ref s, ref o, unit, 1, Rounding.Trunc, out _, out _, out total);

			total = Wide.Quotient(s.Time + (Wide)s.Days * NsPerDay, s_Lengths[(int)unit]);
			return true;
		}

		// ---- local times ----

		// DifferenceISODateTime.
		static Span Difference(IsoDate date, long time, IsoDate other, long otherTime, Unit largest)
		{
			long left = otherTime - time;
			int sign = date.CompareTo(other);

			// The time goes the other way than the days: one day less.
			if (sign != 0 && System.Math.Sign(left) == sign)
			{
				other = other.AddDays(sign);
				left -= sign * NsPerDay;
			}

			Span s = Until(date, other, largest < Unit.Day ? largest : Unit.Day);
			s.Time = left;

			if (largest > Unit.Day)
			{
				s.Time += (Wide)s.Days * NsPerDay;
				s.Days = 0;
			}

			return s;
		}

		bool Between(IsoDate date, long time, IsoDate other, long otherTime, out Stretch o)
		{
			o = new Stretch { Start = date.At(time), End = other.At(otherTime), Date = date, Time = time };
			return date.IsInRange(time) && other.IsInRange(otherTime) || FailLimits();
		}

		// DifferencePlainDateTimeWithRounding.
		bool Difference(IsoDate date, long time, IsoDate other, long otherTime, ref Settings how, out Span s)
		{
			Stretch o;
			s = new Span();

			if (date.CompareTo(other) == 0 && time == otherTime)
				return true;

			if (!Between(date, time, other, otherTime, out o))
				return false;

			s = Difference(date, time, other, otherTime, how.Largest);
			return how.IsExact || Round(ref s, ref o, ref how);
		}

		// DifferencePlainDateTimeWithTotal.
		bool Total(IsoDate date, long time, IsoDate other, long otherTime, Unit unit, out double total)
		{
			Stretch o;
			total = 0;

			if (date.CompareTo(other) == 0 && time == otherTime)
				return true;

			if (!Between(date, time, other, otherTime, out o))
				return false;

			Span s = Difference(date, time, other, otherTime, unit);
			return Total(ref s, ref o, unit, out total);
		}

		// ---- in a zone ----

		// AddInstant.
		bool Add(Wide epoch, Wide time, out Wide sum)
		{
			sum = epoch + time;
			return IsEpoch(sum);
		}

		// AddZonedDateTime: days are those of the calendar, and the time is exact.
		bool Add(Wide epoch, Zone zone, ref Span s, bool rejects, out Wide sum)
		{
			sum = epoch;

			if (s.DateSign != 0)
			{
				long time;
				IsoDate date = LocalOf(zone, epoch, out time);

				if (!Add(date, ref s, rejects, out date))
					return false;

				if (!date.IsInRange(time))
					return FailLimits();

				if (!EpochOf(zone, date, time, Disambiguation.Compatible, out sum))
					return false;
			}

			return Add(sum, s.Time, out sum);
		}

		// DifferenceZonedDateTime.
		bool Difference(Wide start, Wide end, Zone zone, Unit largest, out Span s)
		{
			long time, endTime;
			IsoDate date = LocalOf(zone, start, out time), endDate = LocalOf(zone, end, out endTime), middle = endDate;
			Wide left = end - start, reached;
			int sign = -left.Sign; // the other way
			s = new Span { Time = left };

			if (date.CompareTo(endDate) == 0)
				return true;

			// So many whole days that the rest goes the same way. A clock that is changed can cost one more.
			for (int back = System.Math.Sign(endTime - time) == sign ? 1 : 0; ; back++)
			{
				middle = endDate.AddDays(back * sign);

				if (!EpochOf(zone, middle, time, Disambiguation.Compatible, out reached))
					return false;

				left = end - reached;

				if (left.Sign != sign || back == 2)
					break;
			}

			s = Until(date, middle, largest < Unit.Day ? largest : Unit.Day);
			s.Time = left;
			return true;
		}

		// DifferenceZonedDateTimeWithRounding.
		bool Difference(Wide start, Wide end, Zone zone, ref Settings how, out Span s)
		{
			if (how.Largest > Unit.Day)
			{
				s = new Span { Time = (end - start).Round(how.Step, how.Mode) };
				return true;
			}

			if (!Difference(start, end, zone, how.Largest, out s))
				return false;

			if (how.IsExact)
				return true;

			var o = new Stretch { Start = start, End = end, Zone = zone };
			o.Date = LocalOf(zone, start, out o.Time);
			return Round(ref s, ref o, ref how);
		}

		// DifferenceZonedDateTimeWithTotal.
		bool Total(Wide start, Wide end, Zone zone, Unit unit, out double total)
		{
			Span s;
			total = 0;

			if (unit > Unit.Day)
			{
				total = Wide.Quotient(end - start, s_Lengths[(int)unit]);
				return true;
			}

			if (!Difference(start, end, zone, unit, out s))
				return false;

			var o = new Stretch { Start = start, End = end, Zone = zone };
			o.Date = LocalOf(zone, start, out o.Time);
			return Total(ref s, ref o, unit, out total);
		}

		// ---- relativeTo ----

		// GetTemporalRelativeToOption: a date, a time in a zone, or null.
		bool RelativeOption(Value options, out Moment relative)
		{
			Value v;
			IsoDate date;
			long time;
			Calendar calendar;
			relative = null;

			if (options.IsUndefined)
				return true;

			if (!Get(options, "relativeTo", out v))
				return false;

			if (v.IsUndefined)
				return true;

			Moment m = MomentOf(v);

			if (m != null && m.Kind <= Kind.Zoned && m.Kind != Kind.YearMonth && m.Kind != Kind.MonthDay)
			{
				relative = m.Kind == Kind.DateTime ? new Moment(Kind.Date, m.Calendar) { Date = m.Date } : m;
				return true;
			}

			var how = new ZoneSettings { Offset = OffsetUse.Reject, Disambiguation = Disambiguation.Compatible };
			Zone zone;

			if (v.HasProperties)
			{
				Fields f;

				if (!CalendarOf(v, out calendar) || !ReadFields(v, calendar, Field.Date | Field.Time | Field.Offset | Field.Zone, 0, false, out f) || !DateFrom(f, false, out date) || !Regulate(f.Time, false, out time))
					return false;

				zone = f.Zone;
				how.HasOffset = (f.Has & Field.Offset) != 0;
				how.Nanoseconds = f.Offset;
			}
			else
			{
				IsoReader text;

				if (!Read(v, IsoReader.Goals.Zoned | IsoReader.Goals.DateTime, "relativeTo", out text) || !ZoneIn(text, out zone) || !CalendarIn(text, out calendar))
					return false;

				date = new IsoDate(text.Year, text.Month, text.Day);
				time = text.HasTime ? text.Time : StartOfDay;
				how.Set(text);
			}

			if (zone == null)
			{
				relative = new Moment(Kind.Date, calendar) { Date = date };
				return IsoDate.AreInRange(date.Days) || FailLimits();
			}

			Wide epoch;

			if (!Interpret(date, time, zone, ref how, out epoch))
				return false;

			relative = InZone(epoch, zone, calendar);
			return true;
		}
	}
}
