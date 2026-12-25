﻿using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using MoonSharp.Interpreter.DataStructs;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Interop;

namespace MoonSharp.Interpreter.Execution.VM
{
	sealed partial class Processor
	{
		// What an instruction returns instead of the next address: the function it called yields, or the
		// instruction raised m_RaisedError.
		const int YIELD_SPECIAL_TRAP = -99;
		const int ERROR_TRAP = -100;
		const int RESULTS_TRAP = -101; // several results of a C# function are on the value stack: UseResults
		const int NOT_FUSED = int.MinValue;
		const int NO_CALL = -1;

		// The error an instruction raised, on its way from there to Processing_LoopValue. It is thrown only
		// when no pcall of that loop catches it: an exception costs .NET about 10 µs.
		InterpreterException m_RaisedError;

		internal int Raise(InterpreterException error)
		{
			m_RaisedError = error;
			return ERROR_TRAP;
		}

		internal InterpreterException TakeRaisedError()
		{
			InterpreterException error = m_RaisedError;
			m_RaisedError = null;
			return error;
		}

		// Set when the loop must first return the value on top of the stack into the pending C# frame on
		// top of the call stack (see ClrCallWithHandlersReturned).
		bool m_ReturnToPending;

		internal long AutoYieldCounter = 0;

		// Whether this resume of the coroutine ends after AutoYieldCounter instructions, and how many ran.
		bool m_AutoYields;
		long m_AutoYieldExecuted;

		private DynValue Processing_Loop(int instructionPtr)
		{
			return Processing_LoopValue(instructionPtr).ToDynValue();
		}

		// The loop itself, without a try block: Mono keeps every variable of a method that is live in a try
		// block in memory, never in a register. errorPtr is where Processing_LoopValue reads the address of
		// a failure, the one after the failing instruction or YIELD_SPECIAL_TRAP: every instruction that can
		// throw writes it first, and one that pushes a value can (stack overflow).
		private LuaValue ExecuteInstructions(int instructionPtr, ref int errorPtr)
		{
			frame_changed:

			if (instructionPtr <= YIELD_SPECIAL_TRAP)
				goto trap;

			ref CallStackItem frame = ref m_ExecutionStack.Peek();
			EnterChunk(frame.Function);

			switch (instructionPtr)
			{
				case ByteCode.RegisterResume:
					instructionPtr = RegisterLoop(ref errorPtr, true);
					break;
				case ByteCode.RegisterContinue:
					instructionPtr = RegisterLoop(ref errorPtr, false);
					break;
				case ByteCode.RegisterTailReturn:
					errorPtr = instructionPtr + 1;
					instructionPtr = ExecRet(instructionPtr, ref errorPtr);
					break;
				default:
					errorPtr = instructionPtr + 1;
					RegisterStart(frame.Function.Register);
					instructionPtr = RegisterLoop(ref errorPtr, false);
					break;
			}

			if (instructionPtr < 0 && instructionPtr > YIELD_SPECIAL_TRAP)
				goto return_to_native_code;

			goto frame_changed;

		trap:

			if (instructionPtr == ERROR_TRAP)
				return default(LuaValue);

			if (instructionPtr == RESULTS_TRAP)
			{
				instructionPtr = UseResults(ref errorPtr);
				goto frame_changed;
			}

			LuaValue yieldRequest = m_ValueStack.Pop().ToScalar();

			// A coroutine can always yield to the script that resumed it, but that script may be unable to wait.
			if (m_CanYield && !(ResumerCannotWait && yieldRequest.ToDynValue().YieldRequest.Awaited != null))
				return yieldRequest;

			ScriptRuntimeException cannotYield = yieldRequest.ToDynValue().YieldRequest.Awaited != null
				? (m_CanYield ? ScriptRuntimeException.CannotWaitResumed() : ScriptRuntimeException.CannotWait(this.State == CoroutineState.Main))
				: this.State == CoroutineState.Main
				? ScriptRuntimeException.CannotYieldMain() : ScriptRuntimeException.CannotYield();

			// Lua raises it in coroutine.yield, a C function, without a position.
			cannotYield.DoNotDecorateMessage = m_Script.Options.UseLuaErrorLocations;
			errorPtr = YIELD_SPECIAL_TRAP;
			Raise(cannotYield);
			return default(LuaValue);

		return_to_native_code:
			return m_ValueStack.Pop();
		}

		// Runs the code at instructionPtr and handles its errors. It returns the result as a VM value, so a
		// typed call from C# reads it without a DynValue (Processor_HostCall.cs).
		private LuaValue Processing_LoopValue(int instructionPtr)
		{
			InterpreterException ex;

			repeat_execution:

			try
			{
				// A pending C# frame on top (after a resume, or after an error handler of the call it
				// waited for) takes the value on top of the stack as its result first.
				if (m_ReturnToPending)
				{
					m_ReturnToPending = false;
					EnterTopChunk(); // for the position of an error: the loop has not begun

					if (m_AwaitRequest == null)
					{
						ReturnToPendingFrames();
					}
					else
					{
						// The coroutine waited for C# work (Coroutine_ResumeValue): its result is the result of
						// the call that waited, and its exception an error of that call, raised in this try block.
						DynValue awaited = TakeAwaited();

						// coroutine.resume of a coroutine that waits once more
						if (awaited.Type == DataType.YieldRequest)
							return awaited.ToLuaValue();

						PushFromHost(awaited);

						if (PendingFrameOnTop())
							ReturnToPendingFrames();
					}
				}

				int address = instructionPtr;

				// An error before the first instruction of a function has the position of the function.
				if (address >= ByteCode.RegisterReturns)
					instructionPtr = address + 1;

				if (m_Debug.LibraryWork >= INTERRUPT_INTERVAL)
				{
					EnterTopChunk(); // the same
					LibraryWork(0);
				}

				if (address < 0)
					return m_ValueStack.Pop();

				Closure called = m_ExecutionStack.Count > 0 ? m_ExecutionStack.Peek().Function : null;

				if (called != null)
					EnterChunk(called);
				else
					EnterTopChunk();

				// Straight into the function, without ExecuteInstructions around it: nearly every call from C#.
				if (address >= ByteCode.RegisterReturns)
				{
					RegisterStart(called.Register);
					address = RegisterLoop(ref instructionPtr, false);
				}
				else if (address == ByteCode.RegisterResume)
				{
					address = RegisterLoop(ref instructionPtr, true);
				}

				if (address < 0 && address > YIELD_SPECIAL_TRAP)
				{
					// Without a copy in between: every call from C# ends here.
					if (m_RaisedError == null && m_Debug.StoppedAt < 0)
						return m_ValueStack.Pop();

					m_ValueStack.Pop();
				}
				else
				{
					LuaValue result = ExecuteInstructions(address, ref instructionPtr);

					if (m_RaisedError == null && m_Debug.StoppedAt < 0)
						return result;
				}

				// A C# function that caught the stop came last, or asks to wait.
				if (m_Debug.StoppedAt >= 0)
				{
					m_RaisedError = null;
					throw Stop(m_Debug.StoppedAt);
				}

				ex = TakeRaisedError();
			}
			catch (InterpreterException thrown)
			{
				ex = thrown;
			}
#if ENABLE_IL2CPP && !UNITY_6000_0_OR_NEWER
			// This il2cpp raises an exception anew where a filter says no, and its stack trace begins there, without the C#
			// method that threw. A captured trace outlasts the filters of the callers. Here a filter runs no earlier than this block.
			catch (Exception thrown)
			{
				bool captured = thrown.Data.Contains(InterpreterException.ScriptStackKey); // by an inner loop
				ShowClrException(thrown, instructionPtr);

				if (!captured)
					ExceptionDispatchInfo.Capture(thrown).Throw();

				throw;
			}
#else
			catch (Exception thrown) when (ShowClrException(thrown, instructionPtr))
			{
				throw; // not reached: the filter only looks
			}
#endif

			bool isNew = ex.CallStack == null; // not from a nested loop, which has shown it to the debugger
			FillDebugData(ex, instructionPtr);

			// Script error handlers (pcall, xpcall) see runtime errors and compile errors raised while
			// running (require of a broken module), as in Lua; an interrupt passes them by.
			if (ex is ScriptRuntimeException || ex is SyntaxErrorException)
			{
				AttachedDebugger attached = m_Debug.ActiveDebugger;

				if (attached != null && isNew && ex is ScriptRuntimeException
					&& m_RunningChunk.IsAddress(ex.Address)
					&& attached.Debugger.SignalRuntimeException((ScriptRuntimeException)ex))
				{
					BreakInDebugger(attached, ex.Address);
				}

				if (!RunMessageHandlers(ex, GetCurrentSourceRef(ex.Address)))
					KeepStack(ex, ex.Address);

				while (m_ExecutionStack.Count > 0)
				{
					if (m_PendingCloseCount > 0)
						ex = CloseForError(ex);

					// Each frame takes its function and arguments with it (a pending C# frame has none
					// left), so the value stack ends where the handling frame's result goes.
					CallStackItem csi = PopToBasePointer();
					m_ValueStack.RemoveLast(csi.ArgCount + 1);

					if (csi.ErrorHandler != null)
					{
						instructionPtr = csi.ReturnAddress;
						EnterTopChunk();
						m_Kept = default(KeptStack);

						// A handler of a memory error runs on a reserve (BeginRecovery), which goes back to the length before it.
						if (m_Script.MemoryLimit != 0 && !m_Debug.Recovering)
							ShrinkStacksAfterError();

						var cbargs = new DynValue[] { m_Script.ChargeErrorValue(ex.ErrorValue) };

						var context = new ScriptExecutionContext(this, csi.ErrorHandler, GetCurrentSourceRef(instructionPtr));
						DynValue handled = csi.ErrorHandler.Invoke(context, cbargs);

						// A handler that asks to wait or to yield, or whose tail call fails: an error of its own, for the next handler.
						ScriptRuntimeException refused = FinishRequest(context, ref handled);

						if (refused != null)
						{
							ex = refused;
							FillDebugData(ex, instructionPtr);
							KeepStack(ex, ex.Address);
							continue;
						}

						PushFromHost(handled);

						// The handled frame returned into a pending C# frame: that frame returns next,
						// inside the try block, so its own handlers see errors of its continuation.
						m_ReturnToPending = csi.Handlers.ReturnsToPending;

						goto repeat_execution;
					}
					else if ((csi.Flags & CallStackItemFlags.EntryPoint) != 0)
					{
						break;
					}
				}

				if (ex.ErrorObject != null)
					DescribeErrorObject(ex);
			}
			else
			{
				KeepStack(ex, ex.Address);
			}

			// The code above runs after the catch block, not inside it. A throw inside it starts a nested
			// dispatch while the frames it would unwind are still on the stack; through N nested loops (C#
			// callbacks that call back into Lua) CoreCLR then spends O(N^2) unwinding, minutes for a few
			// thousand levels. Capture the stack trace once, at the innermost loop: capturing it again at every
			// level copies a trace that grows with the depth, which is O(N^2) as well.
			ex.Rethrow();

			if (ex.DispatchInfo == null)
				ex.DispatchInfo = ExceptionDispatchInfo.Capture(ex);

			m_Debug.LibraryWork += 1000; // an exception again, see FillDebugData
			ex.DispatchInfo.Throw();
			return default(LuaValue);
		}

