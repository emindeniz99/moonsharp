using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using MoonSharp.Interpreter.DataStructs;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Platforms;

namespace MoonSharp.Interpreter.Execution.VM
{
	sealed partial class Processor
	{
		// Maximum stack depths. The stacks start small and grow on demand, so an idle Script or
		// coroutine does not hold two arrays of this size.
		// Slots are 24-byte structs (values) and frames are structs too, so the initial arrays stay small:
		// 64 values and 8 frames are 1.5 KB and about 0.6 KB, as much as 256 and 64 references were.
		const int STACK_SIZE = 131072;
		// The registers of a call are all on the value stack, as in Lua (LUAI_MAXSTACK).
		const int REGISTER_STACK_SIZE = 1000000;
		// What a message handler (xpcall) may use past STACK_SIZE while it handles a stack overflow.
		const int HANDLER_VALUE_RESERVE = 256;
		const int HANDLER_FRAME_RESERVE = 64;
		// Handlers in handlers each add to the limit, 200 at most (C stack overflow). Does not compile when the number is negative.
		const uint STACKS_FIT = ValueStack.MaxSize - REGISTER_STACK_SIZE - 200 * HANDLER_VALUE_RESERVE;
		const int INITIAL_VALUE_STACK_SIZE = 64;
		const int INITIAL_EXECUTION_STACK_SIZE = 8;

		// The chunk of the function that runs. Without a frame it means nothing and is that of the last one (ForgetLastChunk):
		// to clear it after every call from C# costs a write barrier under Unity's incremental collector, and so does the
		// next call that sets it again.
		ByteCode m_RunningChunk;

		ValueStack m_ValueStack;
		CallStack m_ExecutionStack;
		GrowingArray<Processor> m_CoroutinesStack;

		Table m_GlobalTable;
		Script m_Script;
		Processor m_Parent = null;
		CoroutineState m_State;
		bool m_CanYield = true;
		int m_SavedInstructionPtr = -1;
		// Where next or a loop with pairs was last, in whichever table (Table.Next): the loop goes on there.
		internal int NextPosition;
		DebugContext m_Debug;

		// Open upvalues of this processor's stack, sorted by stack index, highest first (lfunc.c's openupval).
		Upvalue m_OpenUpvalues;


		public Processor(Script script, Table globalContext)
		{
			m_ValueStack = new ValueStack(INITIAL_VALUE_STACK_SIZE, STACK_SIZE, script);
			m_ExecutionStack = new CallStack(INITIAL_EXECUTION_STACK_SIZE, STACK_SIZE, script);
			m_CoroutinesStack = new GrowingArray<Processor>();

			m_Debug = new DebugContext();
			m_GlobalTable = globalContext;
			m_Script = script;
			m_Lua55 = script.Lua55;
			m_State = CoroutineState.Main;
			DynValue.NewCoroutine(new Coroutine(this)); // creates an associated coroutine for the main processor
		}

		/// <summary>
		/// The first register code has been compiled.
		/// </summary>
		internal void AllowRegisters()
		{
			m_ValueStack.Limit = REGISTER_STACK_SIZE;
		}

		private Processor(Processor parentProcessor)
		{
			m_ValueStack = new ValueStack(INITIAL_VALUE_STACK_SIZE, parentProcessor.m_ValueStack.Limit, parentProcessor.m_Script);
			m_ExecutionStack = new CallStack(INITIAL_EXECUTION_STACK_SIZE, STACK_SIZE, parentProcessor.m_Script);
			m_Debug = parentProcessor.m_Debug;
			m_GlobalTable = parentProcessor.m_GlobalTable;
			m_Script = parentProcessor.m_Script;
			m_Lua55 = parentProcessor.m_Lua55;
			m_Parent = parentProcessor;
			m_State = CoroutineState.NotStarted;

			if (m_Script.HotFiles != null)
				m_Script.HotFiles.Add(this);
		}

		//Takes the value and execution stack from recycleProcessor
		internal Processor(Processor parentProcessor, Processor recycleProcessor)
		{
			m_ValueStack = recycleProcessor.m_ValueStack;
			m_ExecutionStack = recycleProcessor.m_ExecutionStack;

			m_Debug = parentProcessor.m_Debug;
			m_GlobalTable = parentProcessor.m_GlobalTable;
			m_Script = parentProcessor.m_Script;
			m_Lua55 = parentProcessor.m_Lua55;
			m_Parent = parentProcessor;
			m_State = CoroutineState.NotStarted;

			if (m_Script.HotFiles != null)
				m_Script.HotFiles.Add(this);
		}

