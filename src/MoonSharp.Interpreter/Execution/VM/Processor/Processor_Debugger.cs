using System;
using System.Collections.Generic;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.DataStructs;

namespace MoonSharp.Interpreter.Execution.VM
{
	// This part is practically written procedural style - it looks more like C than C#.
	// This is intentional so to avoid this-calls and virtual-calls as much as possible.
	// Same reason for the "sealed" declaration.
	sealed partial class Processor
	{
		/// <summary>
		/// A breakpoint goes with its chunk: nothing can show it or clear it afterwards.
		/// </summary>
		internal void ForgetBreakpoints(Predicate<SourceRef> isGone)
		{
			if (m_Debug.BreakPoints != null)
				m_Debug.BreakPoints.RemoveAll(isGone);
		}

		internal void AttachDebugger(IDebugger debugger)
		{
			var service = new DebugService(m_Script, this);
			m_Debug.DebuggerAttached = new AttachedDebugger(debugger, service);
			m_Debug.Rearm(0); // a running loop takes the slow path at its next instruction
			AllTrapsChanged();
			debugger.SetDebugService(service);
		}

		internal void DetachDebugger()
		{
			AttachedDebugger attached = m_Debug.DebuggerAttached;

			if (attached != null)
			{
				attached.Debugger.SetDebugService(null);
				m_Debug.DebuggerAttached = null;
				AllTrapsChanged();
			}
		}

		/// <summary>
		/// The breakpoints of a source have changed, or the debugger that they are for. Any thread: the script's thread
		/// sets the traps before its next instruction (<see cref="ApplyTraps"/>), or when its next call begins.
		/// </summary>
		internal void TrapsChanged(SourceCode source)
		{
			SourceText text = source.TextOrNull;

			if (text != null && text.Chunk != null)
				TrapsChanged(text.Chunk);
		}

		internal void TrapsChanged(ByteCode chunk)
		{
			lock (m_Debug)
			{
				ByteCode stale = null;
				m_Debug.StaleTraps = m_Debug.StaleTraps ?? new List<WeakReference<ByteCode>>();

				foreach (WeakReference<ByteCode> w in m_Debug.StaleTraps)
				{
					if (w.TryGetTarget(out stale) && stale == chunk)
						break;

					stale = null;
				}

				if (stale == null)
					m_Debug.StaleTraps.Add(new WeakReference<ByteCode>(chunk));

				m_Debug.TrapsStale = true;
			}

			m_Debug.Wake();
		}

		private void AllTrapsChanged()
		{
			for (int k = 0; k < m_Script.SourceCodeCount; k++)
				TrapsChanged(m_Script.GetSourceCode(k));
		}

		private void ApplyTraps()
		{
			WeakReference<ByteCode>[] chunks;

			lock (m_Debug)
			{
				chunks = m_Debug.StaleTraps.ToArray();
				m_Debug.StaleTraps.Clear();
				m_Debug.TrapsStale = false;
			}

			AttachedDebugger attached = m_Debug.DebuggerAttached;

			foreach (WeakReference<ByteCode> w in chunks)
			{
				ByteCode chunk;

				if (!w.TryGetTarget(out chunk))
					continue;

				if (attached != null)
					BreakpointTraps.Set(chunk);
				else
					BreakpointTraps.Clear(chunk);
			}
		}

		private void StackTrap(int address)
		{
			TrapSite site;

			if (m_RunningChunk.Traps != null && m_RunningChunk.Traps.TryGetValue(address, out site) && site.IsTrap)
				TrapNote(address, address, site.First);
		}

		/// <summary>
		/// A line can begin at <paramref name="address"/>, in stack code or in register code, of a function with a
		/// breakpoint: what <see cref="ListenDebugger"/> does there for a debugger that looks at every instruction,
		/// without the pause and the steps, which make a debugger look. <paramref name="order"/> grows from one place of the function to the
		/// next, as the addresses of stack code and the numbers of the statements of register code do.
		/// </summary>
		private void TrapNote(int address, int order, bool first)
		{
			AttachedDebugger attached = m_Debug.ActiveDebugger;

			if (attached == null)
				return;

			SourceRef here = m_RunningChunk.SourceOf(address);
			ref FrameTrace trace = ref TraceOfFrame(attached, first);

			if (order <= trace.Order)
				trace.Statement = null;

			trace.Order = order;

			// A statement of register code can be one that nobody wrote, as the return at the end of a function.
			if (here == null || here.CannotBreakpoint || here == trace.Header)
				return;

			bool isNew = trace.Statement == null || !IsSameStop(attached, trace.Statement, here);
			trace.Statement = here;
			bool stop = false;

			if (trace.HeaderBreakpoint)
			{
				trace.HeaderBreakpoint = false;

				if (!(here.Breakpoint && IsSameStop(attached, trace.Header, here)))
					stop = IsBreakpointHit(attached, trace.Header);
			}

			if (isNew && here.Breakpoint)
				stop |= IsBreakpointHit(attached, here);

			if (stop)
				BreakInDebugger(attached, address);
		}

