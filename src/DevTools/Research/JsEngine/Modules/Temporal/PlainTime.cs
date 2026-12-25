using System;

namespace JsEngine
{
	sealed partial class TemporalLibrary
	{
		// In the order in which the language reads them.
		static readonly string[] s_TimeNames = { "hour", "microsecond", "millisecond", "minute", "nanosecond", "second" };
		static readonly Unit[] s_TimeUnits = { Unit.Hour, Unit.Micro, Unit.Milli, Unit.Minute, Unit.Nano, Unit.Second };

		void SetupTime(JsObject temporal)
		{
			JsObject proto, all = Class(temporal, Kind.Time, 0, (r, at, n, to) =>
			{
				var parts = new double[6];
				long time;
				return WholeArguments(at, n, parts, 0) && Regulate(parts, true, out time) && GiveTime(to, time);
			}, out proto);

			R.Method(all, "from", 1, (r, at, n, to) =>
			{
				long time;
				return ToTime(r.Argument(at, n, 0), r.Argument(at, n, 1), out time) && GiveTime(to, time);
			});
			R.Method(all, "compare", 2, (r, at, n, to) =>
			{
				long a, b;
				return ToTime(r.Argument(at, n, 0), Value.Undefined, out a) && ToTime(r.Argument(at, n, 1), Value.Undefined, out b) && r.Return(to, (double)a.CompareTo(b));
			});

			TimeGetters(proto, Kind.Time);
			Method(proto, Kind.Time, "with", 1, (self, at, n, to) =>
			{
				double[] parts;
				bool rejects;
				long time;

				if (!IsPartial(R.Argument(at, n, 0)) || !TimeFields(R.Argument(at, n, 0), TimeParts(self.Time), out parts) || !OverflowOption(R.Argument(at, n, 1), out rejects))
					return false;

				return Regulate(parts, rejects, out time) && GiveTime(to, time);
			});
			Method(proto, Kind.Time, "add", 1, (self, at, n, to) => AddToTime(self, at, n, to, false));
			Method(proto, Kind.Time, "subtract", 1, (self, at, n, to) => AddToTime(self, at, n, to, true));

			foreach (bool one in new[] { false, true })
			{
				bool isSince = one;
				Method(proto, Kind.Time, isSince ? "since" : "until", 1, (self, at, n, to) =>
				{
					long time;
					Settings how;

					if (!ToTime(R.Argument(at, n, 0), Value.Undefined, out time) || !DifferenceOptions(R.Argument(at, n, 1), Unit.Hour, Unit.Nano, Unit.Nano, Unit.Hour, isSince, out how))
						return false;

					var s = new Span { Time = ((Wide)(time - self.Time)).Round(how.Step, how.Mode) };
					return Give(to, ref s, how.Largest, isSince);
				});
			}

			Method(proto, Kind.Time, "round", 1, (self, at, n, to) =>
			{
				Settings how;
				return RoundOptions(at, n, false, out how) && GiveTime(to, RoundTime(self.Time, (long)how.Increment, how.Smallest, how.Mode) % NsPerDay);
			});
			Method(proto, Kind.Time, "equals", 1, (self, at, n, to) =>
			{
				long time;
				return ToTime(R.Argument(at, n, 0), Value.Undefined, out time) && R.Return(to, time == self.Time);
			});
			Method(proto, Kind.Time, "toString", 0, (self, at, n, to) =>
			{
				Value options = R.Argument(at, n, 0);
				int digits;
				long step;
				Rounding mode;
				return Options(options) && PrecisionOptions(options, out digits, out step, out mode) && R.Return(to, TimeText(Round(self.Time, step, mode) % NsPerDay, digits));
			});
			Method(proto, Kind.Time, "toLocaleString", 0, (self, at, n, to) => R.Return(to, TimeText(self.Time, AutoDigits)));
			Method(proto, Kind.Time, "toJSON", 0, (self, at, n, to) => R.Return(to, TimeText(self.Time, AutoDigits)));
		}

		bool AddToTime(Moment self, int at, int n, int to, bool subtracts)
		{
			DurationData d;
			Wide rest;

			if (!ToDuration(R.Argument(at, n, 0), out d))
				return false;

			Wide time = TimeOf(d.Parts, false);
			((subtracts ? -time : time) + self.Time).DivideDown(NsPerDay, out rest);
			return GiveTime(to, (long)rest.Low);
		}

		void TimeGetters(JsObject proto, Kind kind)
		{
			for (Unit unit = Unit.Hour; unit <= Unit.Nano; unit++)
			{
				Unit one = unit;
				Getter(proto, kind, s_Units[(int)unit], (self, at, n, to) => R.Return(to, (double)TimePart(self.Time, one)));
			}
		}

		// ---- the time of a day ----

