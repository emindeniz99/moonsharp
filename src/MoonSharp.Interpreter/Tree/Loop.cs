using MoonSharp.Interpreter.DataStructs;
using System.Collections.Generic;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.Tree
{
	internal class Loop : ILoop
	{
		public RuntimeScopeBlock Scope;
		GrowingArray<int> m_BreakJumps, m_ContinueJumps; // null in the loops without one, nearly all

		public void CompileBreak(ByteCode bc)
		{
			bc.Emit_Exit(Scope);

			if (m_BreakJumps == null)
				m_BreakJumps = new GrowingArray<int>();

			m_BreakJumps.Add(bc.Emit_Jump(OpCode.Jump, -1));
		}

		/// <summary>
		/// 'break' goes to <paramref name="address"/>.
		/// </summary>
		public void SetBreakPoint(ByteCode bc, int address)
		{
			if (m_BreakJumps != null)
			{
				for (int k = 0; k < m_BreakJumps.Count; k++)
					bc.SetNumVal(m_BreakJumps[k], address);
			}
		}

		public void CompileContinue(ByteCode bc)
		{
			// What ends an iteration clears the loop's own locals. Those of the blocks inside it end here.
			bc.Emit_Clean(Scope, Scope.To + 1);

			if (m_ContinueJumps == null)
				m_ContinueJumps = new GrowingArray<int>();

			m_ContinueJumps.Add(bc.Emit_Jump(OpCode.Jump, -1));
		}

		/// <summary>
		/// The next instruction ends an iteration: 'continue' goes there.
		/// </summary>
		public void SetContinuePoint(ByteCode bc)
		{
			if (m_ContinueJumps != null)
			{
				for (int k = 0; k < m_ContinueJumps.Count; k++)
					bc.SetNumVal(m_ContinueJumps[k], bc.GetJumpPointForNextInstruction());
			}
		}

		public bool IsBoundary()
		{
			return false;
		}
	}

	internal class LoopBoundary : ILoop
	{
		public void CompileBreak(ByteCode bc)
		{
			throw new InternalErrorException("CompileBreak called on LoopBoundary");
		}

		public void CompileContinue(ByteCode bc)
		{
			throw new InternalErrorException("CompileContinue called on LoopBoundary");
		}

		public bool IsBoundary()
		{
			return true;
		}
	}

}
