using System;
using MoonSharp.Interpreter.Debugging;

namespace MoonSharp.Interpreter.Execution.VM
{
	sealed partial class Processor
	{
		private SourceRef GetCurrentSourceRef(int instructionPtr)
		{
			SourceRef source = RegisterSource(instructionPtr);

			if (source != null)
				return source;

			instructionPtr = PlaceAddress(instructionPtr);

			if (m_RunningChunk != null && m_RunningChunk.IsAddress(instructionPtr))
			{
				return m_RunningChunk.SourceOf(instructionPtr);
			}
			return null;
		}


		/// <summary>
		/// Where the function of a frame was called.
		/// </summary>
		private SourceRef CallLocation(ref CallStackItem frame, int below)
		{
			return frame.CallingSourceRef ?? RegisterSource(frame.ReturnAddress - 1, below) ?? ReturnPoint(PlaceAddress(frame.ReturnAddress - 1, below), below).Source;
		}

		/// <summary>
		/// A place that a function returns to: it is in the chunk of the innermost Lua function that stays, whichever chunk
		/// is the running one.
		/// </summary>
		private CodeAddress ReturnPoint(int address, int depth = 0)
		{
			return new CodeAddress(ChunkAt(depth), address);
		}

		/// <summary>
		/// The position of the call that returns to <paramref name="returnAddress"/>: ReturnPoint(returnAddress - 1).Source,
		/// for every call of a C# function.
		/// </summary>
		private SourceRef CallSource(int returnAddress)
		{
			if (returnAddress < 1 || m_ExecutionStack.Count == 0)
				return null;

			Closure caller = m_ExecutionStack.Peek().Function;
			ByteCode chunk = caller != null ? caller.Chunk : ChunkAt(1);
			return chunk != null && returnAddress <= chunk.Count ? RegisterSource(returnAddress - 1) ?? chunk.SourceOf(PlaceAddress(returnAddress - 1)) : null;
		}

		/// <summary>
		/// The chunk of the innermost Lua function from <paramref name="depth"/> frames below the top on, or null.
		/// </summary>
		private ByteCode ChunkAt(int depth)
		{
			for (int i = depth; i < m_ExecutionStack.Count; i++)
			{
				Closure function = m_ExecutionStack.Peek(i).Function;

				if (function != null)
					return function.Chunk;
			}

			return null;
		}

		// Whether a frame of this loop has the handler of a pcall for the error, and no debugger looks at it first.
		private bool IsCaughtHere(InterpreterException ex)
		{
			if (!(ex is ScriptRuntimeException || ex is SyntaxErrorException) || m_Debug.ActiveDebugger != null)
				return false;

			for (int i = 0; i < m_ExecutionStack.Count; i++)
			{
				ref CallStackItem frame = ref m_ExecutionStack.Peek(i);

				if (frame.ErrorHandler != null)
					return true;

				if ((frame.Flags & CallStackItemFlags.EntryPoint) != 0)
					break;
			}

			return false;
		}

		/// <summary>
		/// The position of the last instruction of the register frame, up to where it is, that has one: those with which a chunk begins and
		/// ends have none. Else that of its first statement.
		/// </summary>
		private static SourceRef NearestPlace(ref CallStackItem frame)
		{
			ByteCode chunk = frame.Function.Chunk;
			RegisterProto p = frame.Function.Register;
			SourceRef place = null;

			for (int pc = Math.Min(frame.SavedPc, p.Code.Length) - 1; pc >= 0 && place == null; pc--)
				place = chunk.SourceAt(p.SourceNumber(pc));

			return place ?? chunk.SourceAt(p.FirstSource);
		}

		private void FillDebugData(InterpreterException ex, int ip)
		{
			// adjust IP
			if (ip == YIELD_SPECIAL_TRAP)
			{
				ip = m_SavedInstructionPtr;
				EnterTopChunk(); // it is a return address
			}
			else if (!ByteCode.IsPosition(ip))
				ip -= 1;

			SourceRef sref = RegisterSource(ip);
			ip = PlaceAddress(ip);
			ex.Address = ip;

			if (sref == null)
				sref = GetCurrentSourceRef(ip);

			if (sref == null && m_ExecutionStack.Count > 0 && (m_ExecutionStack.Peek().Flags & CallStackItemFlags.RegisterFrame) != 0)
				sref = NearestPlace(ref m_ExecutionStack.Peek());

			// A chunk starts with instructions that have no position (BeginFn, then _ENV set up). An error
			// there, the value stack overflowing as a chunk starts (a cyclic require), is reported at the
			// chunk's first statement instead of as "bytecode:<n>".
			if (sref == null && ip >= 0 && ip < m_RunningChunk.Count && m_RunningChunk.Code[ip].OpCode == OpCode.BeginFn)
			{
				for (int i = ip + 1; sref == null && i < m_RunningChunk.Count && m_RunningChunk.Code[i].OpCode != OpCode.Ret; i++)
					sref = m_RunningChunk.SourceOf(i);
			}

			// The return that ends a chunk has no position either: a __close that fails there is reported at the
			// last statement before it.
			for (int i = ip - 1; sref == null && i >= 0 && i < m_RunningChunk.Count && m_RunningChunk.Code[i].OpCode != OpCode.Meta; i--)
				sref = m_RunningChunk.SourceOf(i);

			if (ex.NameAt > 0 && m_ExecutionStack.Count > 0)
				ex.NameTheFunction(m_ExecutionStack.Peek().ClrFunction?.Name);

			ex.DecorateMessage(m_Script, sref, ex.InstructionPtr);

			// The innermost level sees every frame; outer levels see what is left after the inner ones
			// unwound. Building the list again at each of N nested levels costs O(N^2).
			if (ex.CallStack == null && IsCaughtHere(ex))
			{
				// Nobody sees the exception of an error that a pcall of this loop catches, only its value: no list of the calls.
				m_Debug.LibraryWork += 1000 + Math.Min(m_ExecutionStack.Count, 2 * ScriptStackTrace.KEPT);
			}
			else if (ex.CallStack == null)
			{
				ex.CallStack = Debugger_GetCallStack(sref, ScriptStackTrace.KEPT);

				// Neither has a position in its message.
				if (ex.ChunkName == null && (ex.ErrorObject != null || ex is ScriptInterruptedException))
				{
					foreach (WatchItem call in ex.CallStack)
					{
						if (ScriptStackTrace.IsUserCode(m_Script, call.Location))
						{
							ex.SetPosition(m_Script, call.Location);
							break;
						}
					}
				}

				// An exception takes the time of a thousand instructions, more on Mono, so a script that catches such
				// errors in a loop could run far past a time limit. The loop looks at this count when it goes on after a pcall.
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
				ex.DecoratedMessage = PerformMessageDecorationBeforeUnwind(toString, ex.ErrorObject, null, true).CastToStringPlain() ?? ex.DecoratedMessage;
		}


	}
}
