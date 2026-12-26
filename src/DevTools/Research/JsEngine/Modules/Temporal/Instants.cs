using System;

namespace JsEngine
{
	// Instant, ZonedDateTime and Now.
	sealed partial class TemporalLibrary
	{
		// ---- numbers of nanoseconds ----

		// A big integer of a script as nanoseconds since 1970, in the range.
		bool ToEpoch(Value v, out Wide epoch)
		{
			BigInt n;
			epoch = Wide.Zero;

			if (!R.BigInts.ToBigInt(v, out n))
				return false;

			// More than 74 bits are too many.
			epoch = n.Long != null || n.High > 1023 ? new Wide(1024, 0) : new Wide((long)n.High, n.Low);

			if (n.IsNegative)
				epoch = -epoch;

			return IsEpoch(epoch);
		}

		bool GiveEpoch(int to, Wide epoch)
		{
			Wide size = epoch.Size;
			R.Charge(BigInt.Bytes);
			return R.Return(to, Value.Of(Tag.BigInt, new BigInt((ulong)size.High, size.Low, epoch.Sign < 0)));
		}

		bool GiveInstant(int to, Wide epoch) { return IsEpoch(epoch) && Give(to, new Moment(Kind.Instant, null) { Epoch = epoch }); }

		void EpochGetters(JsObject proto, Kind kind)
		{
			Getter(proto, kind, "epochMilliseconds", (self, at, n, to) => R.Return(to, self.Epoch.DivideDown(1000000, out _).ToDouble()));
			Getter(proto, kind, "epochNanoseconds", (self, at, n, to) => GiveEpoch(to, self.Epoch));
		}

		// ---- Instant ----

		void SetupInstant(JsObject temporal)
		{
			JsObject proto, all = Class(temporal, Kind.Instant, 1, (r, at, n, to) => { Wide epoch; return ToEpoch(r.Argument(at, n, 0), out epoch) && GiveInstant(to, epoch); }, out proto);
			Shared(all, proto, Kind.Instant, InstantFrom, true);
			EpochGetters(proto, Kind.Instant);
			R.Method(all, "fromEpochNanoseconds", 1, (r, at, n, to) => { Wide epoch; return ToEpoch(r.Argument(at, n, 0), out epoch) && GiveInstant(to, epoch); });
			R.Method(all, "fromEpochMilliseconds", 1, (r, at, n, to) => { double d; return Integral(r.Argument(at, n, 0), out d) && GiveMilliseconds(to, d); });
			Method(proto, Kind.Instant, "add", 1, (self, at, n, to) => AddToInstant(self, at, n, to, false));
			Method(proto, Kind.Instant, "subtract", 1, (self, at, n, to) => AddToInstant(self, at, n, to, true));

			foreach (bool one in new[] { false, true })
			{
				bool isSince = one;
				Method(proto, Kind.Instant, isSince ? "since" : "until", 1, (self, at, n, to) =>
				{
					Moment other;
					Settings how;

					if (!InstantFrom(R.Argument(at, n, 0), Value.Undefined, out other) || !DifferenceOptions(R.Argument(at, n, 1), Unit.Hour, Unit.Nano, Unit.Nano, Unit.Second, isSince, out how))
						return false;

					var s = new Span { Time = (other.Epoch - self.Epoch).Round(how.Step, how.Mode) };
					return Give(to, ref s, how.Largest, isSince);
				});
			}

			Method(proto, Kind.Instant, "round", 1, (self, at, n, to) =>
			{
				Value options;
				var how = new Settings();

				if (!OptionsOrUnit(R.Argument(at, n, 0), "smallestUnit", out options) || !IncrementOption(options, out how.Increment) || !ModeOption(options, Rounding.HalfExpand, out how.Mode)
					|| !UnitOption(options, "smallestUnit", out how.Smallest))
					return false;

				if (how.Smallest == Unit.Unset)
					return FailRange("smallestUnit is needed");

				if (!IsUnit(how.Smallest, "smallestUnit", Unit.Hour, Unit.Nano) || !IsIncrement(how.Increment, NsPerDay / s_Lengths[(int)how.Smallest], true))
					return false;

				return GiveInstant(to, self.Epoch.Round(how.Step, how.Mode, true));
			});
			Method(proto, Kind.Instant, "toZonedDateTimeISO", 1, (self, at, n, to) => { Zone zone; return ToZone(R.Argument(at, n, 0), out zone) && Give(to, InZone(self.Epoch, zone, Calendar.Iso)); });

			// The bridge from the older dates.
			Value date = R.Global.Slot(R.Global.Shape.Find(R.NameOf("Date", true)));
			JsObject properties = R.PropertiesOf((JsFunction)date.Object);
			var dates = (JsObject)properties.Slot(properties.Shape.Find(R.NameOf("prototype", true))).Object;
			R.Method(dates, "toTemporalInstant", 0, (r, at, n, to) =>
			{
				Runtime.DateData d;
				return r.ThisDate(at, out d) && (!double.IsNaN(d.Time) || FailRange("Invalid time value")) && GiveMilliseconds(to, d.Time);
			});
		}

