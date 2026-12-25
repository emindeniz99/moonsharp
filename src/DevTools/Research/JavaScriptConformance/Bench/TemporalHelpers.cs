namespace Jint.Tests.Test262;

/// <summary>The one internal function of Jint that its NodaTimeZoneProvider calls.</summary>
static class TemporalHelpers
{
	/// <summary>Days from 1970-01-01 in the Gregorian calendar, for any year; the month and the day can be outside of their range.</summary>
	public static long IsoDateToDays(int year, int month, int day)
	{
		long months = year * 12L + month - 1 - 2, y = Math.DivRem(months, 12, out long m); // a year that begins in March

		if (m < 0)
		{
			m += 12;
			y--;
		}

		long century = y >= 0 ? y / 400 : (y - 399) / 400, ofCentury = y - century * 400;
		return century * 146097 + ofCentury * 365 + ofCentury / 4 - ofCentury / 100 + (153 * m + 2) / 5 + day - 1 - 719468;
	}
}
