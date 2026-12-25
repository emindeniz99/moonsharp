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

			m_Block = new CompositeStatement(lcontext);

			if (lcontext.Lexer.Current.Type != TokenType.Eof)
				throw new SyntaxErrorException(lcontext.Lexer.Current, "<eof> expected near '{0}'", lcontext.Lexer.Current.Text);

			m_StackFrame = lcontext.Scope.PopFunction();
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
