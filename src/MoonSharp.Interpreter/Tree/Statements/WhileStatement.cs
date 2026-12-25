using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.VM;


namespace MoonSharp.Interpreter.Tree.Statements
{
	class WhileStatement : Statement
	{
		internal Expression m_Condition;
		internal Statement m_Block;
		internal RuntimeScopeBlock m_StackFrame;
		internal SourceRef m_Start, m_End;

		internal override SourceRef Place { get { return m_Start; } }

		public WhileStatement(ScriptLoadingContext lcontext)
			: base(lcontext)
		{
			Token whileTk = CheckTokenType(lcontext, TokenType.While);

			m_Condition = Expression.Expr(lcontext);

			m_Start = whileTk.GetSourceRefUpTo(lcontext.Lexer.Current);

			//m_Start = BuildSourceRef(context.Start, exp.Stop);
			//m_End = BuildSourceRef(context.Stop, context.END());

			lcontext.Scope.PushLoopBlock();
			CheckTokenType(lcontext, TokenType.Do);
			m_Block = new CompositeStatement(lcontext);
			m_End = CheckBlockEnd(lcontext, TokenType.End, "while", whileTk.FromLine).GetSourceRef();
			m_StackFrame = lcontext.Scope.PopBlock();

			lcontext.Refs.Add(m_Start);
			lcontext.Refs.Add(m_End);
		}


		public override void Compile(ByteCode bc)
		{
			Loop L = new Loop()
			{
				Scope = m_StackFrame
			};


			bc.LoopTracker.Loops.Add(L);

			bc.PushSourceRef(m_Start);

			// Cleared once; each iteration ends with Emit_Leave (see ForLoopStatement).
			bc.Emit_Enter(m_StackFrame);

			int start = bc.GetJumpPointForNextInstruction();

			m_Condition.Compile(bc);
			var jumpend = bc.Emit_Jump(OpCode.Jf, -1);

			m_Block.Compile(bc);
			L.SetContinuePoint(bc);

			bc.PopSourceRef();
			bc.PushSourceRef(m_End);
			bc.Emit_Debug("..end");
	
			bc.Emit_Leave(m_StackFrame);
			bc.Emit_Jump(OpCode.Jump, start);
			
			bc.LoopTracker.Loops.RemoveLast();

			int exitpoint = bc.GetJumpPointForNextInstruction();

			L.SetBreakPoint(bc, exitpoint);

			bc.SetNumVal(jumpend, exitpoint);

			bc.PopSourceRef();
		}

	}
}
