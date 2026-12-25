using System;

namespace JsEngine
{
	// The object behind a Temporal.Duration: ten whole numbers, all of one sign, from the years on. It never changes.
	sealed class DurationData : IHeld, ITemporalDuration
	{
		public double[] Parts { get; }

		public const int Bytes = 24 + 24 + 80;

		public DurationData(double[] parts) { Parts = parts; }

		public void Visit(MemoryMeter meter) { meter.Count(Bytes); }

		public int Sign
		{
			get
			{
				foreach (double part in Parts)
					if (part != 0)
						return part < 0 ? -1 : 1;

				return 0;
			}
		}

		// DefaultTemporalLargestUnit.
		public Unit Largest
		{
			get
			{
				for (Unit unit = Unit.Year; unit < Unit.Nano; unit++)
					if (Parts[(int)unit] != 0)
						return unit;

				return Unit.Nano;
			}
		}

		public DurationData Negated()
		{
			var parts = new double[10];

			for (int k = 0; k < 10; k++)
				parts[k] = 0 - Parts[k];

			return new DurationData(parts);
		}
	}

	sealed partial class TemporalLibrary
	{
		// In the order in which the language reads them.
		static readonly Unit[] s_DurationOrder = { Unit.Day, Unit.Hour, Unit.Micro, Unit.Milli, Unit.Minute, Unit.Month, Unit.Nano, Unit.Second, Unit.Week, Unit.Year };

		delegate bool DurationNative(DurationData self, int at, int count, int to);

		void SetupDuration(JsObject temporal)
		{
			JsObject proto, all = Class(temporal, Kind.Duration, 0, (r, at, n, to) =>
			{
				var parts = new double[10];

				for (int k = 0; k < 10; k++)
					if (k < n && !r.Stack[at + 1 + k].IsUndefined && !Integral(r.Stack[at + 1 + k], out parts[k]))
						return false;

				return Give(to, parts);
			}, out proto);

			R.Method(all, "from", 1, (r, at, n, to) => { DurationData d; return ToDuration(r.Argument(at, n, 0), out d) && Give(to, d.Parts); });
			R.Method(all, "compare", 2, (r, at, n, to) => CompareDurations(at, n, to));

			for (Unit unit = Unit.Year; unit <= Unit.Nano; unit++)
			{
				int k = (int)unit;
				DurationGetter(proto, s_Units[10 + k], (self, at, n, to) => R.Return(to, self.Parts[k]));
			}

			DurationGetter(proto, "sign", (self, at, n, to) => R.Return(to, (double)self.Sign));
			DurationGetter(proto, "blank", (self, at, n, to) => R.Return(to, self.Sign == 0));
			DurationMethod(proto, "with", 1, (self, at, n, to) => { double[] parts; return ReadParts(R.Argument(at, n, 0), self.Parts, out parts) && Give(to, parts); });
			DurationMethod(proto, "negated", 0, (self, at, n, to) => Give(to, self.Negated().Parts));
			DurationMethod(proto, "abs", 0, (self, at, n, to) => Give(to, self.Sign < 0 ? self.Negated().Parts : self.Parts));
			DurationMethod(proto, "add", 1, (self, at, n, to) => AddDurations(self, at, n, to, false));
			DurationMethod(proto, "subtract", 1, (self, at, n, to) => AddDurations(self, at, n, to, true));
			DurationMethod(proto, "round", 1, RoundDuration);
			DurationMethod(proto, "total", 1, TotalOfDuration);
			DurationMethod(proto, "toString", 0, (self, at, n, to) =>
			{
				Value options = R.Argument(at, n, 0);
				int digits;
				long step;
				Rounding mode;

				if (!Options(options) || !PrecisionOptions(options, out digits, out step, out mode))
					return false;

				if (digits == NoSeconds)
					return FailRange("minute is not a valid value for smallestUnit");

				if (step == 1)
					return R.Return(to, DurationText(self.Parts, digits));

				Span s = SpanOf(self, false);
				double[] parts;
				s.Time = s.Time.Round(step, mode);
				return IsTime(s.Time) && PartsOf(ref s, self.Largest < Unit.Second ? self.Largest : Unit.Second, false, out parts) && R.Return(to, DurationText(parts, digits));
			});
			DurationMethod(proto, "toLocaleString", 0, (self, at, n, to) => R.Return(to, DurationText(self.Parts, AutoDigits)));
			DurationMethod(proto, "toJSON", 0, (self, at, n, to) => R.Return(to, DurationText(self.Parts, AutoDigits)));
		}

