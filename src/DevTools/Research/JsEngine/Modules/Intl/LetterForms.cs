using System;

namespace JsEngine
{
	// sort.txt: its parts, and the normal form NFD, which it has too: letters in their parts, and marks in the order of their classes. string.Normalize does nothing on a .NET without its data about cultures, and has the
	// Unicode of its platform elsewhere.
	sealed class LetterForms
	{
		readonly string m_Text;
		readonly string[][] m_Composed = new string[256][]; // é: e and the mark. Pages, because a Dictionary of char is 20 KB of machine code of its own
		readonly byte[] m_Classes = new byte[0x10000 - 0x300]; // by the code after 0x300: places of the classes, not their numbers

		public const int Bytes = 170000;

		public LetterForms(string text)
		{
			m_Text = text;

			// "\0301áaÁA"
			for (Reader r = Part("composed"); !r.IsAtEnd; r.Skip())
			{
				string mark = r.Next == '=' ? "" : null;

				if (mark == null)
					mark = r.Text();
				else
					r.Skip();

				while (!r.IsAtEnd && r.Next != ' ')
				{
					char c = r.Text()[0];
					string[] page = m_Composed[c >> 8] = m_Composed[c >> 8] ?? new string[256];
					page[c & 255] = r.Text() + mark;
				}
			}

			byte place = 1;

			for (Reader r = Part("classes"); !r.IsAtEnd; r.Skip(), place++)
				while (!r.IsAtEnd && r.Next != ' ')
					for (int c = r.Range(out int last); c <= last; c++)
						m_Classes[c - 0x300] = place;
		}

		// The line after "[Latn]".
		public Reader Part(string name)
		{
			int at = m_Text.IndexOf("\n[" + name + "]", StringComparison.Ordinal);

			if (at < 0)
				throw new ArgumentException("The data file sort.txt of Intl is damaged: it has no " + name);

			at = m_Text.IndexOf('\n', at + 1) + 1;
			int end = m_Text.IndexOf('\n', at);
			return new Reader(m_Text, at, end > at && m_Text[end - 1] == '\r' ? end - 1 : end);
		}

		// 0 is none: such a character keeps its place.
		public int ClassOf(char c) { return c < 0x300 ? 0 : m_Classes[c - 0x300]; }

		// Writes the normal form into a buffer that grows, and gives its length.
		public int PartsOf(string text, ref char[] to)
		{
			int length = 0, marks = 0; // where the marks at the end begin

			if (to == null || to.Length < 4 * text.Length)
				to = new char[4 * text.Length];

			foreach (char c in text)
			{
				int first = length;

				if (c >= 0xac00 && c < 0xd7a4)
				{
					Order(to, marks, length);
					int n = c - 0xac00;
					to[length++] = (char)(0x1100 + n / 588);
					to[length++] = (char)(0x1161 + n % 588 / 28);

					if (n % 28 > 0)
						to[length++] = (char)(0x11a7 + n % 28);

					marks = length;
					continue;
				}

				to[length++] = c;

				// The letter in front has parts again: ǻ is å and a mark.
				for (string parts; to[first] >= 0xc0 && (parts = m_Composed[to[first] >> 8]?[to[first] & 255]) != null; )
				{
					Array.Copy(to, first + 1, to, first + parts.Length, length - first - 1);
					parts.CopyTo(0, to, first, parts.Length);
					length += parts.Length - 1;
				}

				for (int k = first; k < length; k++)
					if (ClassOf(to[k]) == 0)
					{
						Order(to, marks, k);
						marks = k + 1;
					}
			}

			Order(to, marks, length);
			return length;
		}

		// Marks in the order of their classes, and those of one class as they were. A script can put any number of them on a letter.
		void Order(char[] text, int from, int end)
		{
			bool isInOrder = true;

			for (int k = from + 1; k < end; k++)
				isInOrder &= ClassOf(text[k - 1]) <= ClassOf(text[k]);

			if (isInOrder)
				return;

			var marks = new char[end - from];
			Array.Copy(text, from, marks, 0, marks.Length);

			for (int place = 1; place < 256 && from < end; place++)
				foreach (char mark in marks)
					if (ClassOf(mark) == place)
						text[from++] = mark;
		}

		public static int Digit(char c) { return c <= '9' ? c - '0' : c - 'a' + 10; }

		// A line of the file. A character is itself, \0301 by its code, or several in {}.
		public sealed class Reader
		{
			readonly string m_Text;
			readonly int m_End;
			int m_At;

			public Reader(string text, int at, int end)
			{
				m_Text = text;
				m_At = at;
				m_End = end;
			}

			public bool IsAtEnd { get { return m_At >= m_End; } }

			public char Next { get { return m_Text[m_At]; } }

			public void Skip() { m_At++; }

			char One()
			{
				if (m_Text[m_At] != '\\')
					return m_Text[m_At++];

				int code = 0;

				for (int k = 1; k < 5; k++)
					code = code * 16 + Digit(m_Text[m_At + k]);

				m_At += 5;
				return (char)code;
			}

			public string Text()
			{
				if (Next != '{')
					return One().ToString();

				string all = "";

				for (m_At++; Next != '}'; )
					all += One();

				m_At++;
				return all;
			}

			// "①-⑳" or one character: the first, and the last.
			public int Range(out int last)
			{
				int first = last = One();

				if (!IsAtEnd && Next == '-')
				{
					m_At++;
					last = One();
				}

				return first;
			}

			// Whether the word is a range alone. Else it stays where it is.
			public bool IsRange(out int first, out int last)
			{
				int at = m_At;
				first = last = 0;

				if (Next == '{' || Next == '|')
					return false;

				first = One();

				if (IsAtEnd || Next != '-')
				{
					m_At = at;
					return false;
				}

				m_At++;
				last = One();
				return true;
			}
		}
	}
}