		bool GiveMilliseconds(int to, double milliseconds) { return Math.Abs(milliseconds) <= 8.64e15 ? GiveInstant(to, (Wide)(long)milliseconds * 1000000) : IsEpoch(new Wide(1024, 0)); }

		// ToTemporalInstant. An object becomes a text, so that others can stand for an instant.
		bool InstantFrom(Value v, Value options, out Moment made)
		{
			Moment m = MomentOf(v);
			IsoReader text;
			Value simple;
			made = null;

			if (m != null && (m.Kind == Kind.Instant || m.Kind == Kind.Zoned))
			{
				made = m.Kind == Kind.Instant ? m : new Moment(Kind.Instant, null) { Epoch = m.Epoch };
				return true;
			}

			if (!R.ToPrimitive(ref v, true, out simple) || !Read(simple, IsoReader.Goals.Instant, "time with Z or an offset", out text))
				return false;

			made = new Moment(Kind.Instant, null) { Epoch = new IsoDate(text.Year, text.Month, text.Day).At(text.Time) - text.Offset };
			return IsEpoch(made.Epoch);
		}

		bool AddToInstant(Moment self, int at, int n, int to, bool subtracts)
		{
			DurationData d;

			if (!ToDuration(R.Argument(at, n, 0), out d))
				return false;

			if (d.Largest <= Unit.Day)
				return FailRange("Only hours and smaller units can be added to an Instant: a day has another length in each zone");

			Wide time = TimeOf(d.Parts, false);
			return GiveInstant(to, self.Epoch + (subtracts ? -time : time));
		}

		// TemporalInstantToString, with the options of toString.
		bool InstantText(Moment m, Value options, int to)
		{
			int digits;
			long step, time;
			Rounding mode;
			Value v = Value.Undefined;
			Zone zone = null;

			// The time zone is read before the unit is judged.
			Unit unit;

			if (!DigitsOption(options, out digits) || !ModeOption(options, Rounding.Trunc, out mode) || !UnitOption(options, "smallestUnit", out unit) || !options.IsUndefined && !Get(options, "timeZone", out v)
				|| !IsUnit(unit, "smallestUnit", Unit.Minute, Unit.Nano) || !v.IsUndefined && !ToZone(v, out zone))
				return false;

			step = Precision(unit, ref digits);
			Wide epoch = m.Epoch.Round(step, mode, true);

			if (!IsEpoch(epoch))
				return false;

			IsoDate date = LocalOf(zone ?? m_Utc, epoch, out time);
			return R.Return(to, DateTimeText(date, time, digits, zone == null ? "Z" : RoundedOffsetText(zone.OffsetAt(epoch))));
		}

		// ---- ZonedDateTime ----

