using MoonSharp.Interpreter.Debugging;

namespace MoonSharp.Interpreter.Execution.VM
{
	sealed partial class Processor
	{
		private SourceRef GetCurrentSourceRef(int instructionPtr)
		{
			if (instructionPtr >= 0 && instructionPtr < m_RootChunk.Code.Count)
			{
				return m_RootChunk.Code[instructionPtr].SourceCodeRef;
			}
			return null;
		}


		private void FillDebugData(InterpreterException ex, int ip)
		{
			// adjust IP
			if (ip == YIELD_SPECIAL_TRAP)
				ip = m_SavedInstructionPtr;
			else
				ip -= 1;

			ex.InstructionPtr = ip;

			SourceRef sref = GetCurrentSourceRef(ip);

			// SPIKE (register VM): when the innermost script frame runs register code, the error comes from
			// the instruction before its saved pc (register code saves it before anything that can raise).
			for (int k = 0; k < m_ExecutionStack.Count; k++)
			{
				ref CallStackItem f = ref m_ExecutionStack.Peek(k);

				if (f.BasePointer < 0)
					continue;

				if ((f.Flags & CallStackItemFlags.RegisterFrame) != 0)
					sref = f.Function.Register.Refs[System.Math.Max(f.SavedPc - 1, 0)];

				break;
			}

			// A chunk starts with instructions that have no position (BeginFn, then _ENV set up). An error
			// there, the value stack overflowing as a chunk starts (a cyclic require), is reported at the
			// chunk's first statement instead of as "bytecode:<n>".
			if (sref == null && ip >= 0 && ip < m_RootChunk.Code.Count && m_RootChunk.Code[ip].OpCode == OpCode.BeginFn)
			{
				for (int i = ip + 1; sref == null && i < m_RootChunk.Code.Count && m_RootChunk.Code[i].OpCode != OpCode.Ret; i++)
					sref = m_RootChunk.Code[i].SourceCodeRef;
			}

			ex.DecorateMessage(m_Script, sref, ip);

			// The innermost level sees every frame; outer levels see what is left after the inner ones
			// unwound. Building the list again at each of N nested levels costs O(N^2).
			if (ex.CallStack == null)
			{
				ex.CallStack = Debugger_GetCallStack(sref);

				// An exception takes the time of a thousand instructions, more on Mono, and deep in a recursion
				// this list takes a whole interval, so a script that catches such errors in a loop could run far
				// past a time limit. The loop looks at this count when it goes on after a pcall.
				m_Debug.LibraryWork += 1000 + ex.CallStack.Count;
			}
		}

		/// <summary>
		/// When an error leaves the host's outermost call into the Script, gives it the text of its value's
		/// __tostring as its message, as lua.c does. Not before: no script code may run for an error that a
		/// pcall further out catches.
		/// </summary>
		private void DescribeErrorObject(InterpreterException ex)
		{
			if (m_Debug.EntryDepth != 1)
				return;

			DynValue toString = GetMetamethod(ex.ErrorObject, "__tostring");

			if (toString != null)
				ex.DecoratedMessage = PerformMessageDecorationBeforeUnwind(toString, ex.ErrorObject, null).CastToString() ?? ex.DecoratedMessage;
		}


	}
}
