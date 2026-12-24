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
		internal Expression m_RValues;
		internal Statement m_Block;
		internal int CallAddress = -1;
		SourceRef m_RefFor, m_RefEnd;
		internal bool m_Lua55;
		internal bool m_Generalized;
		internal int ToCloseAddress = -1;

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

			CheckTokenType(lcontext, TokenType.In);

			m_RValues = new ExprListExpression(Expression.ExprList(lcontext), lcontext);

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

			lcontext.LoopStackValues += 1;
			m_Block = new CompositeStatement(lcontext);
			lcontext.LoopStackValues -= 1;

			m_RefEnd = CheckTokenType(lcontext, TokenType.End).GetSourceRef();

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

			// get iterator tuple
			m_RValues.Compile(bc);

			if (m_Lua55)
			{
				bc.Emit_ToCloseLoop(m_StackFrame);
				ToCloseAddress = bc.GetJumpPointForLastInstruction();
			}

			// prepares iterator tuple - stack : iterator-tuple
			bc.Emit_IterPrep(m_Generalized);

			// Cleared once; each iteration ends with Emit_Leave (see ForLoopStatement).
			bc.Emit_Enter(m_StackFrame);

			// loop start - stack : iterator-tuple
			int start = bc.GetJumpPointForNextInstruction();

			// expand the tuple - stack : iterator-tuple, f, var, s
			bc.Emit_ExpTuple(0);

			// calls f(s, var) - stack : iterator-tuple, iteration result
			bc.Emit_Call(2, Processor.IteratorCallName);
			CallAddress = bc.GetJumpPointForLastInstruction();

			// perform assignment of iteration result- stack : iterator-tuple, iteration result
			for (int i = 0; i < m_NameExps.Length; i++)
				m_NameExps[i].CompileAssignment(bc, 0, i);

			// pops  - stack : iterator-tuple
			bc.Emit_Pop();

			// repushes the main iterator var - stack : iterator-tuple, main-iterator-var
			bc.Emit_Load(m_Names[0]);

			// updates the iterator tuple - stack : iterator-tuple, main-iterator-var
			bc.Emit_IterUpd();

			// checks head, jumps if nil - stack : iterator-tuple, main-iterator-var
			var endjump = bc.Emit_Jump(OpCode.JNil, -1);

			// executes the stuff - stack : iterator-tuple
			m_Block.Compile(bc);
			L.SetContinuePoint(bc);

			bc.PopSourceRef();
			bc.PushSourceRef(m_RefEnd);

			// loop back again - stack : iterator-tuple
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

			bc.Emit_Pop();

			foreach (int jump in L.BreakJumps)
				bc.SetNumVal(jump, exitpointBreaks);

			bc.SetNumVal(endjump, exitpointLoopExit);

			bc.PopSourceRef();
		}


	}
}
