using System;
using System.Runtime.ExceptionServices;
using MoonSharp.Interpreter.Debugging;

namespace MoonSharp.Interpreter.Execution.VM
{
	// The to-be-closed variables of Lua 5.4: 'local x <close>' and the fourth value of a generic for. The
	// compiler emits ToClose where one is declared and Close where its scope ends (a block's end, break, goto,
	// return); an error closes those of the frames it unwinds. A function without such a variable has neither
	// instruction, and its frames carry nothing for them.
	sealed partial class Processor
	{
		struct PendingClose
		{
			public int Depth;       // the call stack's size while the function that declared it runs
			public int Key;         // see ByteCode.Emit_Close
			public LuaValue Value;
		}

		// The values that wait, of every running function of this coroutine, in the order they were declared.
		PendingClose[] m_PendingCloses;
		int m_PendingCloseCount;

		// The error a coroutine died of, until coroutine.close takes it.
		DynValue m_DeathError;

		private void ExecToClose(ref CodeInstruction i, int basePointer)
		{
			LuaValue value;

			if (i.NumVal2 >= 0)
			{
				value = m_ValueStack.Items[basePointer + i.NumVal2];
			}
			else if (i.NumVal2 == -2)
			{
				// The fourth value of a generic for, written out.
				value = m_ValueStack.Pop();
			}
			else
			{
				// The values of a generic for as one value, before IterPrep takes the first three.
				LuaValue values = m_ValueStack.Peek();

				if (values.Type != DataType.Tuple)
					return;

				ValueStack list = values.Object as ValueStack;

				if (list != null)
				{
					// '...', which stays where the call put it, or results in a list of their own (TakeResultList)
					if (ValueStack.VarArgsCount(values.Number) < 4)
						return;

					value = list.Items[ValueStack.VarArgsStart(values.Number) + 3];
				}
				else
				{
					DynValue[] tuple = values.TupleValue.Tuple;

					if (tuple.Length < 4)
						return;

					value = tuple[3].ToLuaValue();
				}
			}

			AddPendingClose(i.NumVal, ref value);
		}

		const int PendingCloseBytes = MemoryMeter.ValueBytes + 8;

		private void AddPendingClose(int key, ref LuaValue value)
		{
			// nil and false are not closed.
			if (!value.CastToBool())
				return;

			if (GetMetamethod(value, "__close") == null)
			{
				ref CallStackItem frame = ref CompleteFrame(0);
				string name = (key & 1) == 0 ? "(for state)" : m_RunningChunk.SymbolLists[frame.Debug_Symbols - 1][key >> 1].i_Name;
				throw new ScriptRuntimeException("variable '{0}' got a non-closable value", name);
			}

			if (m_PendingCloses == null)
			{
				m_PendingCloses = new PendingClose[4];
			}
			else if (m_PendingCloseCount == m_PendingCloses.Length)
			{
				// Source closes what a block declared when it leaves the block; a dump can declare in a loop.
				m_Script.Charge((long)PendingCloseBytes * m_PendingCloseCount);
				Array.Resize(ref m_PendingCloses, m_PendingCloseCount * 2);
			}

			m_PendingCloses[m_PendingCloseCount++] = new PendingClose { Depth = m_ExecutionStack.Count, Key = key, Value = value };
		}

		/// <summary>
		/// Closes what the running function has waiting from <paramref name="fromKey"/> up, the last declared
		/// first. An error of a __close leaves the others waiting: the error closes them as it unwinds.
		/// </summary>
		private void ExecClose(int fromKey, int instructionPtr)
		{
			int depth = m_ExecutionStack.Count;
			SourceRef location = null;

			while (m_PendingCloseCount > 0)
			{
				ref PendingClose top = ref m_PendingCloses[m_PendingCloseCount - 1];

				if (top.Depth != depth || top.Key < fromKey)
					break;

				// Where the scope ends is the line of the caller, for debuggers, tracebacks and error(message, 2).
				location = location ?? GetCurrentSourceRef(instructionPtr) ?? s_HostCallLocation;
				CallClose(new ScriptExecutionContext(this, null, location), TakePendingClose(), null, location);
			}
		}

