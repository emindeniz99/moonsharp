using System;
using System.Collections.Generic;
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
		}

		// What exists only while a debugger is attached.
		private class AttachedDebugger
		{
			public readonly IDebugger Debugger;
			public readonly DebugService Service;
			// Breakpoints and steps go by line, not by statement.
			public readonly bool LineBased;

			public DebuggerAction.ActionType CurrentAction = DebuggerAction.ActionType.None;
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
			public int InstructionPtr;
			// The line of the function itself. Only instructions that set the frame up have it.
			public SourceRef Header;
			// The header had a breakpoint when the function was called: it is for the first statement.
			public bool HeaderBreakpoint;
		}
	}
}