		/// <summary>
		/// The debugger's record of the frame that runs. A frame that it has not seen before gets a new one;
		/// <paramref name="atStart"/> says that the frame is at its first statement, where a breakpoint on the function's
		/// own line is hit.
		/// </summary>
		private ref FrameTrace TraceOfFrame(AttachedDebugger attached, bool atStart)
		{
			ref FrameTrace trace = ref attached.TraceOf(this);

			if (m_ExecutionStack.Count == 0)
				return ref trace;

			ref CallStackItem frame = ref m_ExecutionStack.Peek();

			// The flag is the frame's, the record another debugger's after one was attached in the middle of a call.
			if ((frame.Flags & CallStackItemFlags.Traced) == 0 || !trace.HasHeader)
			{
				frame.Flags |= CallStackItemFlags.Traced;
				SourceRef header = HeaderOfFrame();
				trace = new FrameTrace() { Header = header, HasHeader = true, HeaderBreakpoint = atStart && header != null && header.Breakpoint };
			}

			return ref trace;
		}

		/// <summary>
		/// Decides whether the debugger has to see every instruction from here on. It has nothing to look for when its
		/// last answer was to run, no breakpoint is set and no pause is asked for: the script then runs its fused
		/// instructions and its register code, as without a debugger. Called where a call of the host begins, at every
		/// checkpoint of a debugger that rests (every INTERRUPT_INTERVAL instructions, and at once after the first
		/// breakpoint is set), so a breakpoint or a pause that another thread brings is seen then.
		/// </summary>
		private void LookOrRest(AttachedDebugger attached)
		{
			bool watch = attached.CurrentAction != DebuggerAction.ActionType.Run
				|| attached.PauseRequested || attached.Debugger.IsPauseRequested();

			// What the debugger knew about the frames is old after a rest.
			if (watch && !attached.Watching)
			{
				attached.ForgetTraces();
				attached.InStatement = true;
			}

			attached.Watching = watch;
		}

		internal void RequestDebuggerPause()
		{
			AttachedDebugger attached = m_Debug.DebuggerAttached;

			if (attached != null)
			{
				attached.PauseRequested = true;
				m_Debug.Wake(); // the checkpoint asks LookOrRest
			}
		}

		internal bool DebuggerEnabled
		{
			get { return m_Debug.DebuggerEnabled; }
			set
			{
				AttachedDebugger attached = m_Debug.DebuggerAttached;

				if (value && !m_Debug.DebuggerEnabled && attached != null)
				{
					attached.ForgetTraces();
					attached.Watching = true;
					m_Debug.Rearm(0); // as when a debugger is attached
				}

				m_Debug.DebuggerEnabled = value;
			}
		}


