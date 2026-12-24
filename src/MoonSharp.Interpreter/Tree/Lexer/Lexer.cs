using System.Collections.Generic;
using System.Text;

namespace MoonSharp.Interpreter.Tree
{
	class Lexer
	{
		Token m_Current = null;
		string m_Code;
		int m_PrevLineTo = 0;
		int m_PrevColTo = 1;
		int m_Cursor = 0;
		int m_Line = 1;
		int m_Col = 0;
		int m_SourceId;
		bool m_AutoSkipComments = false;
		bool m_Json = false;
		// One string per identifier (Script.CompiledNames); null for JSON.
		Dictionary<string, string> m_Names;
		// Takes the steps of the lexer, so that load and json.parse of a long text can be interrupted; or null.
		Execution.VM.Processor m_Processor;
		LuauFeatures m_Luau;
		// Tokens, their characters and work that the Script has not counted yet.
		int m_Tokens, m_Work;
		long m_TextLength;

		// The script runs Lua 5.5: '//', '&', '|', '~', '<<' and '>>' are operators.
		internal bool Lua55;

		public Lexer(int sourceID, string scriptContent, bool autoSkipComments, Dictionary<string, string> names = null,
			Execution.VM.Processor processor = null, LuauFeatures luau = LuauFeatures.None)
		{
			m_Luau = luau;
			m_Processor = processor;
			m_Code = scriptContent;
			m_SourceId = sourceID;
			m_Names = names;

			// remove unicode BOM if any
			if (m_Code.Length > 0 && m_Code[0] == 0xFEFF)
				m_Code = m_Code.Substring(1);

			m_AutoSkipComments = autoSkipComments;
		}

		/// <summary>
		/// A lexer for JSON: "[[" opens two arrays instead of a Lua long string, and strings use
		/// JSON's escapes instead of Lua's.
		/// </summary>
		internal static Lexer ForJson(string json, Execution.VM.Processor processor)
		{
			return new Lexer(0, json, false, null, processor) { m_Json = true };
		}

		/// <summary>
		/// Whether the code that is read can use <paramref name="feature"/>.
		/// </summary>
		internal bool Has(LuauFeatures feature)
		{
			return (m_Luau & feature) == feature;
		}

		public Token Current
		{
			get
			{
				if (m_Current == null)
					Next();

				return m_Current;
			}
		}

		private Token FetchNewToken()
		{
			while (true)
			{
				Token T = ReadToken();

				if (m_Luau != LuauFeatures.None)
					T = ReadLuauOperator(T);

				//System.Diagnostics.Debug.WriteLine("LEXER : " + T.ToString());

				if ((T.Type != TokenType.Comment && T.Type != TokenType.HashBang) || (!m_AutoSkipComments))
					return T;
			}
		}

		public void Next()
		{
			int start = m_Cursor;
			m_Current = FetchNewToken();
			CountWork(start);
		}

		private void CountWork(int start)
		{
			int work = 1 + ((m_Cursor - start) >> 4);

			if (m_Json)
			{
				if (m_Processor != null)
					m_Processor.WorkInCall(work);

				return;
			}

			m_Tokens++;
			m_TextLength += m_Current.Text.Length;

			if ((m_Work += work) >= 1024)
				CountTokens();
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
			m_Current = ReadSimpleStringToken(m_Line, m_Col, '`');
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
			return next;
		}

		private void CursorNext()
		{
			if (CursorNotEof())
			{
				char c = CursorChar();

				// A carriage return alone is a line break too, as in Lua (the line ending of classic Mac OS).
				if (c == '\n' || (c == '\r' && !(m_Cursor + 1 < m_Code.Length && m_Code[m_Cursor + 1] == '\n')))
				{
					m_Col = 0;
					m_Line += 1;
				}
				else
				{
					m_Col += 1;
				}

				m_Cursor += 1;
			}
		}

		private char CursorChar()
		{
			if (m_Cursor < m_Code.Length)
				return m_Code[m_Cursor];
			else
				return '\0'; //  sentinel
		}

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

