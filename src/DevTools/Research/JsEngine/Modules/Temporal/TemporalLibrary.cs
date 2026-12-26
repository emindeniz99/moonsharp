using System;

namespace JsEngine
{
	// What a Temporal object is: those of TemporalKind, and Duration. The place in the arrays of names and shapes too. Those up to Zoned have a calendar.
	enum Kind { Date, DateTime, YearMonth, MonthDay, Zoned, Time, Instant, Duration }

	// From the largest to the smallest. Auto and Unset are what an option can be besides.
	enum Unit { Year, Month, Week, Day, Hour, Minute, Second, Milli, Micro, Nano, Auto, Unset }

	// How to round. The names are s_Modes of TemporalLibrary.
	enum Rounding { Ceil, Floor, Expand, Trunc, HalfCeil, HalfFloor, HalfExpand, HalfTrunc, HalfEven }

	// The object behind a Temporal object, whose Kind says what counts. It never changes.
	sealed class Moment : IHeld, ITemporalValue
	{
		public readonly Kind Kind;
		public IsoDate Date; // of a year and month or a month and day the whole day that stands for it
		public long Time; // nanoseconds since midnight
		public Wide Epoch; // nanoseconds since 1970 in UTC, of an instant and with a zone
		public Zone Zone; // Date and Time are the local ones there
		public long Offset; // of the zone then, in nanoseconds
		public readonly Calendar Calendar;

		public const int Bytes = 88;

		public Moment(Kind kind, Calendar calendar)
		{
			Kind = kind;
			Calendar = calendar;
		}

		public void Visit(MemoryMeter meter) { meter.Count(Bytes); }

		// ---- for Intl ----

		TemporalKind ITemporalValue.Kind { get { return (TemporalKind)Kind; } }

		double ITemporalValue.Milliseconds
		{
			get
			{
				if (Kind == Kind.Zoned || Kind == Kind.Instant)
					return (long)Epoch.DivideDown(1000000, out _).Low;

				return (Kind == Kind.Time ? 0 : Date.Days * 86400000.0) + Time / 1000000;
			}
		}

		string ITemporalValue.Calendar { get { return Calendar.Id; } }
		string ITemporalValue.ZoneId { get { return Zone?.Id; } }
	}

	// Temporal, by https://tc39.es/proposal-temporal/ : the operations here have the names of that text where they do the same.
	sealed partial class TemporalLibrary : IHeld
	{
		readonly Runtime R;
		readonly Shape[] m_Shapes = new Shape[(int)Kind.Duration + 1];

		static readonly string[] s_Kinds = { "PlainDate", "PlainDateTime", "PlainYearMonth", "PlainMonthDay", "ZonedDateTime", "PlainTime", "Instant", "Duration" };

		public TemporalLibrary(Runtime runtime, JsZones zones)
		{
			R = runtime;
			m_Source = zones;
		}

		// here: the zone of Temporal.Now, or null.
		public void Setup(string here)
		{
			if (here != null && (!new IsoReader(here).ReadZoneAlone() || !FindZone(here, out m_Here)))
				throw new ArgumentException("The time zone '" + here + "' is not known" + JsZones.Advice(m_Source), nameof(here));

			JsObject temporal = R.NewProto();
			R.Define(R.Global, R.NameOf("Temporal", true), Flags.Writable | Flags.Configurable, Value.Of(temporal));
			R.Define(temporal, R.SymbolToStringTag, Flags.Configurable, Value.Of("Temporal"));
			SetupDate(temporal);
			SetupDateTime(temporal);
			SetupYearMonth(temporal);
			SetupMonthDay(temporal);
			SetupZoned(temporal);
			SetupTime(temporal);
			SetupInstant(temporal);
			SetupDuration(temporal);
			SetupNow(temporal);
		}

		// ---- classes ----

		// Temporal.PlainTime and the like, which only new can call.
		JsObject Class(JsObject temporal, Kind kind, int length, Native make, out JsObject proto)
		{
			string name = s_Kinds[(int)kind];
			proto = R.NewProto();
			m_Shapes[(int)kind] = R.NewRoot(proto);
			JsFunction f = R.Method(temporal, name, length, (r, at, n, to) => r.NewTarget != null ? make(r, at, n, to) : r.FailType("Constructor Temporal." + name + " requires 'new'"));
			f.Constructs = true;
			JsObject all = R.PropertiesOf(f);
			R.Define(all, R.NameOf("prototype", true), Flags.None, Value.Of(proto));
			R.Define(proto, R.NameOf("constructor", true), Flags.Writable | Flags.Configurable, Value.Of(f));
			R.Define(proto, R.SymbolToStringTag, Flags.Configurable, Value.Of("Temporal." + name));
			R.Method(proto, "valueOf", 0, (r, at, n, to) => r.FailType("A Temporal." + name + " is no number and has no order of its own: use compare, equals or toString"));
			return all;
		}