		private void ListenDebugger(AttachedDebugger attached, int instructionPtr, int order, bool registers = false, bool first = false)
		{
			SourceRef here = m_RunningChunk.SourceOf(instructionPtr);
			// Register code comes where a statement starts.
			OpCode opcode = registers ? OpCode.Nop : m_RunningChunk.Code[instructionPtr].OpCode;
			ref FrameTrace trace = ref TraceOfFrame(attached, registers && first);

			if (opcode == OpCode.Meta || opcode == OpCode.BeginFn)
				trace = new FrameTrace() { Header = here, HeaderBreakpoint = here != null && here.Breakpoint, HasHeader = true };

			// No statement is under way where one starts.
			if (registers)
				attached.InStatement = false;

			if (attached.InStatement)
			{
				attached.InStatement = false;

				if (opcode != OpCode.Meta && opcode != OpCode.BeginFn)
					trace.Statement = here;
			}
			// A jump back starts a line again, as for Lua's line hook: a loop on one line.
			else if (order <= trace.Order)
				trace.Statement = null;

			trace.Order = order;

			// The instructions that set a frame up have the function's line; its parameters have no values yet.
			bool inStatement = here != null && !here.CannotBreakpoint && here != trace.Header;
			bool isNew = false;
			SourceRef headerBreakpoint = null;

			if (inStatement)
			{
				isNew = trace.Statement == null || !IsSameStop(attached, trace.Statement, here);
				trace.Statement = here;

				if (trace.HeaderBreakpoint && !(here.Breakpoint && IsSameStop(attached, trace.Header, here)))
					headerBreakpoint = trace.Header;

				trace.HeaderBreakpoint = false;
			}

			// Breakpoints run Lua code: trace may point to an old array after this.
			// A pause waits for the next statement: in the middle of one, the values that it works on have been read, and
			// one that the user changes there would be lost. Every loop starts a statement again and again.
			bool stop = (attached.PauseRequested || attached.Debugger.IsPauseRequested()) && isNew;

			if (headerBreakpoint != null)
				stop |= IsBreakpointHit(attached, headerBreakpoint);

			if (isNew && here.Breakpoint)
				stop |= IsBreakpointHit(attached, here);

			if (stop || IsStepDone(attached, instructionPtr, inStatement, isNew))
				BreakInDebugger(attached, instructionPtr);
		}

		private SourceRef HeaderOfFrame()
		{
			Closure function = m_ExecutionStack.Count > 0 ? m_ExecutionStack.Peek().Function : null;

			if (function == null)
				return null;

			int meta = function.EntryPointByteCodeLocation;
			return m_RunningChunk.FindMeta(ref meta) ? m_RunningChunk.SourceOf(meta) : null;
		}

		private static bool IsSameStop(AttachedDebugger attached, SourceRef a, SourceRef b)
		{
			return attached.LineBased ? a.SourceIdx == b.SourceIdx && a.FromLine == b.FromLine : a == b;
		}

		private static bool IsBreakpointHit(AttachedDebugger attached, SourceRef breakpoint)
		{
			try
			{
				Func<SourceRef, bool> filter = attached.Service.BreakpointFilter;

				if (filter != null)
					return filter(breakpoint);

				DynamicExpression condition = BreakpointConditions.Get(breakpoint);
				return condition == null || condition.Evaluate().CastToBool();
			}
			catch (InterpreterException)
			{
				// A condition that fails is not an error of the script. Stop, so that somebody looks at it.
				return true;
			}
		}

		private bool IsStepDone(AttachedDebugger attached, int instructionPtr, bool inStatement, bool isNew)
		{
			switch (attached.CurrentAction)
			{
				case DebuggerAction.ActionType.Run:
					return false;
				case DebuggerAction.ActionType.ByteCodeStepIn:
					return true;
				case DebuggerAction.ActionType.ByteCodeStepOver:
					return attached.ByteCodeTarget.Is(m_RunningChunk, instructionPtr);
				case DebuggerAction.ActionType.ByteCodeStepOut:
					return HasStepFrameReturned(attached);
				// A step ends where a statement starts, in stack code as in register code: not in what is left of the
				// statement that made a call, after the call has returned.
				case DebuggerAction.ActionType.StepOut:
					return isNew && HasStepFrameReturned(attached);
				case DebuggerAction.ActionType.StepIn:
					return isNew;
				case DebuggerAction.ActionType.StepOver:
					return isNew && (HasStepFrameReturned(attached)
						|| (this == attached.StepProcessor && m_ExecutionStack.Count == attached.StepDepth));
				default:
					// The first statement after a debugger was attached.
					return inStatement;
			}
		}

		/// <summary>
		/// True when the frame a step started in has returned, or when its coroutine has yielded or ended.
		/// </summary>
		private static bool HasStepFrameReturned(AttachedDebugger attached)
		{
			Processor processor = attached.StepProcessor;

			return (processor.m_State != CoroutineState.Main && processor.m_State != CoroutineState.Running)
				|| processor.m_ExecutionStack.Count < attached.StepDepth;
		}

		private void BreakInDebugger(AttachedDebugger attached, int instructionPtr)
		{
			WaitForAction(attached, instructionPtr);

			// A step looks at the next instruction, also after a stop at an error, where the debugger may have rested.
			LookOrRest(attached);

			if (attached.Watching)
				m_Debug.Rearm(0);
		}

