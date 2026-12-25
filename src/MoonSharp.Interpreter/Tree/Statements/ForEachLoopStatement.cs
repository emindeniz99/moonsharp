using System.Collections.Generic;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.VM;

using MoonSharp.Interpreter.Tree.Expressions;

namespace MoonSharp.Interpreter.Tree.Statements
{
	class ForEachLoopStatement : Statement
	{
		internal RuntimeScopeBlock m_StackFrame;
		internal SymbolRef[] m_Names;
		IVariable[] m_NameExps;
		internal Expression[] m_RValues;
		internal Statement m_Block;
		internal int CallAddress = -1;
		internal int LoopAddress = -1; // where each round starts
		SourceRef m_RefFor, m_RefEnd;
		int m_Line; // where the values after 'in' start, the line of the call of the iterator in Lua
		internal bool m_Lua55;
		internal bool m_Generalized;
		internal int ToCloseAddress = -1, PrepareAddress = -1;

		public ForEachLoopStatement(ScriptLoadingContext lcontext, Token firstNameToken, Token forToken)
			: base(lcontext)
		{
			//	for namelist in explist do block end | 		

			List<string> names = new List<string>();
			names.Add(firstNameToken.Text);

			while (lcontext.Lexer.Current.Type == TokenType.Comma)
			{
				lcontext.Lexer.Next();
				Token name = CheckTokenType(lcontext, TokenType.Name);
				names.Add(name.Text);
				TypeAnnotation.SkipAnnotation(lcontext);
			}

			// After one name both loops are possible, and Lua says so.
			if (names.Count == 1 && lcontext.Lexer.Current.Type != TokenType.In)
			{
				throw new SyntaxErrorException(lcontext.Lexer.Current, "'=' or 'in' expected near {0}", Near(lcontext.Lexer.Current))
				{
					IsPrematureStreamTermination = (lcontext.Lexer.Current.Type == TokenType.Eof)
				};
			}

			CheckTokenType(lcontext, TokenType.In);
			m_Line = lcontext.Lexer.Current.FromLine;

			m_RValues = Expression.ExprList(lcontext);

			lcontext.Scope.PushLoopBlock();

			m_Names = new SymbolRef[names.Count];
			m_NameExps = new IVariable[names.Count];

			for (int i = 0; i < m_Names.Length; i++)
				m_Names[i] = lcontext.Scope.TryDefineLocal(names[i]);

			// Lua 5.5: the control variable is read-only, and the loop holds a value to close (its fourth).
			m_Lua55 = lcontext.Script.Lua55;

			if (m_Lua55)
				lcontext.Scope.MarkConst(m_Names[0]);

			lcontext.Scope.CurrentBlock.InsideToBeClosed |= m_Lua55;

			for (int i = 0; i < m_Names.Length; i++)
				m_NameExps[i] = new SymbolRefExpression(lcontext, m_Names[i]);

			m_RefFor = forToken.GetSourceRef(CheckTokenType(lcontext, TokenType.Do));

			lcontext.LoopStackValues += 3;
			m_Block = new CompositeStatement(lcontext);
			lcontext.LoopStackValues -= 3;

			m_RefEnd = CheckBlockEnd(lcontext, TokenType.End, "for", forToken.FromLine).GetSourceRef();

			m_StackFrame = lcontext.Scope.PopBlock();

			m_Generalized = lcontext.Lexer.Has(LuauFeatures.GeneralizedIteration);
			lcontext.Source.Refs.Add(m_RefFor);
			lcontext.Source.Refs.Add(m_RefEnd);
		}


