using System;
using System.Globalization;
using System.Linq;
using System.Text;
using MoonSharp.Interpreter.Compatibility;

namespace MoonSharp.Interpreter.Tree
{
	internal static class LexerUtils
	{
		public static double ParseNumber(Token T)
		{
			string txt = T.Text;
			double res;

			// up to 15 decimal digits are a whole number that a double holds exactly
			if (T.Type == TokenType.Number && txt.Length <= 15)
			{
				long whole = 0;
				int i = 0;

				for (; i < txt.Length && txt[i] >= '0' && txt[i] <= '9'; i++)
					whole = whole * 10 + (txt[i] - '0');

				if (i == txt.Length && i > 0)
					return whole;
			}

			ulong bits;

			if (CoreLib.BasicModule.TryParseLuaNumber(txt, out res))
				return res;

			if (!TryParseBinary(txt, out bits))
				throw new SyntaxErrorException(T, "malformed number near '{0}'", txt);

			return bits;
		}

		// 0b1010, up to 64 digits after the first 1. Only a Lexer with LuauFeatures.NumberLiterals gives such a text.
		internal static bool TryParseBinary(string text, out ulong bits)
		{
			bits = 0;
			bool ok = text.Length > 2 && text[1] == 'b';

			for (int i = 2; i < text.Length; i++)
			{
				ok &= (text[i] == '0' || text[i] == '1') && bits >> 63 == 0;
				bits = bits << 1 | (text[i] == '1' ? 1UL : 0UL);
			}

			return ok;
		}

		public static int HexDigit2Value(char c)
		{
			if (c >= '0' && c <= '9')
				return c - '0';
			else if (c >= 'A' && c <= 'F')
				return 10 + (c - 'A');
			else if (c >= 'a' && c <= 'f')
				return 10 + (c - 'a');
			else
				throw new InternalErrorException("invalid hex digit near '{0}'", c);
		}

		public static bool CharIsDigit(char c)
		{
			return c >= '0' && c <= '9';
		}

		public static bool CharIsHexDigit(char c)
		{
			return CharIsDigit(c) ||
				c == 'a' || c == 'b' || c == 'c' || c == 'd' || c == 'e' || c == 'f' ||
				c == 'A' || c == 'B' || c == 'C' || c == 'D' || c == 'E' || c == 'F';
		}

		public static string AdjustLuaLongString(string str)
		{
			if (str.StartsWith("\r\n", StringComparison.Ordinal))
				str = str.Substring(2);
			else if (str.StartsWith("\n", StringComparison.Ordinal))
				str = str.Substring(1);

			return str;
		}

		/// <summary>
		/// Unescapes the body of a JSON string: \" \\ \/ \b \f \n \r \t and \uXXXX, where
		/// surrogate pairs come as two escapes and stay two UTF-16 units.
		/// </summary>
		public static string UnescapeJsonString(Token token, string str)
		{
			if (!Framework.Do.StringContainsChar(str, '\\'))
				return str;

			StringBuilder sb = new StringBuilder(str.Length);

			for (int i = 0; i < str.Length; i++)
			{
				char c = str[i];

				if (c != '\\')
				{
					sb.Append(c);
					continue;
				}

				char e = (++i < str.Length) ? str[i] : '\0';

				switch (e)
				{
					case '"': sb.Append('"'); break;
					case '\\': sb.Append('\\'); break;
					case '/': sb.Append('/'); break;
					case 'b': sb.Append('\b'); break;
					case 'f': sb.Append('\f'); break;
					case 'n': sb.Append('\n'); break;
					case 'r': sb.Append('\r'); break;
					case 't': sb.Append('\t'); break;
					case 'u':
						int code = 0;

						for (int k = 0; k < 4; k++)
						{
							if (++i >= str.Length || !CharIsHexDigit(str[i]))
								throw new SyntaxErrorException(token, "four hexadecimal digits expected after '\\u'");

							code = code * 16 + HexDigit2Value(str[i]);
						}

						sb.Append((char)code);
						break;
					default:
						throw new SyntaxErrorException(token, "invalid escape sequence near '\\{0}'", e);
				}
			}

			return sb.ToString();
		}

