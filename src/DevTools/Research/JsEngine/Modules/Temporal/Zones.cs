using System;

namespace JsEngine
{
	// A time zone: UTC or an offset such as +05:30. SystemZone and DataZone are those with a name whose offset changes.
	class Zone
	{
		public readonly string Id;
		readonly long m_Offset; // nanoseconds east of Greenwich

		protected const long NsPerSecond = 1000000000;

		public Zone(string id, long offset)
		{
			Id = id;
			m_Offset = offset;
		}

		// The same for names that mean the same zone: GMT and Etc/UTC are UTC. The other names have no table here, so Asia/Calcutta is not the same as Asia/Kolkata.
		public virtual string Primary { get { return HasName ? "UTC" : Id; } }

		public virtual int Bytes { get { return 80; } }

		// Of a zone with a name, UTC too: +00:00 is another one.
		public bool HasName { get { return Id[0] != '+' && Id[0] != '-'; } }

		public virtual long OffsetAt(Wide epoch) { return m_Offset; }

		// The next change of the offset after epoch, or the last one before it. at: the first nanosecond with the new offset.
		public virtual bool FindChange(Wide epoch, bool isNext, out Wide at)
		{
			at = Wide.Zero;
			return false;
		}

		// The second that a time is in.
		protected static long SecondOf(Wide epoch) { return unchecked((long)epoch.DivideDown(NsPerSecond, out _).Low); }
	}

	enum Disambiguation { Compatible, Earlier, Later, Reject }

	enum OffsetUse { Prefer, Use, Ignore, Reject }

	sealed partial class TemporalLibrary
	{
		static readonly string[] s_Disambiguation = { "compatible", "earlier", "later", "reject" };
		static readonly string[] s_OffsetUse = { "prefer", "use", "ignore", "reject" };
		readonly Zone m_Utc = new Zone("UTC", 0);
		const long NsPerMinute = 60000000000;
		const long StartOfDay = -1; // in place of a time: when the day begins there, which need not be midnight

		// How a local time with an offset becomes an instant.
		struct ZoneSettings
		{
			public Disambiguation Disambiguation;
			public OffsetUse Offset;
			public bool HasOffset, IsUtc; // IsUtc: the text had a Z, so the zone does not matter
			public bool IsRounded; // the text had an offset without seconds, which is as good as the exact one
			public long Nanoseconds;

			public void Set(IsoReader text)
			{
				HasOffset = text.HasOffset;
				IsUtc = text.IsUtc;
				IsRounded = !text.HasSeconds;
				Nanoseconds = text.Offset;
			}
		}

		bool ZoneOptions(Value options, OffsetUse missing, out ZoneSettings how, out bool rejects)
		{
			int first = 0, second = 0;
			how = new ZoneSettings();
			rejects = false;

			if (!Options(options) || !Option(options, "disambiguation", s_Disambiguation, 0, out first) || !Option(options, "offset", s_OffsetUse, (int)missing, out second))
				return false;

			how.Disambiguation = (Disambiguation)first;
			how.Offset = (OffsetUse)second;
			return OverflowOption(options, out rejects);
		}

		// ---- names ----

		// ToTemporalTimeZoneIdentifier.
		bool ToZone(Value v, out Zone zone)
		{
			Moment m = MomentOf(v);
			zone = null;

			if (m != null && m.Kind == Kind.Zoned)
			{
				zone = m.Zone;
				return true;
			}

			if (!v.IsText)
				return R.FailType("The time zone must be a text or a Temporal.ZonedDateTime");

			string s = Rope.TextOf(v.Object);
			var reader = new IsoReader(s);

			if (!R.Work(s.Length))
				return false;

			if (reader.ReadZoneAlone())
				return FindZone(s, out zone);

			if (!reader.Read(IsoReader.Goals.Any))
				return FailZone(s);

			if (reader.Zone != null)
				return FindZone(reader.Zone, out zone);

			if (reader.IsUtc)
				zone = m_Utc;
			else if (!reader.HasOffset || reader.HasSeconds)
				return FailZone(s);
			else
				zone = FixedZone(reader.Offset);

			return true;
		}

		bool FailZone(string s) { return FailRange("'" + Runtime.Shortened(s) + "' is not a time zone"); }

		// The zone in brackets behind a time, or null.
		bool ZoneIn(IsoReader text, out Zone zone)
		{
			zone = null;
			return text.Zone == null || FindZone(text.Zone, out zone);
		}

		// Europe/Paris or +01:30. The name is good as such.
		bool FindZone(string name, out Zone zone)
		{
			zone = m_Utc;

			if (name[0] == '+' || name[0] == '-')
			{
				var reader = new IsoReader(name);
				reader.ReadOffsetAlone(false);
				zone = FixedZone(reader.Offset);
				return true;
			}

			return string.Equals(name, "UTC", StringComparison.OrdinalIgnoreCase) || FindNamed(name, out zone);
		}

		Zone FixedZone(long offset) { return new Zone(OffsetText(offset), offset); }

