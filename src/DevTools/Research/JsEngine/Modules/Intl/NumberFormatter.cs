using System;
using System.Globalization;

namespace JsEngine
{
	enum Style { Decimal, Percent, Currency, Unit }
	enum CurrencyDisplay { Code, Symbol, NarrowSymbol, Name }
	enum Notation { Standard, Scientific, Engineering, Compact }
	enum SignDisplay { Auto, Never, Always, ExceptZero, Negative }
	enum Grouping { Min2, Auto, Always, Never }
	enum Priority { Auto, MorePrecision, LessPrecision }

	// How many digits a number gets, for NumberFormat and PluralRules.
	class DigitOptions : IntlData
	{
		public int LeastWhole = 1, LeastDecimals, MostDecimals = 3, LeastDigits, MostDigits; // LeastDigits 0: they do not count
		public bool HasDecimals = true;
		public int Increment = 1;
		public RoundingMode Mode = RoundingMode.HalfExpand;
		public Priority Priority;
		public bool StripsZeros; // trailingZeroDisplay: "stripIfInteger"
		public Notation Notation;

		// Rounds, and says how many decimals are to be written.
		public int Round(Digits d)
		{
			int decimals;

			if (!d.IsFinite)
				return 0;

			if (LeastDigits == 0)
			{
				d.Round(-MostDecimals, Increment, Mode);
				decimals = Math.Max(LeastDecimals, d.Count - d.Point);
			}
			else if (!HasDecimals)
			{
				d.Round(d.Magnitude - MostDigits + 1, 1, Mode);
				decimals = Math.Max(LeastDigits - 1 - d.Magnitude, d.Count - d.Point);
			}
			else
			{
				// The two ways to round, by the place of the last digit that each keeps.
				int byDecimals = -MostDecimals, byDigits = d.Magnitude - MostDigits + 1, before = d.Magnitude;
				d.Round(Priority == Priority.MorePrecision ? Math.Min(byDecimals, byDigits) : Math.Max(byDecimals, byDigits), 1, Mode);

				if (!d.IsZero && d.Magnitude != before && byDecimals == byDigits)
					byDigits++;

				bool digits = byDigits <= byDecimals == (Priority == Priority.MorePrecision);
				decimals = Math.Max(digits ? LeastDigits - 1 - d.Magnitude : LeastDecimals, d.Count - d.Point);
			}

			return StripsZeros && d.Count <= d.Point || decimals < 0 ? 0 : decimals;
		}
	}

	// A number as text in one language, with all that Intl.NumberFormat can ask for.
	sealed class NumberFormatter : DigitOptions
	{
		public readonly LocaleData Data;
		public string Locale, System; // as resolvedOptions gives them
		public Style Style;
		public string Currency, Unit;
		public CurrencyDisplay CurrencyDisplay = CurrencyDisplay.Symbol;
		public bool IsAccounting, IsLong; // compactDisplay: "long"
		public char UnitWidth = 's';
		public SignDisplay Sign;
		public Grouping Grouping = Grouping.Auto;

		readonly PluralRules m_Rules;
		string m_From; // the number system whose patterns are used: another one than System when the language has none for it
		string m_Digits, m_Decimal, m_Group, m_CurrencyText;
		public string[] Symbols;
		string m_Positive, m_Negative; // the parts before and after the number: "prefix\0suffix"
		int m_First, m_Next, m_Least; // digits of the first group and of the others, and of what is before a first group
		string[] m_Compact; // the patterns from 1,000 on for each category that was asked for
		int m_Largest = 14; // the magnitude of the last one: larger numbers have it too

		public const int DecimalSign = 0, GroupSign = 1, Percent = 2, Plus = 3, Minus = 4, Approximately = 5, Exponential = 6, Infinity = 9, Nan = 10, CurrencyDecimal = 12, CurrencyGroup = 13;

		public NumberFormatter(LocaleData data, PluralRules rules)
		{
			Data = data;
			m_Rules = rules;
		}

		// A percent sign as the unit of a compact number, "5 Mio. %", or the usual pattern for the unit percent.
		bool HasPercentUnit { get { return Notation == Notation.Compact && (Style == Style.Percent || IsPercentUnit); } }
		bool IsPercentUnit { get { return Style == Style.Unit && Unit == "percent" && UnitWidth != 'l'; } }
		PartName PercentField { get { return Style == Style.Unit ? PartName.Unit : PartName.PercentSign; } }
		bool HasLongName { get { return Style == Style.Currency && CurrencyDisplay == CurrencyDisplay.Name; } }

