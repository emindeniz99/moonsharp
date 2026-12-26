using System;
using System.Collections.Generic;
using System.Globalization;
using JavaScriptRegExp;

namespace JsEngine
{
	// The order of letters of one language: the Unicode Collation Algorithm (https://www.unicode.org/reports/tr10/) with sort.txt and the rules of the language, whose form README.md describes. Script/collator.ts is the
	// same. A letter is one number, its weight: the primary weight, then 14 bits for the secondary one, 11 for the tertiary one, and 0 for a small letter, 2 for a capital and 1 for both, as "Ch". A mark has the primary 0.
	sealed class LetterOrder
	{
		public const long Primary = 1L << 27, Secondary = 1L << 13;
		const int Common = 32 * 32, Small = 2 * 64; // the usual secondary and tertiary weight. Weights of the table have 31 places between them for the rules, and 63
		const int Variants = 0x11f; // secondary weights from here on belong to no mark: ‘ is ' with the first of them
		const int Han = 0x50000, Others = 0x400000;

		// What stands in a page: 0 when nobody has asked for the character yet, its weight, Ignored, or the place of a Letter as -2, -3 and so on.
		const long Ignored = -1;

		// A character with several weights, or one that begins something longer, such as c with a cedilla.
		sealed class Letter
		{
			public long[] Weights; // null: only what is longer is known
			public Longer Longer; // the longest first
		}

		sealed class Longer
		{
			public string Rest; // after the first character
			public long[] Weights;
			public Longer Next;
		}

		readonly LetterForms m_Forms;
		readonly long[][] m_Pages = new long[256][];
		readonly Many<Letter> m_Letters = new Many<Letter>();
		readonly int[] m_Same = Array.Empty<int>(); // characters that are as the usual form, from one code to another: １ as 1
		int m_FirstDigit, m_Numbers, m_Emoji, m_Han;
		char[] m_Text = Array.Empty<char>(); // while a text is read in its normal form

		public long AfterMarks { get; private set; } // punctuation ends here
		public readonly bool IsBackwards, IsShifted;
		public int Bytes { get; private set; }

		public static long WeightOf(long primary, int secondary, int tertiary, int letterCase) { return (primary << 27) + ((long)secondary << 13) + (tertiary << 2) + letterCase; }

		public static int SecondaryOf(long w) { return (int)(w >> 13) & 0x3fff; }

		public static int TertiaryOf(long w) { return (int)(w >> 2) & 0x7ff; }

		static bool IsCapital(int code) { return code >= 8 && code <= 12 || code == 14 || code == 17 || code == 18 || code == 29; }