		delegate bool MomentNative(Moment self, int at, int count, int to);

		// A method, or a getter, that only objects of this kind have.
		void Method(JsObject proto, Kind kind, string name, int length, MomentNative native) { R.Method(proto, name, length, (r, at, n, to) => { Moment self; return This(at, kind, name, out self) && native(self, at, n, to); }); }

		void Getter(JsObject proto, Kind kind, string name, MomentNative native) { R.Getter(proto, name, (r, at, n, to) => { Moment self; return This(at, kind, name, out self) && native(self, at, n, to); }); }

		static Moment MomentOf(Value v) { return v.IsObject ? ((PlainObject)v.Object).Data as Moment : null; }

		static Moment MomentOf(Value v, Kind kind)
		{
			Moment m = MomentOf(v);
			return m != null && m.Kind == kind ? m : null;
		}

		bool This(int at, Kind kind, string name, out Moment self)
		{
			self = MomentOf(R.Stack[at], kind);
			return self != null || R.FailType("Temporal." + s_Kinds[(int)kind] + ".prototype." + name + " was called on something else");
		}

		bool Give(int to, Moment m)
		{
			R.Charge(PlainObject.Bytes + Moment.Bytes);
			return R.Return(to, new PlainObject(m_Shapes[(int)m.Kind]) { Data = m });
		}

		// ---- arguments ----

		bool FailRange(string message) { return R.Fail("RangeError", message); }

		// v.name. A script can run.
		bool Get(Value v, Name name, out Value field)
		{
			int own, before;
			field = Value.Undefined;

			if (!R.Hold(1, out own, out before))
				return false;

			bool ok = R.Get(ref v, name, own);

			if (ok)
				field = R.Stack[own];

			R.m_NativeTop = before;
			return ok;
		}

		bool Get(Value v, string name, out Value field) { return Get(v, R.NameOf(name, true), out field); }

		// ToIntegerWithTruncation.
		bool Whole(Value v, out double whole)
		{
			if (!R.ToNumber(ref v, out whole))
				return false;

			if (double.IsNaN(whole) || double.IsInfinity(whole))
				return FailRange(R.NumberText(whole) + " is not a finite number");

			whole = Math.Truncate(whole) + 0.0;
			return true;
		}

		bool WholeArgument(int at, int count, int k, double missing, out double whole)
		{
			whole = missing;
			return k >= count || R.Stack[at + 1 + k].IsUndefined || Whole(R.Stack[at + 1 + k], out whole);
		}

		// ---- options ----

		// GetOptionsObject: undefined stays undefined, and none of the operations below asks that.
		bool Options(Value v) { return v.IsUndefined || v.HasProperties || R.FailType("The options must be an object or undefined"); }

		// GetOption for one of the texts in names: its place there.
		bool Option(Value options, string key, string[] names, int missing, out int which)
		{
			Value v;
			string text;
			which = missing;

			if (options.IsUndefined)
				return true;

			if (!Get(options, key, out v))
				return false;

			if (v.IsUndefined)
				return true;

			if ((text = R.ToText(ref v)) == null)
				return false;

			for (which = names.Length - 1; which >= 0 && names[which] != text; which--) { }

			return which >= 0 || FailRange("Value " + Runtime.Shortened(text) + " out of range for the option " + key);
		}

		static readonly string[] s_Overflow = { "constrain", "reject" };
		static readonly string[] s_Modes = { "ceil", "floor", "expand", "trunc", "halfCeil", "halfFloor", "halfExpand", "halfTrunc", "halfEven" };
		// The place is that of the Unit, or ten more, or twenty for auto.
		static readonly string[] s_Units = { "year", "month", "week", "day", "hour", "minute", "second", "millisecond", "microsecond", "nanosecond",
			"years", "months", "weeks", "days", "hours", "minutes", "seconds", "milliseconds", "microseconds", "nanoseconds", "auto" };

		// Of a day and smaller units: nanoseconds, and what the increment of a rounding has to divide.
		static readonly long[] s_Lengths = { 0, 0, 0, NsPerDay, 3600000000000, 60000000000, 1000000000, 1000000, 1000, 1 };
		static readonly int[] s_Increments = { 0, 0, 0, 0, 24, 60, 60, 1000, 1000, 1000 };
		internal const long NsPerDay = 86400000000000;

		// With the check that the options are an object.
		bool OverflowOption(Value options, out bool rejects)
		{
			int which = 0;
			bool ok = Options(options) && Option(options, "overflow", s_Overflow, 0, out which);
			rejects = which == 1;
			return ok;
		}

		bool ModeOption(Value options, Rounding missing, out Rounding mode)
		{
			int which;
			bool ok = Option(options, "roundingMode", s_Modes, (int)missing, out which);
			mode = (Rounding)which;
			return ok;
		}

