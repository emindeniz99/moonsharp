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
		SymbolRef m_Env;
		SymbolRef m_VarArgs;

		public ChunkStatement(ScriptLoadingContext lcontext)
			: base(lcontext)
		{
			lcontext.Scope.PushFunction(this, true);
			m_Env = lcontext.Scope.DefineLocal(WellKnownSymbols.ENV);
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

		public override void Compile(Execution.VM.ByteCode bc)
		{
			int meta = bc.Emit_Meta(ROOT_NAME, OpCodeMetadataType.ChunkEntrypoint);

			bc.Emit_BeginFn(m_StackFrame);

			bc.Emit_Args(m_VarArgs);

			bc.Emit_Load(SymbolRef.Upvalue(WellKnownSymbols.ENV, 0));
			bc.Emit_Store(m_Env, 0, 0);
			bc.Emit_Pop();

			m_Block.Compile(bc);

			if (m_StackFrame.HasToBeClosed)
				bc.Emit_Close(0);

			bc.Emit_Ret(0);

			bc.SetNumVal(meta, bc.GetJumpPointForLastInstruction() - meta);
		}

		public SymbolRef CreateUpvalue(BuildTimeScope scope, SymbolRef symbol)
		{
			return null;
		}
	}
}
