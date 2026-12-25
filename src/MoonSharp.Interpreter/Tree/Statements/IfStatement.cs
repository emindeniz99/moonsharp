using System.Collections.Generic;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.VM;


namespace MoonSharp.Interpreter.Tree.Statements
{
	class IfStatement : Statement
	{
		internal class IfBlock
		{
			public Expression Exp;
			public Statement Block;
			public RuntimeScopeBlock StackFrame;
			public SourceRef Source;
			public int EndJump; // the jump over the blocks after it, while the statement compiles
		}

		internal IfBlock[] m_Ifs = new IfBlock[1];
		internal int m_IfCount;
		internal IfBlock m_Else = null;
		internal SourceRef m_End;

		internal override SourceRef Place { get { return m_Ifs[0].Source; } }

		public IfStatement(ScriptLoadingContext lcontext)
			: base(lcontext)
		{
			int line = lcontext.Lexer.Current.FromLine;

			do
			{
				if (m_IfCount == m_Ifs.Length)
					System.Array.Resize(ref m_Ifs, m_IfCount * 2);

				m_Ifs[m_IfCount++] = CreateIfBlock(lcontext);
			}
			while (lcontext.Lexer.Current.Type == TokenType.ElseIf);

			if (lcontext.Lexer.Current.Type == TokenType.Else)
			{
				m_Else = CreateElseBlock(lcontext);
			}

			// No statement starts at 'end', nor at 'else': a debugger does not stop there (Processor.ListenDebugger).
			m_End = CheckBlockEnd(lcontext, TokenType.End, "if", line).GetSourceRef().SetNoBreakPoint();
			lcontext.Refs.Add(m_End);
		}

		/// <summary>'if condition then block end', for code that is not in the text.</summary>
		internal IfStatement(ScriptLoadingContext lcontext, Expression condition, Statement block, SourceRef place)
			: base(lcontext)
		{
			m_IfCount = 1;
			m_Ifs[0] = new IfBlock() { Exp = condition, Block = block, Source = place };
			m_End = place;
		}

		IfBlock CreateIfBlock(ScriptLoadingContext lcontext)
		{
			Token type = CheckTokenType(lcontext, TokenType.If, TokenType.ElseIf);

			lcontext.Scope.PushBlock();

			var ifblock = new IfBlock();

			ifblock.Exp = Expression.Expr(lcontext);
			ifblock.Source = type.GetSourceRef(CheckTokenType(lcontext, TokenType.Then));
			ifblock.Block = new CompositeStatement(lcontext);
			ifblock.StackFrame = lcontext.Scope.PopBlock();
			lcontext.Refs.Add(ifblock.Source);


			return ifblock;
		}

		IfBlock CreateElseBlock(ScriptLoadingContext lcontext)
		{
			Token type = CheckTokenType(lcontext, TokenType.Else);

			lcontext.Scope.PushBlock();

			var ifblock = new IfBlock();
			ifblock.Block = new CompositeStatement(lcontext);
			ifblock.StackFrame = lcontext.Scope.PopBlock();
			ifblock.Source = type.GetSourceRef().SetNoBreakPoint();
			lcontext.Refs.Add(ifblock.Source);
			return ifblock;
		}


		public override void Compile(Execution.VM.ByteCode bc)
		{
			int lastIfJmp = -1;

			for (int i = 0; i < m_IfCount; i++)
			{
				IfBlock ifblock = m_Ifs[i];

				using (bc.EnterSource(ifblock.Source))
				{
					if (lastIfJmp >= 0)
						bc.SetNumVal(lastIfJmp, bc.GetJumpPointForNextInstruction());

					ifblock.Exp.Compile(bc);
					lastIfJmp = bc.Emit_Jump(OpCode.Jf, -1);
					bc.Emit_Enter(ifblock.StackFrame);
					ifblock.Block.Compile(bc);
				}

				using (bc.EnterSource(m_End))
				{
					bc.Emit_Leave(ifblock.StackFrame);
					ifblock.EndJump = bc.Emit_Jump(OpCode.Jump, -1);
				}
			}

			bc.SetNumVal(lastIfJmp, bc.GetJumpPointForNextInstruction());

			if (m_Else != null)
			{
				using (bc.EnterSource(m_Else.Source))
				{
					bc.Emit_Enter(m_Else.StackFrame);
					m_Else.Block.Compile(bc);
				}

				using (bc.EnterSource(m_End))
					bc.Emit_Leave(m_Else.StackFrame);
			}

			for (int i = 0; i < m_IfCount; i++)
				bc.SetNumVal(m_Ifs[i].EndJump, bc.GetJumpPointForNextInstruction());
		}



	}
}
