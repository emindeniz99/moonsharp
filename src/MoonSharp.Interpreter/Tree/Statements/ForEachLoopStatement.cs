using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution;

namespace MoonSharp.Interpreter.Tree.Statements
{
	sealed class ForEachLoopStatement : Statement
	{
		internal RuntimeScopeBlock m_StackFrame;
		internal SymbolRef[] m_Names;
		internal Expression[] m_RValues;
		internal Statement[] m_Block;
		internal SourceRef m_RefFor, m_RefEnd;
		internal int m_Line; // where the values after 'in' start, the line of the call of the iterator in Lua
		internal bool m_Lua55;
		internal bool m_Generalized;

		internal override SourceRef Place { get { return m_RefFor; } }

		public ForEachLoopStatement(ScriptLoadingContext lcontext, Token firstNameToken, Token forToken)
		{
			//	for namelist in explist do block end | 		

			// The names wait for the block of the loop.
			int firstName = lcontext.Names.Count;
			lcontext.Names.Add(firstNameToken.Text);

			while (lcontext.Lexer.Current.Type == TokenType.Comma)
			{
				lcontext.Lexer.Next();
				Token name = CheckTokenType(lcontext, TokenType.Name);
				lcontext.Names.Add(name.Text);
				TypeAnnotation.SkipAnnotation(lcontext);
			}

			// After one name both loops are possible, and Lua says so.
			if (lcontext.Names.Count == firstName + 1 && lcontext.Lexer.Current.Type != TokenType.In)
			{
				throw new SyntaxErrorException(lcontext.Lexer.Current, "'=' or 'in' expected near {0}", Near(lcontext.Lexer.Current))
				{
					IsPrematureStreamTermination = (lcontext.Lexer.Current.Type == TokenType.Eof)
				};
			}

			CheckTokenType(lcontext, TokenType.In);
			m_Line = lcontext.Lexer.Current.FromLine;

			m_RValues = Expression.ExprList(lcontext);

			lcontext.Scope.PushLoopBlock();

			m_Names = new SymbolRef[lcontext.Names.Count - firstName];

			for (int i = 0; i < m_Names.Length; i++)
				m_Names[i] = lcontext.Scope.DefineLocal(lcontext.Names[firstName + i]);

			lcontext.Names.Release(firstName);

			// Lua 5.5: the control variable is read-only, and the loop holds a value to close (its fourth).
			m_Lua55 = lcontext.Script.Lua55;

			if (m_Lua55)
				lcontext.Scope.MarkConst(m_Names[0]);

			lcontext.Scope.CurrentBlock.InsideToBeClosed |= m_Lua55;

			m_RefFor = forToken.GetSourceRef(CheckTokenType(lcontext, TokenType.Do));

			m_Block = Block(lcontext);

			m_RefEnd = CheckBlockEnd(lcontext, TokenType.End, "for", forToken.FromLine).GetSourceRef();

			m_StackFrame = lcontext.Scope.PopBlock();

			m_Generalized = lcontext.Lexer.Has(LuauFeatures.GeneralizedIteration);
			lcontext.Refs.Add(m_RefFor);
			lcontext.Refs.Add(m_RefEnd);
		}
	}
}
