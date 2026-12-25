#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || MOONSHARP_DEBUG_SERVER // see ReleaseBuild.cs

using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Debugging;

namespace MoonSharp.VsCodeDebugger.DebuggerLogic
{
	/// <summary>
	/// Debugs one script for a session. The script's thread calls the IDebugger methods, the session's thread the
	/// others. The session's one lock guards everything here, so the two cannot wait for each other in a circle.
	/// While the script is stopped its thread waits in GetAction, and also does the session's work on the script
	/// (see <see cref="Invoke"/>): C# objects see the thread they always see. When such an object runs Lua code, the
	/// VM calls the IDebugger methods again, while m_IsStopped is true: that code is not debugged.
	/// </summary>
	internal sealed class AsyncDebugger : IDebugger
	{
		readonly Dictionary<int, LoadedSource> m_Sources = new Dictionary<int, LoadedSource>();

		ScriptDebugSession m_Session;
		bool m_Connected;
		bool m_IsStopped;
		string m_StopReason;
		Action m_Work;
		Exception m_WorkError;
		DebuggerAction.ActionType m_LastAction = DebuggerAction.ActionType.None;
		DebuggerAction.ActionType? m_Resume;

		// Read at every instruction, without the lock.
		volatile bool m_PauseRequested;

		public AsyncDebugger(Script script, Func<SourceCode, string> sourceFinder, string name)
		{
			Script = script;
			SourceFinder = sourceFinder;
			Name = name;
		}

		public Script Script { get; }
		public Func<SourceCode, string> SourceFinder { get; }
		public string Name { get; }
		public int ThreadId { get; private set; }

		public DebugService DebugService { get; private set; }
		public IEnumerable<LoadedSource> Sources => m_Sources.Values;
		public List<WatchItem> CallStack { get; private set; } = new List<WatchItem>();
		public List<WatchItem> Coroutines { get; private set; } = new List<WatchItem>();

		/// <summary>The error the script stopped at, or null when it stopped for another reason.</summary>
		public ScriptRuntimeException Error { get; private set; }

		public bool IsStopped => m_IsStopped && m_Resume == null;

		object Sync => m_Session.Sync;

		// ---- called by the session, with its lock held --------------------------------------------------

		public void Attach(ScriptDebugSession session, int threadId)
		{
			m_Session = session;
			ThreadId = threadId;
			Script.AttachDebugger(this);
		}

		public void Detach()
		{
			Disconnect();
			Script.DetachDebugger();
		}

		public void Connect()
		{
			m_Connected = true;
		}

		/// <summary>
		/// Forgets what a client asked for. A stopped script goes on.
		/// </summary>
		public void Disconnect()
		{
			m_Connected = false;
			m_PauseRequested = false;

			// The step that the script may be in belongs to the client that left.
			if (m_LastAction != DebuggerAction.ActionType.None)
				m_LastAction = DebuggerAction.ActionType.Run;

			foreach (LoadedSource source in m_Sources.Values)
				SetBreakpointLines(source, new int[0]);

			Monitor.PulseAll(Sync);
		}

		public void RequestPause()
		{
			if (!IsStopped)
			{
				m_PauseRequested = true;

				if (DebugService != null)
					DebugService.RequestPause();
			}
		}

		public LoadedSource GetSource(int sourceId)
		{
			m_Sources.TryGetValue(sourceId, out LoadedSource source);
			return source;
		}

		public void SetBreakpointLines(LoadedSource source, IEnumerable<int> lines)
		{
			var breakpoints = new Dictionary<int, DynamicExpression>();

			foreach (int line in lines)
				breakpoints[line] = null;

			DebugService.ResetBreakPoints(source.Code, breakpoints);
		}

		public void Resume(DebuggerAction.ActionType action)
		{
			m_Resume = action;
			Monitor.PulseAll(Sync);
		}

		/// <summary>
		/// Runs <paramref name="work"/> on the thread of the stopped script and waits for it.
		/// </summary>
		public void Invoke(Action work)
		{
			if (!IsStopped)
				throw new InvalidOperationException("the script is not stopped");

			m_Work = work;
			Monitor.PulseAll(Sync);

			while (m_Work != null)
				Monitor.Wait(Sync);

			Exception error = m_WorkError;
			m_WorkError = null;

			if (error != null)
				ExceptionDispatchInfo.Capture(error).Throw();
		}

		// ---- called on the script's thread --------------------------------------------------------------

		/// <param name="frameIndex">The <see cref="WatchItem.FrameIndex"/> of a frame, or -1 for the innermost script function.</param>
		public DynValue Evaluate(string expression, int frameIndex)
		{
			DynValue value = Script.CreateDynamicExpression(expression).Evaluate(Script.CreateDynamicExecutionContext(null, frameIndex));
			return value.Type == DataType.Void ? DynValue.Nil : value;
		}

