// The tokens of JavaScript and TypeScript, one at a time, on the parser's demand.
//
// Three tokens depend on what the parser expects, so the parser asks again when it knows: a '/' that starts a regular
// expression (RescanRegExp), the '}' that ends an expression inside a template (RescanTemplate), and '>', which is
// always given alone, because in TypeScript `Array<Array<T>>` ends two lists (RescanGreater joins '>>', '>=' and so on).
using System;
using System.Globalization;
using System.Text;

namespace JsEngine.Parsing
{
	internal enum T : byte
	{
		EOF, Name, PrivateName, Number, BigInt, String, Template, RegExp,

		// reserved words
		Break, Case, Catch, Class, Const, Continue, Debugger, Default, Delete, Do, Else, Enum, Export, Extends, False,
		Finally, For, Function, If, Import, In, InstanceOf, New, Null, Return, Super, Switch, This, Throw, True, Try,
		TypeOf, Var, Void, While, With,

		// punctuation
		LBrace, RBrace, LParen, RParen, LBracket, RBracket, Dot, Ellipsis, Semicolon, Comma, Question, QuestionDot, Colon,
		Arrow, At, Bang, Tilde, PlusPlus, MinusMinus,

		// binary operators, in the order of Operator from Equal on
		EqEq, NotEq, EqEqEq, NotEqEq, Less, LessEq, Greater, GreaterEq, Shl, Shr, Ushr, Plus, Minus, Star, Slash, Percent,
		StarStar, Bar, Caret, Amp, AmpAmp, BarBar, QuestionQuestion,

		// assignment operators: Assign, then one per binary operator from Shl on, in the same order
		Assign, ShlAssign, ShrAssign, UshrAssign, PlusAssign, MinusAssign, StarAssign, SlashAssign, PercentAssign,
		StarStarAssign, BarAssign, CaretAssign, AmpAssign, AmpAmpAssign, BarBarAssign, QuestionQuestionAssign,
	}

	/// <summary>One string per name, for the life of an engine: the tree compares names by reference.</summary>
	internal sealed class NameTable
	{
		string[] m_Slots = new string[256];
		uint[] m_Hashes = new uint[256];
		T[] m_Kinds = new T[256]; // the reserved word that it is, or T.Name
		int m_Count;
		char[] m_Text = new char[2048]; // all names, one after another, and where the one of each slot begins: a character of an array needs no call in IL2CPP code
		int[] m_Starts = new int[256];
		int m_End;

		public const uint HashStart = 2166136261, HashFactor = 16777619;

		public string Intern(char[] text, int start, int length, out T kind)
		{
			uint hash = HashStart;

			for (int i = start; i < start + length; i++)
				hash = (hash ^ text[i]) * HashFactor;

			return Intern(text, start, length, hash, out kind);
		}

		// The lexer makes the hash while it looks for the end of a name.
		public string Intern(char[] text, int start, int length, uint hash, out T kind)
		{
			int mask = m_Slots.Length - 1, at = (int)hash & mask;

			for (; m_Slots[at] != null; at = (at + 1) & mask)
			{
				if (m_Hashes[at] == hash && m_Slots[at].Length == length && IsSame(m_Starts[at], text, start, length))
				{
					kind = m_Kinds[at];
					return m_Slots[at];
				}
			}

			var s = new string(text, start, length);
			kind = Lexer.ReservedWordOf(s);
			m_Slots[at] = s;
			m_Hashes[at] = hash;
			m_Kinds[at] = kind;
			m_Starts[at] = m_End;

			if (m_End + length > m_Text.Length)
				Array.Resize(ref m_Text, Math.Max(2 * m_Text.Length, m_End + length));

			Array.Copy(text, start, m_Text, m_End, length);
			m_End += length;

			if (++m_Count * 2 > m_Slots.Length)
				Grow();

			return s;
		}

		bool IsSame(int at, char[] text, int start, int length)
		{
			char[] names = m_Text;

			for (int i = 0; i < length; i++)
				if (names[at + i] != text[start + i])
					return false;

			return true;
		}

		string[] m_Words = new string[64];

		/// <summary>One of those that a parser asks for at its start, each at its own place: for the next parser of these names they are there.</summary>
		public string Word(int place, string name)
		{
			if (place >= m_Words.Length)
				Array.Resize(ref m_Words, 2 * m_Words.Length);

			return m_Words[place] ?? (m_Words[place] = Intern(name));
		}

		public string Intern(string name)
		{
			T kind;
			return Intern(name.ToCharArray(), 0, name.Length, out kind);
		}

