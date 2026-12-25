using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Tree.Expressions;

namespace MoonSharp.Interpreter.Tree.Statements
{
	sealed class FunctionCallStatement : Statement
	{
		internal readonly FunctionCallExpression m_Call;
		readonly SourceRef m_Ref;

		internal override SourceRef Place { get { return m_Ref; } }

		// The call was parsed last.
		public FunctionCallStatement(ScriptLoadingContext lcontext, FunctionCallExpression call)
		{
			m_Call = call;
			m_Ref = lcontext.PlaceOfCall();
			lcontext.Refs.Add(m_Ref);
		}

		/// <summary>A call that is not in the text.</summary>
		internal FunctionCallStatement(FunctionCallExpression call, SourceRef place)
		{
			m_Call = call;
			m_Ref = place;
		}
	}
}
