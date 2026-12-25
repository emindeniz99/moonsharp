using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.VM;


namespace MoonSharp.Interpreter.Tree.Statements
{
	/// <summary>
	/// Luau's 'continue', the last statement of its block. It is a name that Luau reads as a statement where a call
	/// or an assignment does not start with it.
	/// </summary>
	class ContinueStatement : Statement
	{
		SourceRef m_Ref;

		internal override SourceRef Place { get { return m_Ref; } }

		public ContinueStatement(ScriptLoadingContext lcontext)
			: base(lcontext)
		{
			Token token = CheckTokenType(lcontext, TokenType.Name);
			m_Ref = token.GetSourceRef();
			lcontext.Refs.Add(m_Ref);

			if (!lcontext.Scope.RegisterContinue(token))
				throw new SyntaxErrorException(token, "<continue> at line {0} not inside a loop", token.FromLine);
		}

		internal static bool IsAt(ScriptLoadingContext lcontext)
		{
			if (!lcontext.Lexer.Has(LuauFeatures.ContinueStatement) || lcontext.Lexer.Current.Text != "continue")
				return false;

			switch (lcontext.Lexer.LookAhead().Type)
			{
				case TokenType.Dot:
				case TokenType.Colon:
				case TokenType.Comma:
				case TokenType.Brk_Open_Square:
				case TokenType.Brk_Open_Round:
				case TokenType.Brk_Open_Curly:
				case TokenType.Brk_Open_Curly_Shared:
				case TokenType.String:
				case TokenType.String_Long:
				case TokenType.Op_Assignment:
				case TokenType.Op_CompoundAssignment:
					return false;
				default:
					return true;
			}
		}

		public override void Compile(ByteCode bc)
		{
			using (bc.EnterSource(m_Ref))
				bc.LoopTracker.Loops[bc.LoopTracker.Loops.Count - 1].CompileContinue(bc);
		}
	}
}