		public LetterOrder(LetterForms forms, string rules)
		{
			m_Forms = forms;
			string[] order = Array.Empty<string>();
			bool isOneKana = false;
			int at = 0;

			// "[reorder Latn Kana Hani][kana]&.."
			while (at < rules.Length && rules[at] == '[' && string.CompareOrdinal(rules, at, "[before", 0, 7) != 0)
			{
				int end = rules.IndexOf(']', at);
				string[] words = rules.Substring(at + 1, end - at - 1).Split(' ');
				at = end + 1;

				switch (words[0])
				{
					case "backwards": IsBackwards = true; break;
					case "alternate": IsShifted = true; break;
					case "kana": isOneKana = true; break;
					case "reorder": order = words; break;
					case "same":
						m_Same = new int[2 * (words.Length - 1)];

						for (int k = 1; k < words.Length; k++)
						{
							string[] range = words[k].Split('-');
							m_Same[2 * k - 2] = int.Parse(range[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
							m_Same[2 * k - 1] = int.Parse(range[range.Length - 1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
						}

						break;
				}
			}

			ReadTable(order, isOneKana);

			// In quotes nothing of a rule is a sign, but no rule that is left has any.
			while (at < rules.Length)
			{
				int end = rules.IndexOf('&', at + 1);
				end = end < 0 ? rules.Length : end;
				Change(rules.Substring(at + 1, end - at - 1));
				at = end;
			}
		}

		// ---- the table ----

		static readonly string[] s_Usual = { "space", "punctuation", "symbol", "currency", "digit" }, s_Scripts = { "Latn", "Grek", "Cyrl", "Geor", "Armn", "Hebr", "Arab", "Deva", "Thai", "Hang", "Kana", "Hani" };

		void ReadTable(string[] order, bool isOneKana)
		{
			int primary = 64;

			foreach (string group in s_Usual)
			{
				if (group == "digit") // numbers of several digits come before the digits
				{
					m_Numbers = primary;
					m_FirstDigit = primary += 4096;
				}

				primary = ReadGroup(group, primary, false);

				if (group == "punctuation")
					AfterMarks = primary * Primary;
				else if (group == "symbol") // room for the pictures, which the file does not have
				{
					m_Emoji = primary;
					primary += 4096;
				}
			}

			for (int k = 1; k < order.Length; k++)
				if (Array.IndexOf(s_Scripts, order[k]) >= 0)
					primary = ReadGroup(order[k], primary, isOneKana);

			foreach (string script in s_Scripts)
				if (Array.IndexOf(order, script) < 0)
					primary = ReadGroup(script, primary, isOneKana);

			// "24=\0301"
			for (var r = m_Forms.Part("marks"); !r.IsAtEnd; r.Skip())
			{
				int secondary = 0;

				for (; r.Next != '='; r.Skip())
					secondary = secondary * 16 + LetterForms.Digit(r.Next);

				r.Skip();
				ReadWord(r, 0, secondary * 32, false);
			}

			for (var r = m_Forms.Part("nothing"); !r.IsAtEnd; )
				for (int c = r.Range(out int last); c <= last; c++)
					Put(((char)c).ToString(), new long[] { 0 });

			// "æ=4a~0e"
			for (var r = m_Forms.Part("as"); !r.IsAtEnd; r.Skip())
			{
				string text = r.Text();
				bool isSame = IsSame(text[0]);
				var weights = new Rows<long>();
				int tertiary = 0;

				for (; !r.IsAtEnd && r.Next != ' '; )
				{
					char c = r.Next;

					if (c == '=' && tertiary == 0 || c == '|')
					{
						r.Skip();
						tertiary = LetterForms.Digit(r.Next) * 64;
						r.Skip();
					}
					else if (c == '~')
					{
						r.Skip();
						weights.Add(WeightOf(0, (Variants + r.Next - '0') * 32, tertiary, 0));
						r.Skip();
					}
					else
					{
						int from = weights.Count;
						string piece = r.Text();
						Add(piece.ToCharArray(), piece.Length, weights, false);

						for (int k = from; k < weights.Count && !isSame; k++)
							weights.Items[k] = weights.Items[k] / Secondary * Secondary + tertiary * 4 + (IsCapital(tertiary / 64) ? 2 : 0);
					}
				}

				Put(text, ToArray(weights));
			}
		}

		static long[] ToArray(Rows<long> list)
		{
			var all = new long[list.Count];
			Array.Copy(list.Items, all, all.Length);
			return all;
		}

		int ReadGroup(string group, int primary, bool isOneKana)
		{
			if (group == "Hani")
			{
				m_Han = primary;
				return primary + Han;
			}

			for (var r = m_Forms.Part(group); !r.IsAtEnd; r.Skip())
			{
				int first, last;

				if (r.IsRange(out first, out last))
					for (; first <= last; first++, primary += 64)
						Put(((char)first).ToString(), new[] { WeightOf(primary, Common, Small, 0) });
				else
				{
					ReadWord(r, primary, Common, isOneKana && group == "Kana");
					primary += 64;
				}
			}

			return primary;
		}

		// "aA|3ａ|4ⓐ"
		void ReadWord(LetterForms.Reader r, int primary, int secondary, bool isOneKana)
		{
			int code = 2;
			bool isFirst = true, isCapital = false; // the second one before the first |

			while (!r.IsAtEnd && r.Next != ' ')
			{
				if (r.Next == '|')
				{
					r.Skip();
					code = LetterForms.Digit(r.Next);
					r.Skip();
					isFirst = isCapital = false;
					continue;
				}

				string text = r.Text();
				int now = isCapital ? 8 : isOneKana && code > 14 && code < 19 ? code < 17 ? 13 : 14 : !IsSame(text[0]) ? code : IsCapital(code) && code != 18 ? 8 : 2;
				Put(text, new[] { WeightOf(primary, secondary, now * 64, primary > 0 && IsCapital(now) ? 2 : 0) });
				isCapital = isFirst;
			}
		}

		bool IsSame(char c)
		{
			for (int k = 0; k < m_Same.Length; k += 2)
				if (c >= m_Same[k] && c <= m_Same[k + 1])
					return true;

			return false;
		}

		void Put(string text, long[] weights)
		{
			long[] page = m_Pages[text[0] >> 8];
			Letter letter;

			if (page == null)
			{
				m_Pages[text[0] >> 8] = page = new long[256];
				Bytes += 2080;
			}

			long old = page[text[0] & 255];

			if (text.Length == 1 && old >= Ignored && weights.Length == 1)
			{
				page[text[0] & 255] = weights[0] == 0 ? Ignored : weights[0];
				return;
			}

			if (old < Ignored)
				letter = m_Letters[(int)(-2 - old)];
			else
			{
				letter = new Letter { Weights = old == 0 ? null : new[] { Math.Max(0, old) } };
				page[text[0] & 255] = -2 - m_Letters.Count;
				m_Letters.Add(letter);
				Bytes += 80;
			}

			if (text.Length == 1)
			{
				letter.Weights = weights;
				return;
			}

			string rest = text.Substring(1);
			Longer before = null, next = letter.Longer;

			while (next != null && (next.Rest.Length > rest.Length || next.Rest.Length == rest.Length && next.Rest != rest))
			{
				before = next;
				next = next.Next;
			}

			if (next != null && next.Rest == rest)
			{
				next.Weights = weights;
				return;
			}

			var longer = new Longer { Rest = rest, Weights = weights, Next = next };
			Bytes += 130;

			if (before == null)
				letter.Longer = longer;
			else
				before.Next = longer;
		}

		// ---- the rules of the language ----

		// "[before 1]i<ı<<<I": what comes behind a letter, or right before it.
		void Change(string rule)
		{
			int at = 0, before = 0, end;

			if (rule.StartsWith("[before", StringComparison.Ordinal))
			{
				before = rule[8] - '0';
				at = 10;
			}

			end = rule.IndexOfAny(s_Signs, at);
			long[] now = rule[at] == '[' ? new[] { WeightOf(0, 0, 31 * 64, 0) } : WeightsOf(rule.Substring(at, end - at)); // [last secondary ignorable]

			while (end < rule.Length)
			{
				int level = 0;
				at = end;

				for (; rule[at] == '<' || rule[at] == '='; at++)
					level += rule[at] == '<' ? 1 : 0;

				end = rule.IndexOfAny(s_Signs, at);
				end = end < 0 ? rule.Length : end;
				string text = rule.Substring(at, end - at);

				if (level > 0)
				{
					int last = now.Length - 1, step = before > 0 ? -31 : 1;

					while (last > 0 && (level == 1 && now[last] < Primary || level == 2 && now[last] < Secondary))
						last--;

					long w = now[last], primary = w / Primary;
					Array.Resize(ref now, last + 1);
					now[last] = level == 1 ? WeightOf(primary + step, Common, Small, 0) : level == 2 ? WeightOf(primary, SecondaryOf(w) + step, Small, 0) : WeightOf(primary, SecondaryOf(w), TertiaryOf(w) + step, 0);
					before = 0;
				}

				int bar = text.IndexOf('|');

				if (bar < 0)
				{
					var weights = (long[])now.Clone();
					int letterCase = CaseOf(text);

					for (int k = 0; k < weights.Length; k++)
						if (weights[k] >= Primary)
							weights[k] = weights[k] / 4 * 4 + letterCase;

					PutAll(text, weights);
				}
				else // "カキ|ー": the mark behind each of these
					for (int k = 0; k < bar; k++)
					{
						long[] first = WeightsOf(text[k].ToString()), both = new long[first.Length + now.Length];
						first.CopyTo(both, 0);
						now.CopyTo(both, first.Length);
						PutAll(text[k] + text.Substring(bar + 1), both);
					}
			}
		}

		static readonly char[] s_Signs = { '<', '=' };

		// By the engine's own table: .NET does not know the small letter of İ, and Unity not that of ẞ.
		static int CaseOf(string text)
		{
			bool hasSmall = false, hasCapital = false;

			foreach (char c in text)
			{
				hasSmall |= CaseRules.Look(CaseMappings.Upper, c) != c;
				hasCapital |= CaseRules.Look(CaseMappings.Lower, c) != c;
			}

			return !hasCapital ? 0 : hasSmall ? 1 : 2;
		}

		// As it is and in its parts, since a text can have both.
		void PutAll(string text, long[] weights)
		{
			Put(text, weights);
			int length = m_Forms.PartsOf(text, ref m_Text);

			if (length != text.Length)
				Put(new string(m_Text, 0, length), weights);
		}

		// ---- the weights of a text ----

		long[] WeightsOf(string text)
		{
			var all = new Rows<long>();
			char[] parts = null;
			int length = m_Forms.PartsOf(text, ref parts);
			Add(parts, length, all, false);
			return ToArray(all);
		}

		// isNumeric: digits are numbers.
		public void Add(string text, Rows<long> all, bool isNumeric)
		{
			int start = all.Count;

			for (int k = 0; k < text.Length; k++)
			{
				char c = text[k], next = k + 1 < text.Length ? text[k + 1] : '\0';

				if (char.IsHighSurrogate(c) && char.IsLowSurrogate(next))
				{
					all.Add(WeightOf(Beyond(char.ConvertToUtf32(c, next)), Common, Small, 0));
					k++;
					continue;
				}

				long w = At(c);

				if (w >= Primary && (!isNumeric || DigitOf(w) < 0) && (c < 0xe40 || c > 0xe44))
				{
					all.Add(w);
					continue;
				}

				if (w == Ignored)
					continue;

				if (w < Ignored)
				{
					Letter letter = m_Letters[(int)(-2 - w)];

					if (letter.Weights != null && !MayContinue(letter, next))
					{
						foreach (long one in letter.Weights)
							if (one != 0)
								all.Add(one);

						continue;
					}
				}

				// Marks, letters of several characters, numbers and Thai.
				all.Count = start;
				int length = m_Forms.PartsOf(text, ref m_Text);
				Add(m_Text, length, all, isNumeric);
				return;
			}
		}

		bool MayContinue(Letter letter, char next)
		{
			if (letter.Longer == null || next == '\0')
				return false;

			if (m_Forms.ClassOf(next) > 0)
				return true;

			for (Longer l = letter.Longer; l != null; l = l.Next)
				if (l.Rest[0] == next)
					return true;

			return false;
		}

		// text is in its normal form, and its order can change.
		void Add(char[] text, int length, Rows<long> all, bool isNumeric)
		{
			for (int k = 0; k < length; k++)
			{
				char c = text[k];

				if (char.IsHighSurrogate(c) && k + 1 < length && char.IsLowSurrogate(text[k + 1]))
				{
					all.Add(WeightOf(Beyond(char.ConvertToUtf32(c, text[++k])), Common, Small, 0));
					continue;
				}

				long w = At(c);

				if (w == Ignored)
					continue;

				if (w > 0)
				{
					if (isNumeric && DigitOf(w) >= 0)
						k = AddNumber(text, length, k, all);
					else if (c >= 0xe40 && c <= 0xe44 && k + 1 < length && text[k + 1] >= 0xe01 && text[k + 1] <= 0xe2e) // vowels of Thai that stand before their letter
					{
						all.Add(At(text[++k]));
						all.Add(w);
					}
					else
						all.Add(w);

					continue;
				}

				Letter letter = m_Letters[(int)(-2 - w)];
				long[] found = letter.Weights;
				int end = k + 1;

				for (Longer l = letter.Longer; l != null; l = l.Next)
					if (IsAt(text, length, k + 1, l.Rest))
					{
						found = l.Weights;
						end += l.Rest.Length;
						break;
					}

				// Marks that belong to it with others between them: a + cedilla + ring is å with a cedilla. Those between must be of another class.
				if (letter.Longer != null)
					for (int at = end; at < length && m_Forms.ClassOf(text[at]) > 0; at++)
						for (Longer l = letter.Longer; l != null; l = l.Next)
							if (l.Rest.Length == end - k && l.Rest[end - k - 1] == text[at] && IsAt(text, length, k + 1, l.Rest, end - k - 1) && (at == end || m_Forms.ClassOf(text[at - 1]) != m_Forms.ClassOf(text[at])))
							{
								char mark = text[at];
								Array.Copy(text, end, text, end + 1, at - end);
								text[end++] = mark;
								found = l.Weights;
								break;
							}

				foreach (long one in found ?? new[] { WeightOf(Beyond(c), Common, Small, 0) })
					if (one != 0)
						all.Add(one);

				k = end - 1;
			}
		}

		static bool IsAt(char[] text, int length, int at, string rest) { return at + rest.Length <= length && IsAt(text, length, at, rest, rest.Length); }

		static bool IsAt(char[] text, int length, int at, string rest, int count)
		{
			for (int k = 0; k < count; k++)
				if (text[at + k] != rest[k])
					return false;

			return true;
		}

		long At(char c)
		{
			long[] page = m_Pages[c >> 8];
			long w = page != null ? page[c & 255] : 0;

			if (w != 0)
				return w;

			// What the table does not have: letters with marks, Hangul, Chinese characters and other scripts.
			string text = c.ToString();
			char[] parts = null;
			int length = m_Forms.PartsOf(text, ref parts);

			if (length == 1 && parts[0] == c)
				Put(text, new[] { WeightOf(Beyond(c), Common, Small, 0) });
			else
			{
				var all = new Rows<long>();
				Add(parts, length, all, false);
				Put(text, ToArray(all));
			}

			return m_Pages[c >> 8][c & 255];
		}

		// The primary weight of what is behind all letters, by its code.
		int Beyond(int code)
		{
			if (code >= 0x1f000 && code < 0x1fc00)
				return m_Emoji + code - 0x1f000;

			if (code >= 0x4e00 && code < 0xa000 || code >= 0xfa0e && code < 0xfa2a)
				return m_Han + code;

			return code >= 0x3400 && code < 0x4dc0 || code >= 0x20000 && code < 0x40000 ? m_Han + 0x10000 + code : Others + code;
		}

		// But ² is none.
		int DigitOf(long w)
		{
			long n = w / Primary - m_FirstDigit;
			return w > 0 && n >= 0 && n < 640 && TertiaryOf(w) < 256 ? (int)n / 64 : -1;
		}

		// 10 after 9: first how long it is, then three digits at a time.
		int AddNumber(char[] text, int length, int k, Rows<long> all)
		{
			int digit, place = all.Count, count = 0, group = 0;
			all.Add(0);

			for (; k < length && (digit = DigitOf(At(text[k]))) >= 0; k++)
			{
				if (count == 0 && digit == 0)
					continue;

				group = group * 10 + digit;

				if (++count % 3 == 0)
				{
					all.Add(WeightOf(m_Numbers + 1 + group, Common, Small, 0));
					group = 0;
				}
			}

			if (count % 3 != 0)
				all.Add(WeightOf(m_Numbers + 1 + group * (count % 3 == 1 ? 100 : 10), Common, Small, 0));

			all.Items[place] = WeightOf(m_Numbers + Math.Min(count, 3000), Common, Small, 0);
			return k - 1;
		}
	}
}