		void Grow()
		{
			string[] slots = m_Slots;
			uint[] hashes = m_Hashes;
			T[] kinds = m_Kinds;
			int[] starts = m_Starts;
			int size = 2 * slots.Length, mask = size - 1;
			m_Slots = new string[size];
			m_Hashes = new uint[size];
			m_Kinds = new T[size];
			m_Starts = new int[size];

			for (int k = 0; k < slots.Length; k++)
			{
				if (slots[k] == null)
					continue;

				int at = (int)hashes[k] & mask;

				while (m_Slots[at] != null)
					at = (at + 1) & mask;

				m_Slots[at] = slots[k];
				m_Hashes[at] = hashes[k];
				m_Kinds[at] = kinds[k];
				m_Starts[at] = starts[k];
			}
		}
	}

	/// <summary>What the lexer needs to go back to a token it has given: for the places that read ahead.</summary>
	internal struct LexerState
	{
		internal int Pos, Start, End, LastEnd;
		internal T Kind;
		internal bool NewlineBefore, Escaped, LegacyOctal, Tail;
		internal string Value, Raw;
		internal double Number;
	}

	internal sealed class Lexer
	{
		readonly string m_Src;
		readonly char[] m_Chars; // the same with a 0 at the end: a character of an array needs no call in IL2CPP code
		readonly NameTable m_Names;
		readonly int m_End; // of the text, or of the function in it that is read
		int m_Pos;
		StringBuilder m_Buffer;

		public T Kind;
		/// <summary>The offsets of the token, and the end of the token before it.</summary>
		public int Start, End, LastEnd;
		/// <summary>A line end stands between the token before and this one.</summary>
		public bool NewlineBefore;
		/// <summary>Name, PrivateName: the name. String: the value. Template: the cooked text, null when an escape is wrong. RegExp: the pattern. BigInt: the digits.</summary>
		public string Value;
		/// <summary>Template: the text as written. RegExp: the flags.</summary>
		public string Raw;
		public double Number;
		/// <summary>A name or a reserved word written with a \u escape; a string or template with an octal escape or \8, \9.</summary>
		public bool Escaped, LegacyOctal;
		/// <summary>Template: this piece ends the template.</summary>
		public bool Tail;

		public string Error;
		public int ErrorAt;
		/// <summary>A script, not a module: &lt;!-- and --&gt; at the start of a line begin a comment, as browsers have it.</summary>
		public bool HtmlComments;
		bool m_AnyToken;

		/// <summary>chars: an array of another one, long enough for this text and one more; or null.</summary>
		public Lexer(string source, NameTable names, char[] chars)
		{
			m_Src = source;
			m_Chars = chars ?? new char[source.Length + 1];
			source.CopyTo(0, m_Chars, 0, source.Length);
			m_Chars[source.Length] = '\0';
			m_End = source.Length;
			m_Names = names;

			// #! in the first line
			if (source.Length > 1 && source[0] == '#' && source[1] == '!')
			{
				while (m_Pos < source.Length && !IsLineEnd(source[m_Pos]))
					m_Pos++;
			}
		}

		/// <summary>Of one function of a text, from `from` to `to`. chars has a place for each character of the text and one more, and can have those of another text.</summary>
		public Lexer(string source, NameTable names, char[] chars, int from, int to)
		{
			m_Src = source;
			m_Chars = chars;
			source.CopyTo(from, chars, from, to - from);
			chars[to] = '\0';
			m_Pos = from;
			m_End = to;
			m_Names = names;
			m_AnyToken = true;
		}

		/// <summary>The next token is the one from there on.</summary>
		public void SkipTo(int at) { m_Pos = End = at; }

		public string Source { get { return m_Src; } }

		public LexerState Save()
		{
			return new LexerState
			{
				Pos = m_Pos, Start = Start, End = End, LastEnd = LastEnd, Kind = Kind, NewlineBefore = NewlineBefore, Escaped = Escaped,
				LegacyOctal = LegacyOctal, Tail = Tail, Value = Value, Raw = Raw, Number = Number,
			};
		}

		public void Restore(in LexerState s)
		{
			m_Pos = s.Pos; Start = s.Start; End = s.End; LastEnd = s.LastEnd; Kind = s.Kind; NewlineBefore = s.NewlineBefore;
			Escaped = s.Escaped; LegacyOctal = s.LegacyOctal; Tail = s.Tail; Value = s.Value; Raw = s.Raw; Number = s.Number;
		}

		/// <summary>The first error stays; from then on every token is EOF, so the parser comes to its end.</summary>
		public void Fail(string message, int at)
		{
			if (Error == null)
			{
				Error = message;
				ErrorAt = at;
			}

			m_Pos = m_End;
			Kind = T.EOF;
			Start = End = m_End;
		}

		static bool IsLineEnd(char c) { return c == '\n' || c == '\r' || c == '\u2028' || c == '\u2029'; }

		static bool IsSpace(char c)
		{
			return c == ' ' || c == '\t' || c == '\v' || c == '\f' || c == '\u00a0' || c == '\ufeff'
				|| (c >= '\u1680' && char.GetUnicodeCategory(c) == UnicodeCategory.SpaceSeparator);
		}

