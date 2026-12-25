using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.Tree.Statements
{
	class GotoStatement : Statement
	{
		internal SourceRef SourceRef { get; private set; }
		internal Token GotoToken { get; private set; }
		public string Label { get; private set; }

		internal int DefinedVarsCount { get; private set; }
		internal string LastDefinedVarName { get; private set; }

		// The jump and the label in register code, -1 until they are compiled.
		internal int RegisterJump = -1;
		internal int RegisterLabel = -1;

		// The goto is where a value waits to be closed (Lua 5.4), and the first key it closes.
		bool m_Closes;
		internal int m_CloseFromKey;

		internal override SourceRef Place { get { return SourceRef; } }

		public GotoStatement(ScriptLoadingContext lcontext)
			: base(lcontext)
		{
			GotoToken = CheckTokenType(lcontext, TokenType.Goto);
			Token name = CheckTokenType(lcontext, TokenType.Name);

			SourceRef = GotoToken.GetSourceRef(name);
			lcontext.Refs.Add(SourceRef);

			Label = name.Text;
			m_Closes = lcontext.Scope.CurrentBlock.InsideToBeClosed;

			lcontext.Scope.RegisterGoto(this);
		}

		internal bool Closes
		{
			get { return m_Closes; }
		}

		/// <summary>The key from which the values that wait to be closed are out of scope at the label.</summary>
		internal void SetCloseFromKey(int key)
		{
			m_CloseFromKey = key;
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
