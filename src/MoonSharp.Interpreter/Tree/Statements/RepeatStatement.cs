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

		public override void Compile(ByteCode bc)
		{
			Loop L = new Loop()
			{
				Scope = m_StackFrame
			};

			bc.PushSourceRef(m_Repeat);

			bc.LoopTracker.Loops.Add(L);

			// Cleared once; each iteration ends with Emit_Leave (see ForLoopStatement).
			bc.Emit_Enter(m_StackFrame);

			int start = bc.GetJumpPointForNextInstruction();

			m_Block.Compile(bc);
			L.SetContinuePoint(bc);

			bc.PopSourceRef();
			bc.PushSourceRef(m_Until);
			bc.Emit_Debug("..end");

			m_Condition.Compile(bc);
			bc.Emit_Leave(m_StackFrame);
			bc.Emit_Jump(OpCode.Jf, start);

			bc.LoopTracker.Loops.RemoveLast();

			int exitpoint = bc.GetJumpPointForNextInstruction();

			L.SetBreakPoint(bc, exitpoint);

			bc.PopSourceRef();
		}


	}
}