		private LuaValue TakePendingClose()
		{
			LuaValue value = m_PendingCloses[--m_PendingCloseCount].Value;
			m_PendingCloses[m_PendingCloseCount].Value = default(LuaValue);
			return value;
		}

		// __close(value) or __close(value, error): called as a C# function calls a script function, so it
		// cannot yield.
		private void CallClose(LuaValue value, DynValue error)
		{
			CallClose(new ScriptExecutionContext(this, null, s_HostCallLocation), value, error);
		}

		private void CallClose(ScriptExecutionContext context, LuaValue value, DynValue error, SourceRef location = null)
		{
			DynValue v = value.ToDynValue();
			DynValue handler = GetMetamethod(v, "__close") ?? DynValue.Nil;

			if (handler.Type != DataType.Function && handler.Type != DataType.ClrFunction && GetMetamethod(handler, "__call") == null)
				throw new ScriptRuntimeException("attempt to call a {0} value (metamethod 'close')", handler.Type.ToLuaTypeString());

			Processor runs = context.Processor; // not this one for coroutine.close
			bool recovers = runs.BeginRecovery();

			try
			{
				CallClose(context, handler, v, error, location);
			}
			finally
			{
				if (recovers)
					runs.EndRecovery();
			}
		}

		private void CallClose(ScriptExecutionContext context, DynValue handler, DynValue v, DynValue error, SourceRef location)
		{
			// The host's own clean-up (a file, a lock) runs at the last level of the native stack too, where a
			// call is refused: the level that opened the value has room for one C# function.
			if (handler.Type == DataType.ClrFunction)
				context.CallClr(handler, error == null ? new[] { v } : new[] { v, error });
			else if (location != null && handler.Type == DataType.Function)
				Call(handler, new[] { v }, location);
			else if (error == null)
				context.Call(handler, v);
			else
				context.Call(handler, v, error);
		}

