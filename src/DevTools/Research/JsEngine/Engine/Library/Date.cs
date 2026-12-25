using System;

namespace JsEngine
{
	// Date. Local time is that of one zone, which the host sets: a script gives the same texts on every machine, and nobody's zone is told to it unasked.
	sealed partial class Runtime
	{
		// Minutes east of Greenwich, the whole year, and the name that Date.prototype.toString writes behind them.
		public int TimeZoneMinutes;
		public string TimeZoneName = "Coordinated Universal Time";

		const long DayMs = 86400000;
		const string Weekdays = "SunMonTueWedThuFriSat", Months = "JanFebMarAprMayJunJulAugSepOctNovDec";
		// The parts of a time, as Date.UTC takes them.
		const int Year = 0, Month = 1, Day = 2, Hour = 3, Minute = 4, Second = 5, Milli = 6, Weekday = 7;

		// Milliseconds since 1970 in UTC, or NaN.
		sealed class DateData
		{
			public double Time;
		}

		void SetupDate()
		{
			JsObject proto = NewProto();
			var shape = new Shape(proto);
			JsFunction constructor = Constructor("Date", 7, proto, (r, at, n, to) =>
			{
				double time = Now();

				if (r.NewTarget == null)
					return r.Return(to, Value.Of(r.DateText(time, true, true)));

				if (n == 1)
				{
					Value v = r.Stack[at + 1];
					var other = v.IsObject ? ((PlainObject)v.Object).Data as DateData : null;

					if (other != null)
						time = other.Time;
					else if (!r.ToPrimitive(ref v, false, out v, "default"))
						return false;
					else if (v.IsText)
					{
						string s = Rope.TextOf(v.Object);

						if (!r.Work(s.Length))
							return false;

						time = r.ParseDate(s);
					}
					else if (r.ToNumber(ref v, out time))
						time = Clip(time);
					else
						return false;
				}
				else if (n > 1)
				{
					if (!r.PartsArgument(at, n, out time))
						return false;

					time = Clip(time - r.TimeZoneMinutes * 60000.0);
				}

				r.Charge(PlainObject.Bytes + 24);
				return r.Return(to, Value.Of(new PlainObject(shape) { Data = new DateData { Time = time } }));
			});
			JsObject date = PropertiesOf(constructor);
			Method(date, "now", 0, (r, at, n, to) => r.ReturnNumber(to, Now()));
			Method(date, "parse", 1, (r, at, n, to) =>
			{
				string s = "undefined";
				return (n == 0 || r.ToText(ref r.Stack[at + 1], out s)) && r.Work(s.Length) && r.ReturnNumber(to, r.ParseDate(s));
			});
			Method(date, "UTC", 7, (r, at, n, to) => { double time; return r.PartsArgument(at, n, out time) && r.ReturnNumber(to, Clip(time)); });

			Method(proto, "getTime", 0, (r, at, n, to) => { DateData o; return r.ThisDate(at, out o) && r.ReturnNumber(to, o.Time); });
			Method(proto, "valueOf", 0, (r, at, n, to) => { DateData o; return r.ThisDate(at, out o) && r.ReturnNumber(to, o.Time); });
			Method(proto, "setTime", 1, (r, at, n, to) =>
			{
				DateData o;
				double time;
				return r.ThisDate(at, out o) && r.NumberArgument(at, n, 0, out time) && r.ReturnNumber(to, o.Time = Clip(time));
			});
			Method(proto, "getTimezoneOffset", 0, (r, at, n, to) =>
			{
				DateData o;
				return r.ThisDate(at, out o) && r.ReturnNumber(to, double.IsNaN(o.Time) ? double.NaN : 0.0 - r.TimeZoneMinutes);
			});

			AddPart(proto, "FullYear", Year, 3);
			AddPart(proto, "Month", Month, 2);
			AddPart(proto, "Date", Day, 1);
			AddPart(proto, "Hours", Hour, 4);
			AddPart(proto, "Minutes", Minute, 3);
			AddPart(proto, "Seconds", Second, 2);
			AddPart(proto, "Milliseconds", Milli, 1);
			AddPart(proto, "Day", Weekday, 0);
			Method(proto, "getYear", 0, (r, at, n, to) => { DateData o; return r.ThisDate(at, out o) && r.ReturnNumber(to, r.PartOf(o.Time, Year, true) - 1900); });
			Method(proto, "setYear", 1, (r, at, n, to) =>
			{
				DateData o;
				double year;

				if (!r.ThisDate(at, out o) || !r.NumberArgument(at, n, 0, out year))
					return false;

				if (n > 0)
					r.Stack[at + 1].SetNumber(FullYear(year));

				return r.SetParts(at, Math.Min(n, 1), to, Year, 1, true);
			});

			Method(proto, "toString", 0, (r, at, n, to) => { DateData o; return r.ThisDate(at, out o) && r.Return(to, Value.Of(r.DateText(o.Time, true, true))); });
			Method(proto, "toDateString", 0, (r, at, n, to) => { DateData o; return r.ThisDate(at, out o) && r.Return(to, Value.Of(r.DateText(o.Time, true, false))); });
			Method(proto, "toTimeString", 0, (r, at, n, to) => { DateData o; return r.ThisDate(at, out o) && r.Return(to, Value.Of(r.DateText(o.Time, false, true))); });
			Method(proto, "toLocaleString", 0, (r, at, n, to) => { DateData o; return r.ThisDate(at, out o) && r.Return(to, Value.Of(r.LocaleDate(o.Time, true, true))); });
			Method(proto, "toLocaleDateString", 0, (r, at, n, to) => { DateData o; return r.ThisDate(at, out o) && r.Return(to, Value.Of(r.LocaleDate(o.Time, true, false))); });
			Method(proto, "toLocaleTimeString", 0, (r, at, n, to) => { DateData o; return r.ThisDate(at, out o) && r.Return(to, Value.Of(r.LocaleDate(o.Time, false, true))); });
			JsFunction utc = Method(proto, "toUTCString", 0, (r, at, n, to) => { DateData o; return r.ThisDate(at, out o) && r.Return(to, Value.Of(r.UtcText(o.Time))); });
			Define(proto, NameOf("toGMTString", true), Flags.Writable | Flags.Configurable, Value.Of(utc));
			Method(proto, "toISOString", 0, (r, at, n, to) =>
			{
				DateData o;

				if (!r.ThisDate(at, out o))
					return false;

				return double.IsNaN(o.Time) ? r.Fail("RangeError", "Invalid time value") : r.Return(to, Value.Of(r.IsoText(o.Time)));
			});
			Name iso = NameOf("toISOString", true);
			Method(proto, "toJSON", 1, (r, at, n, to) =>
			{
				Value self = r.Stack[at], time;
				int own;

				if (!r.ToPrimitive(ref self, false, out time))
					return false;

				if (time.IsNumber && !IsFinite(time.Number))
					return r.Return(to, Value.Null);

				if (!r.Reserve(1, out own) || !r.Get(ref self, iso, own))
					return false;

				return r.Stack[own].IsFunction ? r.CallWith((JsFunction)r.Stack[own].Object, self, 0, Value.Undefined, to) : r.FailType("toISOString is not a function");
			});
			Method(proto, SymbolToPrimitive, "[Symbol.toPrimitive]", 1, (r, at, n, to) =>
			{
				Value hint = r.Argument(at, n, 0), result;
				string wanted = hint.IsText ? Rope.TextOf(hint.Object) : "";

				if (!r.Stack[at].HasProperties || wanted != "default" && wanted != "string" && wanted != "number")
					return r.FailType("Invalid hint: " + r.TextOf(hint));

				return r.AskForPrimitive(r.Stack[at], wanted != "number", out result) && r.Return(to, result);
			}, Flags.Configurable);
		}