		/// <summary>
		/// Whether a call of the host is in this script, or in a coroutine of it.
		/// </summary>
		internal bool IsRunning
		{
			get { return m_Debug.EntryDepth > 0; }
		}

		public DynValue Call(DynValue function, DynValue[] args)
		{
			return Call(function, args, s_HostCallLocation);
		}

		/// <param name="location">Where the Lua function below on the stack is, when it did not make the call:
		/// an operator of it raised the error that a message handler is called for.</param>
		private DynValue Call(DynValue function, DynValue[] args, SourceRef location)
		{
			GrowingArray<Processor> coroutinesStack = m_Parent != null ? m_Parent.m_CoroutinesStack : this.m_CoroutinesStack;

			if (coroutinesStack.Count > 0 && coroutinesStack[coroutinesStack.Count - 1] != this)
				return coroutinesStack[coroutinesStack.Count - 1].Call(function, args, location);

			NativeThread thread = EnterProcessor();
			int registers = m_RegisterTop;

			int valueStackBase = m_ValueStack.Count;
			int executionStackBase = m_ExecutionStack.Count;

			// A callback that made its result with ScriptExecutionContext.Return and calls Lua before it returns:
			// the functions of that call leave their results in the same place.
			LuaValue pending = CallResult;

			try
			{
				var stopwatch = this.m_Script.PerformanceStats.StartStopwatch(Diagnostics.PerformanceCounter.Execution);

				bool canYield = m_CanYield;
				m_CanYield = false;
				bool completed = false;
				ByteCode running = m_RunningChunk;

				try
				{
					int entrypoint = PushClrToScriptStackFrame(CallStackItemFlags.CallEntryPoint, function, args);
					m_ExecutionStack.Peek().CallingSourceRef = location;
					DynValue result = Processing_Loop(entrypoint);
					completed = true;
					return result;
				}
				catch (Exception ex) when (NoteLeaving(ex))
				{
					throw; // not reached: the filter only keeps the exception for the values that wait to be closed
				}
				finally
				{
					// On an error, unwinding stops at the entry point frame and leaves the function, its
					// arguments and whatever the failing instruction pushed. Drop them, or every failed call
					// shrinks the stack. A finally block, not catch and rethrow: see Processing_Loop.
					if (!completed)
					{
						DropFailedCall(valueStackBase, executionStackBase);
					}

					m_CanYield = canYield;

					if (executionStackBase > 0 && m_RunningChunk != running)
						m_RunningChunk = running;

					if (stopwatch != null)
						stopwatch.Dispose();
				}
			}
			finally
			{
				CallResult.Set(pending);
				LeaveProcessor(thread);

				if (m_RegisterTop == 0)
					m_RegisterTop = registers;
			}
		}

		/// <summary>
		/// The stacks as they were when a call of the host began, after it failed. Unwinding leaves values above
		/// that; code from a damaged binary chunk can also have popped more than it pushed, and a count below
		/// the start (or below zero) would fail every later call of the Script.
		/// </summary>
		private void DropFailedCall(int valueStackBase, int executionStackBase)
		{
			// First, while their frames are still there.
			if (m_PendingCloseCount > 0)
				CloseForLeaving(executionStackBase);

			CloseUpvalues(valueStackBase);
			m_ValueStack.RestoreCount(valueStackBase);
			m_ExecutionStack.CropAtCount(executionStackBase);
			m_ExecutionStack.RestoreCount(executionStackBase);
		}

		// pushes all what's required to perform a clr-to-script function call. function can be null if it's already
		// at vstack top.
		private int PushClrToScriptStackFrame(CallStackItemFlags flags, DynValue function, DynValue[] args)
		{
			if (function == null)
				function = m_ValueStack.Peek().ToDynValue();
			else
				m_ValueStack.Push(function);  // func val

			Closure closure = function.Function;

			if (closure.OwnerScript != m_Script)
				throw FunctionOfAnotherScript();

			int argCount = PushHostArguments(args);

			ref CallStackItem frame = ref m_ExecutionStack.Push();
			frame.BasePointer = m_ValueStack.Count;
			frame.ArgCount = argCount;
			frame.Debug_EntryPoint = closure.EntryPointByteCodeLocation;
			frame.ReturnAddress = -1;
			frame.SetFunction(closure);
			frame.CallingSourceRef = s_HostCallLocation;
			frame.Flags = flags;

			return closure.EntryPointByteCodeLocation;
		}


