using System.Runtime.CompilerServices;
using System.Text;
using MoonSharp.Interpreter.DataStructs;

namespace MoonSharp.Interpreter.Tree
{
	class Lexer
	{
		Token m_Current;
		string m_Code;
		// The text once more, a byte for each character: 128 or more for one that is not ASCII. il2cpp calls a function for a character of a
		// string, and none for an element of an array.
		readonly byte[] m_Bytes;
		int m_PrevLineTo = 0;
		int m_PrevColTo = 1;
		int m_Cursor = 0;
		int m_Line = 1;
		int m_Col = 0;
		int m_SourceId;
		bool m_AutoSkipComments = false;
		bool m_Json = false;
		// One string per identifier (Script.CompiledNames); null for JSON.
		NameTable m_Names;
		// Takes the steps of the lexer, so that load and json.parse of a long text can be interrupted; or null.
		Execution.VM.Processor m_Processor;
		LuauFeatures m_Luau;
		// Tokens, their characters and work that the Script has not counted yet.
		int m_Tokens, m_Work;

		/// <summary>
		/// The tokens that <see cref="CountTokens"/> has counted.
		/// </summary>
		long m_TextLength;

		// The tokens that were read, for a text that can be exchanged (HotSource), or null. Asked where JSON is, once a token.
		GrowingArray<Token> m_Log;
		bool m_IsSpecial; // JSON, or with a log

		internal void Log(GrowingArray<Token> log)
		{
			m_Log = log;
			m_IsSpecial = true;
		}

		// The script runs Lua 5.5: '//', '&', '|', '~', '<<' and '>>' are operators.
		internal bool Lua55;

		// The text of a file: a first line that starts with '#' is a comment, as lua's loadfile has it ("# generated").
		internal bool File;

		/// <param name="bytes">The text as SourceText.ToBytes gives it.</param>
		public Lexer(int sourceID, string scriptContent, byte[] bytes, bool autoSkipComments, NameTable names = null,
			Execution.VM.Processor processor = null, LuauFeatures luau = LuauFeatures.None)
		{
			m_Luau = luau;
			m_Processor = processor;
			m_Code = scriptContent;
			m_SourceId = sourceID;
			m_Names = names;

			// remove unicode BOM if any
			if (m_Code.Length > 0 && m_Code[0] == 0xFEFF)
			{
				bool isAscii;
				m_Code = m_Code.Substring(1);
				bytes = Debugging.SourceText.ToBytes(m_Code, out isAscii);
			}

			m_Bytes = bytes;
			m_AutoSkipComments = autoSkipComments;
		}

		/// <summary>
		/// A lexer for JSON: "[[" opens two arrays instead of a Lua long string, and strings use
		/// JSON's escapes instead of Lua's.
		/// </summary>
		internal static Lexer ForJson(string json, Execution.VM.Processor processor)
		{
			bool isAscii;
			return new Lexer(0, json, Debugging.SourceText.ToBytes(json, out isAscii), false, null, processor) { m_Json = true, m_IsSpecial = true };
		}

		/// <summary>
		/// Whether the code that is read can use <paramref name="feature"/>.
		/// </summary>
		internal bool Has(LuauFeatures feature)
		{
			return (m_Luau & feature) == feature;
		}