				if (j >= m_Code.Length)
					return false;
				if (m_Code[j] != pattern[i])
					return false;
			}
			return true;
		}

		private bool CursorNotEof()
		{
			return m_Cursor < m_Code.Length;
		}

		private bool IsWhiteSpace(char c)
		{
			return char.IsWhiteSpace(c);
		}

		private void SkipWhiteSpace()
		{
			for (; CursorNotEof() && IsWhiteSpace(CursorChar()); CursorNext())
			{
			}
		}


		private Token ReadToken()
		{
			SkipWhiteSpace();

			int fromLine = m_Line;
			int fromCol = m_Col;

			if (!CursorNotEof())
				return CreateToken(TokenType.Eof, fromLine, fromCol, "<eof>");

			char c = CursorChar();

			switch (c)
			{
				case '|':
					CursorCharNext();
					return CreateToken(Lua55 ? TokenType.Op_BOr : TokenType.Lambda, fromLine, fromCol, "|");
				case '&':
					if (!Lua55)
						goto default;

					return CreateSingleCharToken(TokenType.Op_BAnd, fromLine, fromCol);
				case ';':
					CursorCharNext();
					return CreateToken(TokenType.SemiColon, fromLine, fromCol, ";");
				case '=':
					return PotentiallyDoubleCharOperator('=', TokenType.Op_Assignment, TokenType.Op_Equal, fromLine, fromCol);
				case '<':
					if (Lua55 && m_Cursor + 1 < m_Code.Length && m_Code[m_Cursor + 1] == '<')
					{
						CursorCharNext();
						return CreateSingleCharToken(TokenType.Op_Shl, fromLine, fromCol);
					}

					return PotentiallyDoubleCharOperator('=', TokenType.Op_LessThan, TokenType.Op_LessThanEqual, fromLine, fromCol);
				case '>':
					if (Lua55 && m_Cursor + 1 < m_Code.Length && m_Code[m_Cursor + 1] == '>')
					{
						CursorCharNext();
						return CreateSingleCharToken(TokenType.Op_Shr, fromLine, fromCol);
					}

					return PotentiallyDoubleCharOperator('=', TokenType.Op_GreaterThan, TokenType.Op_GreaterThanEqual, fromLine, fromCol);
				case '~':
				case '!':
					if (CursorCharNext() != '=' && Lua55 && c == '~')
						return CreateToken(TokenType.Op_BXorOrNot, fromLine, fromCol, "~");

					if (CursorChar() != '=')
						throw new SyntaxErrorException(CreateToken(TokenType.Invalid, fromLine, fromCol), "unexpected symbol near '{0}'", c);

					CursorCharNext();
					return CreateToken(TokenType.Op_NotEqual, fromLine, fromCol, "~=");
				case '.':
					{
						char next = CursorCharNext();
						if (next == '.')
							return PotentiallyDoubleCharOperator('.', TokenType.Op_Concat, TokenType.VarArgs, fromLine, fromCol);
						else if (LexerUtils.CharIsDigit(next))
							return ReadNumberToken(fromLine, fromCol, true);
						else
							return CreateToken(TokenType.Dot, fromLine, fromCol, ".");
					}
				case '+':
					return CreateSingleCharToken(TokenType.Op_Add, fromLine, fromCol);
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
					return CreateSingleCharToken(TokenType.Op_Mul, fromLine, fromCol);
				case '/':
					if (Lua55)
						return PotentiallyDoubleCharOperator('/', TokenType.Op_Div, TokenType.Op_IDiv, fromLine, fromCol);

					return CreateSingleCharToken(TokenType.Op_Div, fromLine, fromCol);
				case '%':
					return CreateSingleCharToken(TokenType.Op_Mod, fromLine, fromCol);
				case '^':
					return CreateSingleCharToken(TokenType.Op_Pwr, fromLine, fromCol);
				case '$':
					return PotentiallyDoubleCharOperator('{', TokenType.Op_Dollar, TokenType.Brk_Open_Curly_Shared, fromLine, fromCol);
				case '#':
					if (m_Cursor == 0 && m_Code.Length > 1 && m_Code[1] == '!')
						return ReadHashBang(fromLine, fromCol);

					return CreateSingleCharToken(TokenType.Op_Len, fromLine, fromCol);
				case '[':
					{
						char next = CursorCharNext();
						if (!m_Json && (next == '=' || next == '['))
						{
							string str = ReadLongString(fromLine, fromCol, null, "string");
							return CreateToken(TokenType.String_Long, fromLine, fromCol, str);
						}
						return CreateToken(TokenType.Brk_Open_Square, fromLine, fromCol, "[");
					}
				case ']':
					return CreateSingleCharToken(TokenType.Brk_Close_Square, fromLine, fromCol);
				case '(':
					return CreateSingleCharToken(TokenType.Brk_Open_Round, fromLine, fromCol);
				case ')':
					return CreateSingleCharToken(TokenType.Brk_Close_Round, fromLine, fromCol);
				case '{':
					return CreateSingleCharToken(TokenType.Brk_Open_Curly, fromLine, fromCol);
				case '}':
					return CreateSingleCharToken(TokenType.Brk_Close_Curly, fromLine, fromCol);
				case ',':
					return CreateSingleCharToken(TokenType.Comma, fromLine, fromCol);
				case ':':
					return PotentiallyDoubleCharOperator(':', TokenType.Colon, TokenType.DoubleColon, fromLine, fromCol);
				case '"':
				case '\'':
					CursorCharNext();
					return ReadSimpleStringToken(fromLine, fromCol, c);
				case '\0':
					throw new SyntaxErrorException(CreateToken(TokenType.Invalid, fromLine, fromCol), "unexpected symbol near '{0}'", CursorChar())
					{
						IsPrematureStreamTermination = true
					};
				default:
					{
						if (char.IsLetter(c) || c == '_')
						{
							string name = ReadNameToken();
							return CreateNameToken(name, fromLine, fromCol);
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
							return CreateSingleCharToken(c == '?' ? TokenType.Op_Question : TokenType.Op_Ampersand, fromLine, fromCol);
						}
					}

					throw new SyntaxErrorException(CreateToken(TokenType.Invalid, fromLine, fromCol), "unexpected symbol near '{0}'", CursorChar());
			}
		}

		private string ReadLongString(int fromLine, int fromCol, string startpattern, string subtypeforerrors)
		{
			// here we are at the first '=' or second '['
			StringBuilder text = new StringBuilder(1024);
			string end_pattern;

			if (startpattern == null)
			{
				int start = m_Cursor;

				for (char c = CursorChar(); ; c = CursorCharNext())
				{
					if (!CursorNotEof())
					{
						throw new SyntaxErrorException(
							CreateToken(TokenType.Invalid, fromLine, fromCol),
							"unfinished long {0} near '<eof>'", subtypeforerrors) { IsPrematureStreamTermination = true };
					}
					else if (c == '[')
					{
						end_pattern = "]" + new string('=', m_Cursor - start) + "]";
						break;
					}
					else if (c == '=')
					{
						continue;
					}
					else
					{
						throw new SyntaxErrorException(
							CreateToken(TokenType.Invalid, fromLine, fromCol),
							"invalid long {0} delimiter near '{1}'", subtypeforerrors, c) { IsPrematureStreamTermination = true };
					}
				}
			}
			else
			{
				end_pattern = startpattern.Replace('[', ']');
			}


			for (char c = CursorCharNext(); ; c = CursorCharNext())
			{
				// A line break in any of its four forms (\n, \r, \r\n, \n\r) is one "\n", as in llex.c.
				if (c == '\r' || c == '\n')
				{
					char second = m_Cursor + 1 < m_Code.Length ? m_Code[m_Cursor + 1] : '\0';

					if ((second == '\r' || second == '\n') && second != c)
						CursorNext();

					text.Append('\n');
					continue;
				}

				if (!CursorNotEof())
				{
					throw new SyntaxErrorException(
							CreateToken(TokenType.Invalid, fromLine, fromCol),
							"unfinished long {0} near '{1}'", subtypeforerrors, text.ToString()) { IsPrematureStreamTermination = true };
				}
				else if (c == ']' && CursorMatches(end_pattern))
				{
					for (int i = 0; i < end_pattern.Length; i++)
						CursorCharNext();

					return LexerUtils.AdjustLuaLongString(text.ToString());
				}
				else
				{
					text.Append(c);
				}
			}
		}

		private Token ReadNumberToken(int fromLine, int fromCol, bool leadingDot)
		{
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
					text.Append(c);
				}
				else if (c == '.' && !dotAdded)
				{
					dotAdded = true;
					text.Append(c);
				}
				else if (LexerUtils.CharIsHexDigit(c) && isHex && !exponentPart)
				{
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
			return CreateToken(numberType, fromLine, fromCol, tokenStr);
		}

		private Token CreateSingleCharToken(TokenType tokenType, int fromLine, int fromCol)
		{
			char c = CursorChar();
			CursorCharNext();
			return CreateToken(tokenType, fromLine, fromCol, c.ToString());
		}

		private Token ReadHashBang(int fromLine, int fromCol)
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


		private Token ReadComment(int fromLine, int fromCol)
		{
			StringBuilder text = new StringBuilder(32);

			bool extraneousFound = false;

			for (char c = CursorCharNext(); CursorNotEof(); c = CursorCharNext())
			{
				if (c == '[' && !extraneousFound && text.Length > 0 && text[0] == '[')
				{
					text.Append('[');
					//CursorCharNext();
					string comment = ReadLongString(fromLine, fromCol, text.ToString(), "comment");
					return CreateToken(TokenType.Comment, fromLine, fromCol, comment);
				}
				else if (c == '\n' || c == '\r')
				{
					// The \n of a \r\n is white space for the next token.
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
		private Token ReadSimpleStringToken(int fromLine, int fromCol, char separator)
		{
			StringBuilder text = new StringBuilder(32);
			bool interpolated = separator == '`';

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
						char first = c;
						text[text.Length - 1] = '\n';
						c = CursorCharNext();

						if ((c == '\r' || c == '\n') && c != first)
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
						CreateToken(TokenType.Invalid, fromLine, fromCol),
						"unfinished string near '{0}'", text.ToString());
				}
				else if (c == separator)
				{
					CursorCharNext();
					Token t = CreateToken(interpolated ? TokenType.String_Interpolated : TokenType.String, fromLine, fromCol);
					t.Text = m_Json ? LexerUtils.UnescapeJsonString(t, text.ToString()) : LexerUtils.UnescapeLuaString(t, text.ToString());
					return t;
				}
				else if (c == '{' && interpolated)
				{
					c = CursorCharNext();
					Token t = CreateToken(TokenType.String_InterpolatedPart, fromLine, fromCol);

					if (c == '{')
						throw new SyntaxErrorException(t, "'{{' in an interpolated string, use '\\{' for a brace");

					t.Text = LexerUtils.UnescapeLuaString(t, text.ToString());
					return t;
				}
				else
				{
					text.Append(c);
				}
			}

			throw new SyntaxErrorException(
				CreateToken(TokenType.Invalid, fromLine, fromCol),
				"unfinished string near '{0}'", text.ToString()) { IsPrematureStreamTermination = true };
		}


		private Token PotentiallyDoubleCharOperator(char expectedSecondChar, TokenType singleCharToken, TokenType doubleCharToken, int fromLine, int fromCol)
		{
			string op = CursorChar().ToString();

			CursorCharNext();

			if (CursorChar() == expectedSecondChar)
			{
				CursorCharNext();
				return CreateToken(doubleCharToken, fromLine, fromCol, op + expectedSecondChar);
			}
			else
				return CreateToken(singleCharToken, fromLine, fromCol, op);
		}



		/// <summary>
		/// The operator of Luau that starts with the operator <paramref name="t"/>, the token just read, or that token.
		/// </summary>
		private Token ReadLuauOperator(Token t)
		{
			TokenType type = t.Type;
			string text = t.Text;

			switch (type)
			{
				case TokenType.Op_Add:
				case TokenType.Op_MinusOrSub:
				case TokenType.Op_Mul:
				case TokenType.Op_Div:
				case TokenType.Op_IDiv: // the // of a Lua 5.5 script, for //=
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
						text = (type == TokenType.Op_Concat ? ".." : text) + "=";
						type = TokenType.Op_CompoundAssignment;
					}
					break;
			}

			if (type == t.Type)
				return t;

			m_PrevLineTo = m_Line;
			m_PrevColTo = m_Col;
			return new Token(type, m_SourceId, t.FromLine, t.FromCol, m_Line, m_Col, t.PrevLine, t.PrevCol) { Text = text };
		}

		private Token CreateNameToken(string name, int fromLine, int fromCol)
		{
			TokenType? reservedType = Token.GetReservedTokenType(name);

			if (reservedType.HasValue)
			{
				return CreateToken(reservedType.Value, fromLine, fromCol, name);
			}
			else
			{
				if (m_Names != null)
				{
					string known;

					if (m_Names.TryGetValue(name, out known))
						name = known;
					else
						m_Names.Add(name, name);
				}

				return CreateToken(TokenType.Name, fromLine, fromCol, name);
			}
		}


		private Token CreateToken(TokenType tokenType, int fromLine, int fromCol, string text = null)
		{
			Token t = new Token(tokenType, m_SourceId, fromLine, fromCol, m_Line, m_Col, m_PrevLineTo, m_PrevColTo)
			{
				Text = text
			};
			m_PrevLineTo = m_Line;
			m_PrevColTo = m_Col;
			return t;
		}

		private string ReadNameToken()
		{
			int start = m_Cursor;

			for (char c = CursorChar(); CursorNotEof(); c = CursorCharNext())
			{
				if (!char.IsLetterOrDigit(c) && c != '_')
					break;
			}

			return m_Code.Substring(start, m_Cursor - start);
		}




	}
}