		/// <summary>
		/// A Lua function is an address in the code of its own script. Every place that starts one checks the owner
		/// first: in another script the address is another function, or lies past the code.
		/// </summary>
		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		internal static ScriptRuntimeException FunctionOfAnotherScript()
		{
			return new ScriptRuntimeException("attempt to call a function owned by another script");
		}

		private void LeaveProcessor(NativeThread thread)
		{
			if (m_Debug.Profiler != null)
				LeaveProfiler();

			m_Debug.EntryDepth -= 1;
			thread.Nesting--;

			if (m_RegisterTop != 0)
			{
				ClearRegisters();

				if (m_State == CoroutineState.Suspended || m_State == CoroutineState.ForceSuspended)
					ForgetDeadLocals(LET_GO_LEVELS);

				if (m_State == CoroutineState.ForceSuspended && m_SavedInstructionPtr == ByteCode.RegisterContinue)
					ForgetDeadTemporaries();
			}

			if (m_Parent != null)
			{
				m_Parent.m_CoroutinesStack.RemoveLast();
			}

			// The host's call returns: not a callback or a coroutine to Lua code, and not a coroutine that yields to the host.
			if (m_Debug.EntryDepth == 0 && m_State != CoroutineState.Suspended && m_State != CoroutineState.ForceSuspended)
			{
				AttachedDebugger attached = m_Debug.ActiveDebugger;

				if (attached != null)
					attached.Debugger.SignalExecutionEnded();

				if (m_Script.MemoryLimit != 0)
					ShrinkStacks();
			}

			// The stop was for this call.
			if (m_Debug.EntryDepth == 0 && m_Debug.StoppedAt >= 0)
			{
				m_Debug.StoppedAt = -1;
				m_Debug.LibraryWork = 0;
			}

			if (m_Debug.EntryDepth == 0 && m_Script.HasWeakTables)
			{
				// Not after each short call: a script that has one weak table would pay for it in every Update.
				m_Debug.SinceWipe += m_Debug.Executed + m_Debug.Armed - m_Debug.Countdown;

				if (m_Debug.SinceWipe >= 1000)
				{
					m_Debug.SinceWipe = 0;
					WeakEntries.WipeStack();
				}
			}

			// Last: from here on another thread may be inside.
			if (m_Debug.EntryDepth == 0)
				Volatile.Write(ref m_Debug.OwningThread, 0);
		}

		/// <summary>
		/// Gives back the stacks that a deep recursion left: they count towards <see cref="Script.MemoryLimit"/>, and
		/// up to 12 MB of them would stay for good.
		/// </summary>
		private void ShrinkStacks()
		{
			m_ValueStack.Shrink(INITIAL_VALUE_STACK_SIZE);
			m_ExecutionStack.Shrink(INITIAL_EXECUTION_STACK_SIZE);

			// They grow with the depth of the calls too.
			if (m_CallContexts != null && m_CallContexts.Length > INITIAL_VALUE_STACK_SIZE)
				m_CallContexts = null;

			if (m_CallArguments != null && m_CallArguments.Length > INITIAL_VALUE_STACK_SIZE)
				m_CallArguments = null;
		}

		/// <summary>
		/// The same when a script catches an error, as Lua does: with the empty stacks of a recursion that ran out of memory
		/// still counted, nothing after the pcall could allocate.
		/// </summary>
		private void ShrinkStacksAfterError()
		{
			m_ExecutionStack.ShrinkToUsed(INITIAL_EXECUTION_STACK_SIZE);
			int length = m_ValueStack.Items.Length;

			if (length <= 16 * INITIAL_VALUE_STACK_SIZE || m_ValueStack.Count >= length / 4)
				return;

			int used = m_ValueStack.Count;

			// Register code goes on to the end of its frame without a check.
			for (int i = 0; i < m_ExecutionStack.Count; i++)
			{
				ref CallStackItem frame = ref m_ExecutionStack.Peek(i);

				if ((frame.Flags & CallStackItemFlags.RegisterFrame) != 0)
					used = Math.Max(used, frame.BasePointer + frame.Function.Register.FrameSize);
			}

			if (used >= length / 4)
				return;

			m_ValueStack.ShrinkTo(Math.Max(INITIAL_VALUE_STACK_SIZE, 2 * used));
			m_RegisterTop = Math.Min(m_RegisterTop, m_ValueStack.Items.Length);
		}

