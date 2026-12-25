using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution;

namespace MoonSharp.Interpreter.Tree.Statements
{
	sealed class BreakStatement : Statement
	{
		internal SourceRef m_Ref;

		internal override SourceRef Place { get { return m_Ref; } }

		public BreakStatement(ScriptLoadingContext lcontext)
		{
			m_Ref = CheckTokenType(lcontext, TokenType.Break).GetSourceRef();
			lcontext.Refs.Add(m_Ref);

			// Lua says it at the end, when nothing else is wrong.
			if (!lcontext.Scope.IsInLoop && lcontext.BreakOutsideLoop == null)
				lcontext.BreakOutsideLoop = m_Ref;
		}
	}
}
