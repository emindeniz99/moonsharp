using System;
using System.Collections.Generic;
using System.Text;

namespace JsEngine
{
	// Intl.DateTimeFormat, and toLocaleString of dates.
	sealed partial class IntlLibrary
	{
		sealed class DateTimeFormat : IntlData
		{
			public IntlLibrary Library;
			public DateTimeFormatter Formatter;

			public bool Format(Runtime r, int at, int n, int to) { return Library.FormatDate(Formatter, r.Argument(at, n, 0)) && Library.GiveText(to, Library.m_Output); }
		}

		// What a caller wants when the options name no part of a date: Date.prototype.toLocaleTimeString wants the time.
		[Flags]
		enum Wants { Date = 1, Time = 2, Both = 3 }

		JsObject m_DateTimeFormatProto;
		Shape m_DateTimeFormats;
		readonly Dictionary<string, DatePatterns> m_DatePatterns = new Dictionary<string, DatePatterns>();

		static readonly string[] s_DateKeys = { "ca", "hc", "nu" }, s_HourCycles = { "h11", "h12", "h23", "h24" }, s_FormatMatchers = { "basic", "best fit" }, s_Styles4 = { "full", "long", "medium", "short" };
		static readonly string[] s_Words = { "narrow", "short", "long" }, s_Numbers = { "2-digit", "numeric" }, s_MonthForms = { "2-digit", "numeric", "narrow", "short", "long" };
		static readonly string[] s_ZoneNames = { "short", "long", "shortOffset", "longOffset", "shortGeneric", "longGeneric" }, s_ZoneLetters = { "z", "zzzz", "O", "OOOO", "v", "vvvv" };
		// The options that name a part, in the order in which they are read and in which resolvedOptions gives them, and the letter of each.
		static readonly string[] s_Parts = { "weekday", "era", "year", "month", "day", "dayPeriod", "hour", "minute", "second", "fractionalSecondDigits", "timeZoneName" };
		const string PartLetters = "EGyMdBhmsSz";

		void SetupDateTimeFormat()
		{
			JsObject all = Class("DateTimeFormat", true, (r, at, n, to) =>
			{
				DateTimeFormatter f;
				Value self = r.Stack[at];
				bool isNew = r.NewTarget != null;

				if (isNew && !r.ReadPrototype(m_DateTimeFormatProto) || !NewDateTimeFormatter(r.Argument(at, n, 0), r.Argument(at, n, 1), Wants.Both, Wants.Date, out f)
					|| !Give(to, m_DateTimeFormats, new DateTimeFormat { Library = this, Formatter = f }, 1000))
					return false;

				return isNew || Chain(self, m_DateTimeFormatProto, to);
			}, out m_DateTimeFormatProto);
			JsObject proto = m_DateTimeFormatProto;
			m_DateTimeFormats = R.NewRoot(proto);
			SupportedLocalesOf(all);

			R.Getter(proto, "format", (r, at, n, to) =>
			{
				DateTimeFormat self;

				if (!ThisDateTimeFormat(at, "format", out self))
					return false;

				if (self.Bound == null)
				{
					r.Charge(JsFunction.Bytes + 64);
					self.Bound = new JsFunction { Name = "", Length = 1, Native = self.Format };
				}

				return r.Return(to, self.Bound);
			});
			R.Method(proto, "formatToParts", 1, (r, at, n, to) =>
			{
				DateTimeFormat self;
				return ThisDateTimeFormat(at, "formatToParts", out self) && FormatDate(self.Formatter, r.Argument(at, n, 0)) && GiveParts(to, m_Output);
			});
			R.Method(proto, "formatRange", 2, (r, at, n, to) => DateRange(at, n, "formatRange") && GiveText(to, m_Output));
			R.Method(proto, "formatRangeToParts", 2, (r, at, n, to) => DateRange(at, n, "formatRangeToParts") && GiveParts(to, m_Output, true));
			R.Method(proto, "resolvedOptions", 0, (r, at, n, to) =>
			{
				DateTimeFormat self;
				return ThisDateTimeFormat(at, "resolvedOptions", out self) && r.Return(to, DateOptions(self.Formatter));
			});

			Value date = Value.Undefined;

			// Date itself has no prototype that C# could ask for, but a script cannot have changed it yet.
			if (!Get(Value.Of(R.Global), "Date", out date) || !Get(date, "prototype", out date))
				return;

			var dates = (JsObject)date.Object;
			LocaleDate(dates, "toLocaleString", Wants.Both, Wants.Both);
			LocaleDate(dates, "toLocaleDateString", Wants.Date, Wants.Date);
			LocaleDate(dates, "toLocaleTimeString", Wants.Time, Wants.Time);
		}