		void SetupZoned(JsObject temporal)
		{
			JsObject proto, all = Class(temporal, Kind.Zoned, 2, (r, at, n, to) =>
			{
				Wide epoch;
				Zone zone;
				Calendar calendar;
				Value name = r.Argument(at, n, 1);

				if (!ToEpoch(r.Argument(at, n, 0), out epoch))
					return false;

				if (!name.IsText)
					return r.FailType("The time zone must be a text");

				string s = Rope.TextOf(name.Object);
				return r.Work(s.Length) && (new IsoReader(s).ReadZoneAlone() || FailZone(s)) && FindZone(s, out zone) && CalendarArgument(at, n, 2, out calendar) && Give(to, InZone(epoch, zone, calendar));
			}, out proto);

			Shared(all, proto, Kind.Zoned, ZonedFrom, true);
			EpochGetters(proto, Kind.Zoned);
			DateGetters(proto, Kind.Zoned);
			TimeGetters(proto, Kind.Zoned);
			Getter(proto, Kind.Zoned, "timeZoneId", (self, at, n, to) => R.Return(to, self.Zone.Id));
			Getter(proto, Kind.Zoned, "offset", (self, at, n, to) => R.Return(to, OffsetText(self.Offset)));
			Getter(proto, Kind.Zoned, "offsetNanoseconds", (self, at, n, to) => R.Return(to, (double)self.Offset));
			Getter(proto, Kind.Zoned, "hoursInDay", (self, at, n, to) =>
			{
				Wide start, end;
				return FirstOf(self.Zone, self.Date, out start) && FirstOf(self.Zone, self.Date.AddDays(1), out end) && R.Return(to, Wide.Quotient(end - start, s_Lengths[(int)Unit.Hour]));
			});
			Method(proto, Kind.Zoned, "with", 1, WithZoned);
			Method(proto, Kind.Zoned, "withPlainTime", 0, (self, at, n, to) =>
			{
				long time;
				Wide epoch;

				if (R.Argument(at, n, 0).IsUndefined)
					return FirstOf(self.Zone, self.Date, out epoch) && Give(to, InZone(epoch, self.Zone, self.Calendar));

				return ToTime(R.Argument(at, n, 0), Value.Undefined, out time) && EpochOf(self.Zone, self.Date, time, Disambiguation.Compatible, out epoch) && Give(to, InZone(epoch, self.Zone, self.Calendar));
			});
			Method(proto, Kind.Zoned, "withTimeZone", 1, (self, at, n, to) => { Zone zone; return ToZone(R.Argument(at, n, 0), out zone) && Give(to, InZone(self.Epoch, zone, self.Calendar)); });
			Method(proto, Kind.Zoned, "add", 1, (self, at, n, to) => AddToZoned(self, at, n, to, false));
			Method(proto, Kind.Zoned, "subtract", 1, (self, at, n, to) => AddToZoned(self, at, n, to, true));
			ZonedDifferences(proto);
			Method(proto, Kind.Zoned, "round", 1, RoundZoned);
			Method(proto, Kind.Zoned, "startOfDay", 0, (self, at, n, to) => { Wide epoch; return FirstOf(self.Zone, self.Date, out epoch) && Give(to, InZone(epoch, self.Zone, self.Calendar)); });
			Method(proto, Kind.Zoned, "getTimeZoneTransition", 1, (self, at, n, to) =>
			{
				Value options;
				int which;
				Wide found;

				if (!OptionsOrUnit(R.Argument(at, n, 0), "direction", out options) || !Option(options, "direction", s_Directions, -1, out which))
					return false;

				if (which < 0)
					return FailRange("direction is needed: next or previous");

				// It can be a search through two hundred years.
				if (!R.Work(5000))
					return false;

				return self.Zone.FindChange(self.Epoch, which == 0, out found) && IsoDate.IsEpoch(found) ? Give(to, InZone(found, self.Zone, self.Calendar)) : R.Return(to, Value.Null);
			});
			Method(proto, Kind.Zoned, "toInstant", 0, (self, at, n, to) => GiveInstant(to, self.Epoch));
			Method(proto, Kind.Zoned, "toPlainDate", 0, (self, at, n, to) => GiveDate(to, self.Date, self.Calendar));
			Method(proto, Kind.Zoned, "toPlainTime", 0, (self, at, n, to) => GiveTime(to, self.Time));
			Method(proto, Kind.Zoned, "toPlainDateTime", 0, (self, at, n, to) => GiveDateTime(to, self.Date, self.Time, self.Calendar));
		}

		static readonly string[] s_Directions = { "next", "previous" };
		static readonly string[] s_ShowOffset = { "auto", "never" }, s_ShowZone = { "auto", "never", "critical" };

