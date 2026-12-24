using System.Collections.Generic;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.Tree
{
	internal class Loop : ILoop
	{
		public RuntimeScopeBlock Scope;
		public List<Instruction> BreakJumps = new List<Instruction>();
		List<Instruction> m_ContinueJumps;

		public void CompileBreak(ByteCode bc)
		{
			bc.Emit_Exit(Scope);
			BreakJumps.Add(bc.Emit_Jump(OpCode.Jump, -1));
		}

		public void CompileContinue(ByteCode bc)
		{
			// What ends an iteration clears the loop's own locals. Those of the blocks inside it end here.
			bc.Emit_Clean(Scope, Scope.To + 1);

			if (m_ContinueJumps == null)
				m_ContinueJumps = new List<Instruction>();

			m_ContinueJumps.Add(bc.Emit_Jump(OpCode.Jump, -1));
		}

		/// <summary>
		/// The next instruction ends an iteration: 'continue' goes there.
		/// </summary>
		public void SetContinuePoint(ByteCode bc)
		{
			if (m_ContinueJumps != null)
			{
				foreach (Instruction i in m_ContinueJumps)
					i.NumVal = bc.GetJumpPointForNextInstruction();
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