		// FormatUTCOffsetNanoseconds: with seconds only if there are any.
		string OffsetText(long offset)
		{
			Span<char> text = stackalloc char[24];
			int at = 1;
			text[0] = offset < 0 ? '-' : '+';
			offset = Math.Abs(offset);
			PutTime(text, ref at, offset, offset % NsPerMinute == 0 ? NoSeconds : AutoDigits);
			return Text(text.Slice(0, at));
		}

		// FormatDateTimeUTCOffsetRounded.
		string RoundedOffsetText(long offset) { return OffsetText(Round(offset, NsPerMinute, Rounding.HalfExpand)); }

		// ---- between instants and local times ----

		bool IsEpoch(Wide epoch)
		{
			return IsoDate.IsEpoch(epoch) || FailRange("The time is outside of the range of Temporal, a hundred million days before and after 1970");
		}

		static IsoDate LocalOf(Zone zone, Wide epoch, out long time) { return IsoDate.FromEpoch(epoch + zone.OffsetAt(epoch), out time); }

		// A Temporal.ZonedDateTime.
		static Moment InZone(Wide epoch, Zone zone)
		{
			var m = new Moment(Kind.Zoned) { Epoch = epoch, Zone = zone, Offset = zone.OffsetAt(epoch) };
			m.Date = IsoDate.FromEpoch(epoch + m.Offset, out m.Time);
			return m;
		}

		// GetPossibleEpochNanoseconds: none, one or two, the earlier one first.
		bool Possible(Zone zone, IsoDate date, long time, out int count, out Wide first, out Wide second)
		{
			Wide local = date.At(time);
			long before = zone.OffsetAt(local - NsPerDay), after = zone.OffsetAt(local + NsPerDay);
			first = local - before;
			second = local - after;
			count = 2;

			if (before == after || zone.OffsetAt(second) != after)
				count = 1;

			if (zone.OffsetAt(first) != before)
			{
				first = second;
				count--;
			}

			return (count == 0 || IsEpoch(first)) && (count < 2 || IsEpoch(second));
		}

		// GetEpochNanosecondsFor.
		bool EpochOf(Zone zone, IsoDate date, long time, Disambiguation how, out Wide epoch)
		{
			int count;
			Wide first, second;
			epoch = Wide.Zero;
			return Possible(zone, date, time, out count, out first, out second) && Choose(zone, date, time, how, count, first, second, out epoch);
		}

		// DisambiguatePossibleEpochNanoseconds.
		bool Choose(Zone zone, IsoDate date, long time, Disambiguation how, int count, Wide first, Wide second, out Wide epoch)
		{
			epoch = how == Disambiguation.Later && count == 2 ? second : first;

			if (count == 1)
				return true;

			if (how == Disambiguation.Reject)
				return FailRange(count == 0 ? "This local time does not exist: the clock goes forward over it" : "This local time comes twice: the clock goes back over it");

			if (count == 0)
			{
				// The clock goes over it: as much later as it goes forward, or as much earlier. That is the local time with the offset from before, or from after.
				Wide local = date.At(time);
				epoch = local - zone.OffsetAt(how == Disambiguation.Earlier ? local + NsPerDay : local - NsPerDay);
			}

			return IsEpoch(epoch);
		}

		// GetStartOfDay.
		bool FirstOf(Zone zone, IsoDate date, out Wide epoch)
		{
			int count;
			Wide second;

			if (!Possible(zone, date, 0, out count, out epoch, out second))
				return false;

			if (count == 0)
				zone.FindChange(date.At(0) - NsPerDay, true, out epoch);

			return IsEpoch(epoch);
		}

		// InterpretISODateTimeOffset.
		bool Interpret(IsoDate date, long time, Zone zone, ref ZoneSettings how, out Wide epoch)
		{
			int count;
			Wide first, second;
			epoch = Wide.Zero;

			if (time == StartOfDay)
				return FirstOf(zone, date, out epoch);

			if (!how.IsUtc && (!how.HasOffset || how.Offset == OffsetUse.Ignore))
				return EpochOf(zone, date, time, how.Disambiguation, out epoch);

			if (how.IsUtc || how.Offset == OffsetUse.Use)
			{
				epoch = date.At(time) - how.Nanoseconds;
				return IsEpoch(epoch);
			}

			if (Math.Abs(date.Days) > IsoDate.MostDays)
				return FailLimits();

			if (!Possible(zone, date, time, out count, out first, out second))
				return false;

			for (int k = 0; k < count; k++)
			{
				epoch = k == 0 ? first : second;
				var offset = (long)(date.At(time) - epoch).Low;

				if (offset == how.Nanoseconds || how.IsRounded && Round(offset, NsPerMinute, Rounding.HalfExpand) == how.Nanoseconds)
					return true;
			}

			if (how.Offset == OffsetUse.Reject)
				return FailRange("The offset " + OffsetText(how.Nanoseconds) + " is not that of " + zone.Id + " at this time");

			return Choose(zone, date, time, how.Disambiguation, count, first, second, out epoch);
		}
	}
}