		bool ZonedFrom(Value v, Value options, out Moment made)
		{
			ZoneSettings how;
			bool rejects;
			Zone zone;
			IsoDate date;
			long time;
			Wide epoch;
			Calendar calendar;
			made = MomentOf(v, Kind.Zoned);

			if (made != null)
				return ZoneOptions(options, OffsetUse.Reject, out how, out rejects);

			if (v.HasProperties)
			{
				Fields f;

				if (!CalendarOf(v, out calendar) || !ReadFields(v, calendar, Field.Date | Field.Time | Field.Offset | Field.Zone, Field.Zone, false, out f) || !ZoneOptions(options, OffsetUse.Reject, out how, out rejects)
					|| !DateFrom(f, rejects, out date) || !Regulate(f.Time, rejects, out time))
					return false;

				zone = f.Zone;
				how.HasOffset = (f.Has & Field.Offset) != 0;
				how.Nanoseconds = f.Offset;
			}
			else
			{
				IsoReader text;

				if (!Read(v, IsoReader.Goals.Zoned, "time with a time zone in brackets", out text) || !ZoneIn(text, out zone) || !CalendarIn(text, out calendar)
					|| !ZoneOptions(options, OffsetUse.Reject, out how, out rejects))
					return false;

				date = new IsoDate(text.Year, text.Month, text.Day);
				time = text.HasTime ? text.Time : StartOfDay;
				how.Set(text);
			}

			if (!Interpret(date, time, zone, ref how, out epoch))
				return false;

			made = InZone(epoch, zone, calendar);
			return true;
		}

		bool WithZoned(Moment self, int at, int n, int to)
		{
			Value v = R.Argument(at, n, 0);
			Fields all = FieldsOf(self, Field.Year | Field.MonthCode | Field.Day | Field.Time | Field.Offset), changes;
			ZoneSettings how;
			bool rejects;
			IsoDate date;
			long time;
			Wide epoch;

			if (!IsPartial(v) || !ReadFields(v, self.Calendar, Field.Date | Field.Time | Field.Offset, 0, true, out changes))
				return false;

			Merge(all, changes);

			if (!ZoneOptions(R.Argument(at, n, 1), OffsetUse.Prefer, out how, out rejects) || !DateFrom(all, rejects, out date) || !Regulate(all.Time, rejects, out time))
				return false;

			how.HasOffset = true;
			how.Nanoseconds = all.Offset;
			return Interpret(date, time, self.Zone, ref how, out epoch) && Give(to, InZone(epoch, self.Zone, self.Calendar));
		}

		bool AddToZoned(Moment self, int at, int n, int to, bool subtracts)
		{
			DurationData d;
			bool rejects;
			Wide epoch;

			if (!ToDuration(R.Argument(at, n, 0), out d) || !OverflowOption(R.Argument(at, n, 1), out rejects))
				return false;

			Span s = SpanOf(subtracts ? d.Negated() : d, false);
			return Add(self.Epoch, self.Zone, ref s, rejects, out epoch) && Give(to, InZone(epoch, self.Zone, self.Calendar));
		}

		void ZonedDifferences(JsObject proto)
		{
			foreach (bool one in new[] { false, true })
			{
				bool isSince = one;
				Method(proto, Kind.Zoned, isSince ? "since" : "until", 1, (self, at, n, to) =>
				{
					Moment other;
					Settings how;
					var s = new Span();

					if (!ZonedFrom(R.Argument(at, n, 0), Value.Undefined, out other) || !IsSameCalendar(self, other) || !DifferenceOptions(R.Argument(at, n, 1), Unit.Year, Unit.Nano, Unit.Nano, Unit.Hour, isSince, out how))
						return false;

					if (how.Largest <= Unit.Day && self.Zone.Primary != other.Zone.Primary)
						return FailRange("In two time zones a day has two lengths: use a largestUnit of hours or less, or withTimeZone");

					if (self.Epoch.CompareTo(other.Epoch) != 0 && !Difference(self.Epoch, other.Epoch, self.Zone, ref how, out s))
						return false;

					return Give(to, ref s, how.Largest <= Unit.Day ? Unit.Hour : how.Largest, isSince);
				});
			}
		}

