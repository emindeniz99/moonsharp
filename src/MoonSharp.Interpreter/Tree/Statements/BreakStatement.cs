using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.VM;


namespace MoonSharp.Interpreter.Tree.Statements
{
	class BreakStatement : Statement
	{
		internal SourceRef m_Ref;

		internal override SourceRef Place { get { return m_Ref; } }

		public BreakStatement(ScriptLoadingContext lcontext)
			: base(lcontext)
		{
			m_Ref = CheckTokenType(lcontext, TokenType.Break).GetSourceRef();
			lcontext.Refs.Add(m_Ref);

			// Lua says it at the end, when nothing else is wrong.
			if (!lcontext.Scope.IsInLoop && lcontext.BreakOutsideLoop == null)
				lcontext.BreakOutsideLoop = m_Ref;
		}



		public override void Compile(ByteCode bc)
		{
			using (bc.EnterSource(m_Ref))
				bc.LoopTracker.Loops[bc.LoopTracker.Loops.Count - 1].CompileBreak(bc);
		}
	}
}
