using System;
using System.Collections.Generic;
using System.Globalization;

namespace JsEngine
{
	// Where a text can be divided, by https://www.unicode.org/reports/tr29/ : segments.txt, whose form README.md describes. Script/segmenter.ts is the same.
	sealed class TextBreaks
	{
		readonly int[] m_Starts; // the first character of each range
		readonly byte[] m_Letters, m_Words; // the class of each range, a letter of the file
		public int Bytes { get { return 6 * m_Starts.Length + 100; } }

		public TextBreaks(string text)
		{
			var ranges = new List<long>(); // the start, the end and the two classes, to sort them by the start
			string[] lines = text.Split('\n');

			for (int n = 3; n < lines.Length; n++)
			{
				string line = lines[n].TrimEnd('\r');

				if (line.Length == 0)
					continue;

				foreach (string range in line.Substring(3).Split(' '))
				{
					int dash = range.IndexOf('-');
					long first = Code(dash < 0 ? range : range.Substring(0, dash)), last = dash < 0 ? first : Code(range.Substring(dash + 1));
					ranges.Add(first << 40 | last << 16 | (long)line[0] << 8 | line[1]);
				}
			}

			ranges.Sort();
			var starts = new Rows<int>();
			var letters = new Rows<byte>();
			var words = new Rows<byte>();
			int end = 0;

			foreach (long range in ranges)
			{
				int first = (int)(range >> 40);

				if (first > end) // characters of no class
				{
					starts.Add(end);
					letters.Add((byte)'-');
					words.Add((byte)'-');
				}

				starts.Add(first);
				letters.Add((byte)(range >> 8));
				words.Add((byte)range);
				end = (int)(range >> 16 & 0xffffff) + 1;
			}

			starts.Add(end);
			letters.Add((byte)'-');
			words.Add((byte)'-');
			m_Starts = starts.Items;
			Array.Resize(ref m_Starts, starts.Count);
			m_Letters = letters.Items;
			m_Words = words.Items;
		}

		static int Code(string hex) { return int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture); }

		int RangeOf(int c)
		{
			int at = Array.BinarySearch(m_Starts, c);
			return at < 0 ? ~at - 1 : at;
		}

		char LetterOf(int c)
		{
			if (c >= 0xac00 && c < 0xd7a4) // syllables of Hangul: with a last sound, and without
				return (c - 0xac00) % 28 > 0 ? 't' : 'v';

			return c >= ' ' && c < 127 ? '-' : (char)m_Letters[RangeOf(c)];
		}

		char WordOf(int c) { return (c | 32) >= 'a' && (c | 32) <= 'z' ? 'A' : (char)m_Words[RangeOf(c)]; }

		static int Next(string s, ref int at)
		{
			char c = s[at++];
			return char.IsHighSurrogate(c) && at < s.Length && char.IsLowSurrogate(s[at]) ? char.ConvertToUtf32(c, s[at++]) : c;
		}

		// ---- letters as people count them ----

		public int EndOfLetter(string s, int at)
		{
			int end = at, flags = 0, picture = 0, joined = 0; // 1 behind a picture and its marks, or a letter of India, and 2 when the sign that joins the next came
			char before = LetterOf(Next(s, ref end));

			for (char now = before; ; before = now)
			{
				picture = now == 'X' ? 1 : picture != 1 || !IsMark(now) ? 0 : now == 'J' ? 2 : 1;
				joined = now == 'K' ? 1 : now == 'I' ? 2 * Math.Min(joined, 1) : now == 'E' || now == 'J' ? joined : 0;
				flags = now == 'F' ? flags + 1 : 0;

				if (end == s.Length)
					return end;

				int next = end;
				now = LetterOf(Next(s, ref next));

				if (IsControl(before) || IsControl(now) ? before != 'R' || now != 'N' : !(IsMark(now) || now == 'S' || before == 'P' || now == 'K' && joined == 2 || now == 'X' && picture == 2 || now == 'F' && flags % 2 == 1 || IsSyllable(before, now)))
					return end;

				end = next;
			}
		}

		static bool IsControl(char c) { return c == 'C' || c == 'R' || c == 'N'; }

		static bool IsMark(char c) { return c == 'E' || c == 'e' || c == 'I' || c == 'J'; }

		static bool IsSyllable(char a, char b) { return a == 'L' ? b == 'L' || b == 'V' || b == 'v' || b == 't' : a == 'v' || a == 'V' ? b == 'V' || b == 'T' : (a == 't' || a == 'T') && b == 'T'; }

