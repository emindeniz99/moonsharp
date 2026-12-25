using System;
using System.Runtime.ExceptionServices;
using MoonSharp.Interpreter.Debugging;

namespace MoonSharp.Interpreter.Execution.VM
{
	// This part is practically written procedural style - it looks more like C than C#.
	// This is intentional so to avoid this-calls and virtual-calls as much as possible.
	// Same reason for the "sealed" declaration.
	sealed partial class Processor
	{
		public DynValue Coroutine_Create(DynValue function)
		{
			m_Script.Charge(MemoryMeter.CoroutineBytes + MemoryMeter.ValueBytes * INITIAL_VALUE_STACK_SIZE
				+ MemoryMeter.FrameBytes * INITIAL_EXECUTION_STACK_SIZE);

			// create a processor instance
			Processor P = new Processor(this);

			// Put the function (a Lua closure or a C# function) as first value on the stack, for future reference
			P.m_ValueStack.Push(function);

			// Return the coroutine handle
			return DynValue.NewCoroutine(new Coroutine(P));
		}

		public DynValue Coroutine_Recycle(Processor mainProcessor, Closure closure)
		{
			// Clear the used parts of the stacks to prep for reuse. A coroutine that died with an error can
			// leave open upvalues behind; close them first, or closures would see the new coroutine's values.
			CloseUpvalues(0);
			this.m_ValueStack.ClearUsed();
			this.m_ExecutionStack.ClearUsed();

			// Create a new processor instance, recycling this one
			Processor P = new Processor(mainProcessor, this);

			// Put the closure as first value on the stack, for future reference
			P.m_ValueStack.Push(DynValue.NewClosure(closure));

			// Return the coroutine handle
			return DynValue.NewCoroutine(new Coroutine(P));
		}

		// The yield request of coroutine.yield, reused by every yield of this coroutine, and the values it
		// yields, copied into a buffer the coroutine keeps: Coroutine_Resume takes them before the coroutine
		// can run again, so a yield allocates nothing. m_YieldCount is -1 when no values wait there.
		DynValue m_YieldRequest;
		LuaValue[] m_YieldValues;
		int m_YieldCount = -1;

		/// <summary>
		/// A request to yield the values of <paramref name="args"/> from this coroutine.
		/// </summary>
		internal DynValue YieldRequestFor(CallbackArguments args)
		{
			int count = args.Count;

			if (m_YieldValues == null || m_YieldValues.Length < count)
				m_YieldValues = new LuaValue[Math.Max(4, count)];

			for (int i = 0; i < count; i++)
				m_YieldValues[i] = args.GetLuaValue(i);

			m_YieldCount = count;

			if (m_YieldRequest == null)
				m_YieldRequest = DynValue.NewYieldReq(null);

			return m_YieldRequest;
		}

		/// <summary>
		/// The values the last coroutine.yield left in the buffer, as one VM value: void for none, the value
		/// for one, a tuple for more. The buffer lets go of them.
		/// </summary>
		private LuaValue TakeYieldValues()
		{
			int count = m_YieldCount;
			m_YieldCount = -1;

			if (count == 0)
				return LuaValue.Void;

			LuaValue result;

			if (count == 1)
			{
				result = m_YieldValues[0];
			}
			else
			{
				DynValue[] values = new DynValue[count];

				for (int i = 0; i < count; i++)
					values[i] = m_YieldValues[i].ToDynValue();

				result = DynValue.NewTuple(values).ToLuaValue();
			}

			Array.Clear(m_YieldValues, 0, count);
			return result;
		}

		/// <summary>
		/// True when the top frame is a C# function's: when the coroutine is suspended, only a pending frame
		/// can be (a running C# function cannot yield).
		/// </summary>
		private bool PendingFrameOnTop()
		{
			return m_ExecutionStack.Count > 0 && m_ExecutionStack.Peek().ClrFunction != null;
		}

		// False. The error of the work has no position when a C# function called the one that waited, as in pcall(wait),
		// and not the script or a metamethod: as without the wait. A filter: see HasNoLuaPosition.
		private bool HasNoPosition(ScriptRuntimeException ex)
		{
			if (!PendingFrameOnTop() || ex.Decoration != null)
				return false;

			CallStackItemHandlers handlers = m_ExecutionStack.Peek().Handlers;

			// pcall gives the message as it is, with columns in the positions too
			if (handlers != null && handlers.ErrorHandler != null)
				ex.DoNotDecorateMessage = true;
			else if (handlers == null || !handlers.Metamethod)
				ex.NoLuaPosition = true;

			return false;
		}

