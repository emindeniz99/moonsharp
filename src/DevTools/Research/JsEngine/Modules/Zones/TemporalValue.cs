namespace JsEngine
{
	// What Intl has to know of an object of Temporal to write it. It is here because a game can have one of the two modules without the other.

	enum TemporalKind { Date, DateTime, YearMonth, MonthDay, Zoned, Time, Instant }

	// The Data of a PlainObject that is no Duration.
	interface ITemporalValue
	{
		TemporalKind Kind { get; }

		// Since 1970, rounded down. For the kinds without a zone as if they were in UTC: the first millisecond of a date, a year and month or a month and day, and a time on 1970-01-01.
		double Milliseconds { get; }

		string Calendar { get; } // iso8601. Of a time and an instant too, which have none

		string ZoneId { get; } // of Zoned, else null
	}

	interface ITemporalDuration
	{
		double[] Parts { get; } // years, months, weeks, days, hours, minutes, seconds, milliseconds, microseconds, nanoseconds: all of one sign. Do not change it
	}
}