		public char CharAt(int i) { return At(i); }
		char At(int i) { return i < m_End ? m_Chars[i] : '\0'; }

		void SkipSpace()
		{
			char[] s = m_Chars;
			int length = m_End, at = m_Pos;

			while (at < length)
			{
				char c = s[at];

				if (c == '\n' || c == '\r' || c == '\u2028' || c == '\u2029')
				{
					NewlineBefore = true;
					at++;
				}
				else if (c == ' ' || c == '\t' || IsSpace(c))
				{
					at++;
				}
				else if ((c == '/' && At(at + 1) == '/')
					|| (HtmlComments && c == '<' && At(at + 1) == '!' && At(at + 2) == '-' && At(at + 3) == '-')
					|| (HtmlComments && c == '-' && At(at + 1) == '-' && At(at + 2) == '>' && (NewlineBefore || !m_AnyToken)))
				{
					at += 2;

					while (at < length && !IsLineEnd(s[at]))
						at++;
				}
				else if (c == '/' && At(at + 1) == '*')
				{
					int from = at;
					at += 2;

					for (; ; at++)
					{
						if (at >= length)
						{
							m_Pos = at;
							Fail("Unterminated comment", from);
							return;
						}

						if (s[at] == '*' && At(at + 1) == '/')
							break;

						if (IsLineEnd(s[at]))
							NewlineBefore = true;
					}

					at += 2;
				}
				else
					break;
			}

			m_Pos = at;
		}

		public Func<bool> GoesOn; // ParserOptions
		int m_UntilLook = 1024;

		public void Next()
		{
			// Also when the parser looked ahead, met the error there, and came back: what is wrong would be read again and again.
			if (Error != null)
			{
				Fail(Error, ErrorAt);
				return;
			}

			// A parse that only tries something goes back and forgets the error: so the next look is at once.
			if (GoesOn != null && --m_UntilLook == 0)
			{
				m_UntilLook = GoesOn() ? 1024 : 1;

				if (m_UntilLook == 1)
				{
					Fail("The script is too long for the limits", m_Pos);
					return;
				}
			}

			LastEnd = End;
			NewlineBefore = false;
			Escaped = false;
			LegacyOctal = false;
			// Value stays: only what has one is asked for it.

			char[] s = m_Chars;
			int length = m_End;

			if (m_Pos < length && s[m_Pos] == ' ')
				m_Pos++;

			// Most often there is no more.
			if (m_Pos < length && (s[m_Pos] <= ' ' || s[m_Pos] >= 0x80 || s[m_Pos] == '/' || HtmlComments && (s[m_Pos] == '<' || s[m_Pos] == '-')))
				SkipSpace();

			Start = m_Pos;
			m_AnyToken = true;

			if (m_Pos >= length)
			{
				Kind = T.EOF;
				End = m_Pos;
				return;
			}

			char c = s[m_Pos];

			if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '_' || c == '$')
			{
				int i = m_Pos + 1;
				uint hash = (NameTable.HashStart ^ c) * NameTable.HashFactor;

				while (i < length)
				{
					char d = s[i];

					if (!((d >= 'a' && d <= 'z') || (d >= 'A' && d <= 'Z') || (d >= '0' && d <= '9') || d == '_' || d == '$'))
						break;

					hash = (hash ^ d) * NameTable.HashFactor;
					i++;
				}

				if (i < length && (s[i] == '\\' || s[i] >= 0x80))
				{
					SlowName(T.Name);
					return;
				}

				m_Pos = End = i;
				Value = m_Names.Intern(s, Start, i - Start, hash, out Kind);
				return;
			}

			if (c >= '0' && c <= '9')
			{
				ReadNumber();
				return;
			}