		private void WaitForAction(AttachedDebugger attached, int instructionPtr)
		{
			attached.CurrentAction = DebuggerAction.ActionType.None;
			attached.PauseRequested = false;
			RefreshDebugger(attached, false, instructionPtr);
			int line = LineOfText(instructionPtr);

			while (true)
			{
				var action = attached.Debugger.GetAction(line, m_RunningChunk.SourceOf(instructionPtr));
				DebuggerAction.ActionType step = action.Action;

				// Register code has no instructions of stack code to step through: its steps are statements.
				if (m_ExecutionStack.Count > 0 && (m_ExecutionStack.Peek().Flags & CallStackItemFlags.RegisterFrame) != 0)
				{
					if (step == DebuggerAction.ActionType.ByteCodeStepIn)
						step = DebuggerAction.ActionType.StepIn;
					else if (step == DebuggerAction.ActionType.ByteCodeStepOver)
						step = DebuggerAction.ActionType.StepOver;
					else if (step == DebuggerAction.ActionType.ByteCodeStepOut)
						step = DebuggerAction.ActionType.StepOut;
				}

				switch (step)
				{
					case DebuggerAction.ActionType.StepIn:
					case DebuggerAction.ActionType.StepOver:
					case DebuggerAction.ActionType.StepOut:
					case DebuggerAction.ActionType.ByteCodeStepOut:
						attached.CurrentAction = step;
						attached.StepProcessor = this;
						attached.StepDepth = m_ExecutionStack.Count;
						return;
					case DebuggerAction.ActionType.ByteCodeStepIn:
					case DebuggerAction.ActionType.Run:
						attached.CurrentAction = step;
						return;
					case DebuggerAction.ActionType.ByteCodeStepOver:
						attached.CurrentAction = step;
						attached.ByteCodeTarget = new CodeAddress(m_RunningChunk, instructionPtr + 1);
						return;
					case DebuggerAction.ActionType.ToggleBreakpoint:
						ToggleBreakPoint(action, null);
						RefreshDebugger(attached, true, instructionPtr);
						break;
					case DebuggerAction.ActionType.ResetBreakpoints:
						ResetBreakPoints(action);
						RefreshDebugger(attached, true, instructionPtr);
						break;
					case DebuggerAction.ActionType.SetBreakpoint:
						ToggleBreakPoint(action, true);
						RefreshDebugger(attached, true, instructionPtr);
						break;
					case DebuggerAction.ActionType.ClearBreakpoint:
						ToggleBreakPoint(action, false);
						RefreshDebugger(attached, true, instructionPtr);
						break;
					case DebuggerAction.ActionType.Refresh:
						RefreshDebugger(attached, false, instructionPtr);
						break;
					case DebuggerAction.ActionType.HardRefresh:
						RefreshDebugger(attached, true, instructionPtr);
						break;
					case DebuggerAction.ActionType.ViewFrame:
						var callStack = Debugger_GetCallStack(m_RunningChunk.SourceOf(instructionPtr));

						if (action.StackFrame >= 0 && action.StackFrame < callStack.Count)
						{
							RefreshDebugger(attached, false, instructionPtr, action.StackFrame);
						}

						break;
					case DebuggerAction.ActionType.None:
					default:
						break;
				}
			}
		}

		/// <summary>
		/// The number of the instruction in what the debugger got of its chunk (<see cref="IDebugger.SetByteCode"/>).
		/// </summary>
		private int LineOfText(int instructionPtr)
		{
			for (int level = 0; ByteCode.IsPosition(instructionPtr) && level < m_ExecutionStack.Count; level++)
			{
				ref CallStackItem frame = ref m_ExecutionStack.Peek(level);

				if ((frame.Flags & CallStackItemFlags.RegisterFrame) != 0)
					return frame.Function.Chunk.LineOfText(frame.Function.Register, Math.Max(frame.SavedPc - 1, 0));
			}

			return instructionPtr;
		}

		private void ResetBreakPoints(DebuggerAction action)
		{
			SourceCode src = m_Script.GetSourceCode(action.SourceID);

			var breakpointLines = new Dictionary<int, DynamicExpression>();

			foreach (var line in action.Lines)
			{
				breakpointLines.Add(line, null);
			}

			ResetBreakPoints(src, breakpointLines);
		}

