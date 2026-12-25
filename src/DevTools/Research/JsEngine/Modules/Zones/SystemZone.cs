using System;

namespace JsEngine
{
	// The zones that the system knows. .NET rounds their offsets to minutes, which matters for some before 1972, and says when they change only in a form that is as long to read as to try.
	sealed class SystemZone : ZoneRules
	{
		readonly TimeZoneInfo m_Zone;

		const long Day = 86400, Step = 5 * Day; // the shortest summer of a zone had six days and 23 hours, in Brazil in 2000
		const long First = -5364662400, Table = 4102444800; // 1800, before all changes, and 2100, from where on each year is as the one before
		const long Last = 221845392000, Again = 146097 * Day; // the year 9000, and 400 years, after which the calendar begins again

		SystemZone(string id, TimeZoneInfo zone) : base(id, id) { m_Zone = zone; }

		public static ZoneRules Find(string name)
		{
			try
			{
				return new SystemZone(name, TimeZoneInfo.FindSystemTimeZoneById(name));
			}
			catch (TimeZoneNotFoundException) { return null; }
			catch (InvalidTimeZoneException) { return null; }
		}

		public override int OffsetAt(long second)
		{
			if (second > Last)
				second -= ((second - Last) / Again + 1) * Again;

			var time = new DateTime((Math.Max(second, First) + 62135596800) * TimeSpan.TicksPerSecond, DateTimeKind.Utc);
			return (int)m_Zone.GetUtcOffset(time).TotalSeconds;
		}

		public override bool FindChange(long from, bool isNext, out long at)
		{
			long to;
			at = 0;

			if (isNext)
			{
				from = Math.Max(from, First);
				to = Math.Max(from, Table) + 800 * Day;
				return Search(from, to, Step, ref at);
			}

			// The years after the table are all the same: two of them are enough.
			if (from > Table)
			{
				if (Search(from, Math.Max(from - 800 * Day, Table), -Step, ref at))
					return true;

				from = Table;
			}

			return Search(from, First, -Step, ref at);
		}

		// The first change on the way.
		bool Search(long from, long to, long step, ref long at)
		{
			for (int offset = OffsetAt(from); from < to == step > 0 && from != to; from += step)
			{
				if (OffsetAt(from + step) == offset)
					continue;

				long before = Math.Min(from, from + step), after = before + Step;
				int old = OffsetAt(before);

				while (after - before > 1)
				{
					long middle = before + (after - before) / 2;

					if (OffsetAt(middle) == old)
						before = middle;
					else
						after = middle;
				}

				at = after;
				return true;
			}

			return false;
		}
	}
}