			switch (c)
			{
				case '"': case '\'': ReadString(c); return;
				case '`': m_Pos++; ReadTemplate(); return;
				case '{': One(T.LBrace); return;
				case '}': One(T.RBrace); return;
				case '(': One(T.LParen); return;
				case ')': One(T.RParen); return;
				case '[': One(T.LBracket); return;
				case ']': One(T.RBracket); return;
				case ';': One(T.Semicolon); return;
				case ',': One(T.Comma); return;
				case ':': One(T.Colon); return;
				case '~': One(T.Tilde); return;
				case '@': One(T.At); return;
				case '>': One(T.Greater); return;
				case '.':
					if (At(m_Pos + 1) >= '0' && At(m_Pos + 1) <= '9') { ReadNumber(); return; }
					if (At(m_Pos + 1) == '.' && At(m_Pos + 2) == '.') { Punct(T.Ellipsis, 3); return; }
					One(T.Dot); return;
				case '?':
					if (At(m_Pos + 1) == '?') { Punct(At(m_Pos + 2) == '=' ? T.QuestionQuestionAssign : T.QuestionQuestion, At(m_Pos + 2) == '=' ? 3 : 2); return; }
					if (At(m_Pos + 1) == '.' && !(At(m_Pos + 2) >= '0' && At(m_Pos + 2) <= '9')) { Punct(T.QuestionDot, 2); return; }
					One(T.Question); return;
				case '=':
					if (At(m_Pos + 1) == '=') { Punct(At(m_Pos + 2) == '=' ? T.EqEqEq : T.EqEq, At(m_Pos + 2) == '=' ? 3 : 2); return; }
					if (At(m_Pos + 1) == '>') { Punct(T.Arrow, 2); return; }
					One(T.Assign); return;
				case '!':
					if (At(m_Pos + 1) == '=') { Punct(At(m_Pos + 2) == '=' ? T.NotEqEq : T.NotEq, At(m_Pos + 2) == '=' ? 3 : 2); return; }
					One(T.Bang); return;
				case '<':
					if (At(m_Pos + 1) == '<') { Punct(At(m_Pos + 2) == '=' ? T.ShlAssign : T.Shl, At(m_Pos + 2) == '=' ? 3 : 2); return; }
					if (At(m_Pos + 1) == '=') { Punct(T.LessEq, 2); return; }
					One(T.Less); return;
				case '+':
					if (At(m_Pos + 1) == '+') { Punct(T.PlusPlus, 2); return; }
					if (At(m_Pos + 1) == '=') { Punct(T.PlusAssign, 2); return; }
					One(T.Plus); return;
				case '-':
					if (At(m_Pos + 1) == '-') { Punct(T.MinusMinus, 2); return; }
					if (At(m_Pos + 1) == '=') { Punct(T.MinusAssign, 2); return; }
					One(T.Minus); return;
				case '*':
					if (At(m_Pos + 1) == '*') { Punct(At(m_Pos + 2) == '=' ? T.StarStarAssign : T.StarStar, At(m_Pos + 2) == '=' ? 3 : 2); return; }
					if (At(m_Pos + 1) == '=') { Punct(T.StarAssign, 2); return; }
					One(T.Star); return;
				case '/':
					if (At(m_Pos + 1) == '=') { Punct(T.SlashAssign, 2); return; }
					One(T.Slash); return;
				case '%':
					if (At(m_Pos + 1) == '=') { Punct(T.PercentAssign, 2); return; }
					One(T.Percent); return;
				case '&':
					if (At(m_Pos + 1) == '&') { Punct(At(m_Pos + 2) == '=' ? T.AmpAmpAssign : T.AmpAmp, At(m_Pos + 2) == '=' ? 3 : 2); return; }
					if (At(m_Pos + 1) == '=') { Punct(T.AmpAssign, 2); return; }
					One(T.Amp); return;
				case '|':
					if (At(m_Pos + 1) == '|') { Punct(At(m_Pos + 2) == '=' ? T.BarBarAssign : T.BarBar, At(m_Pos + 2) == '=' ? 3 : 2); return; }
					if (At(m_Pos + 1) == '=') { Punct(T.BarAssign, 2); return; }
					One(T.Bar); return;
				case '^':
					if (At(m_Pos + 1) == '=') { Punct(T.CaretAssign, 2); return; }
					One(T.Caret); return;
				case '#':
					m_Pos++;

					if (IsNameStart(m_Pos) || At(m_Pos) == '\\')
					{
						SlowName(T.PrivateName);
						return;
					}

					Fail("Invalid or unexpected token", Start);
					return;
				case '\\':
					SlowName(T.Name);
					return;
			}

			if (IsNameStart(m_Pos))
			{
				SlowName(T.Name);
				return;
			}

			Fail("Invalid or unexpected token", m_Pos);
		}

		void One(T kind) { Kind = kind; End = ++m_Pos; }
		void Punct(T kind, int length) { Kind = kind; End = m_Pos += length; }

		/// <summary>&lt;&lt; is two brackets where types stand: f&lt;&lt;T>() => T>().</summary>
		public void SplitLess()
		{
			if (Kind == T.Shl)
			{
				Kind = T.Less;
				End = m_Pos = Start + 1;
			}
		}

		/// <summary>After '>': the longest operator that starts here.</summary>
		public void RescanGreater()
		{
			if (Kind != T.Greater || End != Start + 1)
				return;

			int p = Start + 1;

			if (At(p) == '>')
			{
				if (At(p + 1) == '>')
				{
					if (At(p + 2) == '=') { Kind = T.UshrAssign; End = m_Pos = p + 3; }
					else { Kind = T.Ushr; End = m_Pos = p + 2; }
				}
				else if (At(p + 1) == '=') { Kind = T.ShrAssign; End = m_Pos = p + 2; }
				else { Kind = T.Shr; End = m_Pos = p + 1; }
			}
			else if (At(p) == '=') { Kind = T.GreaterEq; End = m_Pos = p + 1; }
		}