		static int TimePart(long time, Unit unit)
		{
			long whole = time / s_Lengths[(int)unit];
			return (int)(unit == Unit.Hour ? whole : whole % s_Increments[(int)unit]);
		}

		// Six, from the hour on.
		static double[] TimeParts(long time)
		{
			var parts = new double[6];

			for (int k = 0; k < 6; k++)
				parts[k] = TimePart(time, Unit.Hour + k);

			return parts;
		}

		// RegulateTime.
		bool Regulate(double[] parts, bool rejects, out long time)
		{
			time = 0;

			for (int k = 0; k < 6; k++)
			{
				int unit = (int)Unit.Hour + k, most = s_Increments[unit] - 1;

				if (rejects && !(parts[k] >= 0 && parts[k] <= most))
					return FailRange("The " + s_Units[unit] + " " + R.NumberText(parts[k]) + " is not from 0 to " + R.NumberText(most));

				time += (long)Math.Min(Math.Max(parts[k], 0), most) * s_Lengths[unit];
			}

			return true;
		}

		// ToTemporalTimeRecord: what o does not have is as in parts. An error if it has nothing.
		bool TimeFields(Value o, double[] missing, out double[] parts)
		{
			bool any = false;
			parts = missing;

			for (int k = 0; k < 6; k++)
			{
				Value v;

				if (!Get(o, s_TimeNames[k], out v))
					return false;

				if (v.IsUndefined)
					continue;

				if (!Whole(v, out parts[s_TimeUnits[k] - Unit.Hour]))
					return false;

				any = true;
			}

			return any || R.FailType("The object has no property of a time, such as hour");
		}

		// IsPartialTemporalObject, or an error.
		bool IsPartial(Value v)
		{
			Value field;

			if (!v.HasProperties)
				return R.FailType("with needs an object with the properties to change");

			if (MomentOf(v) != null)
				return R.FailType("with needs a plain object with the properties to change, and not a Temporal object");

			if (!Get(v, "calendar", out field))
				return false;

			if (!field.IsUndefined)
				return R.FailType("with cannot change the calendar");

			return Get(v, "timeZone", out field) && (field.IsUndefined || R.FailType("with cannot change the timeZone"));
		}

		// ToTemporalTime. The options are only looked at.
		bool ToTime(Value v, Value options, out long time)
		{
			bool rejects;
			Moment m = MomentOf(v);
			time = 0;

			if (m != null && (m.Kind == Kind.Time || m.Kind == Kind.DateTime || m.Kind == Kind.Zoned))
			{
				time = m.Time;
				return OverflowOption(options, out rejects);
			}

			if (v.HasProperties)
			{
				double[] parts;
				return TimeFields(v, new double[6], out parts) && OverflowOption(options, out rejects) && Regulate(parts, rejects, out time);
			}

			IsoReader text;

			if (!Read(v, IsoReader.Goals.Time, "time", out text))
				return false;

			time = text.Time;
			return OverflowOption(options, out rejects);
		}

		// A value that has to be a text, by one of the forms.
		bool Read(Value v, IsoReader.Goals goals, string what, out IsoReader text)
		{
			text = null;

			if (!v.IsText)
				return R.FailType("A " + what + " must be an object or a text");

			string s = Rope.TextOf(v.Object);
			text = new IsoReader(s);
			return R.Work(s.Length) && (text.Read(goals) || FailRange("Cannot read a " + what + " from '" + Runtime.Shortened(s) + "'"));
		}

		// RoundTime. It can be a whole day.
		static long RoundTime(long time, long increment, Unit unit, Rounding mode)
		{
			// halfEven counts the steps from the start of the next larger unit.
			long rest = unit <= Unit.Hour ? time : time % s_Lengths[(int)unit - 1];
			return time - rest + Round(rest, increment * s_Lengths[(int)unit], mode);
		}

		// ---- to text ----

		// 12:30:05.123
		static void PutTime(Span<char> text, ref int at, long time, int digits)
		{
			Put(text, ref at, TimePart(time, Unit.Hour), 2);
			text[at++] = ':';
			Put(text, ref at, TimePart(time, Unit.Minute), 2);

			if (digits == NoSeconds)
				return;

			text[at++] = ':';
			Put(text, ref at, TimePart(time, Unit.Second), 2);
			PutFraction(text, ref at, (int)(time % 1000000000), digits);
		}

		static void PutFraction(Span<char> text, ref int at, int nanoseconds, int digits)
		{
			if (digits == 0 || digits == AutoDigits && nanoseconds == 0)
				return;

			text[at++] = '.';
			Put(text, ref at, nanoseconds, 9);

			if (digits > 0)
				at -= 9 - digits;
			else
				while (text[at - 1] == '0')
					at--;
		}

		string TimeText(long time, int digits)
		{
			Span<char> text = stackalloc char[24];
			int at = 0;
			PutTime(text, ref at, time, digits);
			return Text(text.Slice(0, at));
		}
	}
}