		// Once all options are there.
		public void Prepare(Languages all)
		{
			Symbols = SymbolsOf(all, Data, System);
			m_From = Data.Find("dec." + System) != null ? System : "latn";
			m_Digits = DigitsOf(all, System);
			bool isMoney = Style == Style.Currency;
			m_Decimal = isMoney && Symbols[CurrencyDecimal].Length > 0 ? Symbols[CurrencyDecimal] : Symbols[DecimalSign];
			m_Group = isMoney && Symbols[CurrencyGroup].Length > 0 ? Symbols[CurrencyGroup] : Symbols[GroupSign];
			string pattern = Data.Find(((Style == Style.Percent || IsPercentUnit) && !HasPercentUnit ? "pct." : isMoney && !HasLongName ? "cur." : "dec.") + m_From);

			if (isMoney)
			{
				string own = HasLongName || IsAccounting || System != "latn" ? null : Data.Find("cp." + Currency);

				if (own != null)
				{
					string[] parts = own.Split('|');
					pattern = parts[0];
					m_Decimal = parts[1];
					m_Group = parts[2];
				}
				else if (!HasLongName)
					pattern = pattern.Split('|')[IsAccounting ? 1 : 0];

				m_CurrencyText = CurrencyText();
			}

			Split(pattern, out m_Positive, out m_Negative, out m_First, out m_Next);
			SetGroups();

			if (Notation == Notation.Compact)
			{
				m_Compact = new string[PluralRule.Categories.Length + 1];
				CompactPattern("other", 3);
				m_Largest = m_Compact[m_Compact.Length - 1].Split('|').Length + 2;
			}
		}

		public static string DigitsOf(Languages all, string system) { return LocaleData.Labelled(all.Shared.Find("systems"), system); }

		public static string[] SymbolsOf(Languages all, LocaleData data, string system)
		{
			return data.Parts("sym." + system) ?? all.Shared.Find("sym." + system)?.Split('|') ?? data.Parts("sym.latn");
		}

		void SetGroups()
		{
			int least = Data.Find("num").Split('|')[1][0] - '0';

			if (Grouping == Grouping.Never)
				m_First = 0;
			else if (Grouping == Grouping.Always && m_First == 0)
				m_First = m_Next = 3;

			m_Least = Grouping == Grouping.Always ? 1 : Grouping == Grouping.Min2 ? Math.Max(2, least) : least;
		}

		string CurrencyText()
		{
			string[] signs = CurrencyDisplay == CurrencyDisplay.Code || HasLongName ? null : Data.Parts("c." + Currency);

			if (signs == null)
				return Currency;

			return CurrencyDisplay == CurrencyDisplay.NarrowSymbol && signs.Length > 1 && signs[1].Length > 0 ? signs[1] : signs[0];
		}

		// "#,##,##0.00 ¤;(..)" into what is before and after the number. The place of the number is \0.
		static void Split(string pattern, out string positive, out string negative, out int first, out int next)
		{
			int semicolon = OutsideOfQuotes(pattern, 0, ";"), start, end;
			string one = semicolon < 0 ? pattern : pattern.Substring(0, semicolon);
			positive = Around(one, out start, out end);
			negative = semicolon < 0 ? null : Around(pattern.Substring(semicolon + 1), out start, out end);
			Around(one, out start, out end);
			int point = one.IndexOf('.', start, end - start), whole = point < 0 ? end : point, last = one.LastIndexOf(',', whole - 1, whole - start);
			first = next = 0;

			if (last < 0)
				return;

			first = whole - last - 1;
			int before = last > start ? one.LastIndexOf(',', last - 1, last - start) : -1;
			next = before < 0 ? first : last - before - 1;
		}

		static string Around(string pattern, out int start, out int end)
		{
			start = OutsideOfQuotes(pattern, 0, "#0");

			if (start < 0)
				start = pattern.Length; // "mille" stands for the number too

			end = start;

			while (end < pattern.Length && "#0,.".IndexOf(pattern[end]) >= 0)
				end++;

			return pattern.Substring(0, start) + "\0" + pattern.Substring(end);
		}