		// Message handlers (xpcall) of the frames this error unwinds: down to the frame that
		// handles it or to this loop's entry point, not past them. True when there is a frame that handles it.
		private bool RunMessageHandlers(InterpreterException ex, SourceRef location)
		{
			for (int i = 0; i < m_ExecutionStack.Count; i++)
			{
				// Copies, not a ref: the message handler runs script code, which can move the frames.
				CallStackItemHandlers handlers = m_ExecutionStack.Peek(i).Handlers;
				CallStackItemFlags flags = m_ExecutionStack.Peek(i).Flags;

				if (handlers != null && handlers.ErrorHandlerBeforeUnwind != null)
					ex.SetErrorValue(PerformMessageDecorationBeforeUnwind(handlers.ErrorHandlerBeforeUnwind, ex.ErrorValue, location, ex.Kind == ScriptErrorKind.Memory));

				if (handlers != null && handlers.ErrorHandler != null)
					return true;

				if ((flags & CallStackItemFlags.EntryPoint) != 0)
					break;
			}

			return false;
		}

		// Instructions between two calls of ScriptOptions.InterruptHandler (QuickJS polls as often).
		const int INTERRUPT_INTERVAL = 10000;

		/// <summary>
		/// The slow path of the instruction loop, before an instruction runs.
		/// True when the coroutine yields here because it ran <see cref="AutoYieldCounter"/> instructions.
		/// </summary>
		private bool ExecutionCheckpoint()
		{
			DebugContext debug = m_Debug;
			debug.Rearm(1);

			if (debug.StoppedAt >= 0)
				throw Stop(debug.StoppedAt);

			if (debug.AfterTrap)
			{
				debug.AfterTrap = false;

				if (debug.Executed < debug.NextInterruptCheck && !debug.TrapsStale && debug.AutoYielding == 0 && debug.Watcher == null)
				{
					debug.Listened = false;
					debug.Rearm((int)(debug.NextInterruptCheck - debug.Executed));
					return false;
				}
			}

			if (debug.LibraryWork >= INTERRUPT_INTERVAL)
				LibraryWork(0);

			// The objects that calls of register code have left: a script that never returns to C# lets go of them here.
			if (m_RegisterTop > m_ValueStack.Count)
				ClearRegisters();

			bool interval = debug.Executed >= debug.NextInterruptCheck;

			if (interval)
			{
				debug.NextInterruptCheck = debug.Executed + INTERRUPT_INTERVAL;

				if (m_RegisterTop != 0)
				{
					ForgetDeadLocals(LET_GO_LEVELS);
					ForgetDeadTemporaries();
				}

				AskToStop(debug.Executed, debug);
			}
			else if (debug.AskSoon)
			{
				AskToStop(LastCount(debug), debug);
			}

			if (debug.Profiler != null && debug.Executed >= debug.Profiler.Due)
				debug.Profiler.Look(this, debug.Executed);

			if (debug.TrapsStale)
				ApplyTraps();

			AttachedDebugger attached = debug.ActiveDebugger;
			debug.Listened = false;

			// One that rests asks here whether a breakpoint or a pause has come; one that looks, now and then, whether
			// the last breakpoint has gone.
			if (attached != null && (interval || !attached.Watching))
				LookOrRest(attached);

			// Breakpoints that were set during a stop.
			if (debug.TrapsStale)
				ApplyTraps();

			// Also after a stop whose answer was to run, with no breakpoint left.
			if ((attached == null || !attached.Watching) && debug.AutoYielding == 0)
			{
				debug.Rearm((int)(debug.NextInterruptCheck - debug.Executed));
				debug.ArmProfiler();
			}

			if (m_AutoYields && m_CanYield && ++m_AutoYieldExecuted > AutoYieldCounter)
			{
				m_SavedInstructionPtr = ByteCode.RegisterContinue;
				return true;
			}

			return false;
		}

		static bool s_CallHadMore, s_LoadHadMore;

		// While the first script of a process runs, .NET and Mono compile the loop and the parser: 0.1 to 0.2 s that are not the
		// script's. So the first call of a process that comes to its time limit gets it once more, and so does the first load.
		private bool IsOver(ref long deadline, ref bool hadMore)
		{
			if (deadline == 0 || Stopwatch.GetTimestamp() < deadline)
				return false;

			if (hadMore)
				return true;

			hadMore = true;
			deadline = DeadlineFromNow(m_Debug.TimeLimitMs);
			return false;
		}

		// The time limit first: a handler that the host set for something else does not end it.
		private bool MustStop(long executed)
		{
			if (IsOver(ref m_Debug.Deadline, ref s_CallHadMore))
				return true;

			Func<long, bool> handler = m_Script.Options.InterruptHandler;

			return handler != null && handler(executed);
		}

		/// <summary>
		/// The exception for a stop of the interrupt handler or the time limit. A stop holds until the host's outermost call returns: a C#
		/// function in between can catch the exception, then the next instruction, library step or call throws it again.
		/// </summary>
		private ScriptInterruptedException Stop(long executed)
		{
			// Outside of any call (a load by the host) nothing goes on after it.
			if (m_Debug.EntryDepth > 0)
			{
				m_Debug.StoppedAt = executed;
				m_Debug.LibraryWork = INTERRUPT_INTERVAL;
				m_Debug.Rearm(0);
			}

			return new ScriptInterruptedException(executed);
		}

		private void AskToStop(long executed, DebugContext debug)
		{
			debug.AskSoon = false;

			if (MustStop(executed))
				throw Stop(executed);
		}

		// Milliseconds after which C# functions have taken so long that the interrupt handler is asked, and the most calls
		// between two looks at the clock: Environment.TickCount takes 8 ns on .NET, a call of a C# function 60 to 200.
		const int LONG_CALLS = 10, MAX_CALLS_PER_CLOCK = 4;

		/// <summary>
		/// The time that a script spends in C# functions is not in its instructions: ten calls of a function that takes 100 ms
		/// are 50 of them. So after each such call, or after every fourth while they are fast, the clock says whether the
		/// interrupt handler has to be asked before its next turn. It gets the count of its last turn again, so that a
		/// budget of instructions stops a script at the same instruction on every machine.
		/// </summary>
		private void LookAtClock()
		{
			DebugContext debug = m_Debug;

			if (m_Script.Options.InterruptHandler == null && debug.Deadline == 0)
			{
				debug.CallsUntilClock = 100;
				return;
			}

			int now = Environment.TickCount;
			bool isLong = unchecked(now - debug.Clock) >= LONG_CALLS;
			debug.Clock = now;
			debug.CallsPerClock = isLong ? 1 : Math.Min(2 * debug.CallsPerClock, MAX_CALLS_PER_CLOCK);
			debug.CallsUntilClock = debug.CallsPerClock;

			// Before the next instruction, where the handler can call Lua.
			if (isLong)
			{
				debug.AskSoon = true;
				debug.Rearm(1);
			}
		}

		/// <summary>
		/// For a C# function that another C# function called, as a comparer that table.sort gets. The next instruction can be
		/// 100,000 comparisons away, and nothing holds the stack here: the handler is asked at once.
		/// </summary>
		internal void CountClrCall()
		{
			if (--m_Debug.CallsUntilClock > 0)
				return;

			LookAtClock();

			if (m_Debug.AskSoon)
				LibraryWork(0);
		}

		/// <summary>
		/// The count that the interrupt handler got at its last turn, 1 before the first.
		/// </summary>
		private static long LastCount(DebugContext debug)
		{
			return debug.NextInterruptCheck - INTERRUPT_INTERVAL;
		}

		/// <summary>
		/// Called by library loops that can run long inside one instruction (string.gsub over a long
		/// subject, table.sort, table.concat, string.rep) with the steps they did: every INTERRUPT_INTERVAL
		/// steps the interrupt handler runs, as between instructions, so a time limit or a cancellation
		/// stops them too. The steps do not add to the instruction count the handler gets, which stays
		/// deterministic.
		/// </summary>
		internal void LibraryWork(int units)
		{
			DebugContext debug = m_Debug;

			bool isDue = (debug.LibraryWork += units) >= INTERRUPT_INTERVAL;

			if (!isDue && !debug.AskSoon)
				return;

			if (debug.StoppedAt >= 0)
			{
				// The C# __close functions of what a stopped script leaves run to their end.
				if (m_Script.Stopping != null)
					return;

				throw Stop(debug.StoppedAt);
			}

			if (isDue)
				debug.LibraryWork = 0;

			LuaValue[] items = m_ValueStack.Items;
			AskToStop(isDue ? debug.Executed + debug.Armed - debug.Countdown : LastCount(debug), debug);

			// The handler can call Lua, and the stack moves when it grows. The instruction that runs may hold the array
			// or a ref into it.
			if (m_ValueStack.Items != items)
				m_ValueStack.MoveBack(items);
		}

		internal void AddLibraryWork(int units)
		{
			m_Debug.LibraryWork += units;
		}

		/// <summary>
		/// Counts <paramref name="steps"/> steps of a memory measurement as instructions, so that an instruction limit
		/// stops a script that causes one after the other. The interrupt handler waits for the next look at it: it can
		/// call Lua, and register code measures in the middle of an instruction.
		/// </summary>
		internal void CountMeasurement(int steps)
		{
			m_Debug.Executed += steps;

			if ((m_Debug.LibraryWork += steps) >= INTERRUPT_INTERVAL)
				m_Debug.Rearm(1);
		}

		/// <summary>
		/// Stops the script when its time is over, without the interrupt handler, which can call Lua.
		/// </summary>
		internal void CheckTime()
		{
			if (m_Debug.EntryDepth > 0 && IsOver(ref m_Debug.Deadline, ref s_CallHadMore))
				throw Stop(LastCount(m_Debug));
		}

		/// <summary>
		/// Reports an operation that goes over a string once: a step for 16 characters. Without it a script
		/// could copy a string of a million characters 10,000 times, seconds of work, between two looks at the
		/// interrupt handler.
		/// </summary>
		internal void StringWork(int length)
		{
			if (length < 1024)
				return;

			// Longer than a CLR string can be ('..' of two long strings): not an OutOfMemoryException.
			if (length > CoreLib.StringModule.MaxStringLength)
				throw new ScriptRuntimeException("string length overflow");

			LibraryWork(length >> 4);
		}

		/// <summary>
		/// Counts the values of a list that an instruction copies, '...' or the results of a call: a step for four, as for the
		/// arguments of a call. One value costs nothing.
		/// </summary>
		private void ListWork(ref LuaValue v)
		{
			if (v.Type == DataType.Tuple)
			{
				int count = ListLength(ref v);

				if (count >= 64)
					LibraryWork(count >> 2);
			}
		}

		/// <summary>
		/// Whether a call from the host runs.
		/// </summary>
		internal bool IsInCall
		{
			get { return m_Debug.EntryDepth > 0; }
		}

		/// <summary>
		/// <see cref="LibraryWork"/> for what a host can also call while no script runs, JSON and the check of a dump:
		/// the limits of the last call do not apply to that.
		/// </summary>
		internal void WorkInCall(int units)
		{
			if (m_Debug.EntryDepth > 0)
				LibraryWork(units);
		}

		/// <summary>
		/// Starts the clock for a load that no script asked for: compiling a stranger's text has a time limit of its own.
		/// </summary>
		internal void BeginLoad()
		{
			if (m_Debug.EntryDepth == 0)
			{
				m_Debug.LoadWork = 0;
				m_Debug.LoadDeadline = DeadlineFromNow();
			}
		}