		void LocaleDate(JsObject dates, string name, Wants required, Wants defaults)
		{
			DateTimeFormatter last = null; // as LocaleNumber
			string lastLocale = null;

			R.Method(dates, name, 0, (r, at, n, to) =>
			{
				var data = DataOf<Runtime.DateData>(r.Stack[at]);
				Value locales = r.Argument(at, n, 0), options = r.Argument(at, n, 1);
				string locale = !options.IsUndefined ? null : locales.IsUndefined ? "" : locales.IsString ? (string)locales.Object : null;
				DateTimeFormatter f = last;

				if (data == null)
					return r.FailType("this is not a Date object.");

				double time = data.Time;

				if (double.IsNaN(time))
					return r.Return(to, "Invalid Date");

				if (locale == null || f == null || lastLocale != locale || m_Here == null && f.Zone.Minutes != r.TimeZoneMinutes)
				{
					if (!NewDateTimeFormatter(locales, options, required, defaults, out f))
						return false;

					if (locale != null)
					{
						last = f;
						lastLocale = locale;
					}
				}

				m_Output.Clear();
				f.Format(time, m_Output);
				return GiveText(to, m_Output);
			});
		}

		bool ThisDateTimeFormat(int at, string name, out DateTimeFormat self)
		{
			Value v = R.Stack[at];
			bool isOne = false;
			self = DataOf<DateTimeFormat>(v);

			if (self != null)
				return true;

			if (v.HasProperties && !Inherits(v, m_DateTimeFormatProto, out isOne) || isOne && !Get(v, m_Fallback, out v))
				return false;

			self = DataOf<DateTimeFormat>(v);
			return self != null || FailThis("DateTimeFormat.prototype." + name, at);
		}

		// The time that a value means: a Date or a number.
		bool TimeOf(Value v, out double time)
		{
			if (!R.ToNumber(ref v, out time))
				return false;

			if (!(Math.Abs(time) <= 8.64e15))
				return FailRange("Invalid time value");

			time = Math.Truncate(time) + 0.0;
			return true;
		}

		bool FormatDate(DateTimeFormatter f, Value v)
		{
			double time = 0;
			ITemporalValue value = TemporalOf(v);

			if (value != null)
			{
				if (!ForTemporal(f, value, out f))
					return false;

				time = value.Milliseconds;
			}
			else if (v.IsUndefined)
				time = Runtime.Now();
			else if (!TimeOf(v, out time))
				return false;

			m_Output.Clear();
			f.Format(time, m_Output);
			return true;
		}

		bool DateRange(int at, int n, string name)
		{
			DateTimeFormat self;
			double from, end;

			if (!ThisDateTimeFormat(at, name, out self))
				return false;

			Value a = R.Argument(at, n, 0), b = R.Argument(at, n, 1);

			if (a.IsUndefined || b.IsUndefined)
				return R.FailType((a.IsUndefined ? "startDate" : "endDate") + " cannot be undefined");

			ITemporalValue first = TemporalOf(a), second = TemporalOf(b);
			DateTimeFormatter f = self.Formatter;

			if (first != null || second != null)
			{
				if (first == null || second == null || first.Kind != second.Kind)
					return R.FailType("a range of Temporal needs two values of one kind");

				if (!ForTemporal(f, first, out _) || !ForTemporal(f, second, out f))
					return false;

				from = first.Milliseconds;
				end = second.Milliseconds;
			}
			else if (!R.ToNumber(ref a, out from) || !R.ToNumber(ref b, out end) || !TimeOf(Value.Of(from), out from) || !TimeOf(Value.Of(end), out end))
				return false;

			m_Output.Clear();
			f.FormatRange(from, end, m_Output);
			return true;
		}

		// ---- the options ----

		bool KnowsDates(LocaleData data, string key, ref string value)
		{
			if (key == "nu")
				return KnowsNumbers(data, key, ref value);

			if (key == "ca")
			{
				value = value ?? "gregory";
				return CalendarData.Has(data, value);
			}

			return value == null || Array.IndexOf(s_HourCycles, value) >= 0;
		}