		// The request of the C# work that this coroutine waits for, or null.
		DynValue m_AwaitRequest;

		// The script that resumed this coroutine runs where nobody can wait: see Coroutine.ResumeFromScript.
		internal bool ResumerCannotWait;

		/// <summary>Whether a wait for C# work can leave the code that runs here.</summary>
		internal bool CanWait { get { return m_CanYield && !ResumerCannotWait; } }

		// False while a C# function that cannot be resumed (string.gsub, table.sort, a host's call) runs a script function.
		internal bool CanYield { get { return m_CanYield; } }
		// What the interrupt handler's count was when the host's outermost resume ended in a wait, and how many
		// instructions were left until the handler's next call: none, or less, when steps of the compiler or of a memory
		// measurement went over it, which count between two instructions. 0 executed for a wait inside coroutine.resume.
		long m_WaitExecuted, m_WaitRemaining;

		internal ScriptAwaitable Awaited { get { return m_AwaitRequest == null ? null : m_AwaitRequest.YieldRequest.Awaited; } }

		private void Wait(DynValue request)
		{
			m_AwaitRequest = request;

			if (m_Debug.EntryDepth == 1)
			{
				m_WaitExecuted = m_Debug.Executed + m_Debug.Armed - m_Debug.Countdown;
				m_WaitRemaining = m_Debug.NextInterruptCheck - m_WaitExecuted;
			}
			else
			{
				m_WaitExecuted = 0;
			}
		}

		/// <summary>
		/// The host resumes a coroutine that waited: the count of instructions goes on where it was, so that a
		/// budget of the interrupt handler covers the script's work before and after a wait, and a script that
		/// waits in a loop is stopped too. EnterProcessor has just started a new count.
		/// </summary>
		private void ContinueCount()
		{
			if (m_WaitExecuted == 0)
				return;

			m_Debug.Executed = m_WaitExecuted;
			m_Debug.NextInterruptCheck = m_WaitExecuted + m_WaitRemaining;

			if (m_Debug.Watcher == null)
				m_Debug.Armed = m_Debug.Countdown = (int)Math.Max(0, m_WaitRemaining);

			if (m_Debug.Profiler != null)
			{
				m_Debug.Profiler.Due += m_WaitExecuted;
				m_Debug.ArmProfiler();
			}
		}

		/// <summary>
		/// The result of the work that the coroutine waited for, which is done; its exception is thrown as a script
		/// error. The result can be another request to wait (coroutine.resume of a coroutine that waits again).
		/// </summary>
		private DynValue TakeAwaited()
		{
			ScriptAwaitable awaited = m_AwaitRequest.YieldRequest.Awaited;
			m_AwaitRequest = null;

			DynValue result;

			try
			{
				result = ScriptAwaitable.Result(m_Script, awaited);
			}
			catch (ScriptRuntimeException ex) when (HasNoPosition(ex))
			{
				throw; // not reached: the filter only looks
			}

			if (m_Script.MemoryLimit != 0 && result.Type == DataType.String)
				m_Script.ChargeString(result.String);

			return result;
		}

		/// <summary>
		/// The host stops a coroutine that has not ended: it is dead, and none of its code runs any more, no error
		/// handler and no close handler that is a Lua function. A __close that is a C# function is the host's own
		/// clean-up and is called, as after any stop by the host (<see cref="CloseForLeaving"/>).
		/// </summary>
		internal void Coroutine_Abandon()
		{
			if (m_State == CoroutineState.NotStarted || m_State == CoroutineState.Suspended || m_State == CoroutineState.ForceSuspended)
			{
				m_State = CoroutineState.Dead;
				m_AwaitRequest = null;

				if (m_PendingCloseCount > 0)
				{
					m_Leaving = new OperationCanceledException();
					CloseForLeaving(-1);
				}

				LetGo(false);
			}
		}

		public CoroutineState State { get { return m_State; } }
		public Coroutine AssociatedCoroutine { get; set; }

		// The frames of the last error that no pcall on this coroutine's stack was there for, as it found them, and where it
		// was: unwinding takes the frames away before it is known whether the coroutine dies.
		struct KeptStack
		{
			public Exception Error;
			public SourceRef Location;
			public CallStack Frames;
		}

		KeptStack m_Kept;