		private long DeadlineFromNow()
		{
			return DeadlineFromNow(m_Debug.TimeLimitMs = m_Script.TimeLimitMs); // read once: another thread may set it
		}

		private static long DeadlineFromNow(int limit)
		{
			return limit == 0 ? 0 : Stopwatch.GetTimestamp() + Stopwatch.Frequency * limit / 1000;
		}

		/// <summary>
		/// Counts <paramref name="steps"/> steps of the compiler as instructions, inside a call from the host. Outside one
		/// only the time limit looks at them.
		/// </summary>
		internal void CountLoadWork(int steps)
		{
			if (m_Debug.EntryDepth > 0)
			{
				m_Debug.Executed += steps;
				LibraryWork(steps);
			}
			else if (m_Debug.LoadDeadline != 0 && (m_Debug.LoadWork += steps) >= INTERRUPT_INTERVAL)
			{
				m_Debug.LoadWork = 0;

				if (IsOver(ref m_Debug.LoadDeadline, ref s_LoadHadMore))
					throw new ScriptInterruptedException(0);
			}
		}

		/// <summary>
		/// <see cref="StringWork(int)"/> for a comparison of two strings.
		/// </summary>
		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
		private void CompareWork(string a, string b)
		{
			// The string of a value can be null (DynValue.NewString).
			if (a != null && a.Length >= 1024 && b != null && b.Length >= 1024)
				StringWork(Math.Min(a.Length, b.Length));
		}

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
		private bool StringEquals(string a, string b)
		{
			if (ReferenceEquals(a, b))
				return true;

			CompareWork(a, b);
			return a == b;
		}

		/// <summary>
		/// Counts the long strings among the top <paramref name="count"/> values, the arguments of a C# function: most
		/// functions over a string go over it once. Not only the first: math.max(1, s) reads a number.
		/// </summary>
		private void ArgumentWork(int count)
		{
			LuaValue[] items = m_ValueStack.Items;
			int end = m_ValueStack.Count;

			for (int k = end - count; k < end; k++)
			{
				string s = items[k].Object as string;

				if (s != null && s.Length >= 1024)
					StringWork(s.Length);
			}
		}

		private void StringWork(ref LuaValue value)
		{
			string s = value.Object as string;

			if (s != null)
				StringWork(s.Length);
		}

		/// <summary>
		/// Counts a string of <paramref name="length"/> characters that the VM is about to make, for the memory limit
		/// and as work.
		/// </summary>
		private void NewString(int length)
		{
			m_Script.Charge(MemoryMeter.StringBytes(length));
			StringWork(length);
		}

		/// <summary>
		/// Under a memory limit: gives the stacks room for a message handler or a __close, which an error for the lack of memory
		/// can leave full. It is not counted, comes back with <see cref="EndRecovery"/>, and there is one at a time for the whole
		/// Script, so a script cannot collect it. False when there is none to give.
		/// </summary>
		private bool BeginRecovery()
		{
			if (m_Script.MemoryLimit == 0 || m_Debug.Recovering)
				return false;

			m_Debug.Recovering = true;
			m_ValueStack.BeginReserve(HANDLER_VALUE_RESERVE);
			m_ExecutionStack.BeginReserve(HANDLER_FRAME_RESERVE);
			return true;
		}

		private void EndRecovery()
		{
			m_ValueStack.EndReserve();
			m_ExecutionStack.EndReserve();
			m_Debug.Recovering = false;
		}

		/// <summary>
		/// Calls a message handler with an error value and returns the error value it gives, its first result.
		/// <paramref name="sourceRef"/> is where the error was raised, which is the location of the frame below
		/// the handler unless that frame is a C# function's. When the handler runs out of memory, <paramref name="keepsError"/>
		/// says whether the result is <paramref name="errorValue"/>, or "not enough memory" as in Lua.
		/// </summary>
		internal DynValue PerformMessageDecorationBeforeUnwind(DynValue messageHandler, DynValue errorValue, SourceRef sourceRef, bool keepsError)
		{
			if (sourceRef == null || (m_ExecutionStack.Count > 0 && m_ExecutionStack.Peek().ClrFunction != null))
				sourceRef = s_HostCallLocation;

			// The handler runs on top of the frames of the error. When the error is a stack overflow there is
			// no room left for it, so it gets some of its own, as in Lua (LUAI_MAXSTACK + 200 in ldo.c).
			int valueLimit = m_ValueStack.Limit, frameLimit = m_ExecutionStack.Limit;
			m_ValueStack.Limit = valueLimit + HANDLER_VALUE_RESERVE;
			m_ExecutionStack.Limit = frameLimit + HANDLER_FRAME_RESERVE;
			bool recovers = BeginRecovery();

			try
			{
				DynValue ret;

				if (messageHandler.Type == DataType.Function)
				{
					ret = this.Call(messageHandler, new DynValue[] { errorValue }, sourceRef);
				}
				else if (messageHandler.Type == DataType.ClrFunction)
				{
					// Call, not Callback.Invoke: tostring as the handler returns a tail call to __tostring.
					ret = new ScriptExecutionContext(this, messageHandler.Callback, sourceRef).Call(messageHandler, errorValue);
				}
				else
				{
					throw new ScriptRuntimeException("error handler not set to a function");
				}

				ret = ret.ToScalar();
				return ret.Type == DataType.Void ? DynValue.Nil : ret;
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
				// Lua 5.2's LUA_ERRERR: the message handler raised an error itself. LUA_ERRMEM goes through as it is.
				if (ex.Kind != ScriptErrorKind.Memory)
					return DynValue.NewString("error in error handling");

				return keepsError ? errorValue : ex.ErrorValue;
			}
#if ENABLE_IL2CPP && !UNITY_6000_0_OR_NEWER
			catch (Exception thrown) // no loop is outside that would capture it
			{
				ExceptionDispatchInfo.Capture(thrown).Throw();
				throw;
			}
#endif
			finally
			{
				if (recovers)
					EndRecovery();

				// Those of a handler that this one runs inside, or the usual ones.
				m_ValueStack.Limit = valueLimit;
				m_ExecutionStack.Limit = frameLimit;
			}
		}

		/// <summary>
		/// `{operand}` for what is no string and no float.
		/// </summary>
		private int ExecToStr(ref LuaValue operand, int resume)
		{
			LuaValue value = operand;
			DynValue toString = GetMetamethod(value, "__tostring");

			if (toString == null || toString.IsNil())
			{
				string printed = value.ToDynValue().ToPrintStringPlain(m_Script);
				NewString(printed.Length);
				m_ValueStack.PushObject(DataType.String, printed);
				return resume;
			}

			m_ValueStack.Push(toString.ToLuaValue());
			m_ValueStack.Push(value);
			return Internal_ExecCall(1, resume, metamethod: true);
		}

		/// <summary>
		/// The text of an interpolated string: the <paramref name="parts"/> values from <paramref name="first"/> on, joined.
		/// </summary>
		private void ExecJoinStr(int first, int parts, int register)
		{
			LuaValue[] items = m_ValueStack.Items;
			string[] texts = new string[parts];
			long length = 0;

			for (int k = 0; k < parts; k++)
			{
				texts[k] = RegisterText(ref items[first + k]) ?? items[first + k].ToScalar().CastToString();

				if (texts[k] == null)
					throw new ScriptRuntimeException("'__tostring' must return a string");

				length += texts[k].Length;
			}

			if (parts > 1 || items[first].Type != DataType.String) // `{s}` is s
				NewString((int)Math.Min(length, int.MaxValue));

			items[register].SetObject(DataType.String, parts > 1 ? CoreLib.StringLib.LongText.Concat(texts, length) : texts[0]);
		}

		private CallStackItem PopToBasePointer()
		{
			var csi = m_ExecutionStack.Pop();
			if (csi.BasePointer >= 0)
			{
				CloseUpvalues(csi.BasePointer);
				m_ValueStack.CropAtCount(csi.BasePointer);
			}
			else if (csi.BasePointer < -1)
			{
				// A pending C# frame. An error before the call it asked for had a frame, such as "attempt to
				// call a table value", leaves the function and arguments of that call here.
				m_ValueStack.CropAtCount(-2 - csi.BasePointer);
			}
			return csi;
		}

		/// <summary>
		/// Leaves the running script function: closes the upvalues of its locals and removes its frame,
		/// locals, temporaries, arguments and the function value. Returns the handlers of the frame.
		/// </summary>
		private CallStackItemHandlers PopScriptFrame(out int returnAddress)
		{
			ref CallStackItem csi = ref m_ExecutionStack.Peek();
			returnAddress = csi.ReturnAddress;
			int basePointer = csi.BasePointer;
			int argCount = csi.ArgCount;
			CallStackItemHandlers handlers = csi.Handlers;
			m_ExecutionStack.RemoveLast();

			if (m_OpenUpvalues != null)
				CloseUpvalues(basePointer);

			m_ValueStack.CropAtCount(basePointer - argCount - 1);
			return handlers;
		}

		static readonly DynValue[] s_NoArgs = new DynValue[0];

		/// <summary>
		/// The arguments of a call to a C# function, the top <paramref name="numargs"/> stack values, as
		/// DynValues (Internal_ExecCall expanded a last argument holding several values).
		/// </summary>
		private DynValue[] CreateArgsListForFunctionCall(int numargs)
		{
			if (numargs == 0) return s_NoArgs;

			int first = m_ValueStack.Count - numargs;
			DynValue[] values = new DynValue[numargs];

			for (int idx = 0; idx < numargs; idx++)
				values[idx] = m_ValueStack[first + idx].ToDynValue();

			return values;
		}

		/// <summary>
		/// The value a parameter takes from an argument: the first value of a tuple, and nil for no value
		/// (an argument f() where f returns nothing), since a parameter is a variable.
		/// </summary>
		private static LuaValue ParameterValue(LuaValue argument)
		{
			LuaValue v = argument.ToScalar();
			return v.Type == DataType.Void ? LuaValue.Nil : v;
		}