		// h or H, for the region of a locale: 12 or 24 hours.
		char HourLetterFor(string locale)
		{
			LanguageTag tag = LanguageTag.Parse(WithoutExtensions(locale));
			string region = RegionOf(tag), group = m_Languages.GroupOf("hours.", tag.Language + "-" + region) ?? m_Languages.GroupOf("hours.", region) ?? "H";
			return group[0];
		}

		DatePatterns PatternsFor(LocaleData data, string calendar)
		{
			DatePatterns patterns;
			string key = data.Name + " " + calendar;

			if (!m_DatePatterns.TryGetValue(key, out patterns))
				m_DatePatterns[key] = patterns = new DatePatterns(new CalendarData(data, calendar, m_Languages.Shared));

			return patterns;
		}

		// CreateDateTimeFormat. ownZone: that of a Temporal.ZonedDateTime, which writes it when a script asks for nothing.
		bool NewDateTimeFormatter(Value locales, Value given, Wants required, Wants defaults, out DateTimeFormatter f, string ownZone = null)
		{
			List<string> requested;
			Value options, zone = Value.Undefined;
			string text, calendar, system, cycle;
			int twelve, which;
			f = null;

			if (!Locales(locales, out requested) || !CoerceOptions(given, out options) || !Option(options, "localeMatcher", s_Matchers, "best fit", out text) || !TypeOption(options, "calendar", "ca", out calendar)
				|| !TypeOption(options, "numberingSystem", "nu", out system) || !FlagOption(options, "hour12", out twelve) || !Option(options, "hourCycle", s_HourCycles, null, out cycle))
				return false;

			// hour12 counts more than hourCycle. In Japan the hours of 12 begin with 0.
			if (twelve >= 0)
				cycle = twelve == 0 ? "h23" : Resolve(requested, s_NumberKeys, new string[1], KnowsNumbers).Locale.IndexOf("-JP", StringComparison.Ordinal) >= 0 ? "h11" : "h12";

			Resolved r = Resolve(requested, s_DateKeys, new[] { calendar, cycle, system }, KnowsDates);
			f = new DateTimeFormatter { Data = r.Data, Locale = r.Locale, System = r.Values[2], Patterns = PatternsFor(r.Data, r.Values[0]) };
			f.Dates = f.Patterns.Dates;
			f.Region = RegionOf(LanguageTag.Parse(WithoutExtensions(r.Locale)));
			f.FindZone = FindZone;
			char hour = r.Values[1] == null ? HourLetterFor(r.Locale) : "KhHk"[Array.IndexOf(s_HourCycles, r.Values[1])];

			if (!options.IsUndefined && !Get(options, "timeZone", out zone))
				return false;

			if (ownZone != null)
			{
				if (!zone.IsUndefined)
					return R.FailType("a Temporal.ZonedDateTime has a time zone of its own, so timeZone cannot be an option");

				zone = Value.Of(ownZone);
			}

			if (!SetZone(f, zone))
				return false;

			var skeleton = new StringBuilder();
			bool hasParts = false, hasDate = false, hasTime = false;

			for (int k = 0; k < s_Parts.Length; k++)
			{
				string name = s_Parts[k];

				if (k == 9)
				{
					if (!NumberOption(options, name, 1, 3, 0, out which))
						return false;

					if (which == 0)
						continue;

					skeleton.Append('S', which);
				}
				else
				{
					bool isWord = k < 2 || k == 5;

					if (!Option(options, name, isWord ? s_Words : k == 3 ? s_MonthForms : k == 10 ? s_ZoneNames : s_Numbers, -1, out which))
						return false;

					if (which < 0)
						continue;

					if (k == 10)
						skeleton.Append(s_ZoneLetters[which]);
					else if (isWord || k == 3 && which > 1)
						skeleton.Append(PartLetters[k], isWord ? s_WordLengths[which] : s_WordLengths[which - 2]);
					else
						skeleton.Append(k == 6 ? hour : PartLetters[k], which == 0 ? 2 : 1);
				}

				hasParts = true;
				hasDate |= k == 0 || k >= 2 && k <= 4;
				hasTime |= k >= 5 && k <= 9;
			}

			if (!Option(options, "formatMatcher", s_FormatMatchers, "best fit", out text) || !Option(options, "dateStyle", s_Styles4, -1, out f.DateStyle) || !Option(options, "timeStyle", s_Styles4, -1, out f.TimeStyle))
				return false;

			f.Prepare(m_Languages);
			f.Asked = skeleton.ToString();
			f.Hour = hour;

			if (f.DateStyle >= 0 || f.TimeStyle >= 0)
			{
				if (hasParts)
					return R.FailType("Can't set option " + FirstPart(skeleton[0]) + " when " + (f.DateStyle >= 0 ? "dateStyle" : "timeStyle") + " is used");

				if (required == Wants.Date && f.TimeStyle >= 0 || required == Wants.Time && f.DateStyle >= 0)
					return R.FailType("Invalid option : " + (required == Wants.Date ? "timeStyle" : "dateStyle"));

				SetStyles(f, hour);
				return true;
			}

			bool needsDefaults = !((required & Wants.Date) != 0 && hasDate || (required & Wants.Time) != 0 && hasTime);

			if (needsDefaults && (defaults & Wants.Date) != 0)
				skeleton.Append("yMd");

			if (needsDefaults && (defaults & Wants.Time) != 0)
				skeleton.Append(hour).Append("ms");

			if (needsDefaults && ownZone != null && f.Asked.IndexOfAny(s_ZoneLetter) < 0)
				skeleton.Append('z');

			SetPattern(f, f.Patterns.Best(skeleton.ToString(), true), hour);
			return true;
		}