		static DurationData DurationOf(Value v) { return v.IsObject ? ((PlainObject)v.Object).Data as DurationData : null; }

		Native OfDuration(string name, DurationNative native)
		{
			return (r, at, n, to) =>
			{
				DurationData self = DurationOf(r.Stack[at]);
				return self != null ? native(self, at, n, to) : r.FailType("Temporal.Duration.prototype." + name + " was called on something else");
			};
		}

		void DurationMethod(JsObject proto, string name, int length, DurationNative native) { R.Method(proto, name, length, OfDuration(name, native)); }

		void DurationGetter(JsObject proto, string name, DurationNative native) { R.Getter(proto, name, OfDuration(name, native)); }

		// ---- making ----

		// CreateTemporalDuration. The parts belong to the new object.
		bool Give(int to, double[] parts)
		{
			if (!IsDuration(parts))
				return false;

			R.Charge(PlainObject.Bytes + DurationData.Bytes);
			return R.Return(to, new PlainObject(m_Shapes[(int)Kind.Duration]) { Data = new DurationData(parts) });
		}

		// IsValidDuration, or an error.
		bool IsDuration(double[] parts)
		{
			int sign = 0;
			bool isGood = true;

			// Beyond these a part alone is too much, and below them all fit into a Wide.
			for (int k = 0; k < 10; k++)
			{
				double d = parts[k];
				isGood &= Math.Abs(d) <= (k < 3 ? MostUnits : 1e25 / s_Lengths[k]) && (d == 0 || sign == 0 || d < 0 == sign < 0);

				if (d != 0)
					sign = d < 0 ? -1 : 1;
			}

			return isGood && IsTimeInRange(TimeOf(parts, true)) || FailDuration();
		}

		static bool IsTimeInRange(Wide time) { return time.Size.CompareTo((Wide)MostSeconds * 1000000000) < 0; }

		bool IsTime(Wide time) { return IsTimeInRange(time) || FailDuration(); }

		// TimeDurationFromComponents, with days of 24 hours if they are wanted.
		static Wide TimeOf(double[] parts, bool withDays)
		{
			Wide time = Wide.Zero;

			for (Unit unit = withDays ? Unit.Day : Unit.Hour; unit <= Unit.Nano; unit++)
				time += Wide.Of(parts[(int)unit]) * s_Lengths[(int)unit];

			return time;
		}

		// ToInternalDurationRecord, and with dayIs24 ToInternalDurationRecordWith24HourDays.
		static Span SpanOf(DurationData d, bool dayIs24)
		{
			return new Span { Years = (long)d.Parts[0], Months = (long)d.Parts[1], Weeks = (long)d.Parts[2], Days = dayIs24 ? 0 : (long)d.Parts[3], Time = TimeOf(d.Parts, dayIs24) };
		}

		// TemporalDurationFromInternal without its last check: the time in units up to the largest one.
		bool PartsOf(ref Span s, Unit largest, bool negate, out double[] parts)
		{
			parts = new double[10];
			Wide left = s.Time.Size, days = s.Days;
			int sign = s.Time.Sign;

			for (Unit unit = largest < Unit.Day ? Unit.Day : largest; unit <= Unit.Nano; unit++)
			{
				Wide count = left.Divide(s_Lengths[(int)unit], out left);

				if (sign < 0)
					count = -count;

				if (unit == Unit.Day)
					days += count;
				else
					parts[(int)unit] = count.ToDouble();
			}

			parts[0] = s.Years;
			parts[1] = s.Months;
			parts[2] = s.Weeks;
			parts[3] = days.ToDouble();

			if (negate)
				for (int k = 0; k < 10; k++)
					parts[k] = 0 - parts[k];

			return IsDuration(parts);
		}