		static double Now() { return Math.Floor((DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds); }

		bool ThisDate(int at, out DateData o)
		{
			return ThisData(at, "this method of Date", out o);
		}

		// getHours, setHours and the two for UTC. A setter takes so many parts from this one on.
		void AddPart(JsObject proto, string name, int part, int count)
		{
			foreach (bool local in new[] { true, false })
			{
				bool isLocal = local;
				string utc = local ? "" : "UTC";
				Method(proto, "get" + utc + name, 0, (r, at, n, to) => { DateData o; return r.ThisDate(at, out o) && r.ReturnNumber(to, r.PartOf(o.Time, part, isLocal)); });

				if (count > 0)
					Method(proto, "set" + utc + name, count, (r, at, n, to) => r.SetParts(at, n, to, part, count, isLocal));
			}
		}

		double PartOf(double time, int part, bool local)
		{
			return double.IsNaN(time) ? time : PartOf((long)time + (local ? TimeZoneMinutes * 60000L : 0), part);
		}

		static long FloorDivide(long a, long b) { return a >= 0 ? a / b : -((b - 1 - a) / b); }

		static int PartOf(long time, int part)
		{
			long day = FloorDivide(time, DayMs);
			int rest = (int)(time - day * DayMs);

			switch (part)
			{
				case Hour: return rest / 3600000;
				case Minute: return rest / 60000 % 60;
				case Second: return rest / 1000 % 60;
				case Milli: return rest % 1000;
				case Weekday: return (int)(day + 4 - 7 * FloorDivide(day + 4, 7));
			}

			// Years that begin in March, in groups of 400: the leap day is the last day of one.
			day += 719468;
			long group = FloorDivide(day, 146097);
			int inGroup = (int)(day - group * 146097), year = (inGroup - inGroup / 1460 + inGroup / 36524 - inGroup / 146096) / 365;
			int inYear = inGroup - (365 * year + year / 4 - year / 100), month = (5 * inYear + 2) / 153;

			if (part == Day)
				return inYear - (153 * month + 2) / 5 + 1;

			return part == Month ? (month + 2) % 12 : (int)(year + group * 400) + (month >= 10 ? 1 : 0);
		}

		// Days from 1970 to the first of a month, 0 for January.
		static long DaysTo(long year, int month)
		{
			if (month < 2)
				year--;

			long group = FloorDivide(year, 400);
			int inGroup = (int)(year - group * 400);
			return group * 146097 + inGroup * 365 + inGroup / 4 - inGroup / 100 + (153 * ((month + 10) % 12) + 2) / 5 - 719468;
		}

		// MakeDate(MakeDay(..), MakeTime(..)) of the first seven, which can be any numbers.
		static double TimeOf(double[] parts)
		{
			for (int k = 0; k < 7; k++)
			{
				if (!IsFinite(parts[k]))
					return double.NaN;

				parts[k] = parts[k] < 0 ? Math.Ceiling(parts[k]) : Math.Floor(parts[k]);
			}

			double years = Math.Floor(parts[Month] / 12), year = parts[Year] + years;

			// No day of the month brings one back from further away than this.
			if (Math.Abs(year) > 1e9)
				return double.NaN;

			double day = DaysTo((long)year, (int)(parts[Month] - 12 * years)) + (parts[Day] - 1);
			return day * DayMs + (parts[Hour] * 3600000 + parts[Minute] * 60000 + parts[Second] * 1000 + parts[Milli]);
		}

		static double Clip(double time)
		{
			return Math.Abs(time) <= 8.64e15 ? (time < 0 ? Math.Ceiling(time) : Math.Floor(time)) + 0.0 : double.NaN;
		}

		static double FullYear(double year)
		{
			double whole = year < 0 ? Math.Ceiling(year) : Math.Floor(year);
			return whole >= 0 && whole <= 99 ? 1900 + whole : year;
		}

		// year, month, day.. as arguments, taken for UTC.
		bool PartsArgument(int at, int count, out double time)
		{
			var parts = new double[] { double.NaN, 0, 1, 0, 0, 0, 0 };
			time = 0;

			for (int k = 0; k < count && k < 7; k++)
				if (!ToNumber(ref Stack[at + 1 + k], out parts[k]))
					return false;

			parts[Year] = FullYear(parts[Year]);
			time = TimeOf(parts);
			return true;
		}

		bool SetParts(int at, int count, int to, int first, int most, bool local)
		{
			DateData o;
			var given = new double[most];

			if (!ThisDate(at, out o))
				return false;

			double time = o.Time; // before a script is asked, which can set it: so the language wants it, V8 reads it after
			given[0] = double.NaN;

			for (int k = 0; k < count && k < most; k++)
				if (!ToNumber(ref Stack[at + 1 + k], out given[k]))
					return false;

			// Only a year makes a date of what is none.
			if (double.IsNaN(time) && first != Year)
				return ReturnNumber(to, time);

			double shift = local ? TimeZoneMinutes * 60000.0 : 0;
			var parts = new double[7];

			for (int k = 0; k < 7; k++)
				parts[k] = double.IsNaN(time) ? k == Day ? 1 : 0 : PartOf((long)(time + shift), k);

			for (int k = 0; k < Math.Max(count, 1) && k < most; k++)
				parts[first + k] = given[k];

			return ReturnNumber(to, o.Time = Clip(TimeOf(parts) - shift));
		}

		// ---- to text ----

		// The number with so many digits at least.
		static void Put(Span<char> text, ref int at, int value, int digits)
		{
			int length = 1;

			for (int rest = value / 10; rest > 0; rest /= 10)
				length++;

			length = Math.Max(length, digits);

			for (int k = at + length - 1; k >= at; k--, value /= 10)
				text[k] = (char)('0' + value % 10);

			at += length;
		}

		static void Put(Span<char> text, ref int at, string part)
		{
			part.AsSpan().CopyTo(text.Slice(at));
			at += part.Length;
		}

		static void PutYear(Span<char> text, ref int at, int year)
		{
			if (year < 0)
				text[at++] = '-';

			Put(text, ref at, Math.Abs(year), 4);
		}

		static void PutTime(Span<char> text, ref int at, long time)
		{
			Put(text, ref at, PartOf(time, Hour), 2);
			text[at++] = ':';
			Put(text, ref at, PartOf(time, Minute), 2);
			text[at++] = ':';
			Put(text, ref at, PartOf(time, Second), 2);
		}

		string ChargeText(Span<char> text)
		{
			Charge(24 + 2 * text.Length);
			return text.ToString();
		}

		// Tue Dec 24 2024 and 12:00:00 GMT+0300 (name), or one of them.
		string DateText(double time, bool date, bool clock)
		{
			if (double.IsNaN(time))
				return "Invalid Date";

			Span<char> text = stackalloc char[64];
			long local = (long)time + TimeZoneMinutes * 60000L;
			int at = 0;

			if (date)
			{
				Put(text, ref at, Weekdays.Substring(3 * PartOf(local, Weekday), 3));
				text[at++] = ' ';
				Put(text, ref at, Months.Substring(3 * PartOf(local, Month), 3));
				text[at++] = ' ';
				Put(text, ref at, PartOf(local, Day), 2);
				text[at++] = ' ';
				PutYear(text, ref at, PartOf(local, Year));
			}

			if (!clock)
				return ChargeText(text.Slice(0, at));

			if (date)
				text[at++] = ' ';

			PutTime(text, ref at, local);
			Put(text, ref at, TimeZoneMinutes < 0 ? " GMT-" : " GMT+");
			Put(text, ref at, Math.Abs(TimeZoneMinutes) / 60 * 100 + Math.Abs(TimeZoneMinutes) % 60, 4);
			return ChargeText(text.Slice(0, at)) + " (" + TimeZoneName + ")";
		}

		// Tue, 24 Dec 2024 09:00:00 GMT
		string UtcText(double time)
		{
			if (double.IsNaN(time))
				return "Invalid Date";

			Span<char> text = stackalloc char[40];
			var utc = (long)time;
			int at = 0;
			Put(text, ref at, Weekdays.Substring(3 * PartOf(utc, Weekday), 3));
			Put(text, ref at, ", ");
			Put(text, ref at, PartOf(utc, Day), 2);
			text[at++] = ' ';
			Put(text, ref at, Months.Substring(3 * PartOf(utc, Month), 3));
			text[at++] = ' ';
			PutYear(text, ref at, PartOf(utc, Year));
			text[at++] = ' ';
			PutTime(text, ref at, utc);
			Put(text, ref at, " GMT");
			return ChargeText(text.Slice(0, at));
		}

		// 2024-12-24T09:00:00.000Z, and +012024-.. for years beyond four digits.
		string IsoText(double time)
		{
			Span<char> text = stackalloc char[32];
			var utc = (long)time;
			int at = 0, year = PartOf(utc, Year);
			bool isLong = year < 0 || year > 9999;

			if (isLong)
				text[at++] = year < 0 ? '-' : '+';

			Put(text, ref at, Math.Abs(year), isLong ? 6 : 4);
			text[at++] = '-';
			Put(text, ref at, PartOf(utc, Month) + 1, 2);
			text[at++] = '-';
			Put(text, ref at, PartOf(utc, Day), 2);
			text[at++] = 'T';
			PutTime(text, ref at, utc);
			text[at++] = '.';
			Put(text, ref at, PartOf(utc, Milli), 3);
			text[at++] = 'Z';
			return ChargeText(text.Slice(0, at));
		}

		// As American English writes it, whatever language and options are asked for: 12/24/2024, 3:04:05 PM.
		string LocaleDate(double time, bool date, bool clock)
		{
			if (double.IsNaN(time))
				return "Invalid Date";

			Span<char> text = stackalloc char[40];
			long local = (long)time + TimeZoneMinutes * 60000L;
			int at = 0;

			if (date)
			{
				int year = PartOf(local, Year);
				Put(text, ref at, PartOf(local, Month) + 1, 1);
				text[at++] = '/';
				Put(text, ref at, PartOf(local, Day), 1);
				text[at++] = '/';
				Put(text, ref at, year > 0 ? year : 1 - year, 1);
			}

			if (date && clock)
				Put(text, ref at, ", ");

			if (clock)
			{
				int hour = PartOf(local, Hour), start = at;
				PutTime(text, ref at, local);
				int twelve = (hour + 11) % 12 + 1;
				text[start] = (char)('0' + twelve / 10);
				text[start + 1] = (char)('0' + twelve % 10);

				if (twelve < 10)
				{
					text.Slice(start + 1, at - start - 1).CopyTo(text.Slice(start));
					at--;
				}

				Put(text, ref at, hour < 12 ? " AM" : " PM");
			}

			return ChargeText(text.Slice(0, at));
		}

		// ---- from text ----

		// Date.parse: the form of the language first, then what V8 takes besides.
		double ParseDate(string s)
		{
			var reader = new DateReader(s);
			return reader.Read() ? Clip(TimeOf(reader.Parts) - (reader.HasZone ? reader.Zone : TimeZoneMinutes) * 60000.0) : double.NaN;
		}

		sealed class DateReader
		{
			public double[] Parts;
			public bool HasZone;
			public int Zone; // minutes
			readonly string m_Text;
			int m_At;
			// The numbers of the day so far, in the order in which they stand there.
			readonly int[] m_Days = new int[3];
			int m_DayCount;

			public DateReader(string s) { m_Text = s; }

			bool Skip(char c)
			{
				if (m_At >= m_Text.Length || m_Text[m_At] != c)
					return false;

				m_At++;
				return true;
			}

			char Peek { get { return m_At < m_Text.Length ? m_Text[m_At] : '\0'; } }

			bool AtDigit { get { return (uint)(Peek - '0') <= 9; } }

			// Exactly so many digits, as a number from least to most: a part of the time.
			bool Digits(int count, int least, int most, int part)
			{
				int value = 0;

				for (int k = 0; k < count; k++, m_At++)
				{
					if (!AtDigit)
						return false;

					value = 10 * value + (Peek - '0');
				}

				Parts[part] = value;
				return value >= least && value <= most;
			}

			// A number of exactly so many digits from least to most is the next one of the day.
			bool DayPart(int count, int least, int most, int sign = 1)
			{
				int value = 0, end = m_At;

				for (; end < m_Text.Length && (uint)(m_Text[end] - '0') <= 9 && end - m_At <= count; end++)
					value = 10 * value + (m_Text[end] - '0');

				if (end - m_At != count || value < least || value > most)
					return false;

				m_At = end;
				m_Days[m_DayCount++] = sign * value;
				return true;
			}

			// 2024-12-24T09:00:00.000Z with everything after the year left out, or parts of the time and the zone. Without a time it is UTC, with one local time.
			// What is something else after the day goes on in the free form.
			public bool Read()
			{
				if (AtDigit ? DayPart(4, 0, 9999) : Peek == '+' || Peek == '-')
				{
					if (m_DayCount == 0)
					{
						int sign = Peek == '-' ? -1 : 1;
						m_At++;

						if (!DayPart(6, sign < 0 ? 1 : 0, 999999, sign))
							return ReadFree();
					}

					if (Skip('-') && (!DayPart(2, 1, 12) || Skip('-') && !DayPart(2, 1, 31)))
						return ReadFree();
				}

				if (m_DayCount == 0 || m_At < m_Text.Length && (Peek | 32) != 't')
					return ReadFree();

				Parts = new double[] { m_Days[0], m_DayCount > 1 ? m_Days[1] - 1 : 0, m_DayCount > 2 ? m_Days[2] : 1, 0, 0, 0, 0 };
				HasZone = true;
				return m_At == m_Text.Length || ReadIsoTime();
			}

			bool ReadIsoTime()
			{
				m_At++;

				if (!Digits(2, 0, 24, Hour) || !Skip(':') || !Digits(2, 0, 59, Minute) || Skip(':') && (!Digits(2, 0, 59, Second) || Skip('.') && !Fraction()))
					return false;

				if (Parts[Hour] == 24 && Parts[Minute] + Parts[Second] + Parts[Milli] > 0)
					return false;

				HasZone = m_At < m_Text.Length;

				if (HasZone && !Skip('Z') && !Skip('z'))
				{
					bool west = Peek == '-';

					if (!Skip('+') && !Skip('-'))
						return false;

					double hour = Parts[Hour], minute = Parts[Minute];

					// V8 takes +0300 too.
					if (!Digits(2, 0, 23, Hour) || !Skip(':') && !AtDigit || !Digits(2, 0, 59, Minute))
						return false;

					Zone = (int)(Parts[Hour] * 60 + Parts[Minute]) * (west ? -1 : 1);
					Parts[Hour] = hour;
					Parts[Minute] = minute;
				}

				return m_At == m_Text.Length;
			}

			// The digits after a point, as milliseconds.
			bool Fraction()
			{
				int value = 0, count = 0;

				for (; AtDigit; m_At++, count++)
					value = count < 3 ? 10 * value + (Peek - '0') : value;

				for (int k = count; k < 3; k++)
					value *= 10;

				Parts[Milli] = value;
				return count > 0;
			}

			// Words with their meaning: a month from 0 on, 100 and 112 for AM and PM, 200 and 1000 + minutes for a zone.
			static int Meaning(string s, int from, int length)
			{
				const string words = "jan 0 feb 1 mar 2 apr 3 may 4 jun 5 jul 6 aug 7 sep 8 oct 9 nov 10 dec 11 am 100 pm 112 z 1000 ut 1000 utc 1000 gmt 1000 cdt 700 cst 640 edt 760 est 700 mdt 640 mst 580 pdt 580 pst 520 ";
				string word = s.Substring(from, Math.Min(length, 3)).ToLowerInvariant() + " ";
				int at = (" " + words).IndexOf(" " + word, StringComparison.Ordinal);

				if (at < 0 || word[0] < 'a')
					return -1;

				int end = words.IndexOf(' ', at + word.Length), value = int.Parse(words.Substring(at + word.Length, end - at - word.Length));
				return length > 3 && value > 11 ? -1 : value;
			}

			// Tue Dec 24 2024 12:00:00 GMT+0300 (name), Dec 24, 2024 3:04 PM, 12/24/2024, 2024/12/24 and the like, by the rules of V8's parser: words before the first
			// number and what is in parentheses do not count, years below 50 are of this century, and month and day can be left out.
			bool ReadFree()
			{
				int[] days = m_Days;
				var times = new int[4];
				int dayCount = m_DayCount, timeCount = 0, month = -1, half = -1, zoneSign = 0, zoneHour = -1, zoneMinute = -1;
				bool hasNumber = dayCount > 0;

				while (m_At < m_Text.Length)
				{
					char c = Peek;
					int start = m_At;

					if (AtDigit)
					{
						int n = Number();
						hasNumber = true;

						if (Peek == ':')
						{
							m_At++;

							if (timeCount == 4)
								return false;

							times[timeCount++] = n;

							if (Skip(':'))
							{
								if (timeCount != 1)
									return false;

								times[timeCount++] = 0;
							}
						}
						else if (Peek == '.' && Expects(timeCount, n))
						{
							times[timeCount++] = n;
							m_At++;
							Parts = new double[7];

							if (!Fraction())
								return false;

							// In the next place, whichever it is: 1:02.5 has 500 seconds, which no minute has.
							if (timeCount < 4)
								times[timeCount] = (int)Parts[Milli];

							timeCount = 4;
						}
						else if (zoneHour >= 0 && zoneMinute < 0 && n < 60)
							zoneMinute = n;
						else if (Expects(timeCount, n))
						{
							times[timeCount] = n;
							timeCount = 4;

							if (m_At < m_Text.Length && !Numerals.IsSpace(Peek) && (Peek | 32) != 'z' && Peek != '+' && Peek != '-')
								return false;
						}
						else
						{
							if (dayCount == 3)
								return false;

							days[dayCount++] = n;
							Skip('.');
							Skip('-');
						}
					}
					else if ((c | 32) >= 'a' && (c | 32) <= 'z')
					{
						while ((Peek | 32) >= 'a' && (Peek | 32) <= 'z')
							m_At++;

						int meaning = Meaning(m_Text, start, m_At - start);

						if (meaning >= 0 && meaning < 12)
						{
							month = meaning;
							Skip('-');
						}
						else if ((meaning == 100 || meaning == 112) && timeCount > 0)
							half = meaning - 100;
						else if (meaning > 112 && hasNumber)
						{
							HasZone = true;
							zoneSign = meaning < 1000 ? -1 : 1;
							zoneHour = Math.Abs(meaning - 1000) / 60;
							zoneMinute = 0;
						}
						else if (hasNumber || AtDigit)
							return false;
					}
					else if ((c == '+' || c == '-') && (HasZone && zoneHour == 0 && zoneMinute == 0 || timeCount > 0))
					{
						m_At++;
						int first = m_At, n = AtDigit ? Number() : 0, length = m_At - first;
						HasZone = hasNumber = true;
						zoneSign = c == '-' ? -1 : 1;

						if (Peek == ':')
						{
							m_At++;
							zoneHour = n;
							zoneMinute = -1;
						}
						else if (length == 1 || length == 2)
						{
							zoneHour = n;
							zoneMinute = 0;
						}
						else if (length == 3 || length == 4)
						{
							zoneHour = n / 100;
							zoneMinute = n % 100;
						}
						else
							return false;
					}
					else if ((c == '+' || c == '-' || c == ')') && hasNumber)
						return false;
					else if (c == '(')
					{
						int depth = 0;

						do
						{
							depth += Peek == '(' ? 1 : Peek == ')' ? -1 : 0;
							m_At++;
						} while (depth > 0 && m_At < m_Text.Length);
					}
					else
						m_At++;
				}

				if (dayCount == 0)
					return false;

				while (dayCount < 3)
					days[dayCount++] = 1;

				int year, day;

				if (month < 0)
				{
					bool yearFirst = !IsDay(days[0]);
					year = yearFirst ? days[0] : days[2];
					month = (yearFirst ? days[1] : days[0]) - 1;
					day = yearFirst ? days[2] : days[1];
				}
				else
				{
					bool yearFirst = !IsDay(days[0]);
					year = yearFirst ? days[0] : days[1];
					day = yearFirst ? days[1] : days[0];
				}

				if (half >= 0)
				{
					if (times[0] > 12)
						return false;

					times[0] = times[0] % 12 + half;
				}

				if (month < 0 || month > 11 || !IsDay(day) || times[1] > 59 || times[2] > 59 || times[3] > 999 || times[0] > 24 || times[0] == 24 && times[1] + times[2] + times[3] > 0)
					return false;

				Zone = zoneSign * (zoneHour * 60 + Math.Max(zoneMinute, 0));
				Parts = new double[] { year >= 0 && year < 100 ? year + (year < 50 ? 2000 : 1900) : year, month, day, times[0], times[1], times[2], times[3] };
				return true;
			}

			static bool IsDay(int n) { return n >= 1 && n <= 31; }

			static bool Expects(int count, int n) { return (count == 1 || count == 2) && n < 60 || count == 3 && n < 1000; }

			// All digits; those after the first nine that count are left out.
			int Number()
			{
				int value = 0;

				for (; AtDigit; m_At++)
					value = value < 100000000 ? 10 * value + (Peek - '0') : value;

				return value;
			}
		}
	}
}
