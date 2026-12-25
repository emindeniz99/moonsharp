using System;

namespace JsEngine
{
	// What a part of a formatted text is: the "type" of formatToParts.
	enum PartName
	{
		Literal, Integer, Group, Decimal, Fraction, PlusSign, MinusSign, PercentSign, Currency, Unit, Compact, ExponentSeparator, ExponentMinusSign, ExponentInteger, Infinity, Nan, ApproximatelySign,
		Element, Era, Year, RelatedYear, YearName, Month, Weekday, Day, DayPeriod, Hour, Minute, Second, FractionalSecond, TimeZoneName
	}

	struct Mark
	{
		public int End;
		public PartName PartName;
		public int Source; // of a range: 0 shared, 1 the start, 2 the end
		public string Unit; // of RelativeTimeFormat and DurationFormat
	}

	// A text that grows, with what each part of it is.
	sealed class Output
	{
		public char[] Text = new char[64];
		public int Length;
		public readonly Rows<Mark> Marks = new Rows<Mark>();
		public int Source;
		public string Unit;

		static readonly string[] s_Fields =
		{
			"literal", "integer", "group", "decimal", "fraction", "plusSign", "minusSign", "percentSign", "currency", "unit", "compact", "exponentSeparator", "exponentMinusSign", "exponentInteger", "infinity", "nan", "approximatelySign",
			"element", "era", "year", "relatedYear", "yearName", "month", "weekday", "day", "dayPeriod", "hour", "minute", "second", "fractionalSecond", "timeZoneName"
		};

		public static string NameOf(PartName field) { return s_Fields[(int)field]; }

		const int MostKept = 4096;

		public long Bytes { get { return 2L * Text.Length + 32L * Marks.Items.Length; } }

		public void Clear()
		{
			// What one long text needed is not kept for the short ones.
			if (Text.Length > MostKept)
				Text = new char[64];

			Length = 0;
			Source = 0;
			Unit = null;
			Marks.Clear();

			if (Marks.Items.Length > MostKept)
				Marks.Items = new Mark[64];
		}

		// Spaces and marks for the direction around a sign or a unit are parts of their own.
		public void Add(string s, PartName field)
		{
			int from = 0, to = s.Length;

			if (field >= PartName.PlusSign && field <= PartName.ApproximatelySign && field != PartName.ExponentInteger)
			{
				while (from < to && IsSpace(s[from]))
					from++;

				while (to > from && IsSpace(s[to - 1]))
					to--;
			}

			Add(s, 0, from, PartName.Literal);
			Add(s, from, to - from, field);
			Add(s, to, s.Length - to, PartName.Literal);
		}

		public void Add(string s, int from, int length, PartName field)
		{
			if (length == 0)
				return;

			Fit(length);
			s.CopyTo(from, Text, Length, length);
			Length += length;
			End(field);
		}

		public void Add(Output other)
		{
			int from = 0;
			Fit(other.Length);

			for (int k = 0; k < other.Marks.Count; k++)
			{
				Mark m = other.Marks.Items[k];
				Array.Copy(other.Text, from, Text, Length, m.End - from);
				Length += m.End - from;
				from = m.End;
				Unit = m.Unit;
				End(m.PartName);
			}

			Unit = null;
		}

		public static bool Same(Output a, Output b)
		{
			if (a.Length != b.Length)
				return false;

			for (int k = 0; k < a.Length; k++)
				if (a.Text[k] != b.Text[k])
					return false;

			return true;
		}

		// A part of its own, also when it is empty or the one before is of the same kind: an element of a list.
		public void AddApart(string s, PartName field)
		{
			Fit(s.Length);
			s.CopyTo(0, Text, Length, s.Length);
			Length += s.Length;
			Marks.Add(new Mark { End = Length, PartName = field, Source = Source, Unit = Unit });
		}

		public void Add(char c, PartName field)
		{
			Fit(1);
			Text[Length++] = c;
			End(field);
		}

		void Fit(int more)
		{
			if (Length + more > Text.Length)
				Array.Resize(ref Text, 2 * (Length + more));
		}

		// The text since the last mark is of this kind. Two of one kind beside each other are one part.
		void End(PartName field)
		{
			int last = Marks.Count - 1;

			if (last >= 0 && Marks.Items[last].PartName == field && Marks.Items[last].Source == Source && ReferenceEquals(Marks.Items[last].Unit, Unit))
				Marks.Items[last].End = Length;
			else
				Marks.Add(new Mark { End = Length, PartName = field, Source = Source, Unit = Unit });
		}

		public static bool IsSpace(char c) { return c == ' ' || c == '\t' || c == '\u00a0' || c == '\u202f' || c == '\u200f' || c == '\u200e' || c == '\u061c' || c == '\u2009'; }

		public override string ToString() { return new string(Text, 0, Length); }
	}
}