		static int OutsideOfQuotes(string s, int from, string any)
		{
			bool isQuoted = false;

			for (int k = from; k < s.Length; k++)
				if (s[k] == '\'')
					isQuoted = !isQuoted;
				else if (!isQuoted && any.IndexOf(s[k]) >= 0)
					return k;

			return -1;
		}

		// ---- a number ----

		// What is left to write once the number is rounded.
		public struct Rounded
		{
			public int Decimals, Exponent;
			public string Compact; // the pattern of a compact number, "0K", or null
			public int Sign; // -1, 0 for none, 1
			public string Category; // the plural form for a unit or the name of a currency
		}

		readonly Digits m_Copy = new Digits();

		public Rounded Prepare(Digits d)
		{
			var r = new Rounded();

			if (Style == Style.Percent)
				d.Shift(2);

			if (Notation == Notation.Standard || !d.IsFinite)
				r.Decimals = Round(d);
			else
			{
				int magnitude = d.Magnitude;
				m_Copy.Set(d);
				r.Exponent = ExponentFor(magnitude);
				d.Shift(-r.Exponent);
				r.Decimals = Round(d);

				// 999.9 thousand became 1000 thousand.
				if (!d.IsZero && d.Magnitude + r.Exponent != magnitude)
				{
					int other = ExponentFor(magnitude + 1);

					if (other != r.Exponent)
					{
						d.Set(m_Copy);
						d.Shift(-other);
						r.Exponent = other;
						r.Decimals = Round(d);
					}
				}

				if (Notation == Notation.Compact)
					r.Compact = CompactFor(d, r);
			}

			bool isNegative = d.IsNegative && !d.IsNaN;

			switch (Sign)
			{
				case SignDisplay.Auto: r.Sign = isNegative ? -1 : 0; break;
				case SignDisplay.Always: r.Sign = isNegative ? -1 : 1; break;
				case SignDisplay.ExceptZero: r.Sign = d.IsZero || d.IsNaN ? 0 : isNegative ? -1 : 1; break;
				case SignDisplay.Negative: r.Sign = isNegative && !d.IsZero ? -1 : 0; break;
			}

			if (Style == Style.Unit && (!IsPercentUnit || HasPercentUnit) || HasLongName || HasPercentUnit)
				r.Category = CategoryOf(d, r);

			return r;
		}

		public string CategoryOf(Digits d, Rounded r)
		{
			if (!d.IsFinite)
				return "other";

			Operands o = d.Operands(r.Decimals, r.Exponent);
			return m_Rules.Select(ref o);
		}

		int ExponentFor(int magnitude)
		{
			if (Notation == Notation.Scientific)
				return magnitude;

			if (Notation == Notation.Engineering)
				return magnitude >= 0 ? magnitude / 3 * 3 : (magnitude - 2) / 3 * 3;

			if (magnitude < 3)
				return 0;

			// So many digits as the pattern has zeros stay before the point; what is larger than the last pattern goes on with that one.
			string pattern = CompactPattern("other", Math.Min(magnitude, m_Largest));
			int from, to;

			if (Zeros(pattern, out from, out to) == 0 || pattern.Length == 1)
				return 0;

			return Math.Min(magnitude, m_Largest) - (to - from) + 1;
		}

		static int Zeros(string pattern, out int from, out int to)
		{
			from = to = Math.Max(0, OutsideOfQuotes(pattern, 0, "0"));

			while (to < pattern.Length && pattern[to] == '0')
				to++;

			return to - from;
		}

		string CompactFor(Digits d, Rounded r)
		{
			int magnitude = Math.Min(d.Magnitude + r.Exponent, m_Largest);

			if (r.Exponent == 0 || magnitude < 3)
				return null;

			Operands o = d.Operands(r.Decimals, 0);
			string one = o.I == 1 && r.Decimals == 0 ? CompactPattern("1", magnitude) : null;
			string pattern = !string.IsNullOrEmpty(one) ? one : CompactPattern(m_Rules.Select(ref o), magnitude);
			return pattern.Length == 1 ? null : pattern;
		}

