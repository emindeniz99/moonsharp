using MoonSharp.Interpreter.Execution;

namespace MoonSharp.Interpreter.Tree.Expressions
{
	sealed class FunctionCallExpression : Expression
	{
		internal Expression[] m_Arguments;
		internal Expression m_Function;
		internal string m_Name;
		internal int m_Line; // where the expression starts, the line of a call in Lua
		internal int m_NameLine; // of a method, or else of the arguments

		public FunctionCallExpression(ScriptLoadingContext lcontext, Expression function, Token thisCallName, int line)
		{
			Token callToken = thisCallName.HasValue ? thisCallName : lcontext.Lexer.Current;

			m_Name = thisCallName.HasValue ? thisCallName.Text : null;
			m_NameLine = callToken.FromLine;
			m_Function = function;
			// Lua 5.5 gives a call the line where its arguments start: in a chain over several lines, the line of the
			// call that failed and not the first line of the statement. Lua 5.2 gives it the line of the expression.
			m_Line = lcontext.Lexer.Lua55 ? lcontext.Lexer.Current.FromLine : line;
			lcontext.CallCount++;

			switch (lcontext.Lexer.Current.Type)
			{
				case TokenType.Brk_Open_Round:
					Token openBrk = lcontext.Lexer.Current;
					lcontext.Lexer.Next();
					Token t = lcontext.Lexer.Current;
					if (t.Type == TokenType.Brk_Close_Round)
					{
						m_Arguments = DataStructs.NoItems<Expression>.Array;
						lcontext.SetCall(callToken, t.ToLine, t.ToCol);
						lcontext.Lexer.Next();
					}
					else
					{
						m_Arguments = ExprList(lcontext);
						Token last = CheckMatch(lcontext, openBrk, TokenType.Brk_Close_Round, ")");
						lcontext.SetCall(callToken, last.ToLine, last.ToCol);
					}
					break;
				case TokenType.String:
				case TokenType.String_Long:
					{
						m_Arguments = new Expression[] { new LiteralExpression(lcontext, lcontext.Lexer.Current) };
						lcontext.SetCall(callToken, lcontext.Lexer.Current.ToLine, lcontext.Lexer.Current.ToCol);
					}
					break;
				case TokenType.Brk_Open_Curly:
				case TokenType.Brk_Open_Curly_Shared:
					{
						m_Arguments = new Expression[] { new TableConstructor(lcontext, lcontext.Lexer.Current.Type == TokenType.Brk_Open_Curly_Shared) };
						lcontext.SetCall(callToken, lcontext.Lexer.Current.PrevLine, lcontext.Lexer.Current.PrevCol);
					}
					break;
				default:
					throw new SyntaxErrorException(lcontext.Lexer.Current, "function arguments expected near {0}", Near(lcontext.Lexer.Current))
					{
						IsPrematureStreamTermination = (lcontext.Lexer.Current.Type == TokenType.Eof)
					};
			}
		}

		/// <summary>A call that is not in the text.</summary>
		internal FunctionCallExpression(Expression function, Expression[] arguments, int line)
		{
			m_Function = function;
			m_Arguments = arguments;
			m_Line = m_NameLine = line;
		}

		public override DynValue Eval(ScriptExecutionContext context)
		{
			throw new DynamicExpressionException("Dynamic Expressions cannot call functions.");
		}
	}
}