		bool Give(int to, ref Span s, Unit largest, bool negate)
		{
			double[] parts;
			return PartsOf(ref s, largest, negate, out parts) && Give(to, parts);
		}

		// ---- reading ----

		// ToIntegerIfIntegral.
		bool Integral(Value v, out double whole)
		{
			if (!R.ToNumber(ref v, out whole))
				return false;

			if (double.IsNaN(whole) || double.IsInfinity(whole) || Math.Floor(whole) != whole)
				return FailRange(R.NumberText(whole) + " is not a whole number");

			whole += 0.0; // no -0
			return true;
		}

		// ToTemporalPartialDurationRecord. What is not there is as in missing.
		bool ReadParts(Value o, double[] missing, out double[] parts)
		{
			bool any = false;
			parts = (double[])missing.Clone();

			if (!o.HasProperties)
				return R.FailType("A duration must be an object or a text");

			foreach (Unit unit in s_DurationOrder)
			{
				Value v;

				if (!Get(o, s_Units[10 + (int)unit], out v))
					return false;

				if (v.IsUndefined)
					continue;

				if (!Integral(v, out parts[(int)unit]))
					return false;

				any = true;
			}

			return any || R.FailType("The object has no property of a duration, such as hours");
		}

		// ToTemporalDuration.
		bool ToDuration(Value v, out DurationData d)
		{
			double[] parts;
			d = DurationOf(v);

			if (d != null)
				return true;

			if (!(v.IsText ? ParseDuration(Rope.TextOf(v.Object), out parts) : ReadParts(v, new double[10], out parts)) || !IsDuration(parts))
				return false;

			d = new DurationData(parts);
			return true;
		}

		// P1Y2M3W4DT5H6M7.008S. Only the last part of the time can have a fraction, with nine digits.
		bool ParseDuration(string s, out double[] parts)
		{
			parts = new double[10];
			bool isNegative = s.Length > 0 && s[0] == '-', isTime = false, any = false, isDone = false, isGood = R.Work(s.Length);
			int at = s.Length > 0 && (s[0] == '-' || s[0] == '+') ? 1 : 0, last = -1; // the last unit

			if (!isGood)
				return false;

			isGood = at < s.Length && (s[at++] | 32) == 'p';

			while (isGood && at < s.Length)
			{
				if (!isTime && (s[at] | 32) == 't')
				{
					isTime = true;
					any = false;
					last = (int)Unit.Day;
					at++;
					continue;
				}

				double whole = 0;
				long part = 0;
				int digits = 0;

				for (; at < s.Length && (uint)(s[at] - '0') <= 9; at++, digits++)
					whole = 10 * whole + (s[at] - '0'); // exact up to 2 ** 53, and from there on too long for any unit that a text can have

				bool hasFraction = digits > 0 && isTime && at < s.Length && (s[at] == '.' || s[at] == ',');
				isGood = digits > 0 && !isDone;

				if (hasFraction)
				{
					for (digits = 0, at++; digits < 9 && at < s.Length && (uint)(s[at] - '0') <= 9; at++, digits++)
						part = 10 * part + (s[at] - '0');

					isGood &= digits > 0;

					for (; digits < 9; digits++)
						part *= 10;

					isDone = true;
				}

				int unit = at < s.Length ? (isTime ? "hms" : "ymwd").IndexOf((char)(s[at] | 32)) : -1;
				isGood &= unit >= 0 && s[at] < 128;
				unit += isTime ? (int)Unit.Hour : 0;
				isGood &= unit > last;
				last = unit;
				at++;

				if (!isGood)
					break;

				any = true;
				parts[unit] = whole;
				part *= isTime ? s_Lengths[unit] / 1000000000 : 0;

				for (int k = unit + 1; part > 0 && k < 10; k++)
				{
					parts[k] = part / s_Lengths[k];
					part %= s_Lengths[k];
				}
			}

			if (!isGood || !any)
				return FailRange("Cannot read a duration from '" + Runtime.Shortened(s) + "'");

			if (isNegative)
				for (int k = 0; k < 10; k++)
					parts[k] = 0 - parts[k];

			return true;
		}

