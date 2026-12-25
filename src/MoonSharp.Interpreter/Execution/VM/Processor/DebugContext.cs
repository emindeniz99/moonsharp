using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Diagnostics;

namespace MoonSharp.Interpreter.Execution.VM
{
	sealed partial class Processor
	{
		// Shared by a Script's main processor and all its coroutines.
		private class DebugContext
		{
			public bool DebuggerEnabled = true;
			// Null without a debugger. Another thread can detach it, so read this once per use.
			public AttachedDebugger DebuggerAttached = null;
			// The attached debugger, or null while Script.DebuggerEnabled is false.
			public AttachedDebugger ActiveDebugger { get { return DebuggerEnabled ? DebuggerAttached : null; } }

			// The active debugger while it has to see every instruction: until its first statement, during a step, while
			// a pause is asked for, and as long as the script has a breakpoint. Otherwise null, and the script runs as
			// without a debugger (Processor.LookOrRest); errors still go to ActiveDebugger.
			public AttachedDebugger Watcher
			{
				get
				{
					AttachedDebugger attached = DebuggerAttached;
					return attached != null && attached.Watching && DebuggerEnabled ? attached : null;
				}
			}

			// The chunks whose breakpoints have changed, until the script's thread sets their traps (Processor.ApplyTraps).
			// Any thread adds one, under the lock of the list.
			// Weak: a chunk can go before its turn comes.
			public readonly List<WeakReference<ByteCode>> StaleTraps = new List<WeakReference<ByteCode>>();
			// Written under that lock, and not volatile: each call from the host asks it, and il2cpp makes a full memory barrier of a
			// volatile read, which was a fifth of the time of such a call. Seen late, it is seen at the next checkpoint.
			public bool TrapsStale;
			// Whether the last checkpoint showed its instruction to the debugger.
			public bool Listened;
			// Register code runs the instruction of a trap; the checkpoint that follows is only there to read Run again.
			public bool AfterTrap;

			// While Processor.BeginRecovery gives its reserve: one for the Script, not for each coroutine.
			public bool Recovering;

			// How many SourceRefs have a breakpoint that Processor.SetBreakpoint has set.
			public int Breakpoints;
			public List<SourceRef> BreakPoints = new List<SourceRef>();

			// The loop decrements Countdown on every instruction and takes the slow path
			// (ExecutionCheckpoint) when it reaches zero. Armed is what it was last set to, so
			// Armed - Countdown instructions have run since then.
			public int Countdown;
			public int Armed;
			// Instructions run since the host's outermost call into the Script began, and when the
			// interrupt handler is due next.
			public long Executed;
			// In the calls of the host since the last WeakEntries.WipeStack.
			public long SinceWipe;
			public long NextInterruptCheck;
			// When that call has run for Script.TimeLimitMs, as Stopwatch.GetTimestamp counts. 0 without a limit.
			public long Deadline;
			// The same for a load that the host starts outside a call (Processor.BeginLoad), and its steps since the last look.
			public long LoadDeadline;
			// The limit that Deadline or LoadDeadline was made from.
			public int TimeLimitMs;
			public int LoadWork;
			// Coroutines with an AutoYieldCounter that run now: every instruction takes the slow path.
			public int AutoYielding;
			// Calls into the Script that have not returned yet (host calls, callbacks, resumes).
			public int EntryDepth;
			// The thread of the outermost of those calls (Processor.EnterProcessor), 0 while there is none.
			public int OwningThread;
			// Steps of library loops since the interrupt handler last ran for them (Processor.LibraryWork).
			public int LibraryWork;
			// The count at which the interrupt handler or the time limit stopped the call of the host that runs, or -1. It holds until that call
			// returns, also when a C# function catches the exception.
			public long StoppedAt = -1;
			// Calls of C# functions until the next look at the clock, how many there are between two looks, the time of the last
			// one (Environment.TickCount), and whether the interrupt handler has to be asked because much time has gone by.
			public int CallsUntilClock = 1;
			public int CallsPerClock = 1;
			public int Clock;
			public bool AskSoon;

			// Null while no profiler is on.
			public ScriptProfiler Profiler;

			// The next look of the profiler can come before the next call of the interrupt handler.
			public void ArmProfiler()
			{
				if (Profiler != null && Profiler.Due - Executed < Countdown)
					Armed = Countdown = (int)Math.Max(1, Profiler.Due - Executed);
			}

			public void Rearm(int countdown)
			{
				Executed += Armed - Countdown;
				Armed = Countdown = countdown;
			}

			/// <summary>
			/// Lets the loop run one instruction, which is counted already, and take its checkpoint at the next one.
			/// </summary>
			public void PassTrap()
			{
				Executed += Armed - Countdown;
				Armed = 1;
				Countdown = 2;
				AfterTrap = true;
			}