		static InvalidOperationException TwoThreads(int owner, int threadID)
		{
			return new InvalidOperationException(string.Format("Cannot enter the same MoonSharp processor from two different threads : {0} and {1}. Use one Script for each thread, or a lock", owner, threadID));
		}

		/// <summary>
		/// Refuses a thread that brings code while another thread is inside the Script, as <see cref="EnterProcessor"/>
		/// refuses its call: a load changes the code and the sources that the other thread reads. Until
		/// <see cref="LeaveLoad"/>, which takes the result, a call or a load of another thread is refused too. A load is
		/// free on any thread while nothing else runs, and inside a call on the call's thread.
		/// </summary>
		internal bool EnterLoad()
		{
			if (!m_Script.Options.CheckThreadAccess)
				return false;

			int threadID = CurrentThread().Id;
			int owner = Interlocked.CompareExchange(ref m_Debug.OwningThread, threadID, 0);

			if (owner != 0 && owner != threadID)
				throw TwoThreads(owner, threadID);

			return owner == 0;
		}

		internal void LeaveLoad(bool entered)
		{
			// Unless a call on the way, of a debugger, has opened the script and another thread is inside.
			if (entered)
				Interlocked.CompareExchange(ref m_Debug.OwningThread, 0, CurrentThread().Id);
		}

		/// <summary>
		/// True while a call runs on another thread than the caller's.
		/// </summary>
		internal bool IsAnotherThreadInside
		{
			get
			{
				int owner = Volatile.Read(ref m_Debug.OwningThread);
				return owner != 0 && owner != CurrentThread().Id;
			}
		}

		/// <summary>
		/// Begins a call, a callback's call or a resume; the result is for <see cref="LeaveProcessor"/>.
		/// </summary>
		private NativeThread EnterProcessor()
		{
			// The host is stopping the script and its own __close functions run: no Lua code any more.
			if (m_Script.Stopping != null)
				throw new ScriptInterruptedException(m_Script.Stopping);

			NativeThread thread = CurrentThread();
			int threadID = thread.Id;

			// Before the thread is written down, so that a refusal here leaves nothing behind.
			EnterNative(thread);

			// One thread at a time is inside a Script, in whichever of its coroutines. The thread of the
			// outermost call owns it until that call returns: a callback that calls Lua again, or a coroutine
			// that ends, does not open it for another thread. Taken in one step, because two threads can come
			// at the same time, and only the owner may touch EntryDepth.
			if (!m_Script.Options.CheckThreadAccess)
				m_Debug.OwningThread = threadID;
			else if (m_Debug.OwningThread != threadID)
			{
				int owner = Interlocked.CompareExchange(ref m_Debug.OwningThread, threadID, 0);

				if (owner != 0)
				{
					thread.Nesting--;
					throw TwoThreads(owner, threadID);
				}
			}

			// The host has stopped this call, and a C# function that caught the exception calls the script again.
			if (m_Debug.StoppedAt >= 0 && m_Debug.EntryDepth > 0)
			{
				thread.Nesting--;
				throw Stop(m_Debug.StoppedAt);
			}

			// The host's outermost call into this Script starts a new instruction count. The countdown ends when the
			// interrupt handler is due. A debugger sees the first instruction too; it is asked for last, because one that
			// is attached from now on sets the countdown itself.
			if (m_Debug.EntryDepth++ == 0)
			{
				m_Debug.Executed = 0;
				m_Debug.Deadline = DeadlineFromNow();
				m_Debug.NextInterruptCheck = INTERRUPT_INTERVAL + 1;
				m_Debug.Armed = m_Debug.Countdown = INTERRUPT_INTERVAL + 1;
				m_Debug.AskSoon = false;
				m_Debug.CallsUntilClock = 1;

				// The time between two calls of the host is not the script's.
				if (m_Debug.Deadline != 0 || m_Script.Options.InterruptHandler != null)
					m_Debug.Clock = Environment.TickCount;

				m_Debug.AfterTrap = false;

				if (m_Debug.TrapsStale)
					ApplyTraps();

				AttachedDebugger attached = m_Debug.ActiveDebugger;

				if (attached != null)
				{
					LookOrRest(attached);

					if (attached.Watching)
						m_Debug.Armed = m_Debug.Countdown = 0;
				}

				m_Debug.ArmProfiler();
			}

			if (m_Debug.Profiler != null)
				m_Debug.Profiler.Enter(m_Debug.EntryDepth);

			if (m_Parent != null)
			{
				m_Parent.m_CoroutinesStack.Add(this);
			}

			return thread;
		}

