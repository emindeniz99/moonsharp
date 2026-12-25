// Disable warnings about XML documentation
#pragma warning disable 1591

using System;
using MoonSharp.Interpreter.Execution.VM;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace MoonSharp.Interpreter.CoreLib
{
	/// <summary>
	/// Class implementing time related Lua functions from the 'os' module.
	/// </summary>
	[MoonSharpModule(Namespace = "os")]
	public class OsTimeModule
	{
		static DateTime Time0 = DateTime.UtcNow;
		static DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
		const double MinUnixTime = -62135596800.0, MaxUnixTime = 253402300799.0;

		// In the first and the last hours that DateTime holds, the time zone can lead out of them.
		static bool HasLocalTime(double t)
		{
			if (t >= MinUnixTime + 86400 && t <= MaxUnixTime - 86400)
				return true;

			try
			{
				double local = t + TimeZoneInfo.Local.GetUtcOffset(FromUnixTime(t)).TotalSeconds;
				return local >= MinUnixTime && local <= MaxUnixTime;
			}
			catch (TimeZoneNotFoundException)
			{
				return true; // as UTC, see ToLocal
			}
		}

		private static DateTime FromUnixTime(double unixtime)
		{
			TimeSpan ts = TimeSpan.FromSeconds(unixtime);
			return Epoch + ts;
		}

		[MoonSharpModuleMethod]
		public static DynValue clock(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return executionContext.Result(Math.Max(0.0, (DateTime.UtcNow - Time0).TotalSeconds));
		}

		[MoonSharpModuleMethod]
		public static DynValue difftime(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			if (executionContext.Lua55)
				return executionContext.Result((double)((decimal)Lua55.Library55.Integer(args, 0, "difftime") - Lua55.Library55.Integer(args, 1, "difftime")) + 0.0); // not -0.0

			DynValue t2 = args.AsType(0, "difftime", DataType.Number, false);
			DynValue t1 = args.AsType(1, "difftime", DataType.Number, true);

			if (t1.IsNil())
				return executionContext.Result(t2.Number);

			return executionContext.Result(t2.Number - t1.Number);
		}

		[MoonSharpModuleMethod]
		public static DynValue time(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			DateTime date = DateTime.UtcNow;

			if (args.Count > 0)
			{
				DynValue vt = args.AsType(0, "time", DataType.Table, true);
				if (vt.Type == DataType.Table)
				{
					DateTime? parsed = ParseTimeTable(vt.Table, executionContext.Lua55);

					if (parsed != null)
						parsed = LocalToUtc(parsed.Value, vt.Table.Get("isdst"));

					// A date DateTime cannot hold: nil, as Lua 5.2 returns when mktime fails, and an error since Lua 5.3.
					if (parsed == null)
					{
						if (executionContext.Lua55)
							throw new ScriptRuntimeException("time result cannot be represented in this installation");

						return DynValue.Nil;
					}

					date = parsed.Value;

					// Since Lua 5.3 the table gets the fields of that time: month 13 becomes January.
					if (executionContext.Lua55)
					{
						bool isDst;
						DateTime local = ToLocal(date, out isDst);
						SetFields(executionContext, vt.Table, local, isDst);
					}
				}
			}

			// Whole seconds, as C's time_t; before 1970 they are negative, as os.date reads them.
			double seconds = Math.Floor((date - Epoch).TotalSeconds);

			// An integer since Lua 5.3.
			return executionContext.Lua55 ? executionContext.Result((long)seconds) : executionContext.Result(seconds);
		}

		/// <summary>
		/// The fields of a date table are local time, as os.date("*t") writes them and as C's mktime reads them.
		/// In the hour that the clock repeats when daylight saving ends, the isdst field says which of the two
		/// is meant, so that os.time(os.date("*t", t)) is t; in the hour that the clock skips when it starts,
		/// the time counts on from the hour before.
		/// </summary>
		static DateTime? LocalToUtc(DateTime local, DynValue isdst)
		{
			try
			{
				TimeZoneInfo zone = TimeZoneInfo.Local;
				TimeSpan offset;

				if (zone.IsInvalidTime(local))
				{
					offset = zone.GetUtcOffset(local.AddDays(-1));
				}
				else if (zone.IsAmbiguousTime(local))
				{
					TimeSpan[] offsets = zone.GetAmbiguousTimeOffsets(local);
					TimeSpan standard = offsets[0] < offsets[1] ? offsets[0] : offsets[1];
					TimeSpan daylight = offsets[0] < offsets[1] ? offsets[1] : offsets[0];
					offset = isdst.Type == DataType.Boolean && isdst.Boolean ? daylight : standard;
				}
				else
				{
					offset = zone.GetUtcOffset(local);
				}

				return DateTime.SpecifyKind(local - offset, DateTimeKind.Utc);
			}
			catch (TimeZoneNotFoundException)
			{
				// As in os.date: without a time zone the fields are UTC.
				return DateTime.SpecifyKind(local, DateTimeKind.Utc);
			}
			catch (ArgumentException)
			{
				return null; // the first or last day DateTime holds
			}
		}

		static DateTime? ParseTimeTable(Table t, bool lua55)
		{
			// Lua 5.3 and later read the year first and want integers.
			if (lua55)
			{
				foreach (string field in s_DateFields)
				{
					DynValue v = t.Get(field);
					LuaValue number = v.ToLuaValue();
					long whole = 0;

					if (v.Type == DataType.String && !LuaInteger.TryParseNumber(v.String, out number))
						number = LuaValue.Nil;

					if (v.IsNil() && (field == "year" || field == "month" || field == "day"))
						throw new ScriptRuntimeException("field '{0}' missing in date table", field);

					if (v.IsNotNil() && !Processor.ToInteger(ref number, out whole))
						throw new ScriptRuntimeException("field '{0}' is not an integer", field);

					// C keeps the years from 1900 and the months from 0, each in an int.
					long offset = field == "year" ? 1900 : field == "month" ? 1 : 0;

					if (v.IsNotNil() && (whole >= 0 ? whole - offset > int.MaxValue : whole < int.MinValue + offset))
						throw new ScriptRuntimeException("field '{0}' is out-of-bound", field);
				}
			}

			int sec = GetTimeTableField(t, "sec") ?? 0;
			int min = GetTimeTableField(t, "min") ?? 0;
			int hour = GetTimeTableField(t, "hour") ?? 12;
			int? day = GetTimeTableField(t, "day");
			int? month = GetTimeTableField(t, "month");
			int? year = GetTimeTableField(t, "year");

			if (day == null)
				throw new ScriptRuntimeException("field 'day' missing in date table");

			if (month == null)
				throw new ScriptRuntimeException("field 'month' missing in date table");

			if (year == null)
				throw new ScriptRuntimeException("field 'year' missing in date table");

			if (year == int.MinValue || month == int.MinValue || day == int.MinValue || hour == int.MinValue || min == int.MinValue || sec == int.MinValue)
				return null;

			// Fields outside their usual range move into the next ones, as with C's mktime: month 13 is January
			// of the next year, day 0 the last day of the month before.
			try
			{
				return new DateTime(year.Value, 1, 1).AddMonths(month.Value - 1).AddDays(day.Value - 1)
					.AddHours(hour).AddMinutes(min).AddSeconds(sec);
			}
			catch (ArgumentOutOfRangeException)
			{
				return null;
			}
		}


		static void SetFields(ScriptExecutionContext executionContext, Table t, DateTime time, bool isDst)
		{
			t.Set("year", executionContext.Whole(time.Year));
			t.Set("month", executionContext.Whole(time.Month));
			t.Set("day", executionContext.Whole(time.Day));
			t.Set("hour", executionContext.Whole(time.Hour));
			t.Set("min", executionContext.Whole(time.Minute));
			t.Set("sec", executionContext.Whole(time.Second));
			t.Set("wday", executionContext.Whole(((int)time.DayOfWeek) + 1));
			t.Set("yday", executionContext.Whole(time.DayOfYear));
			t.Set("isdst", DynValue.NewBoolean(isDst));
		}

		static readonly string[] s_DateFields = { "year", "month", "day", "hour", "min", "sec" };

		private static int? GetTimeTableField(Table t, string key)
		{
			DynValue v = t.Get(key);
			double? d = v.CastToNumber();

			// int.MinValue marks a value no int holds (and NaN), whatever the runtime's conversion gives.
			if (d.HasValue)
				return d.Value > int.MinValue && d.Value <= int.MaxValue ? (int)d.Value : int.MinValue;

			return null;
		}

		static DateTime ToLocal(DateTime utc, out bool isDst)
		{
			try
			{
				// Asked with the UTC time: in the hour that comes twice the local time does not tell on .NET 11.
				isDst = TimeZoneInfo.Local.IsDaylightSavingTime(utc);
				return TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.Local);
			}
			catch (TimeZoneNotFoundException)
			{
				// this catches a weird mono bug: https://bugzilla.xamarin.com/show_bug.cgi?id=11817
				// however the behavior is definitely not correct. damn.
				isDst = false;
				return utc;
			}
		}

		[MoonSharpModuleMethod]
		public static DynValue date(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			DateTime reference = DateTime.UtcNow;

			DynValue vformat = args.AsType(0, "date", DataType.String, true);
			DynValue vtime = args.AsType(1, "date", DataType.Number, true);

			string format = (vformat.IsNil()) ? "%c" : vformat.String;

			if (vtime.IsNotNil())
			{
				double t = vtime.Number;

				if (Math.Floor(t) != t && executionContext.Lua55)
					throw ScriptRuntimeException.BadArgument(1, "date", "number has no integer representation");

				// Not a time DateTime holds, in the time zone asked for (or NaN): nil, as Lua 5.2 returns for a time
				// gmtime and localtime cannot convert, and an error since Lua 5.3.
				if (!(t >= MinUnixTime && t <= MaxUnixTime) || !(format.StartsWith("!", StringComparison.Ordinal) || HasLocalTime(t)))
				{
					if (executionContext.Lua55)
						throw new ScriptRuntimeException("date result cannot be represented in this installation");

					return DynValue.Nil;
				}

				reference = FromUnixTime(t);
			}

			bool isDst = false;

			if (format.StartsWith("!", StringComparison.Ordinal))
			{
				format = format.Substring(1);
			}
			else
			{
				reference = ToLocal(reference, out isDst);
			}


			if (format == "*t")
			{
				Table t = new Table(executionContext.GetScript());

				SetFields(executionContext, t, reference, isDst);

				return DynValue.NewTable(t);
			}

			else return executionContext.Result(format.Length < 1024 ? StrFTime(executionContext, format, reference) : LongDate(executionContext, format, reference));
		}

		// The result is up to 24 times as long as the format, and nothing but text is made on the way.
		private static string LongDate(ScriptExecutionContext executionContext, string format, DateTime d)
		{
			try
			{
				return StrFTime(executionContext, format, d);
			}
			catch (OutOfMemoryException)
			{
				throw ScriptRuntimeException.NotEnoughMemory();
			}
		}

		// What .NET writes for a conversion, or null.
		private static string StandardPattern(char conversion)
		{
			switch (conversion)
			{
				case 'a':
					return "ddd";
				case 'A':
					return "dddd";
				case 'b':
				case 'h':
					return "MMM";
				case 'B':
					return "MMMM";
				case 'd':
					return "dd";
				case 'D':
				case 'x':
					return "MM/dd/yy";
				case 'H':
					return "HH";
				case 'I':
					return "hh";
				case 'm':
					return "MM";
				case 'M':
					return "mm";
				case 'p':
					return "tt";
				case 'r':
					return "hh:mm:ss tt";
				case 'R':
					return "HH:mm";
				case 'S':
					return "ss";
				case 'T':
				case 'X':
					return "HH:mm:ss";
				case 'y':
					return "yy";
				default:
					return null;
			}
		}

		private static string StrFTime(ScriptExecutionContext executionContext, string format, DateTime d)
		{
			// ref: http://www.cplusplus.com/reference/ctime/strftime/
			// Names, separators and the calendar are those of the C locale, as in Lua: under the culture of the
			// device, %Y would be 2543 in Thailand for the year 2000.

			StringBuilder sb = new StringBuilder();

			for (int i = 0; i < format.Length; i++)
			{
				char c = format[i];

				if (c != '%')
				{
					sb.Append(c);
					continue;
				}

				// A field takes 0.1 to 1 us, and up to twelve times its two characters.
				executionContext.LibraryWork(8);
				executionContext.CheckBuffer(sb.Length);

				// Lua 5.2's LUA_STRFTIMEOPTIONS. The modifiers E and O change nothing in the C locale.
				int start = i++;
				string conversions = "aAbBcCdDeFgGhHIjmMnprRStTuUVwWxXyYzZ%";

				if (i < format.Length && (format[i] == 'E' || format[i] == 'O'))
					conversions = format[i++] == 'E' ? "cCxXyY" : "deHImMSuUVwWy";

				if (i == format.Length || conversions.IndexOf(format[i]) < 0)
					throw new ScriptRuntimeException("bad argument #1 to 'date' (invalid conversion specifier '{0}')", format.Substring(start));

				c = format[i];

				if (c == '%')
				{
					sb.Append('%');
				}
				else if (StandardPattern(c) != null)
				{
					sb.Append(d.ToString(StandardPattern(c), CultureInfo.InvariantCulture));
				}
				else if (c == 'Y' || c == 'F')
				{
					// Year 1 is "1" in C, and "0001" in .NET.
					sb.Append(d.Year.ToString(CultureInfo.InvariantCulture));

					if (c == 'F')
						sb.Append(d.ToString("-MM-dd", CultureInfo.InvariantCulture));
				}
				else if (c == 'c')
				{
					sb.Append(StrFTime(executionContext, "%a %b %e %H:%M:%S %Y", d));
				}
				else if (c == 'e')
				{
					sb.Append(d.Day.ToString(CultureInfo.InvariantCulture).PadLeft(2));
				}
				else if (c == 'n')
				{
					sb.Append('\n');
				}
				else if (c == 't')
				{
					sb.Append('\t');
				}
				else if (c == 'C')
				{
					sb.Append((int)(d.Year / 100));
				}
				else if (c == 'j')
				{
					sb.Append(d.DayOfYear.ToString("000"));
				}
				else if (c == 'u')
				{
					int weekDay = (int)d.DayOfWeek;
					if (weekDay == 0)
						weekDay = 7;

					sb.Append(weekDay);
				}
				else if (c == 'w')
				{
					int weekDay = (int)d.DayOfWeek;
					sb.Append(weekDay);
				}
				else if (c == 'U')
				{
					// Week number with the first Sunday as the first day of week one (00-53)
					sb.Append(((d.DayOfYear + 6 - (int)d.DayOfWeek) / 7).ToString("00", CultureInfo.InvariantCulture));
				}
				else if (c == 'W')
				{
					// Week number with the first Monday as the first day of week one (00-53)
					sb.Append(((d.DayOfYear + 6 - ((int)d.DayOfWeek + 6) % 7) / 7).ToString("00", CultureInfo.InvariantCulture));
				}
				else if (c == 'V' || c == 'G' || c == 'g')
				{
					// ISO 8601: a week belongs to the year of its Thursday (weeks 01-53)
					DateTime thursday = d.AddDays(3 - ((int)d.DayOfWeek + 6) % 7);

					if (c == 'V')
						sb.Append(((thursday.DayOfYear + 6) / 7).ToString("00", CultureInfo.InvariantCulture));
					else
						sb.Append(c == 'G' ? thursday.Year.ToString(CultureInfo.InvariantCulture) : thursday.ToString("yy", CultureInfo.InvariantCulture));
				}
				else if (c == 'Z' && d.Kind == DateTimeKind.Utc)
				{
					sb.Append("GMT");
				}
				else // 'z', or 'Z' in local time
				{
					// .NET has no abbreviation of the local time zone for %Z
					sb.Append(d.ToString("zzz", CultureInfo.InvariantCulture).Replace(":", ""));
				}
			}

			return sb.ToString();
		}
	}
}