		/// <summary>
		/// Calls the function below the top <paramref name="argsCount"/> values. A Lua function gets a frame
		/// and the returned address is its entry point; a C# function runs here. <paramref name="metamethod"/>
		/// counts the call against the nesting limit and adjusts its result to one value;
		/// <paramref name="call"/> is the address of the call instruction, NO_CALL for a call that is not one of the script's;
		/// <paramref name="returnsToPending"/> says that the frame below is a pending C# frame that takes the
		/// result (see <see cref="ClrCallWithHandlersReturned"/>).
		/// </summary>
		private int Internal_ExecCall(int argsCount, int instructionPtr, CallbackFunction handler = null,
			CallbackFunction continuation = null, bool thisCall = false, int call = NO_CALL, DynValue unwindHandler = null,
			bool metamethod = false, bool returnsToPending = false)
		{
			// A last argument holding several values (a call's results, '...') passes them all, and a call
			// that returned nothing passes none: the callee gets one value per stack slot.
			if (argsCount > 0)
			{
				DataType lastType = m_ValueStack.Peek().Type;

				if (lastType == DataType.Tuple || lastType == DataType.Void)
					argsCount = ExpandLastArgument(argsCount);
			}

			// Every callee goes over its arguments.
			if (argsCount >= 64)
				LibraryWork(argsCount >> 2);

			LuaValue fn = m_ValueStack.Peek(argsCount);
			CallStackItemFlags flags = (thisCall ? CallStackItemFlags.MethodCall : CallStackItemFlags.None);

			// Lua raises "C stack overflow" when metamethod calls nest LUAI_MAXCCALLS (200) deep: an __index
			// function that indexes its own table recursed until then, here it ran without end, since the
			// tail call optimisation below kept the stacks from growing.
			int cCalls = m_ExecutionStack.Count > 0 ? m_ExecutionStack.Peek().CCalls : 0;

			if (metamethod && ++cCalls >= MAX_NATIVE_NESTING)
				throw new ScriptRuntimeException("C stack overflow");

			// if TCO threshold reached
			if ((m_ExecutionStack.Count > this.m_Script.Options.TailCallOptimizationThreshold && m_ExecutionStack.Count > 1)
				|| (m_ValueStack.Count > this.m_Script.Options.TailCallOptimizationThreshold && m_ValueStack.Count > 1))
			{
				// if the current stack item has no "odd" things pending and neither has the new coming one..
				// A call of anything but a function keeps the frame for its error.
				if ((fn.Type == DataType.Function || fn.Type == DataType.ClrFunction)
					&& continuation == null && unwindHandler == null && handler == null && IsTailCall(instructionPtr))
				{
					ScalarizeArguments(argsCount);
					instructionPtr = PerformTCO(argsCount);
					flags |= CallStackItemFlags.TailCall;
				}
			}

			if (fn.Type == DataType.ClrFunction)
			{
				CallbackFunction callback = (CallbackFunction)fn.Object;
				CallStackItemHandlers handlers = CallStackItemHandlers.Create(continuation, handler, unwindHandler, metamethod, returnsToPending);

				if (callback.BuiltinId >= BuiltinProtectedCall && handlers == null)
				{
					bool withMessageHandler = callback.BuiltinId == BuiltinProtectedCallWithMessageHandler;
					int next = ProtectedCallOfLuaFunction(argsCount, instructionPtr, cCalls, withMessageHandler);

					if (next < 0 && call != NO_CALL)
						next = ProtectedCallOfClrFunction(callback, argsCount, instructionPtr, cCalls, withMessageHandler, flags);

					if (next != NOT_FUSED)
						return next;
				}
				else if (callback.BuiltinId != 0 && handlers == null)
				{
					if (callback.BuiltinId < BuiltinNext)
					{
						// Lua 5.5 has integers where the fast calls of Lua 5.2 give floats (Processor_Integers.cs).
						if (m_Lua55 && callback.BuiltinId < BuiltinType ? TryFastCall55(callback.BuiltinId, argsCount) : TryFastCall(callback.BuiltinId, argsCount))
							return instructionPtr;
					}
				}

				ArgumentWork(argsCount);

				DynValue[] args = callback.ReadsArgumentsInPlace ? null : CreateArgsListForFunctionCall(argsCount);

				// instructionPtr - 1: instructionPtr already points to the next instruction at this moment
				// but we need the current instruction here
				SourceRef sref = CallSource(instructionPtr);

				int depth = m_ExecutionStack.Count;
				ref CallStackItem frame = ref m_ExecutionStack.Push();
				frame.ClrFunction = callback;
				frame.ReturnAddress = instructionPtr;
				frame.CallingSourceRef = sref;
				frame.BasePointer = -1;
				frame.ArgCount = argsCount;

				if (WriteBarrier.IsFree || handlers != null)
					frame.Handlers = handlers;

				frame.Flags = flags;
				frame.CCalls = cCalls;

				if (handler != null)
					CountNativeCall(ref frame);

				ScriptExecutionContext ctx = CallContext(depth, callback, sref);
				int top = m_ValueStack.Count;
				var ret = m_Debug.Profiler != null && --callback.ProfilerSkip < 0
					? InvokeTimed(callback, ctx, args, args == null ? CallArguments(depth) : null, m_ValueStack.Count - argsCount, argsCount, thisCall)
					: args == null
					? callback.InvokeOnStack(ctx, CallArguments(depth), m_ValueStack, m_ValueStack.Count - argsCount, argsCount, thisCall)
					: callback.InvokeFromProcessor(ctx, args, thisCall);

				if (--m_Debug.CallsUntilClock <= 0)
					LookAtClock();

				// One plain result, which nearly every library function gives. ClrCallReturned does the same for it, and the rest.
				if (ReferenceEquals(ret, ScriptExecutionContext.ResultInContext) && IsOneResult(CallResult.Type)
					&& handlers == null && m_ValueStack.Count == top && m_Script.MemoryLimit == 0)
				{
					if (CallResult.Type == DataType.String)
						StringWork(ref CallResult);

					m_ValueStack.RemoveLast(argsCount + 1);
					m_ValueStack.PushCopy(ref CallResult);
					CallResult.SetNil();
					m_ExecutionStack.RemoveLast();
					return instructionPtr;
				}

				return ClrCallReturned(callback, ctx, ret, top, argsCount, instructionPtr, call, handlers);
			}
			else if (fn.Type == DataType.Function)
			{
				Closure closure = (Closure)fn.Object;

				if (closure.OwnerScript != m_Script)
					throw FunctionOfAnotherScript();

				ref CallStackItem frame = ref m_ExecutionStack.Push();
				frame.BasePointer = m_ValueStack.Count;
				frame.ArgCount = argsCount;
				frame.ReturnAddress = instructionPtr;
				frame.Function = closure;
				frame.Handlers = CallStackItemHandlers.Create(continuation, handler, unwindHandler, metamethod, returnsToPending);
				frame.Flags = flags;
				frame.CCalls = cCalls;

				if (handler != null)
					CountNativeCall(ref frame);

				return closure.EntryPointByteCodeLocation;
			}

			// fallback to __call metamethod
			var m = GetMetamethod(fn, "__call", MetaCall);

			if (m != null && !m.IsNil() && LeadsToFunction(m))
			{
				LuaValue[] tmp = new LuaValue[argsCount + 1];
				for (int i = 0; i < argsCount + 1; i++)
					tmp[i] = m_ValueStack.Pop();

				m_ValueStack.Push(m);

				for (int i = argsCount; i >= 0; i--)
					m_ValueStack.Push(tmp[i]);

				return Internal_ExecCall(argsCount + 1, instructionPtr, handler, continuation, false, NO_CALL, unwindHandler, metamethod, returnsToPending);
			}

			// f()(): the function is the first value f returned, nil when it returned none.
			if (fn.Type == DataType.Tuple || fn.Type == DataType.Void)
			{
				m_ValueStack.Peek(argsCount).Set(ParameterValue(fn));
				return Internal_ExecCall(argsCount, instructionPtr, handler, continuation, thisCall, call, unwindHandler, metamethod, returnsToPending);
			}

			if (call == NO_CALL)
			{
				ScriptRuntimeException error = (metamethod ? MetamethodIsNoFunction(fn.Type, instructionPtr) : null)
					?? ScriptRuntimeException.AttemptToCallNonFunc(fn.Type);
				throw metamethod ? error : error.WithoutLuaPosition(); // a C# function asked for the call
			}

			return Raise(NamedTypeError("call", fn.Type, argsCount, TypeName(ref fn)) ?? ScriptRuntimeException.AttemptToCallNonFunc(fn.Type));
		}

		/// <summary>
		/// Counts the string, the list, the function or the userdata that <paramref name="callback"/> returned
		/// (<see cref="Script.MemoryLimit"/>), while its arguments are still the top <paramref name="argsCount"/> values.
		/// A library function has counted the strings it wrote to the value stack (LibraryResults.Results).
		/// </summary>
		private void ChargeResult(CallbackFunction callback, LuaValue result, int argsCount)
		{
			if (result.Type == DataType.String)
			{
				if (callback.MovesValues || (argsCount > 0 && ReferenceEquals(result.Object, m_ValueStack.Peek(argsCount - 1).Object)))
					return;

				m_Script.ChargeString((string)result.Object);
			}
			else if (result.Object is ValueStack)
				m_Script.Charge((long)MemoryMeter.ValueBytes * ValueStack.VarArgsCount(result.Number));
			else if (result.Type == DataType.Tuple)
			{
				DynValue[] values = result.TupleValue.Tuple;
				m_Script.Charge((long)MemoryMeter.TupleItemBytes * values.Length);

				foreach (DynValue v in values)
				{
					if (v.Type == DataType.String && !callback.MovesValues)
						m_Script.ChargeString(v.String);
					else if (v.Type == DataType.ClrFunction || v.Type == DataType.UserData)
						m_Script.Charge(MemoryMeter.ObjectBytes(v.Type, v.ToLuaValue().Object));
				}
			}
			else if (result.Type == DataType.ClrFunction || result.Type == DataType.UserData)
				m_Script.Charge(MemoryMeter.ObjectBytes(result.Type, result.Object));
		}

		/// <summary>
		/// Whether a __call metamethod is a function, or a value whose own __call leads to one. If not, the error
		/// is about the value that the script calls.
		/// </summary>
		private bool LeadsToFunction(DynValue metamethod)
		{
			for (int i = 0; i < MaxIndexLoop && metamethod != null; i++)
			{
				if (metamethod.Type == DataType.Function || metamethod.Type == DataType.ClrFunction)
					return true;

				metamethod = GetMetamethod(metamethod, "__call");
			}

			return false;
		}

		// The handlers of the frame that xpcall last protected on this processor, and the message handler
		// (a Closure or a CallbackFunction) they carry: a script that passes the same handler again, as a
		// loop does, gets the same object.
		object m_MessageHandler;
		CallStackItemHandlers m_MessageHandlerHandlers;

		/// <summary>
		/// pcall(f, ...) or, with <paramref name="messageHandler"/>, xpcall(f, msgh, ...) with a Lua function
		/// f: the top <paramref name="argsCount"/> values, with pcall or xpcall below them. f takes that
		/// place on the value stack and gets the frame that the tail call request of the library's function
		/// would give it, with the same handlers (<see cref="CallStackItemHandlers.ProtectedCall"/>, or
		/// xpcall's with the message handler), so the call allocates no request, argument array, callbacks
		/// or handlers. Returns f's entry point, or NOT_FUSED with the stack unchanged when the first argument is
		/// not a Lua function (a C# function, a value with __call, nothing) or xpcall's second is not a
		/// function: the library's function handles those.
		/// </summary>
		private int ProtectedCallOfLuaFunction(int argsCount, int instructionPtr, int cCalls, bool messageHandler)
		{
			// The values in front of the arguments: f, and xpcall's message handler.
			int skip = messageHandler ? 2 : 1;

			if (argsCount < skip)
				return NOT_FUSED;

			LuaValue[] items = m_ValueStack.Items;
			int top = m_ValueStack.Count;
			int callee = top - argsCount;

			// The general call refuses a function of another script, inside the protected call.
			if (items[callee].Type != DataType.Function || ((Closure)items[callee].Object).OwnerScript != m_Script)
				return NOT_FUSED;

			CallStackItemHandlers handlers = CallStackItemHandlers.ProtectedCall;

			if (messageHandler)
			{
				DataType type = items[callee + 1].Type;

				if (type != DataType.Function && type != DataType.ClrFunction)
					return NOT_FUSED;

				if (!ReferenceEquals(items[callee + 1].Object, m_MessageHandler))
				{
					m_MessageHandlerHandlers = CallStackItemHandlers.ProtectedCallWithMessageHandler(items[callee + 1].ToDynValue());
					m_MessageHandler = items[callee + 1].Object;
				}

				handlers = m_MessageHandlerHandlers;
			}

			Closure closure = (Closure)items[callee].Object;
			items[callee - 1].Set(ref items[callee]);

			// Each argument is one value, as the library's function reads it (CallbackArguments.RawGet).
			for (int k = callee + skip; k < top; k++)
				items[k - skip].Set(ParameterValue(items[k]));

			m_ValueStack.RemoveLast(skip);

			ref CallStackItem frame = ref m_ExecutionStack.Push();
			frame.BasePointer = m_ValueStack.Count;
			frame.ArgCount = argsCount - skip;
			frame.ReturnAddress = instructionPtr;
			frame.Function = closure;

			if (WriteBarrier.IsFree || handlers != null)
				frame.Handlers = handlers;

			frame.Flags = CallStackItemFlags.None;
			frame.CCalls = cCalls;
			CountNativeCall(ref frame);
			return closure.EntryPointByteCodeLocation;
		}