		/// <summary>
		/// An error unwinds the frame on top of the call stack: closes what that frame has waiting, with the
		/// error value. The error of a __close takes the place of the one that was on its way, as in Lua:
		/// returns the error that goes on.
		/// </summary>
		private InterpreterException CloseForError(InterpreterException error)
		{
			int depth = m_ExecutionStack.Count;

			while (m_PendingCloseCount > 0 && m_PendingCloses[m_PendingCloseCount - 1].Depth >= depth)
			{
				LuaValue value = TakePendingClose();
				InterpreterException raised = null;
				KeptStack kept = m_Kept;

				try
				{
					CallClose(value, error.ErrorValue);
				}
#if ENABLE_IL2CPP && !UNITY_6000_0_OR_NEWER
				catch (InterpreterException ex) // a filter loses the stack trace of every exception: see Processing_LoopValue
				{
					if (!(ex is ScriptRuntimeException || ex is SyntaxErrorException))
						throw;

#else
				catch (InterpreterException ex) when (ex is ScriptRuntimeException || ex is SyntaxErrorException)
				{
#endif
					raised = ex;
				}
#if ENABLE_IL2CPP && !UNITY_6000_0_OR_NEWER
				catch (Exception thrown) // no loop is outside that would capture it
				{
					ExceptionDispatchInfo.Capture(thrown).Throw();
					throw;
				}
#endif

				if (raised != null)
				{
					error = raised;
					// Its address is in the chunk of the __close.
					RunMessageHandlers(error, error.CallStack != null && error.CallStack.Count > 0 ? error.CallStack[0].Location : null);
				}

				// debug.traceback shows the first error, as Lua, which closes when coroutine.close asks for it. The
				// __close can have had errors of its own.
				m_Kept = kept;

				if (kept.Error != null)
					m_Kept.Error = error;
			}

			return error;
		}

		// The exception that is leaving the script, for the values that still wait to be closed.
		Exception m_Leaving;

		private bool NoteLeaving(Exception ex)
		{
			if (m_PendingCloseCount > 0)
				m_Leaving = ex;

			return false;
		}

		/// <summary>
		/// An exception that script code does not see (an interrupt, the memory limit where it cannot be caught,
		/// an exception of the host) leaves the frames above <paramref name="depth"/>. The host has stopped the
		/// script, so no Lua code runs any more: a __close that is a Lua function is not called, and its variable
		/// counts as closed. A __close that is a C# function is the host's own clean-up and is called, the last
		/// declared first, with the exception's message; what it throws is dropped, and a call into the script
		/// from it is refused (<see cref="Script.Stopping"/>).
		/// </summary>
		private void CloseForLeaving(int depth)
		{
			Exception leaving = m_Leaving ?? new InvalidOperationException("error");
			Exception outer = m_Script.Stopping;
			DynValue error = null;

			m_Script.Stopping = leaving;

			try
			{
				while (m_PendingCloseCount > 0 && m_PendingCloses[m_PendingCloseCount - 1].Depth > depth)
				{
					LuaValue value = TakePendingClose();
					DynValue handler = GetMetamethod(value, "__close");

					if (handler == null || handler.Type != DataType.ClrFunction)
						continue;

					try
					{
						CallClose(value, error ?? (error = DynValue.NewString(leaving.Message)));
					}
					catch (Exception)
					{
					}
				}
			}
			finally
			{
				m_Script.Stopping = outer;
			}

			if (m_PendingCloseCount == 0)
				m_Leaving = null;
		}

		/// <summary>
		/// Forgets what the frames above <paramref name="depth"/> had waiting, without closing.
		/// </summary>
		private void DropPendingCloses(int depth)
		{
			while (m_PendingCloseCount > 0 && m_PendingCloses[m_PendingCloseCount - 1].Depth > depth)
				TakePendingClose();
		}

		private bool RememberDeathError(InterpreterException error)
		{
			m_DeathError = error.ErrorValue;
			return false;
		}

		/// <summary>
		/// coroutine.close for this coroutine, which is suspended, not started or dead: closes what it has
		/// waiting and leaves it dead. Returns the error it died of or that a __close raised, or null.
		/// </summary>
		// Whether coroutine.close runs the __close handlers of this coroutine now.
		internal bool IsBeingClosed;

		internal DynValue Coroutine_Close(ScriptExecutionContext caller)
		{
			DynValue error = m_DeathError;
			m_DeathError = null;

			// Not resumable from the first __close on: a handler that resumed it would run the rest of a body
			// whose variables are half closed. Dead afterwards, also when an interrupt or an exception of the
			// host leaves in the middle.
			m_State = CoroutineState.Running;
			m_AwaitRequest = null; // of a coroutine that waited for C# work, which goes on
			IsBeingClosed = true;

			try
			{
				while (m_PendingCloseCount > 0)
				{
					LuaValue value = TakePendingClose();

					try
					{
						CallClose(caller, value, error);
					}
#if ENABLE_IL2CPP && !UNITY_6000_0_OR_NEWER
					catch (InterpreterException raised) // a filter loses the stack trace of every exception: see Processing_LoopValue
					{
						if (!(raised is ScriptRuntimeException || raised is SyntaxErrorException))
							throw;

#else
					catch (InterpreterException raised) when (raised is ScriptRuntimeException || raised is SyntaxErrorException)
					{
#endif
						error = raised.ErrorValue;
					}
				}
			}
			finally
			{
				IsBeingClosed = false;
				m_State = CoroutineState.Dead;
				DropPendingCloses(-1);
				LetGo(false);
			}

			return error;
		}
	}
}