		bool RoundZoned(Moment self, int at, int n, int to)
		{
			Settings settings;
			Wide start, end, epoch;
			IsoDate date;
			long time;

			if (!RoundOptions(at, n, true, out settings))
				return false;

			if (settings.IsExact)
				return Give(to, self);

			if (settings.Smallest == Unit.Day)
			{
				// A day has the length that the zone gives it.
				if (!FirstOf(self.Zone, self.Date, out start) || !FirstOf(self.Zone, self.Date.AddDays(1), out end))
					return false;

				// When the clock goes back over midnight, the day comes again after its end. The text of the standard asserts that this cannot be; test262 wants the end of the day then
				// (same-date-starts-twice.js).
				epoch = start + (self.Epoch.CompareTo(end) < 0 ? self.Epoch - start : end - start - 1).Round(end - start, settings.Mode);
				return IsEpoch(epoch) && Give(to, InZone(epoch, self.Zone, self.Calendar));
			}

			var how = new ZoneSettings { HasOffset = true, Nanoseconds = self.Offset, Offset = OffsetUse.Prefer };
			RoundLocal(self, ref settings, out date, out time);
			return Interpret(date, time, self.Zone, ref how, out epoch) && Give(to, InZone(epoch, self.Zone, self.Calendar));
		}

		// TemporalZonedDateTimeToString, with the options of toString.
		bool ZonedText(Moment m, Value options, int to)
		{
			string calendar;
			int digits, showsOffset, showsZone;
			long step, time;
			Rounding mode;
			Unit unit;

			if (!CalendarNameOption(options, m.Calendar, out calendar) || !DigitsOption(options, out digits) || !Option(options, "offset", s_ShowOffset, 0, out showsOffset) || !ModeOption(options, Rounding.Trunc, out mode)
				|| !UnitOption(options, "smallestUnit", out unit) || !Option(options, "timeZoneName", s_ShowZone, 0, out showsZone) || !IsUnit(unit, "smallestUnit", Unit.Minute, Unit.Nano))
				return false;

			step = Precision(unit, ref digits);
			Wide epoch = m.Epoch.Round(step, mode, true);

			if (!IsEpoch(epoch))
				return false;

			IsoDate date = LocalOf(m.Zone, epoch, out time);
			string more = showsOffset == 0 ? RoundedOffsetText(m.Zone.OffsetAt(epoch)) : "";

			if (showsZone != 1)
				more += (showsZone == 0 ? "[" : "[!") + m.Zone.Id + "]";

			return R.Return(to, DateTimeText(date, time, digits, more + calendar));
		}

		// ---- Now ----

		static Wide Now() { return (Wide)(DateTime.UtcNow.Ticks - 621355968000000000) * 100; }

		void SetupNow(JsObject temporal)
		{
			JsObject now = R.NewProto();
			R.Define(temporal, R.NameOf("Now", true), Flags.Writable | Flags.Configurable, Value.Of(now));
			R.Define(now, R.SymbolToStringTag, Flags.Configurable, Value.Of("Temporal.Now"));
			R.Method(now, "timeZoneId", 0, (r, at, n, to) => r.Return(to, LocalZone().Id));
			R.Method(now, "instant", 0, (r, at, n, to) => GiveInstant(to, Now()));
			NowMethod(now, "zonedDateTimeISO", (m, to) => Give(to, m));
			NowMethod(now, "plainDateTimeISO", (m, to) => GiveDateTime(to, m.Date, m.Time, m.Calendar));
			NowMethod(now, "plainDateISO", (m, to) => GiveDate(to, m.Date, m.Calendar));
			NowMethod(now, "plainTimeISO", (m, to) => GiveTime(to, m.Time));
		}

		delegate bool Giver(Moment m, int to);

		void NowMethod(JsObject now, string name, Giver give)
		{
			R.Method(now, name, 0, (r, at, n, to) =>
			{
				Zone zone = null;
				Value v = r.Argument(at, n, 0);

				if (!v.IsUndefined && !ToZone(v, out zone))
					return false;

				return give(InZone(Now(), zone ?? LocalZone(), Calendar.Iso), to);
			});
		}

		Zone m_Here;

		// The zone of the host: the one that it named, or that of Date.
		Zone LocalZone() { return m_Here != null ? m_Here : R.TimeZoneMinutes == 0 ? m_Utc : FixedZone(R.TimeZoneMinutes * NsPerMinute); }
	}
}