		string CompactPattern(string category, int magnitude)
		{
			int k = Array.IndexOf(PluralRule.Categories, category) + 1; // 0: "1", the number 1 alone

			if (m_Compact[k] == null)
			{
				bool isMoney = Style == Style.Currency && !HasLongName;
				// There are no long forms of prices.
				string name = isMoney ? "curshort." : IsLong ? "long." : "short.";
				string from = Data.Find(name + m_From + ".other") != null ? m_From : "latn";
				m_Compact[k] = Data.Find(name + from + "." + category) ?? (k == 0 ? "" : Data.Find(name + from + ".other"));
			}

			string all = m_Compact[k];
			int start = 0;

			if (all.Length == 0)
				return all;

			for (int n = 3; n < magnitude; n++)
				start = all.IndexOf('|', start) + 1;

			int end = all.IndexOf('|', start);
			return all.Substring(start, (end < 0 ? all.Length : end) - start);
		}

		// ---- writing ----
		//
		// A number has three things around its digits: inside the exponent, in the middle its sign, its currency and what makes it compact, and outside its unit or the name of its
		// currency.

		public void Format(Digits d, Output to)
		{
			Write(d, Prepare(d), to);
		}

		public void Write(Digits d, Rounded r, Output to) { Write(d, r, to, false); }

		// isAbout: with the sign for "about" that a range from a number to the same one gets.
		void Write(Digits d, Rounded r, Output to, bool isAbout)
		{
			string around = r.Category == null ? null : LongPattern(r.Category), before, after;
			bool isOwn = PatternFor(r, isAbout, out before, out after);

			// "one day" in Arabic has no number.
			if (around != null && around.IndexOf("{0}", StringComparison.Ordinal) < 0)
			{
				to.Add(around, OutsideField);
				return;
			}

			WriteOutside(around, true, to);
			WriteBefore(before, isOwn, d.IsFinite, r, to, isAbout);
			WriteDigits(d, r, to);
			WriteAffix(after, r, to, false, d.IsFinite, false);
			WriteOutside(around, false, to);
		}

		void WriteOutside(string pattern, bool isBefore, Output to)
		{
			int place = pattern == null ? -1 : pattern.IndexOf("{0}", StringComparison.Ordinal);

			if (place >= 0)
				to.Add(isBefore ? pattern.Substring(0, place) : pattern.Substring(place + 3), OutsideField);
		}

		PartName OutsideField { get { return Style == Style.Currency ? PartName.Currency : PercentField; } }

		// True: the pattern says itself where the sign is.
		bool PatternFor(Rounded r, bool isAbout, out string before, out string after)
		{
			string positive = m_Positive, negative = m_Negative;

			if (r.Compact != null)
			{
				int first, next;
				Split(r.Compact, out positive, out negative, out first, out next);
			}

			bool isOwn = negative != null && (r.Sign < 0 || (r.Sign > 0 || isAbout) && negative.IndexOf('-') >= 0);
			string pattern = isOwn ? negative : positive;
			int place = pattern.IndexOf('\0');
			before = pattern.Substring(0, place);
			after = pattern.Substring(place + 1);
			return isOwn;
		}

		void WriteBefore(string before, bool isOwn, bool isDigit, Rounded r, Output to, bool isAbout)
		{
			if (!isOwn)
				WriteSign(r.Sign, isAbout, to);

			WriteAffix(before, r, to, true, isDigit, isAbout);
		}

		void WriteSign(int sign, bool isAbout, Output to)
		{
			if (isAbout)
				to.Add(Symbols[Approximately], PartName.ApproximatelySign);

			if (sign != 0)
				to.Add(Symbols[sign < 0 ? Minus : Plus], sign < 0 ? PartName.MinusSign : PartName.PlusSign);
		}