		/// <summary>
		/// Keeps the frames for debug.traceback, in case <paramref name="error"/> ends this coroutine. The innermost loop that
		/// it leaves sees all of them. Not the middle of a deep stack: the memory limit does not count what is made here.
		/// </summary>
		private void KeepStack(Exception error, int address)
		{
			if (m_Parent == null || ReferenceEquals(error, m_Kept.Error))
				return;

			int last = m_ExecutionStack.Count - ScriptStackTrace.KEPT;
			SourceRef afterGap = last > ScriptStackTrace.KEPT ? CallLocation(ref CompleteFrame(last - 1), last) : null;
			m_Kept = new KeptStack { Error = error, Location = GetCurrentSourceRef(address), Frames = m_ExecutionStack.Copy(ScriptStackTrace.KEPT, afterGap) };
		}

		/// <summary>
		/// The one place where a coroutine ends, whichever way. A script can hold it for long. After an error or a stop the
		/// frames stay, as in Lua, and with them their functions, which the memory limit counts.
		/// </summary>
		private void LetGo(bool failed)
		{
			// A stop does not unwind the frames. Closures that are left see the last values of their upvalues.
			CloseUpvalues(0);

			if (m_RegisterTop != 0)
				ClearRegisters();

			m_RegisterTop = 0;
			m_ValueStack.ClearUsed();

			// A C# function that is the body fails outside of any loop: nothing was kept, and its frame is still there.
			if (failed && m_Kept.Frames != null)
				m_ExecutionStack = m_Kept.Frames;
			else if (!failed)
				m_ExecutionStack.ClearUsed();

			m_Kept = new KeptStack { Location = failed ? m_Kept.Location : null };


			// Most have only some of these: see WriteBarrier.
			if (m_RunningChunk != null) m_RunningChunk = null;
			if (m_CallContexts != null) m_CallContexts = null;
			if (m_CallArguments != null) m_CallArguments = null;
			if (m_ProtectedContext != null) m_ProtectedContext = null;
			if (m_YieldRequest != null) m_YieldRequest = null;
			if (m_YieldValues != null) m_YieldValues = null;
			if (m_PendingCloses != null) m_PendingCloses = null;
			m_YieldCount = -1;
		}

		public DynValue Coroutine_Resume(DynValue[] args)
		{
			return Coroutine_ResumeValue(args).ToDynValue();
		}

