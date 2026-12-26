namespace JsEngine
{
	// A calendar whose months and days are those of ISO 8601, and which only counts the years in another way. All arithmetic is therefore that of IsoDate, and a Calendar is asked only
	// when a script reads or gives a year. Calendars with other months (Hebrew, Islamic, Chinese ..) are left out until a user asks for one.
	sealed class Calendar
	{
		struct Era
		{
			public string Name, Other; // Other: a second name that a script can give
			public int From; // its first day, as Number has it
			public int Zero; // the ISO year before its year 1, or with IsBack the one after it
			public bool IsBack; // its years count into the past
		}

		public readonly string Id;
		readonly int m_Shift; // what its years are ahead of those of ISO
		readonly Era[] m_Eras; // the newest first. The last one has no beginning

		Calendar(string id, int shift, params Era[] eras)
		{
			Id = id;
			m_Shift = shift;
			m_Eras = eras;
		}

		static readonly Era s_Common = new Era { Name = "ce", Other = "ad", From = Number(1, 1, 1) }, s_Before = new Era { Name = "bce", Other = "bc", From = int.MinValue, Zero = 1, IsBack = true };

		public static readonly Calendar Iso = new Calendar("iso8601", 0);

		// Japan took over the Gregorian calendar on 1873-01-01, so meiji begins there with its sixth year, and the days before are in ce.
		static readonly Calendar[] s_All =
		{
			Iso,
			new Calendar("gregory", 0, s_Common, s_Before),
			new Calendar("buddhist", 543, new Era { Name = "be", From = int.MinValue, Zero = -543 }),
			new Calendar("japanese", 0, Japan("reiwa", 2019, 5, 1), Japan("heisei", 1989, 1, 8), Japan("showa", 1926, 12, 25), Japan("taisho", 1912, 7, 30),
				new Era { Name = "meiji", From = Number(1873, 1, 1), Zero = 1867 }, s_Common, s_Before),
			new Calendar("roc", -1911, new Era { Name = "roc", From = Number(1912, 1, 1), Zero = 1911 }, new Era { Name = "broc", From = int.MinValue, Zero = 1912, IsBack = true })
		};

		static Era Japan(string name, int year, int month, int day) { return new Era { Name = name, From = Number(year, month, day), Zero = year - 1 }; }

		static int Number(int year, int month, int day) { return year * 512 + month * 32 + day; }

		// By its name in small or large letters, or null.
		public static Calendar Find(string id)
		{
			foreach (Calendar one in s_All)
				if (string.Equals(id, one.Id, System.StringComparison.OrdinalIgnoreCase))
					return one;

			return null;
		}

		public bool IsIso { get { return this == Iso; } }
		public bool HasEras { get { return m_Eras.Length > 0; } }

		public int YearOf(IsoDate date) { return date.Year + m_Shift; }

		public double IsoYear(double year) { return year - m_Shift; }

		// The era of a day and the year in it. Only with HasEras.
		public string EraOf(IsoDate date, out int year)
		{
			int k = 0, day = Number(date.Year, date.Month, date.Day);

			while (day < m_Eras[k].From)
				k++;

			year = m_Eras[k].IsBack ? m_Eras[k].Zero - date.Year : date.Year - m_Eras[k].Zero;
			return m_Eras[k].Name;
		}

		// The year of this calendar that is that one of an era. It can be outside of the era, which then is another one.
		public bool YearIn(string era, double eraYear, out double year)
		{
			foreach (Era one in m_Eras)
				if (era == one.Name || era == one.Other)
				{
					year = (one.IsBack ? one.Zero - eraYear : one.Zero + eraYear) + m_Shift;
					return true;
				}

			year = 0;
			return false;
		}
	}
}