		// ---- words ----

		public int EndOfWord(string s, int at, out bool isWord)
		{
			int end = at, c = Next(s, ref end), flags = 0;
			char before = WordOf(c);
			isWord = IsWord(before);

			if (before == 'N')
				return c == '\r' && end < s.Length && s[end] == '\n' ? end + 1 : end;

			flags = before == 'F' ? 1 : 0;

			for (bool isJoiner = c == 0x200d, isDirect = true; end < s.Length; )
			{
				int next = end;
				c = Next(s, ref next);
				char now = WordOf(c);

				if (now == 'N')
					return end;

				if (now == 'E') // marks belong to what is before them
				{
					isJoiner = c == 0x200d;
					isDirect = false;
					end = next;
					continue;
				}

				if (!(isJoiner && LetterOf(c) == 'X' || now == 'S' && before == 'S' && isDirect || now == 'F' && flags % 2 == 1 || IsOneWord(before, now) && (now != 'G' || isDirect)))
				{
					// "can't", "3.14": a sign with the same on both sides.
					int after = next;
					char then = 'E';

					while (then == 'E' && after < s.Length)
						then = WordOf(Next(s, ref after));

					if (IsBetween(before, now, then))
					{
						now = then;
						next = after;
					}
					else if (before != 'H' || now != 'Q')
						return end;
				}

				flags = now == 'F' ? flags + 1 : 0;
				isWord |= IsWord(now) || now == '_' && before == '_'; // also __, as in ICU
				isDirect = true;
				isJoiner = false;
				before = now;
				end = next;
			}

			return end;
		}

		static bool IsLetter(char c) { return c == 'A' || c == 'H'; }

		static bool IsWord(char c) { return IsLetter(c) || c == '0' || c == 'K' || c == 'G' || c == 'W' || c == 'T'; }

		static bool IsOneWord(char a, char b)
		{
			if (a == '_' || b == '_')
				return (a == '_' || a == 'K' || a == '0' || IsLetter(a)) && (b == '_' || b == 'K' || b == '0' || IsLetter(b));

			return (IsLetter(a) || a == '0') && (IsLetter(b) || b == '0') || a == b && (a == 'K' || a == 'G' || a == 'T');
		}

		static bool IsBetween(char a, char sign, char b)
		{
			return IsLetter(a) && IsLetter(b) && (sign == 'L' || sign == 'B' || sign == 'Q' || sign == 'D' && a == 'H' && b == 'H') || a == '0' && b == '0' && (sign == 'M' || sign == 'B' || sign == 'Q');
		}