		// ---- names -------------------------------------------------------------------------------------------------

		bool IsNameStart(int i)
		{
			if (i >= m_Src.Length)
				return false;

			char c = m_Src[i];

			if (c < 0x80)
				return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '_' || c == '$';

			return IsNameCodePoint(char.IsHighSurrogate(c) && i + 1 < m_Src.Length && char.IsLowSurrogate(m_Src[i + 1]) ? char.ConvertToUtf32(c, m_Src[i + 1]) : c, true);
		}

		/// <summary>For a letter that .NET does not know yet: whether a table of the host has it. The bool: at the start of a name.</summary>
		public static System.Func<int, bool, bool> IsNewerName;

		static bool IsNameCategory(UnicodeCategory k, bool start)
		{
			switch (k)
			{
				case UnicodeCategory.UppercaseLetter: case UnicodeCategory.LowercaseLetter: case UnicodeCategory.TitlecaseLetter:
				case UnicodeCategory.ModifierLetter: case UnicodeCategory.OtherLetter: case UnicodeCategory.LetterNumber:
					return true;
				case UnicodeCategory.NonSpacingMark: case UnicodeCategory.SpacingCombiningMark: case UnicodeCategory.DecimalDigitNumber:
				case UnicodeCategory.ConnectorPunctuation:
					return !start;
			}

			return false;
		}

		internal static bool IsNameCodePoint(int cp, bool start)
		{
			if (cp < 0x80)
				return (cp >= 'a' && cp <= 'z') || (cp >= 'A' && cp <= 'Z') || cp == '_' || cp == '$' || (!start && cp >= '0' && cp <= '9');

			if (!start && (cp == 0x200c || cp == 0x200d))
				return true;

			if (cp == 0x2e2f)
				return false; // a letter by its category, and Pattern_Syntax

			// Other_ID_Start and Other_ID_Continue, which no category has
			if (cp == 0x2118 || cp == 0x212e || cp == 0x309b || cp == 0x309c || cp == 0x1885 || cp == 0x1886)
				return true;

			if (!start && (cp == 0xb7 || cp == 0x387 || (cp >= 0x1369 && cp <= 0x1371) || cp == 0x19da || cp == 0x30fb || cp == 0xff65))
				return true;

			if (cp >= 0xd800 && cp < 0xe000)
				return false; // half a pair

			string s = char.ConvertFromUtf32(cp);
			return IsNameCategory(CharUnicodeInfo.GetUnicodeCategory(s, 0), start) || IsNewerName != null && IsNewerName(cp, start);
		}

		// A name with a character outside ASCII or with an escape; m_Pos is at its first character.
		void SlowName(T kind)
		{
			StringBuilder b = Buffer();
			string s = m_Src;
			int i = kind == T.PrivateName ? m_Pos : Start;
			bool first = true;

			while (i < s.Length)
			{
				char c = s[i];
				int cp;

				if (c == '\\')
				{
					if (At(i + 1) != 'u')
					{
						Fail("Invalid Unicode escape sequence", i);
						return;
					}

					i += 2;
					cp = ReadUnicodeEscape(ref i);

					if (cp < 0 || cp >= 0xd800 && cp <= 0xdfff || !IsNameCodePoint(cp, first))
					{
						Fail("Invalid Unicode escape sequence", i);
						return;
					}

					Escaped = true;
				}
				else
				{
					cp = char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]) ? char.ConvertToUtf32(c, s[i + 1]) : c;

					if (!IsNameCodePoint(cp, first))
						break;

					i += cp > 0xffff ? 2 : 1;
				}

				if (cp > 0xffff)
					b.Append(char.ConvertFromUtf32(cp));
				else
					b.Append((char)cp);