		static readonly int[] s_WordLengths = { 5, 3, 4 };
		static readonly char[] s_ZoneLetter = { 'z', 'O', 'v' };

		static string FirstPart(char letter)
		{
			int k = PartLetters.IndexOf(letter == 'H' || letter == 'K' || letter == 'k' ? 'h' : letter == 'O' || letter == 'v' ? 'z' : letter);
			return s_Parts[k];
		}

		void SetPattern(DateTimeFormatter f, string pattern, char hour)
		{
			var text = new StringBuilder(pattern);
			bool isQuoted = false, hasHour = false;

			for (int k = 0; k < text.Length; k++)
			{
				char c = text[k];

				if (c == '\'')
					isQuoted = !isQuoted;

				if (isQuoted || c != 'h' && c != 'H' && c != 'K' && c != 'k')
					continue;

				text[k] = hour;
				hasHour = true;
			}

			f.Pattern = text.ToString();
			f.HourLetter = hasHour ? hour : '\0';
			f.Skeleton = DatePatterns.SkeletonOf(f.Pattern);
		}

		void SetStyles(DateTimeFormatter f, char hour)
		{
			string date = f.DateStyle < 0 ? null : f.Dates.Parts("date")[f.DateStyle], time = f.TimeStyle < 0 ? null : f.Dates.Parts("time")[f.TimeStyle];

			// A tag such as de-u-hc-h12 chooses the pattern of the time, "3:04 PM", and an option only changes that of the language: "03:04 PM".
			if (time != null && f.Locale.IndexOf("-hc-", StringComparison.Ordinal) >= 0)
				time = f.Patterns.Best(hour + s_TimeSkeletons[f.TimeStyle]);

			string pattern = date == null ? time : time == null ? date : DatePatterns.Both(f.Dates, f.DateStyle, date, time);

			if (time != null && !IsSameClock(HourOf(time), hour))
			{
				// With another clock than the pattern has, 12 hours and not 24, it is chosen anew.
				string skeleton = DatePatterns.SkeletonOf(pattern).Replace("a", "").Replace("B", "").Replace('h', hour).Replace('H', hour).Replace('K', hour).Replace('k', hour);
				pattern = f.Patterns.Best(skeleton, true);
			}

			SetPattern(f, pattern, hour);
		}

		static readonly string[] s_TimeSkeletons = { "mmsszzzz", "mmssz", "mmss", "mm" };

		static bool IsSameClock(char a, char b) { return (a == 'h' || a == 'K') == (b == 'h' || b == 'K'); }

		static char HourOf(string pattern)
		{
			foreach (char c in pattern)
				if (c == 'h' || c == 'H' || c == 'K' || c == 'k')
					return c;

			return '\0';
		}

		readonly JsZones m_Zones; // what the game gave, or null
		readonly Dictionary<string, DateZone> m_DateZones = new Dictionary<string, DateZone>(StringComparer.OrdinalIgnoreCase); // those with names that were found: some hundred at most
		DateZone m_Here; // the zone of the player when the game named it, or null: then the offset that the engine has