		/// <summary>
		/// How deep C# may nest into the VM, the parser and json on one thread: Lua 5.2's LUAI_MAXCCALLS.
		/// A count, unlike the remaining stack size, gives the same answer on every host.
		/// </summary>
		internal const int MAX_NATIVE_NESTING = 200;

		/// <summary>
		/// What the VM keeps for a thread. One object, because every use of a thread static is a lookup (about 70
		/// instructions on IL2CPP), and so is the id of the current thread.
		/// </summary>
		private sealed class NativeThread
		{
			public readonly int Id = Thread.CurrentThread.ManagedThreadId;
			public int Nesting;

			// The level that had no stack left, since the thread last came through level 8; 0 when none had. To
			// find it out takes Mono 25 to 100 ms, so a recursion that goes on after the error asks only once.
			public int End;

			// On Mono for ARM64 the size of the stack and the levels that fit in it (MonoArm64Stack); elsewhere 0 and all.
			public readonly int StackKilobytes = MonoArm64Stack.Kilobytes();
			public readonly int Levels;

			public NativeThread()
			{
				Levels = StackKilobytes == 0 ? MAX_NATIVE_NESTING : Math.Min(MAX_NATIVE_NESTING, MonoArm64Stack.Levels(StackKilobytes));
			}
		}

		[ThreadStatic]
		static NativeThread t_Thread;

		private static NativeThread CurrentThread()
		{
			return t_Thread ?? (t_Thread = new NativeThread());
		}

		// Lua calls do not nest on the native stack, but a CLR function that calls back into Lua does
		// (string.gsub with a function replacement, table.sort with a comparator, a C# __index): each level
		// runs its own Processing_Loop. Raise a script error while there is still stack to unwind and run
		// error handlers, instead of letting the runtime end the process with a StackOverflowException.
		// HasStackLeft covers hosts that run scripts on a thread with a small stack.
		// A C# function that runs another C# function (pcall(pcall, ...), a __tostring that is tostring) nests
		// too, without a loop of its own, so those calls pass here as well.
		internal static void EnterNative()
		{
			EnterNative(CurrentThread());
		}

		private static void EnterNative(NativeThread thread)
		{
			int nesting = thread.Nesting;

			if (nesting >= thread.Levels || !(nesting < 8 ? HasStackLeft(nesting) : DeepLevelHasStackLeft(thread)))
				throw new ScriptRuntimeException("C stack overflow").WithoutLuaPosition();

			thread.Nesting = nesting + 1;
		}

		private static bool DeepLevelHasStackLeft(NativeThread thread)
		{
			int nesting = thread.Nesting;

			if (nesting == 8)
				thread.End = 0;
			else if (thread.End != 0 && nesting >= thread.End)
				return false;

			if (thread.StackKilobytes != 0 || HasStackLeft(nesting))
				return true;

			thread.End = nesting;
			return false;
		}

		/// <summary>
		/// Whether the thread has the stack for more recursion, in code that is <paramref name="depth"/> levels
		/// deep: 128 KB on 64-bit .NET. Mono's EnsureSufficientExecutionStack checks nothing, but Mono raises an
		/// exception when managed code runs out of stack (native code that does ends the process), and lets a
		/// frame at least 64 KB above catch it, except on ARM64 (<see cref="MonoArm64Stack"/>). So there a method uses 96 KB, less than 0.1 ms, at every
		/// fourth level from the eighth on: four levels take less than the 32 KB between. IL2CPP has neither.
		/// </summary>
		internal static bool HasStackLeft(int depth)
		{
			return HasStackLeft(depth >= 8 && (depth & 3) == 0, depth);
		}

		/// <summary>
		/// <see cref="HasStackLeft(int)"/> for a recursion that knows itself at which levels Mono needs the probe.
		/// </summary>
		internal static bool HasStackLeft(bool probe, int depth)
		{
			try
			{
				RuntimeHelpers.EnsureSufficientExecutionStack();
			}
			catch (InsufficientExecutionStackException)
			{
				return false;
			}

			if (!probe || !PlatformAutoDetector.IsRunningOnMono || PlatformAutoDetector.IsRunningOnAOT)
				return true;

			NativeThread thread = CurrentThread();

			if (thread.StackKilobytes != 0)
				return MonoArm64Stack.Fits(thread.StackKilobytes, thread.Nesting, depth);

			try
			{
				return StackProbe(2048, 0, 0, 0) >= 0;
			}
			catch (StackOverflowException)
			{
				return false;
			}
		}