		/// <summary>
		/// Counts a call that Lua makes from C (pcall's or xpcall's function, the chunk of dofile, require) against
		/// the same limit as the metamethods. Without it "local function f() return pcall(f) end" filled the
		/// stack, and then each of its 65,000 pcalls copied a result one value longer than the last. The new
		/// frame is on the stack, so that pcall catches the error, as in Lua.
		/// </summary>
		private void CountNativeCall(ref CallStackItem frame)
		{
			if (++frame.CCalls >= MAX_NATIVE_NESTING)
				throw new ScriptRuntimeException("C stack overflow").WithoutLuaPosition();
		}

		// The context for library functions that ProtectedCallOfClrFunction runs; null while one is running.
		ScriptExecutionContext m_ProtectedContext;

		/// <summary>
		/// pcall and xpcall of a C# function, as the library's pcall runs it, in the frame of pcall. The arguments are read
		/// where they are, the results go to the instruction after the call, and an error that a library function
		/// raises needs no C# exception. Returns NOT_FUSED with nothing changed when the first argument is something else,
		/// or xpcall's second is not a function.
		/// </summary>
		private int ProtectedCallOfClrFunction(CallbackFunction protector, int argsCount, int instructionPtr, int cCalls,
			bool withMessageHandler, CallStackItemFlags flags)
		{
			int skip = withMessageHandler ? 2 : 1;
			int callee = m_ValueStack.Count - argsCount;

			if (argsCount < skip || m_ValueStack[callee].Type != DataType.ClrFunction)
				return NOT_FUSED;

			DynValue messageHandler = null;

			if (withMessageHandler)
			{
				if (m_ValueStack[callee + 1].Type != DataType.Function && m_ValueStack[callee + 1].Type != DataType.ClrFunction)
					return NOT_FUSED;

				messageHandler = m_ValueStack[callee + 1].ToDynValue();
			}

			ArgumentWork(argsCount - skip);

			CallbackFunction callback = (CallbackFunction)m_ValueStack[callee].Object;
			SourceRef sref = CallSource(instructionPtr);
			int depth = m_ExecutionStack.Count;
			int top = m_ValueStack.Count;

			ref CallStackItem frame = ref m_ExecutionStack.Push();
			frame.ClrFunction = protector;
			frame.ReturnAddress = instructionPtr;
			frame.CallingSourceRef = sref;
			frame.BasePointer = -1;
			frame.ArgCount = argsCount;
			frame.Flags = flags;
			frame.CCalls = cCalls;

			// Each argument is one value, as the library's pcall reads it (CallbackArguments.RawGet).
			for (int k = callee + skip; k < top; k++)
			{
				if (!m_ValueStack[k].IsSingle)
					m_ValueStack[k].Set(ParameterValue(m_ValueStack[k]));
			}

			ScriptExecutionContext ctx = callback.ReusesContext ? m_ProtectedContext : null;

			if (ctx == null)
				ctx = new ScriptExecutionContext(this, callback, sref) { LentForProtectedCall = callback.ReusesContext };
			else
				ctx.Reuse(callback, sref);

			m_ProtectedContext = null;
			DynValue ret = null;
			LuaValue result = LuaValue.Nil;
			ScriptRuntimeException error = null;

			try
			{
				EnterNative();

				try
				{
					ret = m_Debug.Profiler != null && --callback.ProfilerSkip < 0
						? InvokeTimed(callback, ctx, callback.ReadsArgumentsInPlace ? null : CreateArgsListForFunctionCall(argsCount - skip), CallArguments(depth), callee + skip, argsCount - skip, false)
						: callback.ReadsArgumentsInPlace
						? callback.InvokeOnStack(ctx, CallArguments(depth), m_ValueStack, callee + skip, argsCount - skip, false)
						: callback.InvokeFromProcessor(ctx, CreateArgsListForFunctionCall(argsCount - skip), false);
				}
				finally
				{
					LeaveNative();
				}

				if (--m_Debug.CallsUntilClock <= 0)
					LookAtClock();

				if (ReferenceEquals(ret, ScriptExecutionContext.ErrorInContext))
					error = (ScriptRuntimeException)TakeRaisedError();
				else
				{
					bool inContext = ReferenceEquals(ret, ScriptExecutionContext.ResultInContext);
					result = inContext ? ctx.TakeResult() : ret.ToLuaValue();

					if (m_Script.MemoryLimit != 0)
						ChargeResult(callback, result, argsCount - skip);

					if (!inContext && ret.NeedsEntering)
						EnterResult(ref ret, ref result, ref inContext);
				}
			}
			catch (ScriptRuntimeException ex)
			{
				error = ex;
				CoreLib.ErrorHandlingModule.NameTheLibrary(m_Script, callback, ex);
			}
			catch (SyntaxErrorException ex)
			{
				// A compile error raised while running (require of a broken module) is an error like any other.
				error = new ScriptRuntimeException(ex.DecoratedMessage ?? ex.Message) { ChunkName = ex.ChunkName, Line = ex.Line };
			}

			if (callback.ReusesContext)
				m_ProtectedContext = ctx;

			if (error != null)
			{
				m_Kept = default(KeptStack);
				ctx.PerformMessageDecorationBeforeUnwind(messageHandler, error);
				LibraryWork(1000); // as FillDebugData counts an error
				result = m_Script.ChargeErrorValue(error.ErrorValue).ToLuaValue();
			}

			int first = callee;

			if (error == null && (result.Type == DataType.TailCallRequest || result.Type == DataType.YieldRequest))
			{
				m_ValueStack.CropAtCount(callee - 1);
				m_ValueStack.Push(CoreLib.ErrorHandlingModule.ProtectRequest(m_Script, ret, protector.Name, messageHandler));
				m_ExecutionStack.RemoveLast();
				return Internal_CheckForTailRequests(instructionPtr);
			}
			else if (result.Object == m_ValueStack)
			{
				// Several results, above the arguments: the status takes the slot below them.
				first = ValueStack.VarArgsStart(result.Number) - 1;
			}
			else if (result.Type == DataType.Tuple)
			{
				m_ValueStack.CropAtCount(callee - 1);
				m_ValueStack.Push(DynValue.NewTupleNested(DynValue.FromBoolean(error == null), result.ToDynValue()));
				m_ExecutionStack.RemoveLast();
				return instructionPtr;
			}
			else
			{
				m_ValueStack.Resize(result.Type == DataType.Void ? callee + 1 : callee + 2);

				if (result.Type != DataType.Void)
					m_ValueStack[callee + 1].Set(result);

				StringWork(ref result);
			}

			m_ValueStack[first].Set(LuaValue.FromBoolean(error == null));
			m_ExecutionStack.RemoveLast();
			m_FirstResult = first;
			m_ResultsFunction = callee - 1;
			m_ResultsAddress = instructionPtr;
			return RESULTS_TRAP;
		}

		/// <summary>
		/// The function of <see cref="ProtectedCallOfLuaFunction"/> returned: its result on top of the value
		/// stack becomes (true, results), the tuple the continuation of pcall and xpcall builds
		/// (ErrorHandlingModule.pcall_continuation), without the continuation's context, argument list and
		/// status value: the status is the shared read-only one (docs/MIGRATING.md).
		/// </summary>
		private void ProtectedCallReturned()
		{
			DynValue result = m_ValueStack.Peek().ToDynValue();
			DynValue[] values;

			if (result.Type == DataType.Tuple)
			{
				// Each result is one value, as the continuation reads it (CallbackArguments.RawGet).
				DynValue[] results = result.Tuple;
				LibraryWork(results.Length >> 2);
				values = new DynValue[results.Length + 1];

				for (int k = 0; k < results.Length; k++)
				{
					DynValue v = results[k];

					if (v.Type == DataType.Tuple)
						v = v.Tuple.Length > 0 ? v.Tuple[0] : DynValue.Nil;

					values[k + 1] = v.Type == DataType.Void ? DynValue.Nil : v;
				}
			}
			else if (result.Type == DataType.Void)
			{
				// No result: true alone, which is one value and no tuple.
				m_ValueStack.Peek().Set(LuaValue.True);
				return;
			}
			else
			{
				values = new DynValue[2];
				values[1] = result;
			}

			values[0] = DynValue.True;
			m_ValueStack.Peek().Set(DynValue.NewTuple(values).ToLuaValue());
		}

		/// <summary>
		/// A C# function called with handlers (a continuation, pcall's error handlers, a metamethod's
		/// adjustment, or a pending frame below) returned; its frame is on top and its result on the value
		/// stack. A plain result goes through the handlers now. A tail call or a yield leaves the frame on
		/// the stack as a pending frame, without its function and arguments: the call its result asks for
		/// returns into it (<see cref="ReturnToPendingFrames"/>), and the frame's error handler catches
		/// errors raised before that, as a Lua frame's does.
		/// </summary>
		private int ClrCallWithHandlersReturned(int instructionPtr)
		{
			DataType type = m_ValueStack.Peek().Type;

			if (type == DataType.TailCallRequest || type == DataType.YieldRequest)
			{
				ref CallStackItem frame = ref m_ExecutionStack.Peek();
				frame.ArgCount = -1;
				frame.BasePointer = -1 - m_ValueStack.Count; // the request is still on the stack
				return Internal_CheckForTailRequests(instructionPtr, true);
			}

			ReturnToPendingFrames();
			return instructionPtr;
		}

		/// <summary>
		/// Pops the top frame, whose call has returned the value on top of the value stack, and passes that
		/// value through its handlers; then the same for the pending frame below, while the popped frame
		/// returns into one.
		/// </summary>
		private void ReturnToPendingFrames()
		{
			CallStackItemHandlers handlers;

			do
			{
				CallStackItem csi = m_ExecutionStack.Pop();
				handlers = csi.Handlers;
				ApplyReturnHandlers(handlers, CallLocation(ref csi, 0));
			}
			while (handlers.ReturnsToPending);
		}

