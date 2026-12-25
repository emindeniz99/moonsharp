using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.VM;

using MoonSharp.Interpreter.Tree.Expressions;

namespace MoonSharp.Interpreter.Tree.Statements
{
	class ForLoopStatement : Statement
	{
		//for' NAME '=' exp ',' exp (',' exp)? 'do' block 'end'
		internal RuntimeScopeBlock m_StackFrame;
		internal Statement m_InnerBlock;
		internal SymbolRef m_VarName;
		internal Expression m_Start, m_End, m_Step;
		internal SourceRef m_RefFor, m_RefEnd;
		internal bool m_EvaluateAsWritten; // a call in one of the three values could change or see what another one reads

		internal override SourceRef Place { get { return m_RefFor; } }

		public ForLoopStatement(ScriptLoadingContext lcontext, Token nameToken, Token forToken)
			: base(lcontext)
		{
			//	for Name ‘=’ exp ‘,’ exp [‘,’ exp] do block end | 

			// lexer already at the '=' ! [due to dispatching vs for-each]
			CheckTokenType(lcontext, TokenType.Op_Assignment);

			int callsBefore = lcontext.CallCount;
			m_Start = Expression.Expr(lcontext);
			CheckTokenType(lcontext, TokenType.Comma);
			m_End = Expression.Expr(lcontext);

			if (lcontext.Lexer.Current.Type == TokenType.Comma)
			{
				lcontext.Lexer.Next();
				m_Step = Expression.Expr(lcontext);
			}
			else
			{
				m_Step = new LiteralExpression(lcontext, lcontext.Script.Lua55 ? DynValue.FromInteger(1) : DynValue.NewNumber(1.0));
			}

			int constants = (m_Start.IsConstant ? 1 : 0) + (m_End.IsConstant ? 1 : 0) + (m_Step.IsConstant ? 1 : 0);
			m_EvaluateAsWritten = lcontext.CallCount != callsBefore && constants < 2;

			lcontext.Scope.PushLoopBlock();
			m_VarName = lcontext.Scope.DefineLocal(nameToken.Text);

			if (lcontext.Script.Lua55)
				lcontext.Scope.MarkConst(m_VarName); // the control variable is read-only

			m_RefFor = forToken.GetSourceRef(CheckTokenType(lcontext, TokenType.Do));
			m_InnerBlock = new CompositeStatement(lcontext);
			m_RefEnd = CheckBlockEnd(lcontext, TokenType.End, "for", forToken.FromLine).GetSourceRef();
			m_StackFrame = lcontext.Scope.PopBlock();

			lcontext.Refs.Add(m_RefFor);
			lcontext.Refs.Add(m_RefEnd);
		}		
	}
}
