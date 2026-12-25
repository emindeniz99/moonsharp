using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.VM;


namespace MoonSharp.Interpreter.Tree.Statements
{
	class RepeatStatement : Statement
	{
		internal Expression m_Condition;
		internal Statement m_Block;
		internal RuntimeScopeBlock m_StackFrame;
		internal SourceRef m_Repeat, m_Until;

		internal override SourceRef Place { get { return m_Repeat; } }

		public RepeatStatement(ScriptLoadingContext lcontext)
			: base(lcontext)
		{
			Token opener = CheckTokenType(lcontext, TokenType.Repeat);
			m_Repeat = opener.GetSourceRef().SetNoBreakPoint(); // the first statement of the body is the place to stop

			var block = lcontext.Scope.PushLoopBlock();
			m_Block = new CompositeStatement(lcontext);

			Token until = CheckBlockEnd(lcontext, TokenType.Until, "repeat", opener.FromLine);

			lcontext.Scope.UntilBlocks.Add(block);
			m_Condition = Expression.Expr(lcontext);
			lcontext.Scope.UntilBlocks.RemoveLast();

			m_Until = until.GetSourceRefUpTo(lcontext.Lexer.Current);

			m_StackFrame = lcontext.Scope.PopBlock();
			lcontext.Refs.Add(m_Repeat);
			lcontext.Refs.Add(m_Until);
		}


	}
}
