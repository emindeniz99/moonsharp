using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution;

namespace MoonSharp.Interpreter.Tree.Statements
{
	sealed class WhileStatement : Statement
	{
		internal Expression m_Condition;
		internal Statement[] m_Block;
		internal RuntimeScopeBlock m_StackFrame;
		internal SourceRef m_Start, m_End;

		internal override SourceRef Place { get { return m_Start; } }

		public WhileStatement(ScriptLoadingContext lcontext)
		{
			Token whileTk = CheckTokenType(lcontext, TokenType.While);

			m_Condition = Expression.Expr(lcontext);

			m_Start = whileTk.GetSourceRefUpTo(lcontext.Lexer.Current);

			//m_Start = BuildSourceRef(context.Start, exp.Stop);
			//m_End = BuildSourceRef(context.Stop, context.END());

			lcontext.Scope.PushLoopBlock();
			CheckTokenType(lcontext, TokenType.Do);
			m_Block = Block(lcontext);
			m_End = CheckBlockEnd(lcontext, TokenType.End, "while", whileTk.FromLine).GetSourceRef();
			m_StackFrame = lcontext.Scope.PopBlock();

			lcontext.Refs.Add(m_Start);
			lcontext.Refs.Add(m_End);
		}
	}
}