		/// <summary>
		/// What the continuation or the error handler of a callback's tail call returns is a value of the script:
		/// the frame of that callback is gone. A request for a tail call is carried out here, as a call from C#, and
		/// <paramref name="result"/> becomes what it returns. One to wait or to yield cannot be. The error, or null.
		/// </summary>
		private static ScriptRuntimeException FinishRequest(ScriptExecutionContext context, ref DynValue result)
		{
			if (result != null && result.Type == DataType.TailCallRequest)
			{
				try
				{
					result = context.Finish(result);
				}
				catch (ScriptRuntimeException ex)
				{
					return ex;
				}
			}

			if (result == null || result.Type != DataType.YieldRequest)
				return null;

			return result.YieldRequest.Awaited != null ? ScriptRuntimeException.CannotWait(false) : ScriptRuntimeException.CannotYield();
		}

		/// <summary>
		/// Passes the result on top of the value stack through the handlers of the frame that returned it:
		/// its continuation, and the one-value adjustment of a metamethod call.
		/// </summary>
		private void ApplyReturnHandlers(CallStackItemHandlers handlers, SourceRef sourceRef)
		{
			if (handlers.ProtectedLuaCall)
				ProtectedCallReturned();
			else if (handlers.Continuation != null)
			{
				var context = new ScriptExecutionContext(this, handlers.Continuation, sourceRef);
				DynValue continued = handlers.Continuation.Invoke(context, new DynValue[1] { m_ValueStack.Pop().ToDynValue() });
				ScriptRuntimeException refused = FinishRequest(context, ref continued);

				if (refused != null)
					throw refused;

				PushFromHost(continued);
			}

			if (handlers.Metamethod)
			{
				ref LuaValue top = ref m_ValueStack.Peek();
				top.Set(ParameterValue(top));
			}
		}

		/// <summary>
		/// After frames were left: addresses mean the code of the innermost Lua function again.
		/// </summary>
		private void EnterTopChunk()
		{
			ByteCode chunk = ChunkAt(0);

			if (chunk != null && chunk != m_RunningChunk)
				m_RunningChunk = chunk;
		}

		/// <summary>
		/// <see cref="EnterTopChunk"/> for a return to <paramref name="returnAddress"/>: when that is in another chunk,
		/// the address for the next error moves there with it, to the call.
		/// </summary>
		private void EnterCallerChunk(int returnAddress, ref int errorPtr)
		{
			ByteCode returning = m_RunningChunk;
			Closure caller = m_ExecutionStack.Count > 0 ? m_ExecutionStack.Peek().Function : null;

			// The usual case, also after a C# function.
			if (caller != null && caller.Chunk == returning)
				return;

			EnterTopChunk();

			if (m_RunningChunk != returning)
				errorPtr = returnAddress - 1;
		}

		/// <summary>
		/// Whether a call that returns to <paramref name="returnAddress"/> can take the frame of its function: a RET 1
		/// follows *exactly*, and the frame has nothing pending. An entry frame stays: the loop that runs it returns to C#
		/// when it returns, and errors unwind down to it.
		/// </summary>
		private bool IsTailCall(int returnAddress)
		{
			if (returnAddress != ByteCode.RegisterTailReturn)
				return false;

			ref CallStackItem csi = ref m_ExecutionStack.Peek();
			return csi.ClrFunction == null && csi.Handlers == null && (csi.Flags & CallStackItemFlags.EntryPoint) == 0;
		}

		private int PerformTCO(int argsCount)
		{
			LuaValue[] args = new LuaValue[argsCount + 1];

			// Remove all cur args and func ptr
			for (int i = 0; i <= argsCount; i++)
				args[i] = m_ValueStack.Pop();

			// perform a fake RET
			CallStackItem csi = PopToBasePointer();
			int retpoint = csi.ReturnAddress;
			m_ValueStack.RemoveLast(csi.ArgCount + 1);

			// The function that left is still the one that runs, for the call instruction and the position of an error.
			// The address it returned to is in the chunk of the frame that is on top now.

			// Re-push all cur args and func ptr
			for (int i = argsCount; i >= 0; i--)
				m_ValueStack.Push(args[i]);

			return retpoint;
		}

		/// <summary>
		/// Leaves a function whose frame has no handlers: <paramref name="result"/>, one value or void, replaces the
		/// function on the value stack. Returns the address the caller goes on at.
		/// </summary>
		private int ReturnValue(ref LuaValue result)
		{
			ref CallStackItem frame = ref m_ExecutionStack.Peek();
			int basePointer = frame.BasePointer;
			int function = basePointer - frame.ArgCount - 1;
			int returnAddress = frame.ReturnAddress;

			if (m_OpenUpvalues != null)
				CloseUpvalues(basePointer);

			m_ExecutionStack.RemoveLast();
			m_ValueStack.Items[function].Set(ref result);
			m_ValueStack.RemoveLast(m_ValueStack.Count - function - 1);
			return returnAddress;
		}

		/// <summary>
		/// return a, b: leaves the function, and every caller that returns this call's results, and gives the values
		/// to the instruction that takes them. Returns the address after it, or NOT_FUSED with nothing changed when the
		/// results go to C# or to a frame with handlers. They are the <paramref name="count"/> values from slot
		/// <paramref name="first"/> on.
		/// </summary>
		private int FusedReturnMany(int count, int first, ref int errorPtr)
		{
			int depth = 0;

			while (true)
			{
				ref CallStackItem frame = ref m_ExecutionStack.Peek(depth);

				if (frame.Handlers != null || frame.ReturnAddress < 0)
					return NOT_FUSED;

				Closure caller = m_ExecutionStack.Peek(depth + 1).Function;

				if (caller == null)
					return NOT_FUSED;

				if (frame.ReturnAddress != ByteCode.RegisterTailReturn)
				{
					if (frame.ReturnAddress != ByteCode.RegisterResume)
						return NOT_FUSED;

					break;
				}

				depth++;
			}

			int function = 0;
			int returnAddress = 0;

			for (; depth >= 0; depth--)
			{
				ref CallStackItem frame = ref m_ExecutionStack.Peek();
				function = frame.BasePointer - frame.ArgCount - 1;
				returnAddress = frame.ReturnAddress;

				if (m_OpenUpvalues != null)
					CloseUpvalues(frame.BasePointer);

				m_ExecutionStack.RemoveLast();
			}

			EnterCallerChunk(returnAddress, ref errorPtr);
			return GiveResults(function, first, count, returnAddress);
		}

		// What RESULTS_TRAP is about: the first of the results, which end at the top of the stack, the slot of the
		// function that was called and the address after the call.
		int m_FirstResult, m_ResultsFunction, m_ResultsAddress;

		/// <summary>
		/// Room on the value stack for <paramref name="count"/> results of the running library function, from
		/// <paramref name="first"/> in the array it returns. The function writes all of them and then returns
		/// ResultInContext.
		/// </summary>
		internal LuaValue[] ReserveResults(int count, out int first)
		{
			first = m_ValueStack.Count;
			m_ValueStack.Resize(first + count);
			CallResult.Set(m_ValueStack.VarArgs(first, count));
			return m_ValueStack.Items;
		}

		/// <summary>
		/// Takes away what a callback reserved above <paramref name="top"/> with ScriptExecutionContext.Return(x, y)
		/// and did not return: it returned another value, or called Return again. The results it did return, if they
		/// are on the stack, move down to <paramref name="top"/>.
		/// </summary>
		private LuaValue DropAbandonedResults(int top, bool inContext, LuaValue result)
		{
			if (inContext && result.Object == m_ValueStack)
			{
				int first = ValueStack.VarArgsStart(result.Number);
				int count = m_ValueStack.Count - first;
				Array.Copy(m_ValueStack.Items, first, m_ValueStack.Items, top, count);
				m_ValueStack.CropAtCount(top + count);
				return m_ValueStack.VarArgs(top, count);
			}

			m_ValueStack.CropAtCount(top);
			CallResult.SetNil();
			return result;
		}

		/// <summary>
		/// Takes the values from <paramref name="first"/> on off the value stack, as one value with an array of its own.
		/// </summary>
		internal LuaValue TakeResultList(int first)
		{
			int count = m_ValueStack.Count - first;
			ValueStack list = new ValueStack(count, count);
			Array.Copy(m_ValueStack.Items, first, list.Items, 0, count);
			list.Count = count;
			m_ValueStack.CropAtCount(first);
			return list.VarArgs(0, count);
		}

		/// <summary>
		/// The result a library function left with Return or ReserveResults, for another C# function.
		/// </summary>
		internal LuaValue TakeResultOffStack()
		{
			LuaValue result = CallResult;
			CallResult.SetNil();
			return result.Object == m_ValueStack ? TakeResultList(ValueStack.VarArgsStart(result.Number)) : result;
		}

		/// <summary>
		/// Gives the results of a C# function to the instruction after its call, or to the one after the calls of
		/// the functions that return them, as <see cref="FusedReturnMany"/> does. Any other instruction gets one
		/// value that stands for them all.
		/// </summary>
		private int UseResults(ref int errorPtr)
		{
			EnterCallerChunk(m_ResultsAddress, ref errorPtr);
			if (m_Debug.Watcher == null)
			{
				int count = m_ValueStack.Count - m_FirstResult;

				if (m_ResultsAddress == ByteCode.RegisterResume)
					return GiveResults(m_ResultsFunction, m_FirstResult, count, m_ResultsAddress);

				if (m_ResultsAddress == ByteCode.RegisterTailReturn)
				{
					int next = FusedReturnMany(count, m_FirstResult, ref errorPtr);

					if (next != NOT_FUSED)
						return next;
				}
			}

			LuaValue list = TakeResultList(m_FirstResult);
			m_ValueStack.CropAtCount(m_ResultsFunction);
			m_ValueStack.Push(list);
			return m_ResultsAddress;
		}

		/// <summary>
		/// Whether a value stands for so many values, of table.unpack for example, that they stay off the value stack.
		/// </summary>
		private static bool IsLongList(ref LuaValue v)
		{
			return v.Type == DataType.Tuple && ListLength(ref v) > 250;
		}

		private static int ListLength(ref LuaValue tuple)
		{
			return tuple.Object is ValueStack ? ValueStack.VarArgsCount(tuple.Number) : tuple.TupleValue.Tuple.Length;
		}

		/// <summary>
		/// Runs the instruction at <paramref name="address"/>, which takes the results of a call that has returned:
		/// <paramref name="count"/> values on the value stack from <paramref name="first"/>, above the slot of the
		/// function that was called; at least one. Each counts as one value. Returns the address after it. For an
		/// instruction that uses one value, it leaves the first one and returns its address.
		/// </summary>
		private int GiveResults(int function, int first, int count, int address)
		{
			// Every result is copied, as the arguments of a call are. The host's interrupt handler can call Lua, which can
			// move the stack.
			if (count >= 64)
				LibraryWork(count >> 2);

			ValueStack stack = m_ValueStack;
			LuaValue[] items = stack.Items;
			for (int k = first; k < first + count; k++)
			{
				if (!items[k].IsSingle)
					items[k].Set(ParameterValue(items[k]));
			}

			// The values take the place of the function in the frame of register code.
			for (int k = 0; k < count; k++)
				items[function + k] = items[first + k];

			stack.CropAtCount(function + count);
			m_ExecutionStack.Peek().Results = count + 1;
			return address;
		}

