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

		int m_Jump = -1;
		int m_LabelAddress = -1;

		// Values that the loops this goto leaves keep on the value stack: the loops around the goto hold
		// m_LoopStackValues, those around its label m_LabelLoopStackValues.
		int m_LoopStackValues;
		int m_LabelLoopStackValues;

		public GotoStatement(ScriptLoadingContext lcontext)
			: base(lcontext)
		{
			GotoToken = CheckTokenType(lcontext, TokenType.Goto);
			Token name = CheckTokenType(lcontext, TokenType.Name);

			SourceRef = GotoToken.GetSourceRef(name);
			lcontext.Source.Refs.Add(SourceRef);

			Label = name.Text;
			m_LoopStackValues = lcontext.LoopStackValues;

			lcontext.Scope.RegisterGoto(this);
		}

		public override void Compile(ByteCode bc)
		{
			using (bc.EnterSource(SourceRef))
			{
				if (m_LoopStackValues > m_LabelLoopStackValues)
					bc.Emit_Pop(m_LoopStackValues - m_LabelLoopStackValues);

				m_Jump = bc.Emit_Jump(OpCode.Jump, m_LabelAddress);
			}
		}

		internal bool IsCompiled
		{
			get { return m_Jump >= 0; }
		}

		internal void SetLabelLoopStackValues(int labelLoopStackValues)
		{
			m_LabelLoopStackValues = labelLoopStackValues;
		}

		internal void SetDefinedVars(int definedVarsCount, string lastDefinedVarsName)
		{
			DefinedVarsCount = definedVarsCount;
			LastDefinedVarName = lastDefinedVarsName;
		}


		internal void SetAddress(ByteCode bc, int labelAddress)
		{
			m_LabelAddress = labelAddress;

			if (m_Jump >= 0)
				bc.SetNumVal(m_Jump, labelAddress);
		}

	}
}
