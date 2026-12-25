using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using MoonSharp.Interpreter.Debugging;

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

			// How many SourceRefs have a breakpoint that Processor.SetBreakpoint has set.
			public int Breakpoints;

		// A proof (docs/research/2026-12-24-debugger-registers.md): breakpoints are traps in register code, and a
		// debugger that only has breakpoints rests. Stack code does not see them then.
		public bool RegisterTraps;
			public List<SourceRef> BreakPoints = new List<SourceRef>();

			// The loop decrements Countdown on every instruction and takes the slow path
			// (ExecutionCheckpoint) when it reaches zero. Armed is what it was last set to, so
			// Armed - Countdown instructions have run since then.
			public int Countdown;
			public int Armed;
			// Instructions run since the host's outermost call into the Script began, and when the
			// interrupt handler is due next.
			public long Executed;
			public long NextInterruptCheck;
			// Coroutines with an AutoYieldCounter that run now: every instruction takes the slow path.
			public int AutoYielding;
			// Calls into the Script that have not returned yet (host calls, callbacks, resumes).
			public int EntryDepth;
			// The thread of the outermost of those calls (Processor.EnterProcessor), 0 while there is none.
			public int OwningThread;
			// Steps of library loops since the interrupt handler last ran for them (Processor.LibraryWork).
			public int LibraryWork;

			public void Rearm(int countdown)
			{
				Executed += Armed - Countdown;
				Armed = Countdown = countdown;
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
			public int ByteCodeTarget = -1;
			// The frame a step started in: a processor and its number of frames.
			public Processor StepProcessor;
			public int StepDepth;

			// The last exception of C# code that is not an InterpreterException, and whether the debugger is
			// being told about it now. No pcall catches such an exception.
			public Exception ClrException;
			public bool InClrException;

			ConditionalWeakTable<Processor, FrameTraces> m_Traces = new ConditionalWeakTable<Processor, FrameTraces>();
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
				m_Traces = new ConditionalWeakTable<Processor, FrameTraces>();
				m_TracedProcessor = null;
			}

			public ref FrameTrace TraceOf(Processor processor)
			{
				if (processor != m_TracedProcessor)
				{
					m_TracedFrames = m_Traces.GetValue(processor, _ => new FrameTraces());
					m_TracedProcessor = processor;
				}

				int depth = processor.m_ExecutionStack.Count;

				if (depth >= m_TracedFrames.Items.Length)
					Array.Resize(ref m_TracedFrames.Items, depth * 2);

				return ref m_TracedFrames.Items[depth];
			}
		}

		private class FrameTraces
		{
			public FrameTrace[] Items = new FrameTrace[8];
		}

		// Where one frame was when the debugger last saw it.
		private struct FrameTrace
		{
			public SourceRef Statement;
			public int InstructionPtr;
			// The line of the function itself. Only instructions that set the frame up have it.
			public SourceRef Header;
			// The header had a breakpoint when the function was called: it is for the first statement.
			public bool HeaderBreakpoint;
		}
	}
}
