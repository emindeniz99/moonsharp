using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.Tree.Statements
{
	class ChunkStatement : Statement, IClosureBuilder
	{
		// What the functions of a dump show for the main chunk.
		internal const string ROOT_NAME = "<chunk-root>";

		Statement m_Block;
		RuntimeScopeFrame m_StackFrame;
		SymbolRef m_VarArgs;

		public ChunkStatement(ScriptLoadingContext lcontext)
			: base(lcontext)
		{
			lcontext.Scope.PushFunction(this, true);
			lcontext.Scope.DefineLocal(WellKnownSymbols.ENV);
			m_VarArgs = lcontext.Scope.DefineLocal(WellKnownSymbols.VARARGS);
			m_VarArgs.i_VarArgs = true;

			m_Block = lcontext.Hot != null ? HotTop(lcontext) : new CompositeStatement(lcontext);

			if (lcontext.Lexer.Current.Type != TokenType.Eof)
				throw new SyntaxErrorException(lcontext.Lexer.Current, "<eof> expected near '{0}'", lcontext.Lexer.Current.Text);

			m_StackFrame = lcontext.Scope.PopFunction();

			if (lcontext.Hot != null)
				lcontext.Hot.NumberVariables();
		}

		// The statements one by one, for a text that can be exchanged while the script lives.
		static Statement HotTop(ScriptLoadingContext lcontext)
		{
			bool isLast = false;

			while (!isLast && !lcontext.Lexer.Current.IsEndOfBlock())
			{
				int from = lcontext.Hot.At;
				lcontext.Hot.Add(lcontext, CreateStatement(lcontext, out isLast), from);
			}

			while (lcontext.Lexer.Current.Type == TokenType.SemiColon)
				lcontext.Lexer.Next();

			return new CompositeStatement(lcontext, lcontext.Hot.Refused == null ? lcontext.Hot.End(lcontext) : new Statement[0]);
		}

		/// <summary>
		/// For the compiler of register code.
		/// </summary>
		internal RegisterCandidate Candidate()
		{
			return new RegisterCandidate()
			{
				Body = m_Block, Locals = m_StackFrame.DebugSymbols, VarArgs = m_VarArgs.i_Index, IsChunk = true, Closes = m_StackFrame.HasToBeClosed,
			};
		}

		public SymbolRef CreateUpvalue(BuildTimeScope scope, SymbolRef symbol)
		{
			return null;
		}
	}
}
