using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution;

namespace MoonSharp.Interpreter.Tree.Statements
{
	class ScopeBlockStatement : Statement
	{
		internal Statement m_Block;
		internal RuntimeScopeBlock m_StackFrame;
		internal SourceRef m_Do, m_End;

		internal override SourceRef Place { get { return m_Do; } }

		public ScopeBlockStatement(ScriptLoadingContext lcontext)
			: base(lcontext)
		{
			lcontext.Scope.PushBlock();

			Token opener = CheckTokenType(lcontext, TokenType.Do);
			m_Do = opener.GetSourceRef();

			m_Block = new CompositeStatement(lcontext);

			m_End = CheckBlockEnd(lcontext, TokenType.End, "do", opener.FromLine).GetSourceRef().SetNoBreakPoint(); // as that of an 'if'

			m_StackFrame = lcontext.Scope.PopBlock();
			lcontext.Refs.Add(m_Do);
			lcontext.Refs.Add(m_End);
		}



		public override void Compile(Execution.VM.ByteCode bc)
		{
			using(bc.EnterSource(m_Do))
				bc.Emit_Enter(m_StackFrame);

			m_Block.Compile(bc);

			using (bc.EnterSource(m_End))
				bc.Emit_Leave(m_StackFrame);
		}

	}
}
