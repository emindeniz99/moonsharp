using MoonSharp.Interpreter.DataStructs;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution;

namespace MoonSharp.Interpreter.Tree.Statements
{
	sealed class ReturnStatement : Statement
	{
		internal Expression[] m_Values = NoItems<Expression>.Array;
		internal SourceRef m_Ref;

		// The return is where a value waits to be closed (Lua 5.4).
		internal bool m_Closes;

		internal override SourceRef Place { get { return m_Ref; } }

		public ReturnStatement(ScriptLoadingContext lcontext, Expression e, SourceRef sref)
		{
			m_Values = new Expression[] { e };
			m_Ref = sref;
			lcontext.Refs.Add(sref);
		}
		public ReturnStatement(ScriptLoadingContext lcontext)
		{
			Token ret = lcontext.Lexer.Current;
			m_Closes = lcontext.Scope.CurrentBlock.InsideToBeClosed;

			lcontext.Lexer.Next();

			Token cur = lcontext.Lexer.Current;

			if (cur.IsEndOfBlock() || cur.Type == TokenType.SemiColon)
			{
				m_Ref = ret.GetSourceRef();
			}
			else
			{
				m_Values = Expression.ExprList(lcontext);
				m_Ref = ret.GetSourceRefUpTo(lcontext.Lexer.Current);
			}
			lcontext.Refs.Add(m_Ref);
		}
	}
}