		// TemporalDurationToString.
		string DurationText(double[] parts, int digits)
		{
			string text = "";
			bool isNegative = false, isSmall = true; // no unit above the seconds

			for (int k = 0; k < 6; k++)
			{
				if (k == 4)
					text += "T";

				if (parts[k] == 0)
					continue;

				isNegative = parts[k] < 0;
				isSmall = false;
				text += R.NumberText(Math.Abs(parts[k])) + "YMWDHM"[k];
			}

			Wide rest, time = Wide.Zero;

			for (int k = 6; k < 10; k++)
				time += Wide.Of(parts[k]) * s_Lengths[k];

			isNegative |= time.Sign < 0;
			Wide seconds = time.Size.Divide(1000000000, out rest);

			if (time.Sign != 0 || isSmall || digits != AutoDigits)
			{
				Span<char> fraction = stackalloc char[10];
				int at = 0;
				PutFraction(fraction, ref at, (int)rest.Low, digits);
				text += R.NumberText(seconds.Low) + fraction.Slice(0, at).ToString() + "S";
			}
			else if (text[text.Length - 1] == 'T')
				text = text.Substring(0, text.Length - 1);

			R.Charge(24 + 2 * text.Length);
			return (isNegative ? "-P" : "P") + text;
		}

		// ---- arithmetic ----

		bool AddDurations(DurationData self, int at, int n, int to, bool subtracts)
		{
			DurationData other;

			if (!ToDuration(R.Argument(at, n, 0), out other))
				return false;

			Unit largest = self.Largest < other.Largest ? self.Largest : other.Largest;

			if (largest < Unit.Day)
				return FailRange("Years, months and weeks cannot be added without a date to start from: add them to a PlainDate");

			Wide more = TimeOf(other.Parts, true);
			var s = new Span { Time = TimeOf(self.Parts, true) + (subtracts ? -more : more) };
			return IsTime(s.Time) && Give(to, ref s, largest, false);
		}

		// DateDurationDays.
		bool DaysOf(ref Span s, Moment relative, out long days)
		{
			IsoDate later;
			days = s.Days;

			if (s.Years == 0 && s.Months == 0 && s.Weeks == 0)
				return true;

			if (relative == null)
				return FailRange("Years, months and weeks need the option relativeTo, the date to start from");

			var whole = new Span { Years = s.Years, Months = s.Months, Weeks = s.Weeks };

			if (!Add(relative.Date, ref whole, false, out later))
				return false;

			days += later.Days - relative.Date.Days;
			return true;
		}

		bool CompareDurations(int at, int n, int to)
		{
			DurationData one, two;
			Moment relative;
			Value options = R.Argument(at, n, 2);

			if (!ToDuration(R.Argument(at, n, 0), out one) || !ToDuration(R.Argument(at, n, 1), out two) || !Options(options) || !RelativeOption(options, out relative))
				return false;

			bool isSame = true;

			for (int k = 0; k < 10; k++)
				isSame &= one.Parts[k] == two.Parts[k];

			if (isSame)
				return R.Return(to, 0.0);

			Span a = SpanOf(one, false), b = SpanOf(two, false);
			Wide first, second;

			if (relative != null && relative.Kind == Kind.Zoned && (one.Largest <= Unit.Day || two.Largest <= Unit.Day))
				return Add(relative.Epoch, relative.Zone, ref a, false, out first) && Add(relative.Epoch, relative.Zone, ref b, false, out second) && R.Return(to, (double)first.CompareTo(second));

			if (relative == null && (one.Largest < Unit.Day || two.Largest < Unit.Day))
				return FailRange("Years, months and weeks need the option relativeTo, the date to start from");

			if (!DaysOf(ref a, relative, out a.Days) || !DaysOf(ref b, relative, out b.Days))
				return false;

			first = a.Time + (Wide)a.Days * NsPerDay;
			second = b.Time + (Wide)b.Days * NsPerDay;
			return IsTime(first) && IsTime(second) && R.Return(to, (double)first.CompareTo(second));
		}

