using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.Tree.Expressions
{
	sealed class LiteralExpression : Expression
	{
		internal LuaValue Value;

		public LiteralExpression(LuaValue value)
		{
			Value = value;
		}

		public LiteralExpression(string text)
		{
			Value.SetObject(DataType.String, text);
		}

		public LiteralExpression(ScriptLoadingContext lcontext, Token t)
		{
			switch (t.Type)
			{
				case TokenType.Number:
				case TokenType.Number_Hex:
				case TokenType.Number_HexFloat:
					{
						long integer;
						ulong bits;

						// Lua 5.5: a numeral without a fraction or an exponent is an integer, unless it is a decimal one
						// too large for 64 bits, which is a float.
						if (lcontext.Script.Lua55 && t.Type != TokenType.Number_HexFloat && LuaInteger.TryParse(t.Text, out integer))
							Value.SetInteger(integer);
						else if (lcontext.Script.Lua55 && t.Type == TokenType.Number && LexerUtils.TryParseBinary(t.Text, out bits))
							Value.SetInteger(unchecked((long)bits)); // Luau's 0b101, which wraps as a hexadecimal one does
						else
							Value.SetNumber(t.GetNumberValue());
					}
					break;
				case TokenType.String:
				case TokenType.String_Long:
					Value.SetObject(DataType.String, t.Text);
					break;
				case TokenType.True:
					Value.SetBoolean(true);
					break;
				case TokenType.False:
					Value.SetBoolean(false);
					break;
				case TokenType.Nil:
					break;
				default:
					throw new InternalErrorException("type mismatch");
			}

			lcontext.Lexer.Next();
		}

		/// <summary>
		/// Whether <paramref name="e"/> is a number that the text has, and which.
		/// </summary>
		internal static bool IsNumeral(Expression e, out LuaValue number)
		{
			LiteralExpression literal = e as LiteralExpression;
			bool isNumeral = literal != null && (literal.Value.Type == DataType.Number || literal.Value.Type == LuaValue.IntegerType);
			number = isNumeral ? literal.Value : default(LuaValue);
			return isNumeral;
		}

		public override DynValue Eval(ScriptExecutionContext context)
		{
			return Value.ToDynValue();
		}
	}
}