		internal Dictionary<int, DynamicExpression> ResetBreakPoints(SourceCode src, Dictionary<int, DynamicExpression> lineBreakpoints)
		{
			var result = new Dictionary<int, DynamicExpression>();

			foreach (SourceRef srf in src.Refs)
			{
				if (srf.CannotBreakpoint)
					continue;

				if (lineBreakpoints.TryGetValue(srf.FromLine, out var condition))
				{
					srf.Breakpoint = true;
					BreakpointConditions.Set(srf, condition);

					result[srf.FromLine] = condition; // a line can have several statements
				}
				else
				{
					srf.Breakpoint = false;
					BreakpointConditions.Set(srf, null);
				}
			}

			TrapsChanged(src);
			return result;
		}

		private bool ToggleBreakPoint(DebuggerAction action, bool? state)
		{
			SourceCode src = m_Script.GetSourceCode(action.SourceID);

			m_Debug.BreakPoints = m_Debug.BreakPoints ?? new List<SourceRef>();
			bool found = false;
			foreach (SourceRef srf in src.Refs)
			{
				if (srf.CannotBreakpoint)
					continue;

				if (srf.IncludesLocation(action.SourceID, action.SourceLine, action.SourceCol))
				{
					found = true;

					//System.Diagnostics.Debug.WriteLine(string.Format("BRK: found {0} for {1} on contains", srf, srf.Type));

					srf.Breakpoint = state ?? !srf.Breakpoint;

					if (srf.Breakpoint)
					{
						m_Debug.BreakPoints.Add(srf);
					}
					else
					{
						m_Debug.BreakPoints.Remove(srf);
					}
				}
			}

			TrapsChanged(src);

			if (!found)
			{
				int minDistance = int.MaxValue;
				SourceRef nearest = null;

				foreach (SourceRef srf in src.Refs)
				{
					if (srf.CannotBreakpoint)
						continue;

					int dist = srf.GetLocationDistance(action.SourceID, action.SourceLine, action.SourceCol);

					if (dist < minDistance)
					{
						minDistance = dist;
						nearest = srf;
					}
				}

				if (nearest != null)
				{
					//System.Diagnostics.Debug.WriteLine(string.Format("BRK: found {0} for {1} on distance {2}", nearest, nearest.Type, minDistance));

					nearest.Breakpoint = state ?? !nearest.Breakpoint;
					TrapsChanged(src);

					if (nearest.Breakpoint)
					{
						m_Debug.BreakPoints.Add(nearest);
					}
					else
					{
						m_Debug.BreakPoints.Remove(nearest);
					}

					return true;
				}
				else
					return false;
			}
			else
				return true;
		}

		private void RefreshDebugger(AttachedDebugger attached, bool hard, int instructionPtr, int stackFrameIndex = -1)
		{
			if (stackFrameIndex < 0)
			{
				stackFrameIndex = 0;
			}

			SourceRef sref = GetCurrentSourceRef(instructionPtr);
			ScriptExecutionContext context = new ScriptExecutionContext(this, null, sref);

			List<DynamicExpression> watchList = attached.Debugger.GetWatchItems();
			List<WatchItem> callStack = Debugger_GetCallStack(sref);
			List<WatchItem> watches = Debugger_RefreshWatches(context, watchList);
			List<WatchItem> vstack = Debugger_RefreshVStack();
			List<WatchItem> locals = Debugger_RefreshLocals(stackFrameIndex);
			List<WatchItem> closure = Debugger_RefreshClosure(stackFrameIndex);
			List<WatchItem> threads = Debugger_RefreshThreads(context);

			attached.Debugger.Update(WatchType.CallStack, callStack, -1);
			attached.Debugger.Update(WatchType.Watches, watches, -1);
			attached.Debugger.Update(WatchType.VStack, vstack, -1);
			attached.Debugger.Update(WatchType.Locals, locals, stackFrameIndex);
			attached.Debugger.Update(WatchType.Closure, closure, stackFrameIndex);
			attached.Debugger.Update(WatchType.Threads, threads, -1);

			if (hard)
				attached.Debugger.RefreshBreakpoints(m_Debug.BreakPoints ?? new List<SourceRef>());
		}

		/// <summary>
		/// The processor whose code runs: the innermost coroutine, or this one, the main one.
		/// </summary>
		internal Processor Debugger_Running
		{
			get { return m_CoroutinesStack.Count > 0 ? m_CoroutinesStack[m_CoroutinesStack.Count - 1] : this; }
		}

