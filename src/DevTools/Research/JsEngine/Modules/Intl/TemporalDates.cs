using System;

namespace JsEngine
{
	// Dates and times of Temporal in the formats of Intl: https://tc39.es/proposal-temporal/#sec-temporal-intl. A date has no time, so of what a formatter was asked for only the parts count
	// that the value has, and none of them is a TypeError. The values come over ../Zones/TemporalValue.cs, since a game can have one module without the other.
	sealed partial class IntlLibrary
	{
		// By TemporalKind, without Zoned: the letters of a pattern that a value of the kind has, and the parts that it is written with when a script asks for none.
		static readonly string[] s_KindLetters = { "GyMLEcd", "GyMLEcdaBhHKkmsS", "GyML", "MLd", null, "aBhHKkmsS", "GyMLEcdaBhHKkmsSzOv" };
		static readonly string[] s_KindDefaults = { "yMd", "yMdhms", "yM", "Md", null, "hms", "yMdhms" };
		static readonly string[] s_KindNames = { "PlainDate", "PlainDateTime", "PlainYearMonth", "PlainMonthDay", "ZonedDateTime", "PlainTime", "Instant" };
		static readonly DateZone s_Plain = new DateZone(0, "UTC");

		static ITemporalValue TemporalOf(Value v) { return DataOf<ITemporalValue>(v); }

		// The formatter for a value of Temporal that f stands for, or false with an error.
		bool ForTemporal(DateTimeFormatter f, ITemporalValue value, out DateTimeFormatter other)
		{
			TemporalKind kind = value.Kind;
			other = null;

			if (kind == TemporalKind.Zoned)
				return R.FailType("a Temporal.ZonedDateTime has a time zone of its own: call its toLocaleString, or format its toInstant()");

			bool isPart = kind == TemporalKind.YearMonth || kind == TemporalKind.MonthDay;

			if (kind != TemporalKind.Time && kind != TemporalKind.Instant && (isPart || value.Calendar != "iso8601") && value.Calendar != f.Dates.Name)
				return FailRange("a Temporal." + s_KindNames[(int)kind] + " of the calendar " + value.Calendar + " cannot be written in the calendar " + f.Dates.Name);

			f.ForKinds = f.ForKinds ?? new DateTimeFormatter[7];
			other = f.ForKinds[(int)kind] ?? (f.ForKinds[(int)kind] = NewForKind(f, kind));
			return other != null || R.FailType("nothing of a Temporal." + s_KindNames[(int)kind] + " is among the parts that were asked for");
		}

		DateTimeFormatter NewForKind(DateTimeFormatter f, TemporalKind kind)
		{
			string letters = s_KindLetters[(int)kind], pattern;
			char hour = f.Hour;

			if (f.DateStyle >= 0 || f.TimeStyle >= 0)
			{
				if (kind == TemporalKind.Time ? f.TimeStyle < 0 : f.DateStyle < 0 && kind != TemporalKind.DateTime && kind != TemporalKind.Instant)
					return null;

				string kept = Only(f.Skeleton, letters);
				pattern = kept == f.Skeleton ? f.Pattern : f.Patterns.Best(kept, true);
			}
			else
			{
				string kept = Only(f.Asked, letters);

				// An era and a zone alone are no parts: the usual ones come with them.
				if (Only(kept, "yMLEcdaBhHKkmsS").Length == 0)
				{
					if (Only(f.Asked, "yMLEcdaBhHKkmsS").Length > 0)
						return null;

					kept += s_KindDefaults[(int)kind].Replace('h', hour);
				}

				pattern = f.Patterns.Best(kept, true);
			}

			DateTimeFormatter other = f.For(kind == TemporalKind.Instant ? f.Zone : s_Plain);
			SetPattern(other, pattern, hour);
			return other;
		}

		static string Only(string skeleton, string letters)
		{
			var kept = new System.Text.StringBuilder();

			foreach (char c in skeleton)
				if (letters.IndexOf(c) >= 0)
					kept.Append(c);

			return kept.ToString();
		}

		// toLocaleString of the classes of Temporal, if that module was added before this one.
		void SetupTemporal()
		{
			Value temporal, type, proto;

			if (!Get(Value.Of(R.Global), "Temporal", out temporal) || !temporal.IsObject)
				return;

			for (int k = 0; k <= s_KindNames.Length; k++)
			{
				bool isDuration = k == s_KindNames.Length;
				var kind = (TemporalKind)k;

				if (!Get(temporal, isDuration ? "Duration" : s_KindNames[k], out type) || !Get(type, "prototype", out proto))
					return;

				R.Method((JsObject)proto.Object, "toLocaleString", 0, (r, at, n, to) =>
				{
					Value self = r.Stack[at], locales = r.Argument(at, n, 0), options = r.Argument(at, n, 1);

					if (isDuration)
					{
						DurationFormat duration;

						if (DataOf<ITemporalDuration>(self) == null)
							return r.FailType("this is not a Temporal.Duration");

						if (!NewDurationFormat(locales, options, out duration) || !ToDuration(self))
							return false;

						Write(duration);
						return GiveText(to, m_Output);
					}

					ITemporalValue value = TemporalOf(self);
					DateTimeFormatter f;

					if (value == null || value.Kind != kind)
						return r.FailType("this is not a Temporal." + s_KindNames[(int)kind]);

					Wants wants = kind == TemporalKind.Time ? Wants.Time : kind == TemporalKind.DateTime || kind == TemporalKind.Instant || kind == TemporalKind.Zoned ? Wants.Both : Wants.Date;

					if (!NewDateTimeFormatter(locales, options, wants, wants, out f, kind == TemporalKind.Zoned ? value.ZoneId : null))
						return false;

					if (kind == TemporalKind.Zoned)
					{
						if (value.Calendar != "iso8601" && value.Calendar != f.Dates.Name)
							return FailRange("a Temporal.ZonedDateTime of the calendar " + value.Calendar + " cannot be written in the calendar " + f.Dates.Name);
					}
					else if (!ForTemporal(f, value, out f))
						return false;

					m_Output.Clear();
					f.Format(value.Milliseconds, m_Output);
					return GiveText(to, m_Output);
				});
			}
		}
	}
}