		bool RoundDuration(DurationData self, int at, int n, int to)
		{
			Value options;
			Moment relative;
			var how = new Settings();

			if (!OptionsOrUnit(R.Argument(at, n, 0), "smallestUnit", out options) || !UnitOption(options, "largestUnit", out how.Largest) || !RelativeOption(options, out relative)
				|| !IncrementOption(options, out how.Increment) || !ModeOption(options, Rounding.HalfExpand, out how.Mode) || !UnitOption(options, "smallestUnit", out how.Smallest)
				|| !IsUnit(how.Smallest, "smallestUnit", Unit.Year, Unit.Nano))
				return false;

			if (how.Smallest == Unit.Unset)
			{
				if (how.Largest == Unit.Unset)
					return FailRange("smallestUnit or largestUnit is needed");

				how.Smallest = Unit.Nano;
			}

			Unit existing = self.Largest;

			if (how.Largest >= Unit.Auto)
				how.Largest = existing < how.Smallest ? existing : how.Smallest;

			if (!AreUnits(ref how))
				return false;

			if (how.Increment > 1 && how.Largest != how.Smallest && how.Smallest <= Unit.Day)
				return FailRange("For days and larger units roundingIncrement needs a largestUnit that is the same as smallestUnit");

			Span s;

			if (relative != null)
			{
				Wide end;
				IsoDate date;
				long time;

				if (relative.Kind == Kind.Zoned)
				{
					s = SpanOf(self, false);
					return Add(relative.Epoch, relative.Zone, ref s, false, out end) && Difference(relative.Epoch, end, relative.Zone, ref how, out s) && Give(to, ref s, how.Largest <= Unit.Day ? Unit.Hour : how.Largest, false);
				}

				return EndOf(self, relative, out date, out time) && Difference(relative.Date, 0, date, time, ref how, out s) && Give(to, ref s, how.Largest, false);
			}

			if (existing < Unit.Day || how.Largest < Unit.Day)
				return FailRange("Years, months and weeks need the option relativeTo, the date to start from");

			s = new Span { Time = TimeOf(self.Parts, true).Round((Wide)s_Lengths[(int)how.Smallest] * (long)how.Increment, how.Mode) };
			return IsTime(s.Time) && Give(to, ref s, how.Largest, false);
		}

		// Where a duration with days of 24 hours ends that starts at midnight of a date.
		bool EndOf(DurationData d, Moment relative, out IsoDate date, out long time)
		{
			Span s = SpanOf(d, true);
			Wide rest, days = s.Time.DivideDown(NsPerDay, out rest);
			s.Days = (long)days.Low;
			time = (long)rest.Low;
			return Add(relative.Date, ref s, false, out date);
		}

		bool TotalOfDuration(DurationData self, int at, int n, int to)
		{
			Value options;
			Moment relative;
			Unit unit;
			double total;

			if (!OptionsOrUnit(R.Argument(at, n, 0), "unit", out options) || !RelativeOption(options, out relative) || !UnitOption(options, "unit", out unit))
				return false;

			if (unit == Unit.Unset)
				return FailRange("unit is needed");

			if (!IsUnit(unit, "unit", Unit.Year, Unit.Nano))
				return false;

			if (relative == null)
			{
				if (self.Largest < Unit.Day || unit < Unit.Day)
					return FailRange("Years, months and weeks need the option relativeTo, the date to start from");

				total = Wide.Quotient(TimeOf(self.Parts, true), s_Lengths[(int)unit]);
			}
			else if (relative.Kind == Kind.Zoned)
			{
				Wide end;
				Span s = SpanOf(self, false);

				if (!Add(relative.Epoch, relative.Zone, ref s, false, out end) || !Total(relative.Epoch, end, relative.Zone, unit, out total))
					return false;
			}
			else
			{
				IsoDate date;
				long time;

				if (!EndOf(self, relative, out date, out time) || !Total(relative.Date, 0, date, time, unit, out total))
					return false;
			}

			return R.Return(to, total);
		}
	}
}
