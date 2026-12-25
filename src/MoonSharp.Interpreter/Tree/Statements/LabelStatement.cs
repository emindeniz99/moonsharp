using System.Collections.Generic;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution;

namespace MoonSharp.Interpreter.Tree.Statements
{
	class LabelStatement : Statement
	{
		public string Label { get; private set; }
		public SourceRef SourceRef { get; private set; }
		public Token NameToken { get; private set; }

		internal int DefinedVarsCount { get; private set; }
		internal string LastDefinedVarName { get; private set; }

		internal List<GotoStatement> m_Gotos = new List<GotoStatement>();
		internal RuntimeScopeBlock m_StackFrame;

		internal bool Lua55 { get; private set; }

		public LabelStatement(ScriptLoadingContext lcontext)
			: base(lcontext)
		{
			CheckTokenType(lcontext, TokenType.DoubleColon);
			NameToken = CheckTokenType(lcontext, TokenType.Name);
			CheckTokenType(lcontext, TokenType.DoubleColon);

			SourceRef = NameToken.GetSourceRef();
			Label = NameToken.Text;

			Lua55 = lcontext.Script.Lua55;
			lcontext.Scope.DefineLabel(this, Lua55);
		}

		// How many declarations of globals the block had before the label.
		internal int DeclaredGlobals { get; private set; }

		internal void SetDefinedVars(int definedVarsCount, string lastDefinedVarsName, int declaredGlobals = 0)
		{
			DeclaredGlobals = declaredGlobals;
			DefinedVarsCount = definedVarsCount;
			LastDefinedVarName = lastDefinedVarsName;
		}

		internal void RegisterGoto(GotoStatement gotostat)
		{
			m_Gotos.Add(gotostat);
		}

		internal void SetScope(RuntimeScopeBlock runtimeScopeBlock)
		{
			m_StackFrame = runtimeScopeBlock;

			foreach (var gotostat in m_Gotos)
				gotostat.SetCloseFromKey(2 * (runtimeScopeBlock.From + DefinedVarsCount));
		}
	}
}

