using System;

namespace JsEngine
{
	// The time zone of a formatter: an offset from UTC, or one of ../Zones with its names, which come from zone-names.txt and tr-names.txt. The names are chosen as ICU does it, TimeZoneFormat
	// and TimeZoneGenericNames, since the standard leaves them open.
	sealed class DateZone
	{
		public readonly string Id;
		public readonly bool IsUtc;
		public readonly int Minutes; // without a name
		readonly ZoneRules m_Rules; // null without a name
		readonly LocaleLines m_Lines; // of zone-names.txt, or null
		readonly string m_Key; // what CLDR calls it: Asia/Calcutta
		readonly string[] m_Groups; // "TR*", then "Turkey 24553260" and those before it; null when nobody knows them

		const int HalfYear = 184 * 86400, LongestSummer = 345 * 86400; // in Morocco summer ends for the Ramadan alone

		public DateZone(int minutes, string id)
		{
			Minutes = minutes;
			Id = id;
			IsUtc = id == "UTC";
		}

		public DateZone(ZoneRules rules, LocaleLines lines)
		{
			m_Rules = rules;
			m_Lines = lines;
			Id = rules.Id;
			IsUtc = rules.Primary == "UTC";
			m_Key = Id;
			string line = lines?.Find(Id);

			if (line == null)
				line = lines?.Find(m_Key = rules.Primary);

			if (line != null && line.StartsWith(">", StringComparison.Ordinal))
				line = lines.Find(m_Key = line.Substring(1));

			m_Groups = line?.Split('|');
		}

		public bool HasName { get { return m_Rules != null; } }

		public int Bytes { get { return 200 + (m_Rules?.Bytes ?? 0); } }

		static long SecondOf(double time) { return (long)Math.Floor(time / 1000); }

		// Seconds east of Greenwich.
		public int OffsetAt(double time) { return m_Rules == null ? 60 * Minutes : m_Rules.OffsetAt(SecondOf(time)); }

		// ---- names ----

		// "Eastern Standard Time" and "EST", or null: then the offset is written.
		public string NameAt(double time, LocaleData data, bool isLong, Func<string, DateZone> find)
		{
			if (m_Groups == null)
				return null;

			long second = SecondOf(time);
			string group = GroupAt(second);
			return Name(data, group, IsSummer(second, group, find) ? 2 : 1, isLong);
		}

		// "Eastern Time", "ET" or "New York Time". find: the zones with names; region: of the language of the formatter.
		public string GenericNameAt(double time, LocaleData data, string region, bool isLong, Func<string, DateZone> find)
		{
			if (m_Groups == null || data.FindName("locale") == null)
				return null;

			long second = SecondOf(time);
			string group = GroupAt(second), found = Part(data, "zn." + m_Key, 0, isLong), generic = Part(data, "z." + group, 0, isLong);

			if (found != null)
				return found;

			// Without summer about this time it is the standard time, unless both have one name.
			if (group.Length > 0 && !IsSummer(second, group, find) && !HasSummerNear(second))
			{
				string usual = Name(data, group, 1, isLong);

				if (usual != null && !string.Equals(usual, generic, StringComparison.OrdinalIgnoreCase))
					return usual;
			}

			string[] patterns = data.Parts("zone");

			if (generic != null)
			{
				// Another offset than the zone after which the group is named: "Central Time (Regina)".
				string reference = ReferenceOf(group, region), country = Country;
				DateZone golden = reference == m_Key ? null : find(reference);

				if (golden == null)
					return generic;

				int offset = m_Rules.OffsetAt(second), theirs = golden.m_Rules.OffsetAt(second);
				theirs = golden.m_Rules.OffsetAt(second + offset - theirs); // at the same time of the clock there

				if (theirs == offset)
					return generic;

				string place = country.Length > 0 && ReferenceOf(group, country) == m_Key ? data.FindName("t." + country) ?? country : CityOf(data);
				return patterns[7].Replace("{0}", place).Replace("{1}", generic);
			}

			if (Country.Length == 0)
				return null;

			return patterns[4].Replace("{0}", m_Groups[0].EndsWith("*", StringComparison.Ordinal) ? data.FindName("t." + Country) ?? Country : CityOf(data));
		}

		string Country { get { return m_Groups[0].TrimEnd('*'); } }

		string CityOf(LocaleData data) { return data.FindName("zc." + m_Key) ?? m_Key.Substring(m_Key.LastIndexOf('/') + 1).Replace('_', ' '); }

		// The group of zones to which this one belongs then, or "".
		string GroupAt(long second)
		{
			for (int k = 1; k < m_Groups.Length; k++)
			{
				string group = m_Groups[k];
				int space = group.IndexOf(' ');

				if (space < 0)
					return group;

				if (second >= 60 * long.Parse(group.Substring(space + 1), System.Globalization.CultureInfo.InvariantCulture))
					return group.Substring(0, space);
			}

			return "";
		}

		// m.America_Central=America/Chicago|CA:America/Winnipeg|..
		string ReferenceOf(string group, string region)
		{
			string line = m_Lines.Find("m." + group) ?? "";
			int end = line.IndexOf('|');
			return end < 0 ? line : LocaleData.Labelled(line, region) ?? line.Substring(0, end);
		}

		// which: 0 generic, 1 standard, 2 summer. The names of a zone of its own come first: "British Summer Time".
		string Name(LocaleData data, string group, int which, bool isLong) { return Part(data, "zn." + m_Key, which, isLong) ?? (group.Length > 0 ? Part(data, "z." + group, which, isLong) : null); }

		static string Part(LocaleData data, string key, int which, bool isLong)
		{
			string[] all = data.FindName(key)?.Split('|');
			int at = isLong ? which : which + 3;
			return all == null || at >= all.Length || all[at].Length == 0 ? null : all[at];
		}

		// ---- summer ----

		// The database here knows offsets alone. Summer is a time for which the clocks were put forward and are put back within a year.
		bool IsSummer(long second)
		{
			long from, end;
			return m_Rules.FindChange(second, false, out from) && m_Rules.FindChange(second, true, out end) && end - from < LongestSummer && m_Rules.OffsetAt(from - 1) < m_Rules.OffsetAt(second) && m_Rules.OffsetAt(end) < m_Rules.OffsetAt(second);
		}

		// Where summer stays, as in Vancouver since 2026, or ends when the zone moves to another group, the zone after which the group is named tells it.
		bool IsSummer(long second, string group, Func<string, DateZone> find)
		{
			if (IsSummer(second))
				return true;

			string reference = group.Length == 0 ? m_Key : ReferenceOf(group, "");
			DateZone golden = reference == m_Key ? null : find(reference);
			return golden != null && golden.m_Rules.OffsetAt(second) == m_Rules.OffsetAt(second) && golden.IsSummer(second);
		}

		bool HasSummerNear(long second)
		{
			long at;
			return m_Rules.FindChange(second, false, out at) && second - at < HalfYear && IsSummer(at - 1) || m_Rules.FindChange(second, true, out at) && at - second < HalfYear && IsSummer(at);
		}
	}
}