		void WriteAffix(string s, Rounded r, Output to, bool isBefore, bool isDigit, bool isAbout)
		{
			// Between a currency that ends in a letter and the number there is a space that no pattern has.
			bool hasGap = isDigit && m_CurrencyText != null && s.Length > 0 && s[isBefore ? s.Length - 1 : 0] == '¤' && !IsSignOrSpace(m_CurrencyText, isBefore ? m_CurrencyText.Length - 1 : 0);
			int plain = 0;
			PartName letters = r.Compact != null ? PartName.Compact : PartName.Literal; // what is no sign belongs to a compact number, or is only written, as a bracket

			if (hasGap && !isBefore)
				to.Add('\u00a0', PartName.Literal);

			for (int k = 0; k <= s.Length; k++)
			{
				char c = k < s.Length ? s[k] : '\0';

				if (c != '\0' && c != '¤' && c != '%' && c != '-' && c != '+' && c != '\'')
					continue;

				to.Add(s.Substring(plain, k - plain), letters);
				plain = k + 1;

				if (c == '¤')
					to.Add(m_CurrencyText, PartName.Currency);
				else if (c == '%')
					to.Add(Symbols[Percent], PercentField);
				else if (c == '-')
					WriteSign(r.Sign, isAbout, to);
				else if (c == '+')
					to.Add(Symbols[Plus], PartName.PlusSign);
				else if (c == '\'')
				{
					int end = s.IndexOf('\'', k + 1);

					if (end < 0)
						end = s.Length;

					to.Add(end == k + 1 ? "'" : s.Substring(k + 1, end - k - 1), letters);
					k = end;
					plain = k + 1;
				}
			}

			if (hasGap && isBefore)
				to.Add('\u00a0', PartName.Literal);
		}

		// Of the categories S and Z of Unicode, as far as signs of currencies have them.
		static bool IsSignOrSpace(string s, int k)
		{
			switch (char.GetUnicodeCategory(s, k))
			{
				case UnicodeCategory.CurrencySymbol:
				case UnicodeCategory.MathSymbol:
				case UnicodeCategory.ModifierSymbol:
				case UnicodeCategory.OtherSymbol:
				case UnicodeCategory.SpaceSeparator:
					return true;
				default:
					return s[k] >= '\u20a0' && s[k] <= '\u20cf'; // signs that the tables of older runtimes do not know
			}
		}

		// From one number to another. What both have the same is written once, by the rules of ICU.
		public void FormatRange(Digits from, Digits to, Output o)
		{
			Rounded a = Prepare(from), b = Prepare(to);
			string before, after, before2, after2;
			bool isOwn = PatternFor(a, false, out before, out after), isOwn2 = PatternFor(b, false, out before2, out after2);
			Output left = new Output(), right = new Output(), left2 = new Output(), right2 = new Output();
			bool isShared = before == before2 && after == after2 && isOwn == isOwn2 && a.Sign == b.Sign;
			WriteBefore(before, isOwn, from.IsFinite, a, left, false);
			WriteAffix(after, a, right, false, from.IsFinite, false);
			WriteBefore(before2, isOwn2, to.IsFinite, b, left2, false);
			WriteAffix(after2, b, right2, false, to.IsFinite, false);

			if (isShared && a.Exponent == b.Exponent && Digits.Same(from, to))
			{
				Write(from, a, o, true);
				return;
			}

			// A single sign such as $ is written twice.
			isShared &= left.Length + right.Length > 1;
			bool isApart = !isShared && left.Length + right.Length > 0 || Notation == Notation.Scientific || Notation == Notation.Engineering;
			string around = a.Category == null ? null : LongPattern(RangeForm(Data, a.Category, b.Category));
			string between = Data.Find("range." + m_From).Split('|')[0];
			between = between.Substring(3, between.Length - 6);

			if (isApart)
				between = (Output.IsSpace(between[0]) ? "" : " ") + between + (Output.IsSpace(between[between.Length - 1]) ? "" : " ");

			WriteOutside(around, true, o);

			if (isShared)
				o.Add(left);

			o.Source = 1;

			if (!isShared)
				o.Add(left);

			WriteDigits(from, a, o);

			if (!isShared)
				o.Add(right);

			o.Source = 0;
			o.Add(between, PartName.Literal);
			o.Source = 2;

			if (!isShared)
				o.Add(left2);

			WriteDigits(to, b, o);

			if (!isShared)
				o.Add(right2);

			o.Source = 0;

			if (isShared)
				o.Add(right2);

			WriteOutside(around, false, o);
		}

		// The plural form of a range: "1–2 meters".
		public static string RangeForm(LocaleData data, string from, string to) { return LocaleData.Labelled(data.Find("plurals"), from + "-" + to) ?? "other"; }

