using MoonSharp.Interpreter.Execution;

namespace MoonSharp.Interpreter.Tree.Expressions
{
	class LiteralExpression : Expression
	{
		DynValue m_Value;

		public DynValue Value
		{
			get { return m_Value; }
		}


		public LiteralExpression(ScriptLoadingContext lcontext, DynValue value)
			: base(lcontext)
		{
			m_Value = value;
		}


		public LiteralExpression(ScriptLoadingContext lcontext, Token t)
			: base(lcontext)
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
						if (lcontext.Script.Lua55 && t.Type != TokenType.Number_HexFloat && Execution.VM.LuaInteger.TryParse(t.Text, out integer))
							m_Value = DynValue.FromInteger(integer);
						else if (lcontext.Script.Lua55 && t.Type == TokenType.Number && LexerUtils.TryParseBinary(t.Text, out bits))
							m_Value = DynValue.FromInteger(unchecked((long)bits)); // Luau's 0b101, which wraps as a hexadecimal one does
						else
							m_Value = DynValue.NewNumber(t.GetNumberValue()).AsReadOnly();
					}
					break;
				case TokenType.String:
				case TokenType.String_Long:
					m_Value = DynValue.NewString(t.Text).AsReadOnly();
					break;
				case TokenType.True:
					m_Value = DynValue.True;
					break;
				case TokenType.False:
					m_Value = DynValue.False;
					break;
				case TokenType.Nil:
					m_Value = DynValue.Nil;
					break;
				default:
					throw new InternalErrorException("type mismatch");
			}

			if (m_Value == null)
				throw new SyntaxErrorException(t, "unknown literal format near '{0}'", t.Text);

			lcontext.Lexer.Next();
		}

		/// <summary>
		/// The number <paramref name="e"/> is a literal of, for constant folding.
		/// </summary>
		internal static bool IsNumber(Expression e, out double number)
		{
			LiteralExpression literal = e as LiteralExpression;
			bool isNumber = literal != null && literal.m_Value.Type == DataType.Number && !literal.m_Value.IsInteger;
			number = isNumber ? literal.m_Value.Number : 0;
			return isNumber;
		}

		// An integer literal, which only a Lua 5.5 chunk has.
		internal static bool IsInteger(Expression e, out long integer)
		{
			LiteralExpression literal = e as LiteralExpression;
			bool isInteger = literal != null && literal.m_Value.IsInteger;
			integer = isInteger ? literal.m_Value.Integer : 0;
			return isInteger;
		}

		public override void Compile(Execution.VM.ByteCode bc)
		{
			bc.Emit_Literal(m_Value);
		}

		public override DynValue Eval(ScriptExecutionContext context)
		{
			return m_Value;
		}
	}
}