		// By reference: reading the type of the current token does not copy it.
		public ref readonly Token Current
		{
			[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
			get
			{
				if (m_Current.FromLine == 0)
					Next();

				return ref m_Current;
			}
		}

		// The functions that read a token leave it in m_Current, so that a token is written once and not handed
		// from function to function. What they return has no meaning: it lets them end with "return Read...".
		public void Next()
		{
			int start = m_Cursor;

			do
			{
				ReadToken();

				if (m_Luau != LuauFeatures.None)
					ReadLuauOperator();
			}
			while (m_AutoSkipComments && (m_Current.Type == TokenType.Comment || m_Current.Type == TokenType.HashBang));

			CountWork(start);
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private void CountWork(int start)
		{
			int work = 1 + ((m_Cursor - start) >> 4);

			if (m_IsSpecial && CountSpecial(work))
				return;

			m_Tokens++;
			m_TextLength += m_Current.Text.Length;

			if ((m_Work += work) >= 1024)
				CountTokens();
		}

		// Returns whether that was all.
		private bool CountSpecial(int work)
		{
			if (!m_Json)
				m_Log.Add(m_Current);
			else if (m_Processor != null)
				m_Processor.WorkInCall(work);

			return m_Json;
		}

		/// <summary>
		/// Counts the tokens since the last time for the limits of the Script.
		/// </summary>
		internal void CountTokens()
		{
			int tokens = m_Tokens, work = m_Work;
			long textLength = m_TextLength;
			m_Tokens = m_Work = 0;
			m_TextLength = 0;

			if (m_Processor != null)
				m_Processor.GetScript().CountTokens(tokens, textLength, work);
		}

		/// <summary>
		/// Goes on with the text of an interpolated string, after the '}' of an expression, the current token.
		/// </summary>
		internal Token NextInterpolatedText()
		{
			int start = m_Cursor;
			ReadSimpleStringToken(m_Line, m_Col, '`');
			CountWork(start);
			return m_Current;
		}

		public Token PeekNext()
		{
			int snapshot = m_Cursor;
			Token current = m_Current;
			int line = m_Line;
			int col = m_Col;

			Next();
			Token t = Current;

			m_Cursor = snapshot;
			m_Current = current;
			m_Line = line;
			m_Col = col;

			if (m_Log != null)
				m_Log.RemoveLast();

			return t;
		}

		/// <summary>
		/// The token after the current one, or with <paramref name="pastName"/> the one after that if it is a name.
		/// Unlike <see cref="PeekNext"/> it leaves the positions of the tokens that follow as they are without it.
		/// </summary>
		internal Token LookAhead(bool pastName = false)
		{
			int prevLine = m_PrevLineTo;
			int prevCol = m_PrevColTo;
			int cursor = m_Cursor;
			int line = m_Line;
			int col = m_Col;
			Token current = m_Current;
			int logged = m_Log != null ? m_Log.Count : 0;

			Next();

			if (pastName && m_Current.Type == TokenType.Name)
				Next();

			Token next = m_Current;
			m_Current = current;
			m_Cursor = cursor;
			m_Line = line;
			m_Col = col;
			m_PrevLineTo = prevLine;
			m_PrevColTo = prevCol;

			if (m_Log != null)
				m_Log.Truncate(logged);

			return next;
		}

		private static readonly char[] s_LineBreaks = { '\n', '\r' };

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private void CursorNext()
		{
			if (CursorNotEof())
			{
				char c = CursorChar();

				if (c == '\n' || c == '\r')
				{
					m_Cursor += LineBreak(m_Cursor);
					m_Col = 0;
					m_Line += 1;
				}
				else
				{
					m_Cursor += 1;
					m_Col += 1;
				}
			}
		}

		// The character at a place that is in the text.
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private char At(int cursor)
		{
			byte b = m_Bytes[cursor];
			return b < 128 ? (char)b : m_Code[cursor];
		}

		// The length of the line break at a place: \n, \r, \r\n and \n\r are one line break each, as in Lua.
		private int LineBreak(int cursor)
		{
			byte[] bytes = m_Bytes;
			byte second = cursor + 1 < bytes.Length ? bytes[cursor + 1] : (byte)0;
			return (second == '\n' || second == '\r') && second != bytes[cursor] ? 2 : 1;
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private char CursorChar()
		{
			if (m_Cursor < m_Bytes.Length)
				return At(m_Cursor);
			else
				return '\0'; //  sentinel
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private char CursorCharNext()
		{
			CursorNext();
			return CursorChar();
		}

		private bool CursorMatches(string pattern)
		{
			for (int i = 0; i < pattern.Length; i++)
			{
				int j = m_Cursor + i;

				if (j >= m_Bytes.Length)
					return false;
				if (m_Bytes[j] != pattern[i])
					return false;
			}
			return true;
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private bool CursorNotEof()
		{
			return m_Cursor < m_Bytes.Length;
		}

		// Goes over the character at the cursor, which is no line break: the first one of a token never is.
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private void Skip()
		{
			m_Cursor += 1;
			m_Col += 1;
		}

		// Returns the character that follows the white space, which the caller need not read again; '\0' at the end.
		private char SkipWhiteSpace()
		{
			byte[] bytes = m_Bytes;
			int cursor = m_Cursor, start = cursor;
			char c = '\0';

			for (; cursor < bytes.Length; cursor++)
			{
				byte b = bytes[cursor];
				c = (char)b;

				if (b == ' ' || b == '\t')
					continue;

				if (b == '\n' || b == '\r')
				{
					cursor += LineBreak(cursor) - 1;
					start = cursor + 1;
					m_Col = 0;
					m_Line += 1;
				}
				else if (b > ' ' && b < 128)
				{
					break;
				}
				else if (!char.IsWhiteSpace(c = At(cursor)))
				{
					break;
				}
			}

			m_Col += cursor - start;
			m_Cursor = cursor;
			return cursor < bytes.Length ? c : '\0';
		}

		private bool ReadToken()
		{
			char c = SkipWhiteSpace();

			int fromLine = m_Line;
			int fromCol = m_Col;

			if (!CursorNotEof())
				return CreateToken(TokenType.Eof, fromLine, fromCol, "<eof>");

			switch (c)
			{
				case '|':
					Skip();
					return CreateToken(Lua55 ? TokenType.Op_BOr : TokenType.Lambda, fromLine, fromCol, "|");
				case '&':
					if (!Lua55)
						goto default;

					return CreateSingleCharToken(TokenType.Op_BAnd, fromLine, fromCol, "&");
				case ';':
					Skip();
					return CreateToken(TokenType.SemiColon, fromLine, fromCol, ";");
				case '=':
					return PotentiallyDoubleCharOperator('=', TokenType.Op_Assignment, TokenType.Op_Equal, fromLine, fromCol, "=", "==");
				case '<':
					if (Lua55 && m_Cursor + 1 < m_Bytes.Length && m_Bytes[m_Cursor + 1] == '<')
					{
						Skip();
						return CreateSingleCharToken(TokenType.Op_Shl, fromLine, fromCol, "<<");
					}

					return PotentiallyDoubleCharOperator('=', TokenType.Op_LessThan, TokenType.Op_LessThanEqual, fromLine, fromCol, "<", "<=");
				case '>':
					if (Lua55 && m_Cursor + 1 < m_Bytes.Length && m_Bytes[m_Cursor + 1] == '>')
					{
						Skip();
						return CreateSingleCharToken(TokenType.Op_Shr, fromLine, fromCol, ">>");
					}

					return PotentiallyDoubleCharOperator('=', TokenType.Op_GreaterThan, TokenType.Op_GreaterThanEqual, fromLine, fromCol, ">", ">=");
				case '~':
				case '!':
					if (CursorCharNext() != '=' && Lua55 && c == '~')
						return CreateToken(TokenType.Op_BXorOrNot, fromLine, fromCol, "~");

					if (CursorChar() != '=')
						throw new SyntaxErrorException(InvalidToken(fromLine, fromCol), "unexpected symbol near '{0}'", c);

					CursorCharNext();
					return CreateToken(TokenType.Op_NotEqual, fromLine, fromCol, "~=");
				case '.':
					{
						char next = CursorCharNext();
						if (next == '.')
							return PotentiallyDoubleCharOperator('.', TokenType.Op_Concat, TokenType.VarArgs, fromLine, fromCol, "..", "...");
						else if (LexerUtils.CharIsDigit(next))
							return ReadNumberToken(fromLine, fromCol, true);
						else
							return CreateToken(TokenType.Dot, fromLine, fromCol, ".");
					}
				case '+':
					return CreateSingleCharToken(TokenType.Op_Add, fromLine, fromCol, "+");
				case '-':
					{
						char next = CursorCharNext();
						if (next == '-')
						{
							return ReadComment(fromLine, fromCol);
						}
						else
						{
							return CreateToken(TokenType.Op_MinusOrSub, fromLine, fromCol, "-");
						}
					}
				case '*':
					return CreateSingleCharToken(TokenType.Op_Mul, fromLine, fromCol, "*");
				case '/':
					if (Lua55)
						return PotentiallyDoubleCharOperator('/', TokenType.Op_Div, TokenType.Op_FloorDiv, fromLine, fromCol, "/", "//");

					return CreateSingleCharToken(TokenType.Op_Div, fromLine, fromCol, "/");
				case '%':
					return CreateSingleCharToken(TokenType.Op_Mod, fromLine, fromCol, "%");
				case '^':
					return CreateSingleCharToken(TokenType.Op_Pwr, fromLine, fromCol, "^");
				case '$':
					return PotentiallyDoubleCharOperator('{', TokenType.Op_Dollar, TokenType.Brk_Open_Curly_Shared, fromLine, fromCol, "$", "${");
				case '#':
					if (m_Cursor == 0 && (File || (m_Bytes.Length > 1 && m_Bytes[1] == '!')))
						return ReadHashBang(fromLine, fromCol);

					return CreateSingleCharToken(TokenType.Op_Len, fromLine, fromCol, "#");
				case '[':
					{
						char next = CursorCharNext();
						if (!m_Json && (next == '=' || next == '['))
						{
							string str = ReadLongString(fromLine, fromCol, -1, "string");
							return CreateToken(TokenType.String_Long, fromLine, fromCol, str);
						}
						return CreateToken(TokenType.Brk_Open_Square, fromLine, fromCol, "[");
					}
				case ']':
					return CreateSingleCharToken(TokenType.Brk_Close_Square, fromLine, fromCol, "]");
				case '(':
					return CreateSingleCharToken(TokenType.Brk_Open_Round, fromLine, fromCol, "(");
				case ')':
					return CreateSingleCharToken(TokenType.Brk_Close_Round, fromLine, fromCol, ")");
				case '{':
					return CreateSingleCharToken(TokenType.Brk_Open_Curly, fromLine, fromCol, "{");
				case '}':
					return CreateSingleCharToken(TokenType.Brk_Close_Curly, fromLine, fromCol, "}");
				case ',':
					return CreateSingleCharToken(TokenType.Comma, fromLine, fromCol, ",");
				case ':':
					return PotentiallyDoubleCharOperator(':', TokenType.Colon, TokenType.DoubleColon, fromLine, fromCol, ":", "::");
				case '"':
				case '\'':
					CursorCharNext();
					return ReadSimpleStringToken(fromLine, fromCol, c);
				case '\0':
					throw new SyntaxErrorException(InvalidToken(fromLine, fromCol), "unexpected symbol near '{0}'", CursorChar())
					{
						IsPrematureStreamTermination = true
					};
				default:
					{
						if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '_' || (c > '~' && char.IsLetter(c)))
						{
							return ReadNameToken(fromLine, fromCol);
						}
						else if (LexerUtils.CharIsDigit(c))
						{
							return ReadNumberToken(fromLine, fromCol, false);
						}
						else if (c == '`' && Has(LuauFeatures.StringInterpolation))
						{
							CursorCharNext();
							return ReadSimpleStringToken(fromLine, fromCol, c);
						}
						else if ((c == '?' || c == '&') && Has(LuauFeatures.TypeAnnotations))
						{
							return c == '?' ? CreateSingleCharToken(TokenType.Op_Question, fromLine, fromCol, "?") : CreateSingleCharToken(TokenType.Op_Ampersand, fromLine, fromCol, "&");
						}
					}

					throw new SyntaxErrorException(InvalidToken(fromLine, fromCol), "unexpected symbol near '{0}'", CursorChar());
			}
		}

		// A long string, with level -1: the cursor is at the first '=' or at the second '['. Or a long comment that
		// opened with so many '=': the cursor is at the second '['.
		private string ReadLongString(int fromLine, int fromCol, int level, string subtypeforerrors)
		{
			bool comment = level >= 0;

			if (!comment)
			{
				int start = m_Cursor;

				for (char c = CursorChar(); ; c = CursorCharNext())
				{
					if (!CursorNotEof())
					{
						throw new SyntaxErrorException(
							InvalidToken(fromLine, fromCol),
							"unfinished long {0} near '<eof>'", subtypeforerrors) { IsPrematureStreamTermination = true };
					}
					else if (c == '[')
					{
						level = m_Cursor - start;
						break;
					}
					else if (c == '=')
					{
						continue;
					}
					else
					{
						throw new SyntaxErrorException(
							InvalidToken(fromLine, fromCol),
							"invalid long {0} delimiter near '{1}'", subtypeforerrors, c) { IsPrematureStreamTermination = true };
					}
				}
			}

			string end_pattern = level == 0 ? "]]" : "]" + new string('=', level) + "]";

			// The text is the source from here to the closing bracket; LongText looks at its line breaks when it has carriage returns.
			int textStart = m_Cursor + 1;
			bool carriageReturns = false;

			for (char c = CursorCharNext(); ; c = CursorCharNext())
			{
				if (c == '\r' || (c == '\n' && LineBreak(m_Cursor) == 2))
				{
					carriageReturns = true;
					continue;
				}

				if (!CursorNotEof())
				{
					throw new SyntaxErrorException(
							InvalidToken(fromLine, fromCol),
							"unfinished long {0} near '{1}'", subtypeforerrors, LongText(textStart, carriageReturns)) { IsPrematureStreamTermination = true };
				}
				else if (c == ']' && CursorMatches(end_pattern))
				{
					// nobody reads the text of a comment that is skipped
					string text = comment && m_AutoSkipComments ? "" : LongText(textStart, carriageReturns);

					for (int i = 0; i < end_pattern.Length; i++)
						CursorCharNext();

					return LexerUtils.AdjustLuaLongString(text);
				}
			}
		}

		private string LongText(int start, bool carriageReturns)
		{
			if (!carriageReturns)
				return m_Code.Substring(start, m_Cursor - start);

			// A line break in any of its four forms (\n, \r, \r\n, \n\r) is one "\n", as in llex.c.
			StringBuilder text = new StringBuilder(m_Cursor - start);

			for (int i = start; i < m_Cursor; i++)
			{
				char c = m_Code[i];

				if (c == '\r' || c == '\n')
				{
					char second = i + 1 < m_Cursor ? m_Code[i + 1] : '\0';

					if ((second == '\r' || second == '\n') && second != c)
						i++;

					c = '\n';
				}

				text.Append(c);
			}

			return text.ToString();
		}

		// Moves the cursor past digits and returns the character there, '\0' at the end.
		private char AfterDigits(ref int cursor)
		{
			byte[] bytes = m_Bytes;
			int k = cursor;

			while (k < bytes.Length && bytes[k] >= '0' && bytes[k] <= '9')
				k++;

			cursor = k;
			return k < bytes.Length ? At(k) : '\0';
		}

		private bool ReadNumberToken(int fromLine, int fromCol, bool leadingDot)
		{
			if (!leadingDot)
			{
				// Digits, also with a fraction, and nothing else that a numeral can go on with: the text is that of the source.
				int start = m_Cursor, end = start + 1;
				char next = AfterDigits(ref end);
				bool fraction = next == '.';

				if (fraction)
				{
					end++;
					next = AfterDigits(ref end);
				}

				if (next != '.' && next != 'e' && next != 'E' && next != '_' && !(fraction && char.IsLetter(next))
					&& !(end - start == 1 && m_Bytes[start] == '0' && (next == 'x' || next == 'X' || next == 'b' || next == 'B')))
				{
					if (Lua55 && next < 128 && char.IsLetter(next))
						throw MalformedNumber(fromLine, fromCol, start);

					m_Col += end - start;
					m_Cursor = end;
					return CreateToken(TokenType.Number, fromLine, fromCol, m_Code.Substring(start, end - start));
				}
			}

			int numeral = leadingDot ? m_Cursor - 1 : m_Cursor;
			StringBuilder text = new StringBuilder(32);

			//INT : Digit+
			//HEX : '0' [xX] HexDigit+
			//FLOAT : Digit+ '.' Digit* ExponentPart?
			//		| '.' Digit+ ExponentPart?
			//		| Digit+ ExponentPart
			//HEX_FLOAT : '0' [xX] HexDigit+ '.' HexDigit* HexExponentPart?
			//			| '0' [xX] '.' HexDigit+ HexExponentPart?
			//			| '0' [xX] HexDigit+ HexExponentPart
			//
			// ExponentPart : [eE] [+-]? Digit+
			// HexExponentPart : [pP] [+-]? Digit+

			bool isHex = false;
			bool dotAdded = false;
			bool exponentPart = false;
			bool exponentSignAllowed = false;
			bool hexDigits = false;

			if (leadingDot)
			{
				text.Append("0.");
			}
			else if (CursorChar() == '0')
			{
				text.Append(CursorChar());
				char secondChar = CursorCharNext();

				if (secondChar == 'x' || secondChar == 'X')
				{
					isHex = true;
					text.Append(CursorChar());
					CursorCharNext();
				}
				else if ((secondChar == 'b' || secondChar == 'B') && Has(LuauFeatures.NumberLiterals))
				{
					text.Append('b'); // LexerUtils.ParseNumber
					CursorCharNext();
				}
			}

			for (char c = CursorChar(); CursorNotEof(); c = CursorCharNext())
			{
				if (exponentSignAllowed && (c == '+' || c == '-'))
				{
					exponentSignAllowed = false;
					text.Append(c);
				}
				else if (LexerUtils.CharIsDigit(c))
				{
					exponentSignAllowed = false;
					hexDigits |= !exponentPart;
					text.Append(c);
				}
				else if (c == '.' && !dotAdded)
				{
					dotAdded = true;
					text.Append(c);
				}
				else if (LexerUtils.CharIsHexDigit(c) && isHex && !exponentPart)
				{
					hexDigits = true;
					text.Append(c);
				}
				else if (c == 'e' || c == 'E' || (isHex && (c == 'p' || c == 'P')))
				{
					text.Append(c);
					exponentPart = true;
					exponentSignAllowed = true;
					dotAdded = true;
				}
				else if (c == '_' && Has(LuauFeatures.NumberLiterals))
				{
					continue;
				}
				else
				{
					break;
				}
			}

			TokenType numberType = TokenType.Number;

			if (isHex && (dotAdded || exponentPart))
				numberType = TokenType.Number_HexFloat;
			else if (isHex)
				numberType = TokenType.Number_Hex;

			string tokenStr = text.ToString();

			if (Lua55)
			{
				char next = CursorChar();

				if (next == '.' || next == '_' || (next < 128 && char.IsLetter(next)) || (isHex && !hexDigits) || (leadingDot && tokenStr.IndexOf('.', 2) > 0)
					|| (exponentPart && !LexerUtils.CharIsDigit(tokenStr[tokenStr.Length - 1])))
				{
					throw MalformedNumber(fromLine, fromCol, numeral);
				}
			}

			return CreateToken(numberType, fromLine, fromCol, tokenStr);
		}

		// A Lua 5.5 script has to end a number before a name begins, as in Lua: 1local. The text is what Lua's read_numeral has read.
		private SyntaxErrorException MalformedNumber(int fromLine, int fromCol, int start)
		{
			string code = m_Code;
			int end = start + 1;
			string exponent = "eE";

			if (code[start] == '0' && end < code.Length && (code[end] == 'x' || code[end] == 'X'))
			{
				end++;
				exponent = "pP";
			}

			for (; end < code.Length; end++)
			{
				if (exponent.IndexOf(code[end]) >= 0)
				{
					if (end + 1 < code.Length && (code[end + 1] == '+' || code[end + 1] == '-'))
						end++;
				}
				else if (code[end] != '.' && !LexerUtils.CharIsHexDigit(code[end]))
				{
					break;
				}
			}

			if (end < code.Length && (code[end] == '_' || (code[end] < 128 && char.IsLetter(code[end]))))
				end++;

			return new SyntaxErrorException(InvalidToken(fromLine, fromCol), "malformed number near '{0}'", code.Substring(start, end - start));
		}

		private bool CreateSingleCharToken(TokenType tokenType, int fromLine, int fromCol, string text)
		{
			Skip();
			return CreateToken(tokenType, fromLine, fromCol, text);
		}

		private bool ReadHashBang(int fromLine, int fromCol)
		{
			StringBuilder text = new StringBuilder(32);

			for (char c = CursorChar(); CursorNotEof(); c = CursorCharNext())
			{
				if (c == '\n' || c == '\r')
				{
					CursorCharNext();
					return CreateToken(TokenType.HashBang, fromLine, fromCol, text.ToString());
				}
				else
				{
					text.Append(c);
				}
			}

			return CreateToken(TokenType.HashBang, fromLine, fromCol, text.ToString());
		}

		private bool ReadComment(int fromLine, int fromCol)
		{
			// The cursor is at the second '-'. Nobody reads the text of a comment that is skipped, so none is made.
			if (m_AutoSkipComments)
			{
				byte[] bytes = m_Bytes;
				int first = m_Cursor + 1, open = first;

				if (open < bytes.Length && bytes[open] == '[')
				{
					open++;

					while (open < bytes.Length && bytes[open] == '=')
						open++;
				}

				byte stop = open < bytes.Length ? bytes[open] : (byte)0;

				if (open > first && stop == '[')
				{
					m_Col += open - m_Cursor;
					m_Cursor = open;
					ReadLongString(fromLine, fromCol, open - first - 1, "comment");
					return CreateToken(TokenType.Comment, fromLine, fromCol, "");
				}

				// a carriage return in an opening bracket is skipped below, where a text is made
				if (stop != '\r')
				{
					int end = m_Code.IndexOfAny(s_LineBreaks, first);

					if (end < 0)
						end = m_Code.Length;

					m_Col += end - m_Cursor;
					m_Cursor = end;
					CursorNext();
					return CreateToken(TokenType.Comment, fromLine, fromCol, "");
				}
			}

			StringBuilder text = new StringBuilder(32);

			bool extraneousFound = false;

			for (char c = CursorCharNext(); CursorNotEof(); c = CursorCharNext())
			{
				if (c == '[' && !extraneousFound && text.Length > 0 && text[0] == '[')
				{
					text.Append('[');
					//CursorCharNext();
					string comment = ReadLongString(fromLine, fromCol, text.Length - 2, "comment");
					return CreateToken(TokenType.Comment, fromLine, fromCol, comment);
				}
				else if (c == '\n' || c == '\r')
				{
					CursorCharNext();
					return CreateToken(TokenType.Comment, fromLine, fromCol, text.ToString());
				}
				else
				{
					if (c != '[' && c != '=')
						extraneousFound = true;

					text.Append(c);
				}
			}

			return CreateToken(TokenType.Comment, fromLine, fromCol, text.ToString());
		}

		// Reads up to the separator, or to the first expression in a string between backticks.
		private bool ReadSimpleStringToken(int fromLine, int fromCol, char separator)
		{
			bool interpolated = separator == '`';

			// Without an escape, a line break or an expression, the text is that of the source.
			{
				byte[] bytes = m_Bytes;
				int start = m_Cursor, end = start;

				for (; end < bytes.Length; end++)
				{
					byte c = bytes[end];

					if (c == separator || c == '\\' || c == '\n' || c == '\r' || (c == '{' && interpolated))
						break;
				}

				if (end < bytes.Length && bytes[end] == separator)
				{
					m_Col += end + 1 - start;
					m_Cursor = end + 1;
					return CreateToken(interpolated ? TokenType.String_Interpolated : TokenType.String, fromLine, fromCol, m_Code.Substring(start, end - start));
				}
			}

			StringBuilder text = new StringBuilder(32);

			for (char c = CursorChar(); CursorNotEof(); c = CursorCharNext())
			{
			redo_Loop:

				if (c == '\\')
				{
					text.Append(c);
					c = CursorCharNext();

					if (interpolated && (c == '{' || c == '}' || c == '`'))
					{
						text[text.Length - 1] = c;
						continue;
					}

					text.Append(c);

					if (c == '\r' || c == '\n')
					{
						// A backslash before a line break, in any of its four forms, is one "\n".
						text[text.Length - 1] = '\n';
						c = CursorCharNext();
						goto redo_Loop;
					}
					else if (c == 'z')
					{
						c = CursorCharNext();

						if (char.IsWhiteSpace(c))
							SkipWhiteSpace();

						c = CursorChar();

						goto redo_Loop;
					}
					else if (c == 'u' && interpolated)
					{
						c = CursorCharNext();

						if (c != '{')
							goto redo_Loop;

						text.Append(c); // of the escape, not of an expression
					}
				}
				else if (c == '\n' || c == '\r')
				{
					throw new SyntaxErrorException(
						InvalidToken(fromLine, fromCol),
						"unfinished string near '{0}'", text.ToString());
				}
				else if (c == separator)
				{
					CursorCharNext();
					Token t = NewToken(interpolated ? TokenType.String_Interpolated : TokenType.String, fromLine, fromCol, null);
					m_Current = WithText(t, m_Json ? LexerUtils.UnescapeJsonString(t, text.ToString()) : LexerUtils.UnescapeLuaString(t, text.ToString()));
					return true;
				}
				else if (c == '{' && interpolated)
				{
					c = CursorCharNext();
					Token t = NewToken(TokenType.String_InterpolatedPart, fromLine, fromCol, null);

					if (c == '{')
						throw new SyntaxErrorException(t, "'{{' in an interpolated string, use '\\{' for a brace");

					m_Current = WithText(t, LexerUtils.UnescapeLuaString(t, text.ToString()));
					return true;
				}
				else
				{
					text.Append(c);
				}
			}

			throw new SyntaxErrorException(
				InvalidToken(fromLine, fromCol),
				"unfinished string near '{0}'", text.ToString()) { IsPrematureStreamTermination = true };
		}

		// The texts are those of the one and of the two characters: no string is made for an operator.
		private bool PotentiallyDoubleCharOperator(char expectedSecondChar, TokenType singleCharToken, TokenType doubleCharToken, int fromLine, int fromCol,
			string singleText, string doubleText)
		{
			Skip();

			if (CursorChar() == expectedSecondChar)
			{
				CursorCharNext(); // '{' or an operator: no line break either, but once in a hundred tokens
				return CreateToken(doubleCharToken, fromLine, fromCol, doubleText);
			}
			else
				return CreateToken(singleCharToken, fromLine, fromCol, singleText);
		}

		/// <summary>
		/// The operator of Luau that starts with the operator <paramref name="t"/>, the token just read, or that token.
		/// </summary>
		private void ReadLuauOperator()
		{
			TokenType type = m_Current.Type;
			string text = m_Current.Text;

			switch (type)
			{
				case TokenType.Op_Add:
				case TokenType.Op_MinusOrSub:
				case TokenType.Op_Mul:
				case TokenType.Op_Div:
				case TokenType.Op_FloorDiv: // of a Lua 5.5 script, for //=
				case TokenType.Op_Mod:
				case TokenType.Op_Pwr:
				case TokenType.Op_Concat:
					if (type == TokenType.Op_Div && CursorChar() == '/' && Has(LuauFeatures.FloorDivision))
					{
						CursorNext();
						text = "//";
						type = TokenType.Op_FloorDiv;
					}

					if (type == TokenType.Op_MinusOrSub && CursorChar() == '>' && Has(LuauFeatures.TypeAnnotations))
					{
						CursorNext();
						text = "->";
						type = TokenType.Op_Arrow;
					}
					else if (CursorChar() == '=' && Has(LuauFeatures.CompoundAssignment))
					{
						CursorNext();
						text += "=";
						type = TokenType.Op_CompoundAssignment;
					}
					break;
			}

			if (type == m_Current.Type)
				return;

			m_PrevLineTo = m_Line;
			m_PrevColTo = m_Col;
			m_Current = new Token(type, m_SourceId, m_Current.FromLine, m_Current.FromCol, m_Line, m_Col, m_Current.PrevLine, m_Current.PrevCol, text);
		}

		// The token that ends at the cursor becomes the current one.
		private bool CreateToken(TokenType tokenType, int fromLine, int fromCol, string text)
		{
			m_Current = new Token(tokenType, m_SourceId, fromLine, fromCol, m_Line, m_Col, m_PrevLineTo, m_PrevColTo, text);
			m_PrevLineTo = m_Line;
			m_PrevColTo = m_Col;
			return true;
		}

		private Token NewToken(TokenType tokenType, int fromLine, int fromCol, string text)
		{
			Token t = new Token(tokenType, m_SourceId, fromLine, fromCol, m_Line, m_Col, m_PrevLineTo, m_PrevColTo, text);
			m_PrevLineTo = m_Line;
			m_PrevColTo = m_Col;
			return t;
		}

		// The place of an error.
		private Token InvalidToken(int fromLine, int fromCol)
		{
			return NewToken(TokenType.Invalid, fromLine, fromCol, null);
		}

		private static Token WithText(in Token t, string text)
		{
			return new Token(t.Type, t.SourceId, t.FromLine, t.FromCol, t.ToLine, t.ToCol, t.PrevLine, t.PrevCol, text);
		}

		// A name or a reserved word. With a table of names, the text is taken from the source only the first time.
		private bool ReadNameToken(int fromLine, int fromCol)
		{
			byte[] bytes = m_Bytes;
			int start = m_Cursor;
			// The key of the name table, taken while the name is read (NameTable).
			ulong key2 = 0, key;
			int cursor = ReadKey(start, out key);

			if (cursor - start == 8)
				cursor = ReadKey(cursor, out key2);

			// Longer, or with letters that are not ASCII.
			if (cursor < bytes.Length && (bytes[cursor] >= 128 || cursor - start == NameTable.KeyLength) && IsOfName(At(cursor)))
			{
				key = key2 = 0;

				do
					cursor++;
				while (cursor < bytes.Length && IsOfName(At(cursor)));
			}

			m_Cursor = cursor;
			m_Col += cursor - start; // a name has no line break

			TokenType type;
			string name;

			if (m_Names != null)
			{
				name = m_Names.Get(m_Code, start, cursor - start, key, key2, out type);
			}
			else
			{
				name = m_Code.Substring(start, cursor - start);
				type = Token.GetReservedTokenType(name) ?? TokenType.Name;
			}

			return CreateToken(type, fromLine, fromCol, name);
		}

		private static bool IsOfName(char c)
		{
			return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || (c > '~' && char.IsLetterOrDigit(c));
		}

		// Up to eight ASCII characters of a name. Returns where they end.
		private int ReadKey(int cursor, out ulong key)
		{
			byte[] bytes = m_Bytes;
			int end = System.Math.Min(bytes.Length, cursor + 8);
			ulong k = 0;

			for (; cursor < end; cursor++)
			{
				byte c = bytes[cursor];

				if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_'))
					break;

				k = k << 8 | c;
			}

			key = k;
			return cursor;
		}
	}
}