		void WriteDigits(Digits d, Rounded r, Output to)
		{
			if (r.Compact != null && r.Compact.IndexOf('0') < 0)
				return;

			if (d.IsNaN)
			{
				to.Add(Symbols[Nan], PartName.Nan);
				return;
			}

			if (d.IsInfinite)
			{
				to.Add(Symbols[Infinity], PartName.Infinity);
				return;
			}

			int whole = Math.Max(d.IsZero ? 0 : d.Point, LeastWhole);

			for (int power = whole - 1; power >= 0; power--)
			{
				WriteDigit(d.At(power), to, PartName.Integer);

				if (m_First > 0 && power >= m_First && (power - m_First) % m_Next == 0 && whole - m_First >= m_Least)
					to.Add(m_Group, PartName.Group);
			}

			if (r.Decimals > 0)
				to.Add(m_Decimal, PartName.Decimal);

			for (int k = 1; k <= r.Decimals; k++)
				WriteDigit(d.At(-k), to, PartName.Fraction);

			if (Notation != Notation.Scientific && Notation != Notation.Engineering)
				return;

			to.Add(Symbols[Exponential], PartName.ExponentSeparator);

			if (r.Exponent < 0)
				to.Add(Symbols[Minus], PartName.ExponentMinusSign);

			int left = Math.Abs(r.Exponent), step = 1;

			while (left / step >= 10)
				step *= 10;

			for (; step > 0; step /= 10)
				WriteDigit((char)('0' + left / step % 10), to, PartName.ExponentInteger);
		}

		void WriteDigit(char c, Output to, PartName field) { WriteDigit(m_Digits, c, to, field); }

		// digits: the first one when the others follow it, or all ten. Some are outside of the first 65,536 characters.
		public static void WriteDigit(string digits, char c, Output to, PartName field)
		{
			int n = c - '0', each = char.IsHighSurrogate(digits[0]) ? 2 : 1;

			if (digits.Length > 2)
				to.Add(digits, n * each, each, field);
			else if (each == 1)
				to.Add((char)(digits[0] + n), field);
			else
			{
				to.Add(digits[0], field);
				to.Add((char)(digits[1] + n), field);
			}
		}

		// ---- names of units and currencies ----

		// "{0} US dollars", "{0} km/h".
		string LongPattern(string category)
		{
			if (Style == Style.Currency)
			{
				string names = Data.Find("cn." + Currency) ?? Data.FindName("cn." + Currency);
				string name = names == null ? Currency : LocaleData.Form(names, category) ?? names.Split('|')[0];
				return LocaleData.Form(Data.Find("curunit." + m_From), category).Replace("{1}", name);
			}

			string forms = HasPercentUnit ? Data.Find("u.", 's', "percent") : Data.Find("u.", UnitWidth, Unit);

			if (forms != null)
				return LocaleData.Form(forms, category);

			int per = Unit.IndexOf("-per-", StringComparison.Ordinal);
			string upper = LocaleData.Form(Data.Find("u.", UnitWidth, Unit.Substring(0, per)), category), lower = Data.Find("u.", UnitWidth, Unit.Substring(per + 5));
			string own = LocaleData.Labelled(lower, "per");

			if (own != null)
				return own.Replace("{0}", upper);

			var one = new Operands { N = 1, I = 1 };
			string single = LocaleData.Form(lower, m_Rules.Select(ref one)).Replace("{0}", "").Trim();
			return Data.Find("u.", UnitWidth, "per").Replace("{0}", upper).Replace("{1}", single);
		}
	}

	// The plural rules of one language, cardinal or ordinal.
	sealed class PluralRules
	{
		readonly string[] m_Rules = new string[5]; // zero to many, null for none

		public PluralRules(LocaleData data, bool isOrdinal)
		{
			for (int k = 0; k < m_Rules.Length; k++)
				m_Rules[k] = data.Find((isOrdinal ? "nth." : "one.") + PluralRule.Categories[k]);
		}

		public bool Has(int category) { return category == m_Rules.Length || m_Rules[category] != null; }

		public string Select(ref Operands o)
		{
			for (int k = 0; k < m_Rules.Length; k++)
				if (m_Rules[k] != null && PluralRule.Holds(m_Rules[k], ref o))
					return PluralRule.Categories[k];

			return "other";
		}
	}
}