		/// <summary>
		/// Leaves the function on top, whose result is on top of the value stack: void for none, a tuple for several.
		/// <paramref name="address"/> is that of the return. Returns the address where the code goes on.
		/// </summary>
		private int ExecRet(int address, ref int errorPtr)
		{
			ref LuaValue result = ref m_ValueStack.Peek();

			// The usual return of one value or none.
			if (m_ExecutionStack.Peek().Handlers == null)
			{
				if (IsOneResult(result.Type) || result.Type == DataType.Void)
					return ReturnValue(ref result);

				if (result.Object == m_ValueStack)
				{
					// return ...: the values are in this frame, below its locals.
					int first = ValueStack.VarArgsStart(result.Number);
					int count = ValueStack.VarArgsCount(result.Number);

					if (count == 1)
						return ReturnValue(ref m_ValueStack[first]);

					if (count > 0 && count <= 250 && m_Debug.Watcher == null)
					{
						int next = FusedReturnMany(count, first, ref errorPtr);

						if (next != NOT_FUSED)
							return next;
					}
				}
			}

			LuaValue retval = m_ValueStack.Pop();

			// return ...: the values live in this frame. One value is returned as it is; none or several
			// as the DynValue the '...' local used to hold. (The values of table.unpack do not: see there.)
			if (retval.Object == m_ValueStack)
			{
				retval = ValueStack.VarArgsCount(retval.Number) == 1
					? m_ValueStack.Items[ValueStack.VarArgsStart(retval.Number)]
					: retval.ToDynValue().ToLuaValue();
			}

			SourceRef returned = null;
			int retpoint;
			CallStackItemHandlers handlers = PopScriptFrame(out retpoint);
			m_ValueStack.Push(retval);

			if (retval.Type == DataType.TailCallRequest || retval.Type == DataType.YieldRequest)
			{
				returned = GetCurrentSourceRef(address);
				EnterCallerChunk(retpoint, ref errorPtr);
				retpoint = Internal_CheckForTailRequests(retpoint);
			}

			if (handlers != null)
			{
				if (handlers.ProtectedLuaCall && retpoint == ByteCode.RegisterResume && !IsLongList(ref m_ValueStack.Peek()))
				{
					// pcall: true and the results.
					LuaValue results = m_ValueStack.Pop();
					int count = 2;
					m_ValueStack.Push(LuaValue.True);
					m_ValueStack.Push(results);
					EnterCallerChunk(retpoint, ref errorPtr);

					if (!results.IsSingle)
						count = ExpandLastArgument(count);

					int function = m_ValueStack.Count - count;
					return GiveResults(function, function, count, retpoint);
				}

				// The function is still the one that runs, for the position of an error of its handlers.
				ApplyReturnHandlers(handlers, returned ?? GetCurrentSourceRef(address));

				if (handlers.ReturnsToPending)
					ReturnToPendingFrames();
			}

			return retpoint;
		}



		/// <summary>Marks an error that a C# function raised which another one asked for (__tostring = math.sin). False.</summary>
		/// <remarks>
		/// A filter and not a catch block that throws again: since .NET 9 such a block keeps about 15 KB of the stack until
		/// the exception is finally caught. C# functions that call each other 200 levels deep then need 3 MB, HasStackLeft
		/// leaves 128 KB, and the process ends. So no code that can be on the stack once per level may throw inside a catch
		/// block. NativeStackGuardTests.NativeStack_OnASmallStack has them all.
		/// </remarks>
		internal static bool HasNoLuaPosition(ScriptRuntimeException ex)
		{
			if (ex.Decoration == null)
				ex.NoLuaPosition = true;

			return false;
		}

		private int Internal_CheckForTailRequests(int instructionPtr, bool returnsToPending = false)
		{
			ref LuaValue tail = ref m_ValueStack.Peek(0);

			if (tail.Type == DataType.TailCallRequest)
			{
				TailCallData tcd = tail.TupleValue.TailCallData;

				m_ValueStack.RemoveLast(); // discard tail call request

				m_ValueStack.Push(tcd.Function);

				for (int ii = 0; ii < tcd.Args.Length; ii++)
					m_ValueStack.Push(tcd.Args[ii].ToLuaValue(m_Script));

				int depth = m_ExecutionStack.Count;
				int next;

				// A C# function that ends in a tail call of a C# function recurses here.
				EnterNative();

				try
				{
					next = Internal_ExecCall(tcd.Args.Length, instructionPtr, tcd.ErrorHandler, tcd.Continuation, false, NO_CALL, tcd.ErrorHandlerBeforeUnwind,
						false, returnsToPending);
				}
#if ENABLE_IL2CPP && !UNITY_6000_0_OR_NEWER
				catch (ScriptRuntimeException ex) // a filter loses the stack trace of every exception: see Processing_LoopValue
				{
					HasNoLuaPosition(ex);
					throw;
				}
#else
				catch (ScriptRuntimeException ex) when (HasNoLuaPosition(ex))
				{
					throw; // not reached: the filter only looks
				}
#endif
				finally
				{
					LeaveNative();
				}

				// The C# function is gone, so the call instruction does not name this callee (debug.getinfo).
				if (tcd.Continuation == null && m_ExecutionStack.Count > depth)
					m_ExecutionStack.Peek().Flags |= CallStackItemFlags.TailCall;

				if (tcd.CountsAsNativeCall)
					CountNativeCall(ref m_ExecutionStack.Peek());

				return next;
			}
			else if (tail.Type == DataType.YieldRequest)
			{
				m_SavedInstructionPtr = instructionPtr;
				return YIELD_SPECIAL_TRAP;
			}


			return instructionPtr;
		}


		// The operators on operands that their instruction has no way for: strings, metamethods, errors, and a list that C# put into a
		// table, which is its first value. The result goes on top of the value stack, where the one of a metamethod is too. Each returns the
		// address where the code goes on: that of the metamethod, or resume when it is done.

		private int ExecArithmetic(OpCode op, ref LuaValue left, ref LuaValue right, int resume)
		{
			LuaValue l = left.ToScalar(), r = right.ToScalar();
			StringWork(ref l);
			StringWork(ref r);
			double? x = l.CastToNumber(), y = r.CastToNumber();

			if (x.HasValue && y.HasValue)
			{
				l.SetNumber(x.Value);
				r.SetNumber(y.Value);
				NumberArithmetic(op, ref l, ref r, ref m_ValueStack.PushSlot());
				return resume;
			}

			int ip = Internal_InvokeBinaryMetaMethod(l, r, ArithmeticEvent(op), ArithmeticBit(op), resume);
			if (ip != -1) return ip;

			// Lua blames the first operand that does not convert to a number.
			LuaValue wrong = x.HasValue ? r : l;
			return Raise(NamedTypeError(ArithmeticOperation, wrong.Type, x.HasValue ? 0 : 1)
				?? ScriptRuntimeException.ArithmeticOnNonNumber(wrong.ToDynValue()));
		}

		// No array: a static field costs every method of this class a check on il2cpp.
		private static string ArithmeticEvent(OpCode op)
		{
			switch (op)
			{
				case OpCode.Add: return "__add";
				case OpCode.Sub: return "__sub";
				case OpCode.Mul: return "__mul";
				case OpCode.Div: return "__div";
				case OpCode.Power: return "__pow";
				case OpCode.FloorDiv: return "__idiv";
				case OpCode.BAnd: return "__band";
				case OpCode.BOr: return "__bor";
				case OpCode.BXor: return "__bxor";
				case OpCode.Shl: return "__shl";
				case OpCode.Shr: return "__shr";
				default: return "__mod";
			}
		}

		// Of the bitwise operators none is kept.
		private static int ArithmeticBit(OpCode op)
		{
			return op <= OpCode.FloorDiv ? MetaAdd << (int)op : op == OpCode.Mod55 ? MetaMod : 0;
		}

		/// <summary>
		/// a ^ b as C computes it. Unity's Mono and IL2CPP give nan for 1 ^ nan, nan ^ 0 and -1 ^ inf, and 0 for a -0:
		/// always 0 or nan, so only those are looked at again. A call of its own, for the inlining of the loops.
		/// </summary>
		[MethodImpl(MethodImplOptions.NoInlining)]
		internal static double Power(double a, double b)
		{
			if (b == 2) // as real Lua does since 5.4: the square is what scripts ask for most
				return a * a;

			double p = Math.Pow(a, b);

			if (p == 0)
				return Math.Abs(b % 2) == 1 && (a < 0 || a == 0 && 1 / a < 0) ? -0.0 : p;

			return double.IsNaN(p) && (b == 0 || a == 1 || a == -1 && double.IsInfinity(b)) ? 1 : p;
		}

		/// <summary>
		/// Lua 5.2 modulo (manual 3.4.1): a - floor(a/b)*b, so the result has the sign of the divisor.
		/// </summary>
		internal static double Modulo(double a, double b)
		{
			return a - Math.Floor(a / b) * b;
		}

		private int ExecNeg(ref LuaValue operand, int resume)
		{
			if (m_Lua55)
				return ExecUnary55(OpCode.Neg, ref operand, resume);

			LuaValue v = operand.ToScalar();
			StringWork(ref v);
			double? number = v.CastToNumber();

			if (number.HasValue)
			{
				m_ValueStack.PushSlot().SetNumber(-number.Value);
				return resume;
			}

			int ip = Internal_InvokeUnaryMetaMethod(v, "__unm", MetaUnm, resume);
			return ip != -1 ? ip : Raise(NamedTypeError(ArithmeticOperation, v.Type, 0) ?? ScriptRuntimeException.ArithmeticOnNonNumber(v.ToDynValue()));
		}


		/// <summary>
		/// Two tables, or an object and another value, for which <see cref="RegisterEquals"/> has no answer.
		/// </summary>
		private int ExecEq(ref LuaValue left, ref LuaValue right, int resume)
		{
			LuaValue l = left.ToScalar(), r = right.ToScalar();
			bool asks = true;

			// Lua 5.2's get_equalTM takes __eq from the same metatable, or from two whose __eq fields are the same value (classes
			// that copy one __eq into each metatable). Since Lua 5.3 the __eq of either operand is called, the first operand's first.
			if (!m_Lua55 && l.Type == DataType.Table && r.Type == DataType.Table)
			{
				Table ml = GetMetatable(l), mr = GetMetatable(r);
				asks = ml != null && mr != null && (ml == mr || SameEqHandler(ml, mr));
			}

			int ip = asks ? Internal_InvokeBinaryMetaMethod(l, r, "__eq", MetaEq, resume) : -1;

			if (ip != -1)
				return ip;

			m_ValueStack.Push(LuaValue.FromBoolean(LuaValue.RawEquals(ref r, ref l)));
			return resume;
		}

		/// <summary>
		/// Two objects are equal, by Equals of the first: 1, or not: 0. -1 when a metamethod has to say it.
		/// </summary>
		private static int ObjectsEqual(ref LuaValue l, ref LuaValue r)
		{
			if (l.Type != DataType.UserData || r.Type != DataType.UserData)
				return -1;

			UserData first = (UserData)l.Object;
			var descriptor = first.Descriptor as Interop.BasicDescriptors.DispatchingUserDataDescriptor;
			bool equal;

			if (descriptor == null || !descriptor.TryEquals(first, (UserData)r.Object, out equal))
				return -1;

			return equal ? 1 : 0;
		}

		private static bool SameEqHandler(Table ml, Table mr)
		{
			DynValue a = ml.RawGet("__eq");
			DynValue b = mr.RawGet("__eq");

			if (a == null || b == null || a.IsNil())
				return false;

			LuaValue la = a.ToLuaValue(), lb = b.ToLuaValue();
			return LuaValue.RawEquals(ref la, ref lb);
		}