		DebuggerAction IDebugger.GetAction(int ip, SourceRef sourceRef)
		{
			lock (Sync)
			{
				if (m_IsStopped)
					return new DebuggerAction { Action = DebuggerAction.ActionType.Run };

				if (m_LastAction == DebuggerAction.ActionType.None && m_StopReason == null)
				{
					// Without a wait the VM has asked for this breakpoint already, and asking counts as a hit.
					if (WaitForConfiguration() && m_Connected && !m_Session.StopOnEntry && sourceRef != null && sourceRef.Breakpoint && m_Session.IsBreakpointHit(this, sourceRef))
						m_StopReason = "breakpoint";
				}

				string reason = m_StopReason;
				m_StopReason = null;

				if (reason == null && m_PauseRequested)
					reason = "pause";
				else if (reason == null && m_LastAction < DebuggerAction.ActionType.Run)
					reason = "step";
				else if (reason == null && m_LastAction == DebuggerAction.ActionType.None && m_Session.StopOnEntry)
					reason = "entry";

				m_PauseRequested = false;
				m_LastAction = DebuggerAction.ActionType.Run;

				if (reason != null && m_Connected)
					m_LastAction = WaitForResume(reason);

				Error = null;
				return new DebuggerAction { Action = m_LastAction };
			}
		}

		/// <summary>
		/// Before the first statement of a script: the client may still be sending its breakpoints. True when it was.
		/// </summary>
		bool WaitForConfiguration()
		{
			bool waited = false;

			while (m_Connected && !m_Session.IsConfigured)
			{
				waited = true;
				Monitor.Wait(Sync);
			}

			return waited;
		}

		DebuggerAction.ActionType WaitForResume(string reason)
		{
			m_IsStopped = true;

			try
			{
				m_Session.OnStopped(this, reason);

				while (m_Connected)
				{
					if (m_Work != null)
					{
						try
						{
							m_Work();
						}
						catch (Exception ex)
						{
							m_WorkError = ex;
						}

						m_Work = null;
						Monitor.PulseAll(Sync);
					}
					else if (m_Resume != null)
					{
						return m_Resume.Value;
					}
					else
					{
						Monitor.Wait(Sync);
					}
				}

				return DebuggerAction.ActionType.Run;
			}
			finally
			{
				m_IsStopped = false;
				m_Resume = null;

				if (m_Work != null)
				{
					m_Work = null;
					m_WorkError = new InvalidOperationException("the script is not stopped");
					Monitor.PulseAll(Sync);
				}
			}
		}

		bool IDebugger.IsPauseRequested()
		{
			if (m_Session.IsWorking)
				GiveWay();

			return m_PauseRequested;
		}

		/// <summary>
		/// Waits for the thread that works on a request, 20 ms at most. With IL2CPP a thread that needs memory and finds the
		/// lock of the collector taken sleeps up to 17 ms, and each collection wakes it while the lock is still taken: a script
		/// that allocates without a pause kept a request waiting for seconds.
		/// </summary>
		void GiveWay()
		{
			// The thread can wait for this lock, as while a condition or an expression of the client runs.
			if (Monitor.IsEntered(Sync))
				return;

			for (int i = 0; i < 20 && m_Session.IsWorking; i++)
				Thread.Sleep(1);
		}

		bool IsBreakpointHit(SourceRef sourceRef)
		{
			lock (Sync)
			{
				if (m_LastAction == DebuggerAction.ActionType.None)
					WaitForConfiguration();

				if (m_IsStopped || !m_Connected || !m_Session.IsBreakpointHit(this, sourceRef))
					return false;

				m_StopReason = "breakpoint";
				return true;
			}
		}

		bool IDebugger.SignalRuntimeException(ScriptRuntimeException ex)
		{
			lock (Sync)
			{
				if (m_IsStopped || !m_Connected || !(m_Session.StopOnAllErrors || (m_Session.StopOnUncaughtErrors && !DebugService.IsErrorCaught())))
					return false;

				m_StopReason = "exception";
				Error = ex;
				return true;
			}
		}

		void IDebugger.SetSourceCode(SourceCode sourceCode)
		{
			string file = SourceFinder(sourceCode);

			lock (Sync)
			{
				var source = new LoadedSource(sourceCode, string.IsNullOrEmpty(file) ? sourceCode.Name : file);
				m_Sources[sourceCode.SourceID] = source;

				if (m_Connected)
					m_Session.OnSourceLoaded(this, source);
			}
		}

		void IDebugger.SignalExecutionEnded()
		{
			lock (Sync)
			{
				if (m_Connected)
					m_Session.OnExecutionEnded(this);
			}
		}

		void IDebugger.Update(WatchType watchType, IEnumerable<WatchItem> items, int stackFrameIndex)
		{
			if (m_IsStopped)
				return;

			if (watchType == WatchType.CallStack)
				CallStack = new List<WatchItem>(items);
			else if (watchType == WatchType.Threads)
				Coroutines = new List<WatchItem>(items);
		}

		void IDebugger.SetDebugService(DebugService debugService)
		{
			// Null when the script is detached. The session's thread may still use the last one.
			if (debugService == null)
				return;

			DebugService = debugService;
			debugService.BreakpointFilter = IsBreakpointHit;
		}

		List<DynamicExpression> IDebugger.GetWatchItems()
		{
			return new List<DynamicExpression>();
		}

		void IDebugger.RefreshBreakpoints(IEnumerable<SourceRef> refs)
		{
		}

		void IDebugger.SetByteCode(string[] byteCode)
		{
		}

		DebuggerCaps IDebugger.GetDebuggerCaps()
		{
			return DebuggerCaps.CanDebugSourceCode | DebuggerCaps.HasLineBasedBreakpoints;
		}
	}
}

#endif