				first = false;
			}

			if (first)
			{
				Fail("Invalid or unexpected token", Start);
				return;
			}

			m_Pos = End = i;
			string name = b.ToString();
			Value = m_Names.Intern(name);
			Kind = kind == T.Name && !Escaped ? ReservedWord(Value) : kind;
		}

		// After \u: four digits or {digits}. -1 when it is wrong.
		int ReadUnicodeEscape(ref int i)
		{
			int cp = 0;

			if (At(i) == '{')
			{
				int digits = 0;

				for (i++; ; i++, digits++)
				{
					int d = HexValue(At(i));

					if (d < 0)
						break;

					cp = cp * 16 + d;

					if (cp > 0x10ffff)
						return -1;
				}

				if (digits == 0 || At(i) != '}')
					return -1;

				i++;
				return cp;
			}

			for (int k = 0; k < 4; k++, i++)
			{
				int d = HexValue(At(i));

				if (d < 0)
					return -1;

				cp = cp * 16 + d;
			}

			return cp;
		}

		static int HexValue(char c)
		{
			if (c >= '0' && c <= '9') return c - '0';
			if (c >= 'a' && c <= 'f') return c - 'a' + 10;
			if (c >= 'A' && c <= 'F') return c - 'A' + 10;
			return -1;
		}

		StringBuilder Buffer()
		{
			if (m_Buffer == null)
				m_Buffer = new StringBuilder(64);

			m_Buffer.Length = 0;
			return m_Buffer;
		}

		static T ReservedWord(string s)
		{
			switch (s.Length)
			{
				case 2:
					if (s == "do") return T.Do;
					if (s == "if") return T.If;
					if (s == "in") return T.In;
					break;
				case 3:
					if (s == "for") return T.For;
					if (s == "new") return T.New;
					if (s == "try") return T.Try;
					if (s == "var") return T.Var;
					break;
				case 4:
					if (s == "this") return T.This;
					if (s == "true") return T.True;
					if (s == "null") return T.Null;
					if (s == "else") return T.Else;
					if (s == "case") return T.Case;
					if (s == "void") return T.Void;
					if (s == "with") return T.With;
					if (s == "enum") return T.Enum;
					break;
				case 5:
					if (s == "const") return T.Const;
					if (s == "false") return T.False;
					if (s == "while") return T.While;
					if (s == "break") return T.Break;
					if (s == "class") return T.Class;
					if (s == "super") return T.Super;
					if (s == "throw") return T.Throw;
					if (s == "catch") return T.Catch;
					break;
				case 6:
					if (s == "return") return T.Return;
					if (s == "typeof") return T.TypeOf;
					if (s == "delete") return T.Delete;
					if (s == "switch") return T.Switch;
					if (s == "export") return T.Export;
					if (s == "import") return T.Import;
					break;
				case 7:
					if (s == "default") return T.Default;
					if (s == "extends") return T.Extends;
					if (s == "finally") return T.Finally;
					break;
				case 8:
					if (s == "function") return T.Function;
					if (s == "continue") return T.Continue;
					if (s == "debugger") return T.Debugger;
					break;
				case 10:
					if (s == "instanceof") return T.InstanceOf;
					break;
			}

			return T.Name;
		}

		/// <summary>The reserved word that a name written with an escape spells, or T.Name.</summary>
		public static T ReservedWordOf(string name) { return ReservedWord(name); }

		// ---- numbers -----------------------------------------------------------------------------------------------

		void ReadNumber()
		{
			string s = m_Src;
			int i = m_Pos;
			char c = s[i];
			char next = At(i + 1);
			int radix = 10;

			if (c == '0' && (next == 'x' || next == 'X')) radix = 16;
			else if (c == '0' && (next == 'o' || next == 'O')) radix = 8;
			else if (c == '0' && (next == 'b' || next == 'B')) radix = 2;

			if (radix != 10)
			{
				double value = 0;
				int digits = 0;
				bool separator = false;

				for (i += 2; i < s.Length; i++)
				{
					if (s[i] == '_')
					{
						if (digits == 0 || separator) { Fail("Numeric separators are not allowed here", i); return; }
						separator = true;
						continue;
					}

					int d = HexValue(s[i]);

					if (d < 0 || d >= radix)
						break;

					value = value * radix + d;
					digits++;
					separator = false;
				}

				if (digits == 0 || separator) { Fail("Invalid or unexpected token", m_Pos); return; }

				if (At(i) == 'n')
				{
					Value = Clean(m_Pos, i);
					Kind = T.BigInt;
					i++;
				}
				else
				{
					string whole = Clean(m_Pos + 2, i);
					int end;
					Number = digits <= 13 ? value : Numerals.Whole(whole, 0, whole.Length, radix, out end); // one rounding, not one for each digit
					Kind = T.Number;
				}

				FinishNumber(i);
				return;
			}

			if (c == '0' && next == '_')
			{
				Fail("Numeric separator can not be used after leading 0", i + 1);
				return;
			}

			// 017 and 08: only outside strict code
			if (c == '0' && next >= '0' && next <= '9')
			{
				bool octal = true;
				int j = i + 1;

				while (j < s.Length && s[j] >= '0' && s[j] <= '9')
				{
					if (s[j] >= '8')
						octal = false;

					j++;
				}

				LegacyOctal = true;

				if (octal)
				{
					double value = 0;

					for (int k = i + 1; k < j; k++)
						value = value * 8 + (s[k] - '0');

					Number = value;
					Kind = T.Number;
					FinishNumber(j);
					return;
				}
			}

			bool clean = true, isInteger = true, hasExponent = false;
			int start = i, dot = -1;

			if (!Digits(ref i, ref clean, true) && c != '.') { Fail("Invalid or unexpected token", m_Pos); return; }

			if (At(i) == 'n' && !LegacyOctal)
			{
				Value = Clean(start, i);
				Kind = T.BigInt;
				FinishNumber(i + 1);
				return;
			}

			if (At(i) == '.')
			{
				isInteger = false;
				dot = i;
				i++;

				if (At(i) == '_') { Fail("Numeric separators are not allowed here", i); return; }

				Digits(ref i, ref clean);
			}

			if (At(i) == 'e' || At(i) == 'E')
			{
				isInteger = false;
				hasExponent = true;
				i++;

				if (At(i) == '+' || At(i) == '-')
					i++;

				if (!(At(i) >= '0' && At(i) <= '9')) { Fail("Invalid or unexpected token", m_Pos); return; }

				Digits(ref i, ref clean);
			}

			if (Error != null)
				return;

			if (isInteger && clean && i - start <= 15)
			{
				long value = 0;

				for (int k = start; k < i; k++)
					value = value * 10 + (s[k] - '0');

				Number = value;
			}
			else if (dot >= 0 && !hasExponent && clean && i - start <= 16)
			{
				// 0.25: both are exact, so their quotient is the nearest number.
				long value = 0;
				double power = 1;

				for (int k = start; k < i; k++)
				{
					if (k > dot)
						power *= 10;

					if (k != dot)
						value = value * 10 + (m_Chars[k] - '0');
				}

				Number = value / power;
			}
			else
			{
				string text = clean ? s.Substring(start, i - start) : Clean(start, i);
				int end;
				Number = Numerals.Read(text, 0, text.Length, out end); // double.Parse is not exact on Mono
			}

			Kind = T.Number;
			FinishNumber(i);
		}

		// Decimal digits with single underscores between them.
		bool Digits(ref int i, ref bool clean, bool isWhole = false)
		{
			char[] s = m_Chars;
			int from = i;
			bool separator = false;

			for (; i < m_End; i++)
			{
				if (s[i] == '_')
				{
					if (i == from || separator || isWhole && LegacyOctal) { Fail("Numeric separators are not allowed here", i); return false; }
					separator = true;
					clean = false;
				}
				else if (s[i] >= '0' && s[i] <= '9')
				{
					separator = false;
				}
				else
				{
					break;
				}
			}

			if (separator) { Fail("Numeric separators are not allowed here", i - 1); return false; }

			return i > from;
		}

		string Clean(int from, int to)
		{
			StringBuilder b = Buffer();

			for (int k = from; k < to; k++)
			{
				if (m_Src[k] != '_')
					b.Append(m_Src[k]);
			}

			return b.ToString();
		}

		void FinishNumber(int end)
		{
			if (Error != null)
				return;

			// 3in is an error: a name or a digit may not follow at once
			if (IsNameStart(end) || (At(end) >= '0' && At(end) <= '9') || At(end) == '\\')
			{
				Fail("Identifier directly after number", end);
				return;
			}

			m_Pos = End = end;
		}

		// ---- strings and templates ---------------------------------------------------------------------------------

		readonly string[] m_Pieces = new string[64]; // the last short texts between quotes: in a table of data most keys and many values come again

		string Piece(int from, int length)
		{
			string s = m_Src;

			if (length == 0 || length > 24)
				return s.Substring(from, length);

			ref string last = ref m_Pieces[7 * length + s[from] + 3 * s[from + length - 1] & (m_Pieces.Length - 1)];

			if (last == null || last.Length != length || string.CompareOrdinal(last, 0, s, from, length) != 0)
				last = s.Substring(from, length);

			return last;
		}

		void ReadString(char quote)
		{
			char[] s = m_Chars;
			int i = m_Pos + 1;
			int from = i;

			// the usual string has no escape
			while (i < m_End && s[i] != quote && s[i] != '\\' && s[i] != '\n' && s[i] != '\r')
				i++;

			if (i < m_End && s[i] == quote)
			{
				Value = Piece(from, i - from);
				Kind = T.String;
				m_Pos = End = i + 1;
				return;
			}

			StringBuilder b = Buffer();
			b.Append(s, from, i - from);

			for (; ; )
			{
				if (i >= m_End || s[i] == '\n' || s[i] == '\r')
				{
					Fail("Unterminated string literal", Start);
					return;
				}

				char c = s[i];

				if (c == quote)
					break;

				if (c == '\\')
				{
					i++;

					if (!ReadEscape(ref i, b, false))
					{
						Fail(Error ?? "Invalid escape sequence", i);
						return;
					}
				}
				else
				{
					b.Append(c);
					i++;
				}
			}

			Escaped = true;
			Value = b.ToString();
			Kind = T.String;
			m_Pos = End = i + 1;
		}

		// After the backslash. False when the escape is wrong; a template then has no cooked text.
		bool ReadEscape(ref int i, StringBuilder b, bool template)
		{
			string s = m_Src;

			if (i >= s.Length)
				return false;

			char c = s[i++];

			switch (c)
			{
				case 'n': b.Append('\n'); return true;
				case 't': b.Append('\t'); return true;
				case 'r': b.Append('\r'); return true;
				case 'b': b.Append('\b'); return true;
				case 'f': b.Append('\f'); return true;
				case 'v': b.Append('\v'); return true;
				case '\r':
					if (At(i) == '\n')
						i++;

					return true;
				case '\n': case '\u2028': case '\u2029':
					return true;
				case 'x':
					{
						int h = HexValue(At(i)), l = HexValue(At(i + 1));

						if (h < 0 || l < 0)
							return false;

						b.Append((char)(h * 16 + l));
						i += 2;
						return true;
					}
				case 'u':
					{
						int cp = ReadUnicodeEscape(ref i);

						if (cp < 0)
							return false;

						if (cp > 0xffff)
							b.Append(char.ConvertFromUtf32(cp));
						else
							b.Append((char)cp);

						return true;
					}
			}

			if (c >= '0' && c <= '9')
			{
				if (c == '0' && !(At(i) >= '0' && At(i) <= '9'))
				{
					b.Append('\0');
					return true;
				}

				if (template)
					return false;

				LegacyOctal = true;

				if (c >= '8')
				{
					b.Append(c);
					return true;
				}

				int value = c - '0';

				if (At(i) >= '0' && At(i) <= '7')
				{
					value = value * 8 + (s[i++] - '0');

					if (c <= '3' && At(i) >= '0' && At(i) <= '7')
						value = value * 8 + (s[i++] - '0');
				}

				b.Append((char)value);
				return true;
			}

			b.Append(c);
			return true;
		}

		// m_Pos is after the ` or after the } that ends an expression.
		void ReadTemplate()
		{
			string s = m_Src;
			int i = m_Pos;
			int from = i;
			StringBuilder b = Buffer();
			bool cooked = true, carriageReturn = false;

			for (; ; )
			{
				if (i >= s.Length)
				{
					Fail("Unterminated template literal", Start);
					return;
				}

				char c = s[i];

				if (c == '`' || (c == '$' && At(i + 1) == '{'))
					break;

				if (c == '\\')
				{
					i++;

					if (!ReadEscape(ref i, b, true))
					{
						if (Error != null)
							return;

						cooked = false;
					}

					if (i > 0 && s[i - 1] == '\r' || (i > 1 && s[i - 2] == '\r'))
						carriageReturn = true;
				}
				else if (c == '\r')
				{
					// a line end in a template is \n, in the cooked and in the raw text
					b.Append('\n');
					i += At(i + 1) == '\n' ? 2 : 1;
					carriageReturn = true;
				}
				else
				{
					b.Append(c);
					i++;
				}
			}

			Tail = s[i] == '`';
			Raw = s.Substring(from, i - from);

			if (carriageReturn)
				Raw = Raw.Replace("\r\n", "\n").Replace('\r', '\n');

			Value = cooked ? b.ToString() : null;
			Kind = T.Template;
			m_Pos = End = i + (Tail ? 1 : 2);
		}

		/// <summary>The token is the } that ends an expression of a template: reads the next piece.</summary>
		public void RescanTemplate()
		{
			if (Kind != T.RBrace)
			{
				Fail("Unterminated template literal", Start);
				return;
			}

			m_Pos = Start + 1;
			ReadTemplate();
		}

		/// <summary>The token is / or /=, and the parser expects an expression: it is a regular expression.</summary>
		public void RescanRegExp()
		{
			string s = m_Src;
			int i = Start + 1;
			bool inClass = false;

			for (; ; i++)
			{
				if (i >= s.Length || IsLineEnd(s[i]))
				{
					Fail("Invalid regular expression: missing /", Start);
					return;
				}

				char c = s[i];

				if (c == '\\')
				{
					i++;

					if (i >= s.Length || IsLineEnd(s[i]))
					{
						Fail("Invalid regular expression: missing /", Start);
						return;
					}
				}
				else if (c == '[') inClass = true;
				else if (c == ']') inClass = false;
				else if (c == '/' && !inClass) break;
			}

			Value = s.Substring(Start + 1, i - Start - 1);
			int flags = ++i;

			while (i < s.Length && (IsNameCodePoint(s[i], false) && s[i] < 0x80 || s[i] == '\\'))
			{
				if (s[i] == '\\')
				{
					Fail("Invalid regular expression flags", i);
					return;
				}

				i++;
			}

			Raw = s.Substring(flags, i - flags);
			Kind = T.RegExp;
			m_Pos = End = i;
		}
	}
}