		// 48 bytes of stack a level on Mono 6.8, x64.
		[MethodImpl(MethodImplOptions.NoInlining)]
		private static long StackProbe(int levels, long a, long b, long c)
		{
			return levels == 0 ? 0 : (StackProbe(levels - 1, b + 1, c + 1, a + 1) + a + b + c) & long.MaxValue;
		}

		internal static void LeaveNative()
		{
			t_Thread.Nesting--;
		}

		/// <summary>
		/// Returns the open upvalue for the value stack slot at <paramref name="index"/>, creating it if no
		/// closure captured that slot yet, so closures that capture one variable share one upvalue.
		/// </summary>
		private Upvalue FindUpvalue(int index)
		{
			Upvalue previous = null;
			Upvalue current = m_OpenUpvalues;

			while (current != null && current.Index > index)
			{
				previous = current;
				current = current.NextOpen;
			}

			if (current != null && current.Index == index)
				return current;

			Upvalue created = new Upvalue(m_ValueStack, index) { NextOpen = current };

			if (previous == null)
				m_OpenUpvalues = created;
			else
				previous.NextOpen = created;

			return created;
		}

		/// <summary>
		/// Closes the open upvalues of the value stack slots at <paramref name="level"/> and above: their
		/// variables go out of scope, so the upvalues keep the values from now on.
		/// </summary>
		private void CloseUpvalues(int level)
		{
			Upvalue u = m_OpenUpvalues;

			while (u != null && u.Index >= level)
			{
				Upvalue next = u.NextOpen;
				u.Close();
				u.NextOpen = null;
				u = next;
			}

			if (WriteBarrier.IsFree || !ReferenceEquals(m_OpenUpvalues, u))
				m_OpenUpvalues = u;
		}

		/// <summary>
		/// Closes the open upvalue of the value stack slot <paramref name="index"/> alone, if it has one.
		/// </summary>
		private void CloseUpvalue(int index, Upvalue before = null)
		{
			Upvalue u = before == null ? m_OpenUpvalues : before.NextOpen;

			while (u != null && u.Index > index)
			{
				before = u;
				u = u.NextOpen;
			}

			if (u == null || u.Index != index)
				return;

			if (before == null)
				m_OpenUpvalues = u.NextOpen;
			else
				before.NextOpen = u.NextOpen;

			u.Close();
			u.NextOpen = null;
		}

		/// <summary>
		/// Adds this processor's stacks to <paramref name="meter"/>, and on the main one those of the running coroutines.
		/// </summary>
		/// <summary>
		/// Lets go of the chunk that ran last when nothing runs: before a load and a measurement, so that no more than one
		/// chunk stays without a function.
		/// </summary>
		internal void ForgetLastChunk()
		{
			if (m_ExecutionStack.Count == 0)
				m_RunningChunk = null;
		}

		internal void Measure(MemoryMeter meter)
		{
			ForgetDeadRegisters();
			meter.Add(m_ValueStack);
			m_ExecutionStack.Measure(meter);
			MeasureCallObjects(meter);

			if (m_Kept.Frames != null)
				m_Kept.Frames.Measure(meter);

			if (m_AwaitRequest != null)
				meter.Add(Awaited.Coroutine);

			meter.Add(m_DeathError);

			for (int i = 0; i < m_PendingCloseCount; i++)
				meter.Add(ref m_PendingCloses[i].Value);

			if (m_YieldValues != null)
				meter.Bytes += (long)MemoryMeter.ValueBytes * m_YieldValues.Length; // empty between two yields

			if (m_PendingCloses != null)
				meter.Bytes += (long)PendingCloseBytes * m_PendingCloses.Length;

			if (m_CoroutinesStack != null)
				for (int k = 0; k < m_CoroutinesStack.Count; k++)
					meter.Add(m_CoroutinesStack[k].AssociatedCoroutine);
		}

		internal SourceRef GetCoroutineSuspendedLocation()
		{
			return m_State == CoroutineState.Dead ? m_Kept.Location : RegisterSource(m_SavedInstructionPtr) ?? ReturnPoint(PlaceAddress(m_SavedInstructionPtr)).Source;
		}
	}
}