		/// <summary>
		/// The exception filter of the loop, for what is not an InterpreterException: a C# function that threw
		/// a NullReferenceException, say. A filter runs before anything unwinds, so the debugger can stop at the
		/// call with the frames as they were. It always returns false: the exception goes on to the host as
		/// if nobody had looked.
		/// </summary>
		private bool ShowClrException(Exception thrown, int instructionPtr)
		{
			if (!(thrown is InterpreterException))
				KeepStack(thrown, instructionPtr - 1);

			// The innermost loop is asked first and sees all frames.
			if (!(thrown is InterpreterException) && !thrown.Data.IsReadOnly && !thrown.Data.Contains(InterpreterException.ScriptStackTraceKey))
			{
				ScriptStackFrame[] frames = ScriptStackTrace.Frames(m_Script, null, Debugger_GetCallStack(GetCurrentSourceRef(instructionPtr - 1), ScriptStackTrace.KEPT));
				thrown.Data[InterpreterException.ScriptStackKey] = frames;
				thrown.Data[InterpreterException.ScriptStackTraceKey] = ScriptStackTrace.Format(m_Script, frames);
			}

			AttachedDebugger attached = m_Debug.ActiveDebugger;

			// The outer loops, and a callback that throws it again, bring the same object.
			if (attached == null || thrown is InterpreterException || ReferenceEquals(thrown, attached.ClrException))
				return false;

			attached.ClrException = thrown;
			var ex = new ScriptRuntimeException(thrown, thrown.GetType().Name + ": " + thrown.Message);
			FillDebugData(ex, instructionPtr);

			if (!m_RunningChunk.IsAddress(ex.Address))
				return false;

			bool stop;
			attached.InClrException = true;

			try
			{
				stop = attached.Debugger.SignalRuntimeException(ex);
			}
			finally
			{
				attached.InClrException = false;
			}

			if (stop)
				BreakInDebugger(attached, ex.Address);

			return false;
		}

		internal bool Debugger_IsErrorCaught()
		{
			AttachedDebugger attached = m_Debug.ActiveDebugger;

			if (attached != null && attached.InClrException)
				return false;

			for (int c = m_CoroutinesStack.Count; c >= 0; c--)
			{
				CallStack frames = (c > 0 ? m_CoroutinesStack[c - 1] : this).m_ExecutionStack;

				// This one resumed the coroutine that the error leaves. coroutine.wrap passes the error on.
				if (c < m_CoroutinesStack.Count && frames.Count > 0 && frames.Peek().ClrFunction?.Name == "resume")
					return true;

				for (int i = 0; i < frames.Count; i++)
				{
					ref CallStackItem frame = ref frames.Peek(i);

					// pcall catches the errors of a C# function itself.
					if (frame.ErrorHandler != null || frame.ClrFunction?.Name == "pcall" || frame.ClrFunction?.Name == "xpcall")
						return true;
				}
			}

			return false;
		}

		private List<WatchItem> Debugger_RefreshThreads(ScriptExecutionContext context)
		{
			GrowingArray<Processor> coroutinesStack = m_Parent != null ? m_Parent.m_CoroutinesStack : this.m_CoroutinesStack;
			var threads = new List<WatchItem>();

			for (int k = 0; k < coroutinesStack.Count; k++)
			{
				int id = coroutinesStack[k].AssociatedCoroutine.ReferenceID;
				threads.Add(new WatchItem() { Address = id, Name = "coroutine #" + id.ToString() });
			}

			return threads;
		}

		// A register that is not in use can have the type of what was in it.
		private static bool IsRest(ref LuaValue v)
		{
			return v.Object == null && v.Type != DataType.Void && v.Type != DataType.Boolean && ((int)v.Type & LuaValue.TypeMask) != (int)DataType.Number;
		}

		private List<WatchItem> Debugger_RefreshVStack()
		{
			List<WatchItem> lwi = new List<WatchItem>();
			for (int i = 0; i < Math.Min(32, m_ValueStack.Count); i++)
			{
				LuaValue v = m_ValueStack.Peek(i);
				bool isEmpty = IsRest(ref v);

				// The slots of a '...' of a call that has returned hold anything, even that '...' itself.
				for (int k = 0; !isEmpty && v.Object == m_ValueStack && k < ValueStack.VarArgsCount(v.Number); k++)
				{
					int slot = ValueStack.VarArgsStart(v.Number) + k;
					isEmpty = slot >= m_ValueStack.Count || m_ValueStack[slot].Type == DataType.Tuple || IsRest(ref m_ValueStack[slot]);
				}

				lwi.Add(new WatchItem()
				{
					Address = i,
					Value = isEmpty ? DynValue.Nil : v.ToDynValue()
				});
			}

			return lwi;
		}