			/// <summary>
			/// Makes a running loop take its checkpoint at the next instruction. Any thread: another thread than the
			/// script's only writes the countdown, which the loop can overwrite in the same moment (the checkpoint then
			/// comes with the interval, at most INTERRUPT_INTERVAL instructions later), and the instructions that were
			/// left of the interval count as run.
			/// </summary>
			public void Wake()
			{
				if (CurrentThread().Id == System.Threading.Volatile.Read(ref OwningThread))
				{
					AfterTrap = false;
					Rearm(0);
				}
				else
					Countdown = 0;
			}
		}

		// What exists only while a debugger is attached.
		private class AttachedDebugger
		{
			public readonly IDebugger Debugger;
			public readonly DebugService Service;
			// Breakpoints and steps go by line, not by statement.
			public readonly bool LineBased;

			public DebuggerAction.ActionType CurrentAction = DebuggerAction.ActionType.None;
			// See DebugContext.Watcher. Another thread can ask for a pause or set a breakpoint: the script's thread sees it
			// when a call of the host begins and every INTERRUPT_INTERVAL instructions.
			public bool Watching = true;
			// After a rest nobody knows whether the statement that runs has begun: it counts as begun, so that a pause
			// waits for the next one. Register code only changes over where a statement starts and takes this back.
			public bool InStatement;
			// DebugService.RequestPause, from any thread, until the stop.
			public volatile bool PauseRequested;
			public CodeAddress ByteCodeTarget;
			// The frame a step started in: a processor and its number of frames.
			public Processor StepProcessor;
			public int StepDepth;

			// The last exception of C# code that is not an InterpreterException, and whether the debugger is
			// being told about it now. No pcall catches such an exception.
			public Exception ClrException;
			public bool InClrException;

			// What the traces that hold now were made for. Each coroutine has its own and takes them with it.
			object m_TracesFor = new object();
			Processor m_TracedProcessor;
			FrameTraces m_TracedFrames;

			public AttachedDebugger(IDebugger debugger, DebugService service)
			{
				Debugger = debugger;
				Service = service;
				LineBased = (debugger.GetDebuggerCaps() & DebuggerCaps.HasLineBasedBreakpoints) != 0;
			}

			// After a while without the debugger, a frame can be another one than the one traced at its depth.
			public void ForgetTraces()
			{
				m_TracesFor = new object();
				m_TracedProcessor = null;
			}

			public ref FrameTrace TraceOf(Processor processor)
			{
				if (processor != m_TracedProcessor)
				{
					if (processor.m_FrameTraces == null || processor.m_FrameTraces.For != m_TracesFor)
						processor.m_FrameTraces = new FrameTraces(m_TracesFor);

					m_TracedFrames = processor.m_FrameTraces;
					m_TracedProcessor = processor;
				}

				int depth = processor.m_ExecutionStack.Count;

				if (depth >= m_TracedFrames.Items.Length)
					Array.Resize(ref m_TracedFrames.Items, depth * 2);

				return ref m_TracedFrames.Items[depth];
			}
		}

		FrameTraces m_FrameTraces;

		private class FrameTraces
		{
			public readonly object For;
			public FrameTrace[] Items = new FrameTrace[8];

			public FrameTraces(object tracesFor)
			{
				For = tracesFor;
			}
		}

		// Where one frame was when the debugger last saw it.
		private struct FrameTrace
		{
			public SourceRef Statement;
			public int Order; // of the last place in the function that the debugger was at
			// The line of the function itself. Only instructions that set the frame up have it.
			public SourceRef Header;
			// The header had a breakpoint when the function was called: it is for the first statement.
			public bool HeaderBreakpoint;
			// Header is that of the frame. It is not for a frame that the debugger did not see from its start.
			public bool HasHeader;
		}
	}

	/// <summary>
	/// The conditions of the breakpoints that have one. Not in SourceRef: a chunk holds 30 to 60 of those per KB of source, and
	/// only a debugger makes conditions.
	/// </summary>
	internal static class BreakpointConditions
	{
		static readonly ConditionalWeakTable<SourceRef, DynamicExpression> s_Conditions = new ConditionalWeakTable<SourceRef, DynamicExpression>();

		internal static DynamicExpression Get(SourceRef breakpoint)
		{
			DynamicExpression condition;
			return s_Conditions.TryGetValue(breakpoint, out condition) ? condition : null;
		}

		internal static void Set(SourceRef breakpoint, DynamicExpression condition)
		{
			s_Conditions.Remove(breakpoint);

			if (condition != null)
				s_Conditions.Add(breakpoint, condition);
		}
	}
}