		// UTC, +03:00, Europe/Berlin or, without one, the zone of the player.
		bool SetZone(DateTimeFormatter f, Value v)
		{
			if (v.IsUndefined)
			{
				f.Zone = m_Here ?? new DateZone(R.TimeZoneMinutes, R.TimeZoneMinutes == 0 ? "UTC" : OffsetName(R.TimeZoneMinutes));
				return true;
			}

			string text = R.ToText(ref v);
			int minutes;

			if (text == null)
				return false;

			if (!ReadOffset(text, out minutes))
				return FindZone(text, out f.Zone);

			f.Zone = new DateZone(minutes, OffsetName(minutes));
			return true;
		}

		bool FindZone(string name, out DateZone zone)
		{
			zone = FindZone(name);
			return zone != null || FailRange("Invalid time zone specified: " + Runtime.Shortened(name) + JsZones.Advice(m_Zones));
		}

		DateZone FindZone(string name)
		{
			DateZone zone;

			if (m_DateZones.TryGetValue(name, out zone))
				return zone;

			R.Charge(name.Length);
			ZoneRules rules = ZoneRules.OfUtc(name) ?? m_Zones?.Find(name);

			if (rules == null)
				return null;

			m_DateZones[name] = zone = new DateZone(rules, m_Languages.Zones);
			R.Charge(zone.Bytes);
			return zone;
		}

		static string OffsetName(int minutes)
		{
			int size = Math.Abs(minutes);
			return (minutes < 0 ? "-" : "+") + (char)('0' + size / 600) + (char)('0' + size / 60 % 10) + ":" + (char)('0' + size % 60 / 10) + (char)('0' + size % 10);
		}

		// +hh, +hhmm or +hh:mm.
		static bool ReadOffset(string s, out int minutes)
		{
			minutes = 0;

			if (s.Length != 3 && s.Length != 5 && s.Length != 6 || s[0] != '+' && s[0] != '-' || s.Length == 6 && s[3] != ':')
				return false;

			string digits = s.Length == 6 ? s.Substring(1, 2) + s.Substring(4) : s.Substring(1);

			foreach (char c in digits)
				if (c < '0' || c > '9')
					return false;

			int hours = 10 * (digits[0] - '0') + digits[1] - '0', rest = digits.Length > 2 ? 10 * (digits[2] - '0') + digits[3] - '0' : 0;
			minutes = (s[0] == '-' ? -1 : 1) * (60 * hours + rest);
			return hours < 24 && rest < 60;
		}

		// ---- resolvedOptions ----

		JsObject DateOptions(DateTimeFormatter f)
		{
			PlainObject o = NewObject();
			Put(o, "locale", f.Locale);
			Put(o, "calendar", f.Dates.Name);
			Put(o, "numberingSystem", f.System);
			Put(o, "timeZone", f.Zone.Id);

			if (f.HourLetter != '\0')
			{
				Put(o, "hourCycle", s_HourCycles["KhHk".IndexOf(f.HourLetter)]);
				Put(o, "hour12", Value.Of(f.HourLetter == 'h' || f.HourLetter == 'K'));
			}

			if (f.DateStyle < 0 && f.TimeStyle < 0)
				for (int k = 0; k < s_Parts.Length; k++)
				{
					char letter = k == 6 ? f.HourLetter : PartLetters[k];
					int length = 0;

					foreach (char c in f.Skeleton)
						if (c == letter || k == 0 && c == 'c' || k == 3 && c == 'L' || k == 10 && (c == 'O' || c == 'v'))
						{
							letter = c;
							length++;
						}

					// A calendar has an era in each of its patterns, "G", also when nobody asked for one.
					if (length == 0 || k == 1 && length < 3)
						continue;

					if (k == 9)
						Put(o, s_Parts[k], Value.Of((double)length));
					else if (k == 10)
						Put(o, s_Parts[k], s_ZoneNames[Array.IndexOf(s_ZoneLetters, new string(letter, length))]);
					else if (k < 2 || k == 5 || k == 3 && length > 2)
						Put(o, s_Parts[k], length == 5 ? "narrow" : length == 4 ? "long" : "short");
					else
						Put(o, s_Parts[k], length == 2 ? "2-digit" : "numeric");
				}

			Put(o, "dateStyle", f.DateStyle < 0 ? null : s_Styles4[f.DateStyle]);
			Put(o, "timeStyle", f.TimeStyle < 0 ? null : s_Styles4[f.TimeStyle]);
			return o;
		}
	}
}