		// A place at or before at where both kinds always divide.
		public static int SafeBefore(string s, int at)
		{
			for (; at > 0; at--)
				if (s[at - 1] == '\n' || s[at - 1] == ' ' && s[at] < 128 && char.IsLetterOrDigit(s[at]))
					break;

			return at;
		}
	}

	// Intl.Segmenter.
	sealed partial class IntlLibrary
	{
		sealed class Segmenter : IntlData
		{
			public string Locale;
			public bool IsWords;
		}

		// What segment gives.
		sealed class Segments : IHeld
		{
			public string Text;
			public bool IsWords;
			public int Last; // where the segment begins that was asked for last: most scripts go forward

			public void Visit(MemoryMeter meter)
			{
				meter.Count(48);
				meter.Add(Text);
			}
		}

		sealed class SegmentIterator : LibraryIterator
		{
			public IntlLibrary Library;
			public Segments Of;
			public int At;

			public override Native Next { get { return s_NextSegment; } }

			public override int Step(Runtime r, int to)
			{
				if (At >= Of.Text.Length)
					return 0;

				bool isWord;
				int start = At;

				if (!Library.EndOf(Of, start, out At, out isWord))
					return -1;

				return Library.GiveSegment(Of, start, At, isWord, to) ? 1 : -1;
			}

			public override void Visit(MemoryMeter meter)
			{
				meter.Count(48);
				meter.Add(Of.Text);
			}
		}

		static readonly Native s_NextSegment = Runtime.NextOf<SegmentIterator>();
		static readonly string[] s_Granularities = { "grapheme", "word", "sentence" };

		TextBreaks m_Breaks;

		void SetupSegmenter()
		{
			JsObject proto, owner = null, segments = R.NewProto(), iterator = R.NewIteratorProto("Segmenter String Iterator", s_NextSegment);
			Shape shape = null, ofSegments = R.NewRoot(segments);
			JsObject all = Class("Segmenter", false, (r, at, n, to) =>
			{
				List<string> requested;
				string matcher;
				int granularity;
				Value options = r.Argument(at, n, 1);

				if (!r.ReadPrototype(owner) || !Locales(r.Argument(at, n, 0), out requested) || !CheckOptions(options) || !Option(options, "localeMatcher", s_Matchers, "best fit", out matcher) || !Option(options, "granularity", s_Granularities, 0, out granularity))
					return false;

				if (granularity == 2)
					return FailRange("Intl.Segmenter of this module does not find sentences");

				if (m_Languages.Segments == null)
					return FailRange("Intl.Segmenter needs the kinds of characters: add the file segments.txt to the game");

				if (m_Breaks == null)
				{
					if (!R.Work(20000) || !R.Room(50000))
						return false;

					m_Breaks = new TextBreaks(m_Languages.Segments);
					R.Charge(m_Breaks.Bytes);
				}

				return Give(to, shape, new Segmenter { Locale = Resolve(requested, Array.Empty<string>(), Array.Empty<string>(), null).Locale, IsWords = granularity == 1 }, 60);
			}, out proto);
			shape = R.NewRoot(proto);
			owner = proto;
			SupportedLocalesOf(all);
			R.Method(proto, "resolvedOptions", 0, (r, at, n, to) =>
			{
				var self = DataOf<Segmenter>(r.Stack[at]);

				if (self == null)
					return FailThis("Segmenter.prototype.resolvedOptions", at);

				PlainObject o = NewObject();
				Put(o, "locale", self.Locale);
				Put(o, "granularity", s_Granularities[self.IsWords ? 1 : 0]);
				return r.Return(to, o);
			});
			R.Method(proto, "segment", 1, (r, at, n, to) =>
			{
				var self = DataOf<Segmenter>(r.Stack[at]);

				if (self == null)
					return FailThis("Segmenter.prototype.segment", at);

				Value given = r.Argument(at, n, 0);
				string text = r.ToText(ref given);

				if (text == null)
					return false;

				r.Charge(PlainObject.Bytes + 48);
				return r.Return(to, new PlainObject(ofSegments) { Data = new Segments { Text = text, IsWords = self.IsWords } });
			});
			R.Method(segments, "containing", 1, (r, at, n, to) =>
			{
				var self = DataOf<Segments>(r.Stack[at]);
				double index;

				if (self == null)
					return FailThis("Segments.prototype.containing", at);

				Value given = r.Argument(at, n, 0);

				if (!r.ToNumber(ref given, out index))
					return false;

				index = double.IsNaN(index) ? 0 : Math.Truncate(index);
				return index < 0 || index >= self.Text.Length ? r.Return(to, Value.Undefined) : FindSegment(self, (int)index, to);
			});
			R.Method(segments, R.SymbolIterator, "[Symbol.iterator]", 0, (r, at, n, to) =>
			{
				var self = DataOf<Segments>(r.Stack[at]);
				return self == null ? FailThis("Segments.prototype[Symbol.iterator]", at) : r.Return(to, r.MakeIterator(iterator, new SegmentIterator { Library = this, Of = self }));
			});
		}

		bool FindSegment(Segments self, int index, int to)
		{
			int start = TextBreaks.SafeBefore(self.Text, index), end;
			bool isWord;

			if (!R.Work(index - start >> 3))
				return false;

			start = self.Last <= index ? Math.Max(start, self.Last) : start;

			while (EndOf(self, start, out end, out isWord))
			{
				if (end > index)
				{
					self.Last = start;
					return GiveSegment(self, start, end, isWord, to);
				}

				start = end;
			}

			return false;
		}

		bool EndOf(Segments self, int start, out int end, out bool isWord)
		{
			isWord = false;
			end = self.IsWords ? m_Breaks.EndOfWord(self.Text, start, out isWord) : m_Breaks.EndOfLetter(self.Text, start);
			return R.Work(2 + (end - start >> 1));
		}

		bool GiveSegment(Segments self, int start, int end, bool isWord, int to)
		{
			if (end - start > 100 && !R.Room(2L * (end - start)))
				return false;

			PlainObject o = NewObject();
			R.Charge(2 * (end - start) + 24);
			Put(o, "segment", self.Text.Substring(start, end - start));
			Put(o, "index", Value.Of((double)start));
			Put(o, "input", self.Text);

			if (self.IsWords)
				Put(o, "isWordLike", Value.Of(isWord));

			return R.Return(to, o);
		}
	}
}