		/// <summary>
		/// l &lt; r, or l &lt;= r, which leaves a value below the result that says whether the result is the opposite of it.
		/// </summary>
		private int ExecLess(bool orEqual, ref LuaValue left, ref LuaValue right, int resume)
		{
			LuaValue l = left.ToScalar(), r = right.ToScalar();

			if (orEqual)
				m_ValueStack.Push(LuaValue.False);

			if (IsNumber(l.Type) && IsNumber(r.Type))
			{
				m_ValueStack.PushSlot().SetBoolean(orEqual ? NumberLessEq(ref l, ref r) : NumberLess(ref l, ref r));
				return resume;
			}

			if (l.Type == DataType.String && r.Type == DataType.String)
			{
				m_ValueStack.PushSlot().SetBoolean(CompareTexts((string)l.Object, (string)r.Object, orEqual));
				return resume;
			}

			int ip = Internal_InvokeBinaryMetaMethod(l, r, orEqual ? "__le" : "__lt", orEqual ? MetaLe : MetaLt, resume);

			// Lua 5.4 dropped "a <= b is not (b < a)".
			if (ip == -1 && orEqual && !m_Lua55)
			{
				m_ValueStack.Peek().Set(LuaValue.True);
				ip = Internal_InvokeBinaryMetaMethod(r, l, "__lt", MetaLt, resume);
			}

			return ip != -1 ? ip : Raise(ScriptRuntimeException.CompareInvalidType(l.ToDynValue(), r.ToDynValue(), m_Lua55));
		}

		private int ExecLen(ref LuaValue operand, int resume)
		{
			LuaValue v = operand.ToScalar();
			int length;

			if (v.Type == DataType.String)
			{
				length = ((string)v.Object).Length;
			}
			else
			{
				int ip = Internal_InvokeUnaryMetaMethod(v, "__len", MetaLen, resume);
				if (ip != -1) return ip;

				if (v.Type != DataType.Table)
					return Raise(NamedTypeError("get length of", v.Type, 0, TypeName(ref v)) ?? ScriptRuntimeException.LenOnInvalidType(v.ToDynValue()));

				length = ((Table)v.Object).Length;
			}

			if (m_Lua55)
				m_ValueStack.PushSlot().SetInteger(length);
			else
				m_ValueStack.PushSlot().SetNumber(length);

			return resume;
		}


		// 'score ' .. n: the characters of both in one buffer, so that the text of the number is no garbage. Null for what is not that.
		private string JoinNumber(ref LuaValue l, ref LuaValue r)
		{
			if (l.Type == DataType.String && l.Object != null)
				return r.Type != DataType.String ? NumberFormatting.Concat(m_Script.JoinBuffer(), (string)l.Object, ref r, false, m_Lua55) : null;

			return r.Type == DataType.String && r.Object != null ? NumberFormatting.Concat(m_Script.JoinBuffer(), (string)r.Object, ref l, true, m_Lua55) : null;
		}

		// For two values that RegisterConcat does not join.
		private int ExecConcat(ref LuaValue left, ref LuaValue right, int resume)
		{
			LuaValue l = left.ToScalar(), r = right.ToScalar();
			LuaValue joined = default(LuaValue);

			if ((!left.IsSingle || !right.IsSingle) && RegisterConcat(ref l, ref r, ref joined))
			{
				m_ValueStack.Push(joined);
				return resume;
			}

			int ip = Internal_InvokeBinaryMetaMethod(l, r, "__concat", MetaConcat, resume);
			if (ip != -1) return ip;

			bool leftWrong = l.Type != DataType.String && !IsNumber(l.Type);
			LuaValue wrong = leftWrong ? l : r;
			return Raise(NamedTypeError("concatenate", wrong.Type, leftWrong ? 1 : 0, TypeName(ref wrong))
				?? ScriptRuntimeException.ConcatOnNonString(l.ToDynValue(), r.ToDynValue()));
		}

		/// <summary>
		/// t[key] = value for what the instruction itself has no way for: a __newindex, an object, an error. The key is
		/// <paramref name="constantKey"/> when that is not null.
		/// </summary>
		private int IndexSet(IndexKind kind, DynValue constantKey, ref LuaValue table, ref LuaValue key, ref LuaValue stored, int resume)
		{
			int nestedMetaOps = MaxIndexLoop; // sanity check, to avoid potential infinite loop here
			bool isNameIndex = kind == IndexKind.Name;
			bool isMultiIndex = kind == IndexKind.Several;
			LuaValue originalIdx = constantKey != null ? constantKey.ToLuaValue() : key;
			LuaValue idx = originalIdx.ToScalar();
			LuaValue obj = table.ToScalar();
			LuaValue value = ParameterValue(stored);
			LuaValue h;

			if (constantKey == null)
				StringWork(ref idx);

			while (nestedMetaOps > 0)
			{
				--nestedMetaOps;

				if (obj.Type == DataType.Table)
				{
					Table t = (Table)obj.Object;

					// Without a metatable there is no __newindex to find, so skip the lookup of the old value.
					if (!isMultiIndex && (t.MetaTable == null || !t.RawGetValue(ref idx).IsNil()))
					{
						t.SetValue(ref idx, value);
						return resume;
					}

					if (!GetMetamethodRaw(obj, "__newindex", MetaNewIndex, out h))
					{
						if (isMultiIndex) throw new ScriptRuntimeException("cannot multi-index a table. userdata expected");

						t.SetValue(ref idx, value);
						return resume;
					}
				}
				else if (obj.Type == DataType.UserData)
				{
					UserData ud = (UserData)obj.Object;
					var dispatching = ud.Descriptor as Interop.BasicDescriptors.DispatchingUserDataDescriptor;
					ListWork(ref originalIdx); // an indexer gets all the values of u[...]

					if (!(dispatching != null
						? dispatching.SetUserData(this.GetScript(), ud, constantKey, originalIdx, value, isNameIndex)
						: ud.Descriptor.SetIndex(this.GetScript(), ud.Object, constantKey ?? originalIdx.ToDynValue(), value.ToDynValue(), isNameIndex)))
					{
						return Raise(ScriptRuntimeException.UserDataMissingField(ud.Descriptor, idx.String ?? idx.ToDynValue().ToPrintStringPlain()));
					}

					if (--m_Debug.CallsUntilClock <= 0)
						LookAtClock();

					return resume;
				}
				else
				{
					if (!GetMetamethodRaw(obj, "__newindex", MetaNewIndex, out h))
						return Raise(IndexError(constantKey != null, obj, nestedMetaOps));
				}

				if (h.Type == DataType.Function || h.Type == DataType.ClrFunction)
				{
					if (isMultiIndex) throw new ScriptRuntimeException("cannot multi-index through metamethods. userdata expected");
					m_ValueStack.Push(h);
					m_ValueStack.Push(obj);
					m_ValueStack.Push(idx);
					m_ValueStack.Push(value);
					return Internal_ExecCall(3, resume, metamethod: true);
				}
				else
				{
					obj = h;
				}
			}
			return Raise(ScriptRuntimeException.LoopInNewIndex());
		}

		/// <summary>
		/// The table a read of a string's field goes on in: the "__index" of the string metatable when that
		/// is a table, else null. The entry of "__index" there is a hint kept on the script; every use checks
		/// its key, so a replaced or edited metatable is seen.
		/// </summary>
		Table StringIndexTable()
		{
			Table m = m_Script.GetTypeMetatable(DataType.String);
			LuaValue h = default(LuaValue);

			if (m == null)
				return null;

			if (!m.TryGetEntry(m_Script.StringIndexEntry, "__index", ref h))
			{
				int e = m.FindStringEntry("__index", Table.HashString("__index"));

				if (e < 0)
					return null;

				m_Script.StringIndexEntry = e;
				h = m.EntryValue(e);
			}

			return (h.Type == DataType.Table) ? (Table)h.Object : null;
		}

		/// <summary>
		/// t[key], as <see cref="IndexSet"/>: puts the value on top of the value stack.
		/// </summary>
		private int Index(IndexKind kind, DynValue constantKey, ref LuaValue table, ref LuaValue key, int resume)
		{
			int nestedMetaOps = MaxIndexLoop; // sanity check, to avoid potential infinite loop here
			bool isNameIndex = kind == IndexKind.Name;
			bool isMultiIndex = kind == IndexKind.Several;
			LuaValue originalIdx = constantKey != null ? constantKey.ToLuaValue() : key;
			LuaValue idx = originalIdx.ToScalar();
			LuaValue obj = table.ToScalar();
			LuaValue h;

			if (constantKey == null)
				StringWork(ref idx); // the table hashes the key

			while (nestedMetaOps > 0)
			{
				--nestedMetaOps;

				if (obj.Type == DataType.Table)
				{
					if (!isMultiIndex)
					{
						LuaValue v = ((Table)obj.Object).RawGetValue(ref idx);

						if (!v.IsNil())
						{
							m_ValueStack.Push(v);
							return resume;
						}
					}

					if (!GetMetamethodRaw(obj, "__index", MetaIndex, out h))
					{
						if (isMultiIndex) throw new ScriptRuntimeException("cannot multi-index a table. userdata expected");

						m_ValueStack.Push(LuaValue.Nil);
						return resume;
					}
				}
				else if (obj.Type == DataType.UserData)
				{
					UserData ud = (UserData)obj.Object;

					var dispatching = ud.Descriptor as Interop.BasicDescriptors.DispatchingUserDataDescriptor;
					LuaValue v = default(LuaValue);
					bool found;
					ListWork(ref originalIdx);

					if (dispatching != null)
					{
						found = isNameIndex
							? dispatching.IndexUserData(this.GetScript(), ud, constantKey ?? originalIdx.ToDynValue(), out v)
							: dispatching.IndexUserData(this.GetScript(), ud, constantKey, originalIdx, out v);
					}
					else
					{
						DynValue d = ud.Descriptor.Index(this.GetScript(), ud.Object, constantKey ?? originalIdx.ToDynValue(), isNameIndex);
						found = d != null;

						if (found)
							v = d.ToLuaValue(m_Script);
					}

					if (!found)
					{
						return Raise(ScriptRuntimeException.UserDataMissingField(ud.Descriptor, idx.String ?? idx.ToDynValue().ToPrintStringPlain()));
					}

					if (m_Script.MemoryLimit != 0)
						m_Script.ChargeValue(ref v);

					if (--m_Debug.CallsUntilClock <= 0)
						LookAtClock();

					// One value, whatever the getter gives: none is nil, and of several it is the first.
					if (!v.IsSingle)
						v = v.ToScalar();

					m_ValueStack.Push(v.Type == DataType.Void ? LuaValue.Nil : v);
					return resume;
				}
				else
				{
					if (!GetMetamethodRaw(obj, "__index", MetaIndex, out h))
						return Raise(IndexError(constantKey != null, obj, nestedMetaOps));
				}

				if (h.Type == DataType.Function || h.Type == DataType.ClrFunction)
				{
					if (isMultiIndex) throw new ScriptRuntimeException("cannot multi-index through metamethods. userdata expected");
					m_ValueStack.Push(h);
					m_ValueStack.Push(obj);
					m_ValueStack.Push(idx);
					return Internal_ExecCall(2, resume, metamethod: true);
				}
				else
				{
					obj = h;
				}
			}

			return Raise(ScriptRuntimeException.LoopInIndex());
		}
	}
}