		private List<WatchItem> Debugger_RefreshWatches(ScriptExecutionContext context, List<DynamicExpression> watchList)
		{
			return watchList.ConvertAll(w => Debugger_RefreshWatch(context, w));
		}

		internal List<WatchItem> Debugger_RefreshLocals(int stackFrameIndex)
		{
			List<WatchItem> locals = new List<WatchItem>();

			if ((uint)stackFrameIndex >= (uint)m_ExecutionStack.Count) // -1: a continuation, no frame
				return locals;

			ref CallStackItem frame = ref CompleteFrame(stackFrameIndex);

			if (frame.Debug_Symbols > 0 && frame.BasePointer >= 0)
			{
				SymbolRef[] symbols = frame.Function.Chunk.SymbolLists[frame.Debug_Symbols - 1];
				int len = Math.Min(symbols.Length, m_ValueStack.Count - frame.BasePointer);

				for (int i = 0; i < len; i++)
				{
					LuaValue v = m_ValueStack[frame.BasePointer + i];

					locals.Add(new WatchItem()
					{
						IsError = false,
						LValue = symbols[i],
						Value = !IsDeclared(ref frame, i) ? null : v.ToDynValue(),
						Name = symbols[i].i_Name
					});
				}
			}

			return locals;
		}

		internal List<WatchItem> Debugger_RefreshClosure(int stackFrameIndex)
		{
			List<WatchItem> variables = new List<WatchItem>();

			if ((uint)stackFrameIndex >= (uint)m_ExecutionStack.Count) // -1: a continuation, no frame
				return variables;

			ref CallStackItem frame = ref CompleteFrame(stackFrameIndex);

			var closure = frame.Function;

			if (closure != null)
			{
				for (int i = 0; i < closure.GetUpvaluesCount(); i++)
				{
					var name = closure.GetUpvalueName(i);
					var symbolRef = SymbolRef.Upvalue(name, i);

					variables.Add(new WatchItem()
					{
						IsError = false,
						LValue = symbolRef,
						Value = closure.GetUpvalue(i),
						Name = name
					});
				}
			}

			return variables;
		}

		private WatchItem Debugger_RefreshWatch(ScriptExecutionContext context, DynamicExpression dynExpr)
		{
			try
			{
				SymbolRef L = dynExpr.FindSymbol(context);
				DynValue v = dynExpr.Evaluate(context);

				return new WatchItem()
				{
					IsError = dynExpr.IsConstant(),
					LValue = L,
					Value = v,
					Name = dynExpr.ExpressionCode
				};
			}
			catch (Exception ex)
			{
				return new WatchItem()
				{
					IsError = true,
					Value = DynValue.NewString(ex.Message),
					Name = dynExpr.ExpressionCode
				};
			}
		}

		/// <summary>
		/// Whether a call of the script made this frame of a script's function as a tail call: its caller does
		/// nothing after it but return its results. Lua gives such a caller's frame to the function it calls;
		/// here the frame stays below the threshold of the tail call optimisation, and the levels of error()
		/// step over it. A metamethod returns to the same place and is no tail call.
		/// </summary>
		private bool CalledAsTailCall(int frame)
		{
			return ReturnsFromTailCall(m_ExecutionStack.Peek(frame).ReturnAddress, frame + 1);
		}

		/// <summary>
		/// Where the call <paramref name="level"/> levels below the top is, for the message of error(): the top one is at
		/// <paramref name="location"/>. A C# function that waits for the result of a call (pcall) is a level of its own, and a
		/// function that ended in a tail call is none: "return raise(msg)" with error(msg, 2) in raise names the caller of the
		/// function that says so. A tail call of a C# function keeps the level, in Lua too. Null when the stack is not that
		/// deep, or for a C# function, whose location is the call of it and not where the error is.
		/// </summary>
		internal SourceRef LocationOfLevel(int level, SourceRef location)
		{
			if (State != CoroutineState.Running && State != CoroutineState.Main)
				location = GetCoroutineSuspendedLocation();

			// The frame above is one of a Lua function, with no level in between.
			bool belowLua = false;

			for (int i = 0; i < m_ExecutionStack.Count; i++)
			{
				ref CallStackItem c = ref CompleteFrame(i);
				bool isLua = c.ClrFunction == null;

				if (!(isLua && belowLua && CalledAsTailCall(i - 1)) && level-- == 0)
				{
					LibraryWork(i);
					return isLua || (location != null && location.IsClrLocation) ? location : null;
				}

				location = CallLocation(ref c, i + 1);
				belowLua = isLua && c.Continuation == null;

				if (c.Continuation != null && level-- == 0)
				{
					LibraryWork(i);
					return SourceRef.GetClrLocation();
				}
			}

			LibraryWork(m_ExecutionStack.Count);
			return null;
		}