		public static string UnescapeLuaString(Token token, string str)
		{
			if (!Framework.Do.StringContainsChar(str, '\\'))
				return str;

			StringBuilder sb = new StringBuilder();

			bool escape = false;
			bool hex = false;
			int unicode_state = 0;
			string hexprefix = "";
			string val = "";

			foreach (char c in str)
			{
			redo:
				if (escape)
				{
					if (val.Length == 0 && !hex && unicode_state == 0)
					{
						if (c == 'a') { sb.Append('\a'); escape = false; }
						else if (c == '\r') { }  // this makes \\r\n -> \\n
						else if (c == '\n') { sb.Append('\n'); escape = false; }
						else if (c == 'b') { sb.Append('\b'); escape = false; }
						else if (c == 'f') { sb.Append('\f'); escape = false; }
						else if (c == 'n') { sb.Append('\n'); escape = false; }
						else if (c == 'r') { sb.Append('\r'); escape = false; }
						else if (c == 't') { sb.Append('\t'); escape = false; }
						else if (c == 'v') { sb.Append('\v'); escape = false; }
						else if (c == '\\') { sb.Append('\\'); escape = false; }
						else if (c == '"') { sb.Append('\"'); escape = false; }
						else if (c == '\'') { sb.Append('\''); escape = false; }
						else if (c == '[') { sb.Append('['); escape = false; }
						else if (c == ']') { sb.Append(']'); escape = false; }
						else if (c == '/') { sb.Append('/'); escape = false; }
						else if (c == 'x') { hex = true; }
						else if (c == 'u') { unicode_state = 1; }
						else if (c == 'z') { escape = false; } // the lexer has skipped the spaces after it
						else if (CharIsDigit(c)) { val = val + c; }
						else throw new SyntaxErrorException(token, "invalid escape sequence near '\\{0}'", c);
					}
					else
					{
						if (unicode_state == 1)
						{
							if (c != '{')
								throw new SyntaxErrorException(token, "'{' expected near '\\u'");

							unicode_state = 2;
						}
						else if (unicode_state == 2)
						{
							if (c == '}')
							{
								int i;

								if (!int.TryParse(val, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out i) || i < 0 || i > 0x10FFFF)
									throw new SyntaxErrorException(token, "invalid unicode code point near '\\u{{{0}}}'", val);

								// A surrogate is one UTF-16 character, as in json.
								if (i < 0x10000)
									sb.Append((char)i);
								else
									sb.Append(ConvertUtf32ToChar(i));

								unicode_state = 0;
								val = string.Empty;
								escape = false;
							}
							else if (val.Length >= 8)
							{
								throw new SyntaxErrorException(token, "'}' missing, or unicode code point too large after '\\u'");
							}
							else
							{
								val += c;
							}
						}
						else if (hex)
						{
							if (CharIsHexDigit(c))
							{
								val += c;
								if (val.Length == 2)
								{
									int i = int.Parse(val, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
									sb.Append(ConvertUtf32ToChar(i));
									escape = false;
								}
							}
							else
							{
								throw new SyntaxErrorException(token, "hexadecimal digit expected near '\\{0}{1}{2}'", hexprefix, val, c);
							}
						}
						else if (val.Length > 0)
						{
							if (CharIsDigit(c))
							{
								val = val + c;
							}

							if (val.Length == 3 || !CharIsDigit(c))
							{
								int i = int.Parse(val, CultureInfo.InvariantCulture);

								if (i > 255)
									throw new SyntaxErrorException(token, "decimal escape too large near '\\{0}'", val);

								sb.Append(ConvertUtf32ToChar(i));

								escape = false;

								if (!CharIsDigit(c))
									goto redo;
							}
						}
					}
				}
				else
				{
					if (c == '\\')
					{
						escape = true;
						hex = false;
						val = "";
					}
					else
					{
						sb.Append(c);
					}
				}
			}

			if (escape && !hex && unicode_state == 0 && val.Length > 0)
			{
				int i = int.Parse(val, CultureInfo.InvariantCulture);
				sb.Append(ConvertUtf32ToChar(i));
				escape = false;
			}

			if (escape)
			{
				// The string ended inside an escape: "\x4", "\u", "\u{41". It is finished; the escape is not.
				if (hex)
					throw new SyntaxErrorException(token, "hexadecimal digit expected near '\\x{0}'", val);
				if (unicode_state == 1)
					throw new SyntaxErrorException(token, "'{' expected near '\\u'");
				if (unicode_state == 2)
					throw new SyntaxErrorException(token, "'}' missing, or unicode code point too large after '\\u'");

				throw new SyntaxErrorException(token, "unfinished string near '\"{0}\"'", sb.ToString());
			}

			return sb.ToString();
		}

		private static string ConvertUtf32ToChar(int i)
		{
#if ENABLE_DOTNET
			return ((char)i).ToString();
#else
			return char.ConvertFromUtf32(i);
#endif
		}

	}
}