		/// <summary>
		/// <see cref="Coroutine_Resume"/> with the result as a VM value, so coroutine.wrap hands one yielded or
		/// returned value to its caller without a DynValue.
		/// </summary>
		/// <param name="args">The arguments, or null for the one value <paramref name="single"/>.</param>
		/// <param name="single">One argument. After a yield it goes onto the stack as it is.</param>
		internal LuaValue Coroutine_ResumeValue(DynValue[] args, LuaValue single = default(LuaValue))
		{
			bool isSingle = args == null && m_State == CoroutineState.Suspended && (m_SavedInstructionPtr >= 0 || PendingFrameOnTop());

			if (args == null && !isSingle)
				args = new[] { single.ToDynValue() };

			// A resume that is refused changes nothing: the coroutine may be the one that runs, or one that
			// waits for the coroutine it resumed.
			if (m_State != CoroutineState.NotStarted && m_State != CoroutineState.Suspended && m_State != CoroutineState.ForceSuspended)
				throw ScriptRuntimeException.CannotResumeNotSuspended(m_State);

			if (m_State == CoroutineState.ForceSuspended && args != null && args.Length > 0)
				throw new ArgumentException("When resuming a force-suspended coroutine, args must be empty.");

			// A resume before the work is done runs nothing: a loop of the host may ask in every frame.
			if (m_AwaitRequest != null && !m_AwaitRequest.YieldRequest.Awaited.IsCompleted)
				return m_AwaitRequest.ToLuaValue();

			NativeThread thread = EnterProcessor();
			bool completed = false, started = false;

			if (m_AwaitRequest != null && m_Debug.EntryDepth == 1)
				ContinueCount();

			m_AutoYields = AutoYieldCounter > 0;
			m_AutoYieldExecuted = 0;

			if (m_AutoYields)
			{
				m_Debug.AutoYielding++;
				m_Debug.Rearm(0);
			}

			try
			{
				CoroutineState previous = m_State;
				m_State = CoroutineState.Running;
				started = true;
				LuaValue retVal;

				if (previous == CoroutineState.NotStarted && m_ValueStack.Peek().Type == DataType.ClrFunction)
				{
					// A C# function as the body (coroutine.create(select)): call it as the VM calls one. A tail
					// call it returns runs here as the coroutine's code; a yield it returns suspends it.
					string name = ((CallbackFunction)m_ValueStack.Peek().Object).Name;
					int ip;

					try
					{
						ip = Internal_ExecCall(PushHostArguments(args), -1);
					}
#if ENABLE_IL2CPP && !UNITY_6000_0_OR_NEWER
					catch (ScriptRuntimeException ex) // a filter loses the stack trace of every exception: see Processing_LoopValue
					{
						ex.NameTheFunction(name);
						throw;
					}
					catch (Exception thrown) // no loop is in between that would capture it
					{
						ExceptionDispatchInfo.Capture(thrown).Throw();
						throw;
					}
#else
					catch (ScriptRuntimeException ex) when (ex.NameTheFunction(name))
					{
						throw; // not reached: the filter only looks
					}
#endif

					if (ip == YIELD_SPECIAL_TRAP)
						retVal = m_ValueStack.Pop().ToScalar();
					else if (ip < 0)
						retVal = m_ValueStack.Pop();
					else
						retVal = Processing_LoopValue(ip);
				}
				else if (previous == CoroutineState.NotStarted)
				{
					retVal = Processing_LoopValue(PushClrToScriptStackFrame(CallStackItemFlags.ResumeEntryPoint, null, args));
				}
				else if (m_SavedInstructionPtr < 0 && !PendingFrameOnTop())
				{
					// A C# body that yielded (coroutine.create(coroutine.yield)) has nothing left to run:
					// the values of this resume are its results, or the result of the work it waited for.
					DynValue taken = m_AwaitRequest != null ? TakeAwaited() : DynValue.NewTuple(args);
					retVal = taken.ToLuaValue();

					if (taken.NeedsEntering)
						Enter(taken, ref retVal);
				}
				else if (m_AwaitRequest != null)
				{
					// The loop takes the result of the work: its exception is an error of the call that waited.
					m_ReturnToPending = true;
					retVal = Processing_LoopValue(m_SavedInstructionPtr);
				}
				else
				{
					// The values of this resume are the results of the yield call; none is no value, so
					// select('#', coroutine.yield()) is 0 and a local assigned from it is nil.
					if (isSingle)
						m_ValueStack.Push(single);
					else if (previous == CoroutineState.Suspended)
						PushFromHost(DynValue.NewTuple(args));

					// A C# function that yielded with handlers (pcall(coroutine.yield), a continuation)
					// left its frame pending: the values go through it first.
					m_ReturnToPending = PendingFrameOnTop();
					retVal = Processing_LoopValue(m_SavedInstructionPtr);
				}

				completed = true;

				if (retVal.Type == DataType.YieldRequest)
				{
					DynValue request = (DynValue)retVal.Object;

					if (request.YieldRequest.Forced)
					{
						m_State = CoroutineState.ForceSuspended;

						if (request.YieldRequest.Awaited != null)
							Wait(request);

						return retVal;
					}
					else
					{
						m_State = CoroutineState.Suspended;

						// coroutine.yield left its values in the buffer.
						if (request == m_YieldRequest && m_YieldCount >= 0)
							return TakeYieldValues();

						DynValue[] values = request.YieldRequest.ReturnValues;

						// the reused request must not keep the values alive
						if (request == m_YieldRequest)
							request.YieldRequest.ReturnValues = null;

						DynValue yielded = DynValue.NewTuple(values);
						LuaValue result = yielded.ToLuaValue();

						if (yielded.NeedsEntering)
							Enter(yielded, ref result);

						return result;
					}
				}
				else
				{
					m_State = CoroutineState.Dead;
					return retVal;
				}
			}
			catch (InterpreterException error) when (started && RememberDeathError(error)) // not of a resume that is refused
			{
				throw; // not reached: the filter only keeps the error for coroutine.close
			}
			catch (Exception ex) when (NoteLeaving(ex))
			{
				throw; // not reached, as in Call
			}
			finally
			{
				// An unhandled exception leaves the coroutine dead. A finally block, not catch and rethrow:
				// see Processing_Loop.
				if (!completed)
				{
					if (m_PendingCloseCount > 0)
						CloseForLeaving(-1);

					m_State = CoroutineState.Dead;
				}

				if (m_State == CoroutineState.Dead)
					LetGo(!completed);

				if (m_AutoYields)
					m_Debug.AutoYielding--;

				LeaveProcessor(thread);
			}
		}



	}

}