		// GetRoundingIncrementOption.
		bool IncrementOption(Value options, out double increment)
		{
			Value v;
			increment = 1;

			if (options.IsUndefined)
				return true;

			if (!Get(options, "roundingIncrement", out v))
				return false;

			if (v.IsUndefined)
				return true;

			return Whole(v, out increment) && (increment >= 1 && increment <= 1e9 || FailRange("roundingIncrement is not from 1 to 1000000000"));
		}

		// GetTemporalUnitValuedOption.
		bool UnitOption(Value options, string key, out Unit unit)
		{
			int which;
			bool ok = Option(options, key, s_Units, 21, out which);
			unit = which < 20 ? (Unit)(which % 10) : which == 20 ? Unit.Auto : Unit.Unset;
			return ok;
		}

		// ValidateTemporalUnitValue: from largest to smallest, and unset. Auto the caller has to allow itself.
		bool IsUnit(Unit unit, string key, Unit largest, Unit smallest)
		{
			return unit == Unit.Unset || unit >= largest && unit <= smallest || FailRange((unit == Unit.Auto ? "auto" : s_Units[(int)unit]) + " is not a valid value for " + key);
		}

		// ValidateTemporalRoundingIncrement.
		bool IsIncrement(double increment, long most, bool canBeMost)
		{
			return increment <= (canBeMost ? most : most - 1) && most % (long)increment == 0 || FailRange("roundingIncrement " + R.NumberText(increment) + " does not divide " + R.NumberText(most) + " into equal parts");
		}

		// For round(..) and total(..): a text is what the option key means.
		bool OptionsOrUnit(Value given, string key, out Value options)
		{
			options = given;

			if (given.IsUndefined)
				return R.FailType("options or a text with a unit are needed");

			if (!given.IsText)
				return Options(given);

			var o = new PlainObject(new Shape(null));
			R.Define(o, R.NameOf(key, true), Flags.All, given);
			options = Value.Of(o);
			return true;
		}

		const int AutoDigits = -1, NoSeconds = -2; // or 0 to 9 digits behind the seconds

		// GetTemporalFractionalSecondDigitsOption.
		bool DigitsOption(Value options, out int digits)
		{
			Value v;
			string text;
			digits = AutoDigits;

			if (options.IsUndefined)
				return true;

			if (!Get(options, "fractionalSecondDigits", out v))
				return false;

			if (v.IsUndefined)
				return true;

			if (v.IsNumber)
			{
				double d = Math.Floor(v.Number);

				if (!(d >= 0 && d <= 9))
					return FailRange("fractionalSecondDigits value is out of range");

				digits = (int)d;
				return true;
			}

			return (text = R.ToText(ref v)) != null && (text == "auto" || FailRange("fractionalSecondDigits value is out of range"));
		}

		// ToSecondsStringPrecisionRecord: the digits to write, and the nanoseconds to round to.
		static long Precision(Unit smallest, ref int digits)
		{
			if (smallest != Unit.Unset)
				digits = smallest == Unit.Minute ? NoSeconds : 3 * (smallest - Unit.Second);

			if (digits == NoSeconds)
				return s_Lengths[(int)Unit.Minute];

			long length = 1;

			for (int k = digits; k >= 0 && k < 9; k++)
				length *= 10;

			return length;
		}

		// ---- rounding ----

		// Whether the size of a number between two steps goes to the larger one. half: what is left against half of a step, -1, 0 or 1. isOdd: the smaller step.
		internal static bool GoesUp(Rounding mode, bool isNegative, int half, bool isOdd)
		{
			switch (mode)
			{
				case Rounding.Ceil: return !isNegative;
				case Rounding.Floor: return isNegative;
				case Rounding.Expand: return true;
				case Rounding.Trunc: return false;
			}

			if (half != 0)
				return half > 0;

			switch (mode)
			{
				case Rounding.HalfCeil: return !isNegative;
				case Rounding.HalfFloor: return isNegative;
				case Rounding.HalfExpand: return true;
				case Rounding.HalfTrunc: return false;
				default: return isOdd;
			}
		}

		// RoundNumberToIncrement. n + step has to fit.
		static long Round(long n, long step, Rounding mode)
		{
			long size = Math.Abs(n), count = size / step, rest = size - count * step;

			if (rest != 0 && GoesUp(mode, n < 0, rest.CompareTo(step - rest), (count & 1) != 0))
				count++;

			return n < 0 ? -count * step : count * step;
		}

		// ---- texts ----

		// At most 20 characters more than the longest one that Temporal writes.
		string Text(Span<char> text)
		{
			R.Charge(24 + 2 * text.Length);
			return text.ToString();
		}

		static void Put(Span<char> text, ref int at, int value, int digits)
		{
			for (int k = at + digits - 1; k >= at; k--, value /= 10)
				text[k] = (char)('0' + value % 10);

			at += digits;
		}
	}
}
