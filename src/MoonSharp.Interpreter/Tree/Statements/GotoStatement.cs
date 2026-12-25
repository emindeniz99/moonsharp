using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution;

namespace MoonSharp.Interpreter.Tree.Statements
{
	sealed class GotoStatement : Statement
	{
		internal SourceRef SourceRef { get; private set; }
		internal Token GotoToken { get; private set; }
		public string Label { get; private set; }

		internal int DefinedVarsCount { get; private set; }
		internal string LastDefinedVarName { get; private set; }

		// The instructions of the jump and of the label, -1 until they are compiled.
		internal int JumpAt = -1;
		internal int LabelAt = -1;

		// The goto is where a value waits to be closed (Lua 5.4), and the key from which such values are out of scope at the label.
		internal readonly bool m_Closes;
		internal int m_CloseFromKey;

		internal override SourceRef Place { get { return SourceRef; } }

		public GotoStatement(ScriptLoadingContext lcontext)
		{
			GotoToken = CheckTokenType(lcontext, TokenType.Goto);
			Token name = CheckTokenType(lcontext, TokenType.Name);

			SourceRef = GotoToken.GetSourceRef(name);
			lcontext.Refs.Add(SourceRef);

			Label = name.Text;
			m_Closes = lcontext.Scope.CurrentBlock.InsideToBeClosed;

			lcontext.Scope.RegisterGoto(this);
		}

		// How many declarations of globals the block had before the goto.
		internal int DeclaredGlobals;

		internal void SetDefinedVars(int definedVarsCount, string lastDefinedVarsName)
		{
			DefinedVarsCount = definedVarsCount;
			LastDefinedVarName = lastDefinedVarsName;
		}
	}
}