		public override void Compile(ByteCode bc)
		{
			//for var_1, ···, var_n in explist do block end

			bc.PushSourceRef(m_RefFor);

			Loop L = new Loop()
			{
				Scope = m_StackFrame
			};
			bc.LoopTracker.Loops.Push(L);

			// The iterator, its state and the control variable stay on the stack while the loop runs, as Lua keeps
			// them in three registers - stack : f, s, var
			if (m_RValues.Length == 1 || (m_RValues.Length == 2 && m_RValues[1].IsMultiValue))
			{
				// one value, or the values of a call or of '...', which IterPrep takes apart
				foreach (Expression e in m_RValues)
					e.Compile(bc);

				if (m_RValues.Length == 2)
					bc.Emit_MkTuple(2);

				if (m_Lua55)
					ToCloseAddress = bc.Emit_ToCloseLoop(m_StackFrame, false);

				PrepareAddress = bc.Emit_IterPrep(m_Generalized, 1);
			}
			else
			{
				for (int i = 0; i < 3; i++)
				{
					if (i < m_RValues.Length)
						m_RValues[i].CompileScalar(bc);
					else
						bc.Emit_Literal(DynValue.Nil);
				}

				// In Lua 5.5 the fourth waits to be closed; ToClose takes it from the stack after the rest.
				bool closing = m_Lua55 && m_RValues.Length > 3;

				if (closing)
					m_RValues[3].CompileScalar(bc);

				// more than that: evaluated, and dropped
				for (int i = closing ? 4 : 3; i < m_RValues.Length; i++)
				{
					m_RValues[i].Compile(bc);
					bc.Emit_Pop();
				}

				// Without a fourth value only what __iter gives can wait, and IterPrep looks for this instruction.
				if (closing || (m_Lua55 && m_Generalized))
					ToCloseAddress = bc.Emit_ToCloseLoop(m_StackFrame, closing);

				PrepareAddress = bc.Emit_IterPrep(m_Generalized, 3);
			}

			// Cleared once; each iteration ends with Emit_Leave (see ForLoopStatement).
			bc.Emit_Enter(m_StackFrame);

			// loop start - stack : f, s, var
			int start = LoopAddress = bc.GetJumpPointForNextInstruction();

			// copies of the three - stack : f, s, var, f, s, var
			bc.Emit_Copy(2);
			bc.Emit_Copy(2);
			bc.Emit_Copy(2);

			// calls f(s, var) - stack : f, s, var, iteration result
			bc.Emit_IterCall();
			CallAddress = bc.GetJumpPointForLastInstruction();
			bc.SetLuaLine(CallAddress, m_Line);

			// perform assignment of iteration result- stack : f, s, var, iteration result
			for (int i = 0; i < m_NameExps.Length; i++)
				m_NameExps[i].CompileAssignment(bc, 0, i);

			// pops  - stack : f, s, var
			bc.Emit_Pop();

			// repushes the main iterator var - stack : f, s, var, main-iterator-var
			bc.Emit_Load(m_Names[0]);

			// the control variable takes it - stack : f, s, var, main-iterator-var
			bc.Emit_IterUpd();

			// checks head, jumps if nil - stack : f, s, var, main-iterator-var
			var endjump = bc.Emit_Jump(OpCode.JNil, -1);

			// executes the stuff - stack : f, s, var
			m_Block.Compile(bc);
			L.SetContinuePoint(bc);

			bc.PopSourceRef();
			bc.PushSourceRef(m_RefEnd);

			// loop back again - stack : f, s, var
			EndAddress = bc.GetJumpPointForNextInstruction();
			bc.Emit_Leave(m_StackFrame);
			bc.Emit_Jump(OpCode.Jump, start);

			bc.LoopTracker.Loops.Pop();

			int exitpointLoopExit = bc.GetJumpPointForNextInstruction();
			bc.Emit_Leave(m_StackFrame);

			int exitpointBreaks = bc.GetJumpPointForNextInstruction();

			// The closing value, and after a break what the body left to close.
			if (m_Lua55)
				bc.Emit_Close(2 * m_StackFrame.From);

			bc.Emit_Pop(3);

			L.SetBreakPoint(bc, exitpointBreaks);

			bc.SetNumVal(endjump, exitpointLoopExit);

			bc.PopSourceRef();
		}


	}
}
