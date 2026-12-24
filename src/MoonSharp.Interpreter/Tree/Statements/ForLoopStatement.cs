using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.VM;

using MoonSharp.Interpreter.Tree.Expressions;

namespace MoonSharp.Interpreter.Tree.Statements
{
	class ForLoopStatement : Statement
	{
		//for' NAME '=' exp ',' exp (',' exp)? 'do' block 'end'
		internal RuntimeScopeBlock m_StackFrame;
		internal Statement m_InnerBlock;
		internal SymbolRef m_VarName;
		internal Expression m_Start, m_End, m_Step;
		internal SourceRef m_RefFor, m_RefEnd;
		internal bool m_EvaluateAsWritten; // a call in one of the three values could change or see what another one reads

		public ForLoopStatement(ScriptLoadingContext lcontext, Token nameToken, Token forToken)
			: base(lcontext)
		{
			//	for Name ‘=’ exp ‘,’ exp [‘,’ exp] do block end | 

			// lexer already at the '=' ! [due to dispatching vs for-each]
			CheckTokenType(lcontext, TokenType.Op_Assignment);

			int callsBefore = lcontext.CallCount;
			m_Start = Expression.Expr(lcontext);
			CheckTokenType(lcontext, TokenType.Comma);
			m_End = Expression.Expr(lcontext);

			if (lcontext.Lexer.Current.Type == TokenType.Comma)
			{
				lcontext.Lexer.Next();
				m_Step = Expression.Expr(lcontext);
			}
			else
			{
				m_Step = new LiteralExpression(lcontext, lcontext.Script.Lua55 ? DynValue.FromInteger(1) : DynValue.NewNumber(1.0));
			}

			int constants = (m_Start.IsConstant ? 1 : 0) + (m_End.IsConstant ? 1 : 0) + (m_Step.IsConstant ? 1 : 0);
			m_EvaluateAsWritten = lcontext.CallCount != callsBefore && constants < 2;

			lcontext.Scope.PushLoopBlock();
			m_VarName = lcontext.Scope.DefineLocal(nameToken.Text);

			if (lcontext.Script.Lua55)
				lcontext.Scope.MarkConst(m_VarName); // the control variable is read-only

			m_RefFor = forToken.GetSourceRef(CheckTokenType(lcontext, TokenType.Do));
			lcontext.LoopStackValues += 3;
			m_InnerBlock = new CompositeStatement(lcontext);
			lcontext.LoopStackValues -= 3;
			m_RefEnd = CheckBlockEnd(lcontext, TokenType.End, "for", forToken.FromLine).GetSourceRef();
			m_StackFrame = lcontext.Scope.PopBlock();

			lcontext.Source.Refs.Add(m_RefFor);
			lcontext.Source.Refs.Add(m_RefEnd);
		}		


		public override void Compile(ByteCode bc)
		{
			bc.PushSourceRef(m_RefFor);

			Loop L = new Loop()
			{
				Scope = m_StackFrame
			};

			bc.LoopTracker.Loops.Push(L);

			if (bc.Script.Lua55)
			{
				CompileLua55(bc, L);
				return;
			}

			// The loop keeps its limit, step and counter on the stack, in this order.
			if (m_EvaluateAsWritten)
			{
				m_Start.Compile(bc);
				m_End.Compile(bc);
				m_Step.Compile(bc);
				bc.Emit_Swap(0, 2);
				bc.Emit_ToNum(1);
				bc.Emit_Swap(0, 1);
				bc.Emit_ToNum(3);
				bc.Emit_Swap(0, 2);
				bc.Emit_ToNum(2);
				bc.Emit_Swap(0, 1);
			}
			else
			{
				CompileNumber(bc, m_End, 3);
				CompileNumber(bc, m_Step, 2);
				CompileNumber(bc, m_Start, 1);
			}

			// The block's slots are cleared once here; every iteration ends with ForLoop, which closes and
			// clears them again (as Emit_Leave does), so the next iteration starts with a fresh local.
			bc.Emit_Enter(m_StackFrame);

			// The first test and store run once; after each iteration ForLoop steps, tests, stores and
			// jumps back in one instruction.
			var jumpend = bc.Emit_Jump(OpCode.JFor, -1);
			bc.Emit_Store(m_VarName, 0, 0);

			int start = bc.GetJumpPointForNextInstruction();

			m_InnerBlock.Compile(bc);
			L.SetContinuePoint(bc);

			bc.PopSourceRef();
			bc.PushSourceRef(m_RefEnd);

			EndAddress = bc.GetJumpPointForNextInstruction();
			bc.Emit_CloseBlock(m_StackFrame);
			bc.Emit_ForLoop(m_VarName, m_StackFrame, start);

			bc.LoopTracker.Loops.Pop();

			int exitpoint = bc.GetJumpPointForNextInstruction();

			foreach (int jump in L.BreakJumps)
				bc.SetNumVal(jump, exitpoint);

			bc.SetNumVal(jumpend, exitpoint);
			bc.Emit_Pop(3);

			bc.PopSourceRef();
		}

		// Lua 5.5: ForPrep takes the three values as written and decides between a loop over integers and one
		// over floats; ForLoop55 ends each iteration.
		void CompileLua55(ByteCode bc, Loop L)
		{
			m_Start.Compile(bc);
			m_End.Compile(bc);
			m_Step.Compile(bc);

			var jumpend = bc.Emit_Jump(OpCode.ForPrep, -1);
			bc.Emit_Enter(m_StackFrame);
			bc.Emit_Store(m_VarName, 0, 0);

			int start = bc.GetJumpPointForNextInstruction();

			m_InnerBlock.Compile(bc);
			L.SetContinuePoint(bc);

			bc.PopSourceRef();
			bc.PushSourceRef(m_RefEnd);

			EndAddress = bc.GetJumpPointForNextInstruction();
			bc.Emit_CloseBlock(m_StackFrame);
			bc.Emit_ForLoop(m_VarName, m_StackFrame, start, OpCode.ForLoop55);

			bc.LoopTracker.Loops.Pop();

			int exitpoint = bc.GetJumpPointForNextInstruction();

			foreach (int jump in L.BreakJumps)
				bc.SetNumVal(jump, exitpoint);

			bc.SetNumVal(jumpend, exitpoint);
			bc.Emit_Pop(3);

			bc.PopSourceRef();
		}

		static void CompileNumber(ByteCode bc, Expression e, int stage)
		{
			double number;
			e.Compile(bc);

			if (!LiteralExpression.IsNumber(e, out number))
				bc.Emit_ToNum(stage);
		}
	}
}
