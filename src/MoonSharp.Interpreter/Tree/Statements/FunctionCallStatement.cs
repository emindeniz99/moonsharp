using MoonSharp.Interpreter.Debugging;
using System;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.VM;
using MoonSharp.Interpreter.Tree.Expressions;

namespace MoonSharp.Interpreter.Tree.Statements
{
	class FunctionCallStatement : Statement
	{
		internal FunctionCallExpression m_FunctionCallExpression;

		internal override SourceRef Place { get { return m_FunctionCallExpression.SourceRef; } }

		public FunctionCallStatement(ScriptLoadingContext lcontext, FunctionCallExpression functionCallExpression)
			: base(lcontext)
		{
			m_FunctionCallExpression = functionCallExpression;
			lcontext.Refs.Add(m_FunctionCallExpression.SourceRef);
		}
	}
}