		/// <summary>
		/// True when the frame <paramref name="level"/> levels below the top is a Lua function whose last act was the
		/// tail call of the Lua function above it. Lua has no such frame, and debug.getinfo does not count it.
		/// </summary>
		private bool EndedInTailCall(int level)
		{
			if (level < 1 || level >= m_ExecutionStack.Count)
				return false;

			ref CallStackItem callee = ref m_ExecutionStack.Peek(level - 1);

			return callee.ClrFunction == null && callee.Continuation == null && m_ExecutionStack.Peek(level).ClrFunction == null
				&& ReturnsFromTailCall(callee.ReturnAddress, level);
		}

		private bool ReturnsFromTailCall(int address, int caller)
		{
			if (address < 1 || caller >= m_ExecutionStack.Count)
				return false;

			// Register code returns from a tail call to one place, in every chunk.
			if (address == ByteCode.RegisterTailReturn)
				return true;

			// The address is in the code of the caller, which can be of another chunk.
			ByteCode chunk = m_ExecutionStack.Peek(caller).Function?.Chunk;

			if (chunk == null || address >= chunk.Count)
				return false;

			OpCode call = chunk.Code[address - 1].OpCode;
			ref CodeInstruction I = ref chunk.Code[address];

			return (call == OpCode.Call || call == OpCode.ThisCall) && I.OpCode == OpCode.Ret && I.NumVal == 1;
		}

		/// <summary>
		/// The calls that run, the innermost first. With an <paramref name="edge"/>, only so many of the first and of the last
		/// ones, and between them an item for the others: an exception keeps the list, and an endless recursion has 131,072.
		/// </summary>
		internal List<WatchItem> Debugger_GetCallStack(SourceRef startingRef, int edge = int.MaxValue / 2)
		{
			List<WatchItem> wis = new List<WatchItem>();

			for (int i = 0; i < m_ExecutionStack.Count; i++)
			{
				if (i == edge && m_ExecutionStack.Count > 2 * edge)
				{
					i = m_ExecutionStack.Count - edge;
					wis.Add(ScriptStackTrace.OmittedCalls(i - edge));
					startingRef = CallLocation(ref CompleteFrame(i - 1), i);
				}
				else if (i == ScriptStackTrace.KEPT && m_ExecutionStack.Omitted > 0)
				{
					// of a coroutine that has died
					wis.Add(ScriptStackTrace.OmittedCalls(m_ExecutionStack.Omitted));
				}

				ref CallStackItem c = ref CompleteFrame(i);

				ByteCode chunk = c.Function != null ? c.Function.Chunk : null;
				string callname;

				// A function with register code says its name itself; the Meta of stack code has the others'.
				if (chunk != null && c.Function.Register != null)
					callname = chunk.NameOf(c.Function.Register);
				else
					callname = chunk != null && chunk.Code[c.Debug_EntryPoint].OpCode == OpCode.Meta ? chunk.NameOf(ref chunk.Code[c.Debug_EntryPoint]) : null;

				if (c.ClrFunction != null)
				{
					wis.Add(new WatchItem()
					{
						Address = -1,
						FrameIndex = i,
						BasePtr = -1,
						RetAddress = c.ReturnAddress,
						Location = startingRef,
						Name = c.ClrFunction.Name
					});
				}
				else
				{
					wis.Add(new WatchItem()
					{
						Address = c.Debug_EntryPoint,
						FrameIndex = i,
						BasePtr = c.BasePointer,
						RetAddress = c.ReturnAddress,
						Name = callname,
						Location = startingRef,
					});
				}

				startingRef = CallLocation(ref c, i + 1);

				if (c.Continuation != null)
				{
					wis.Add(new WatchItem()
					{
						Name = c.Continuation.Name,
						FrameIndex = -1,
						Location = SourceRef.GetClrLocation()
					});
				}


			}

			return wis;
		}
	}
}
