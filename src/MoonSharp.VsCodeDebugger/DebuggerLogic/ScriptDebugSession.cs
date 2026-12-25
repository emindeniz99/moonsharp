#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || MOONSHARP_DEBUG_SERVER // see ReleaseBuild.cs

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.VsCodeDebugger.SDK;
using Thread = MoonSharp.VsCodeDebugger.SDK.Thread;

namespace MoonSharp.VsCodeDebugger.DebuggerLogic
{
	/// <summary>
	/// Answers the requests of a client. A thread of the protocol is a script: each stops and runs on its own.
	/// </summary>
	internal class ScriptDebugSession : DebugSession
	{
		readonly Dictionary<int, AsyncDebugger> m_Debuggers = new Dictionary<int, AsyncDebugger>();
		int m_NextThreadId = 1;

		// What follows belongs to the connected client: OnConnected resets it.
		readonly Dictionary<string, List<SourceBreakpoint>> m_Breakpoints = new Dictionary<string, List<SourceBreakpoint>>();
		readonly Dictionary<int, Reference> m_References = new Dictionary<int, Reference>();
		readonly List<LoadedSource> m_SentSources = new List<LoadedSource>();
		bool m_Attached;
		string m_ClientBasePath;
		int m_NextId = 1;
		int m_SelectedThreadId;
		bool m_NotifyExecutionEnd;

		/// <summary>
		/// The one lock of the session and its debuggers. Held while a request is answered; a thread that waits
		/// for another one waits with Monitor.Wait, which releases it.
		/// </summary>
		public object Sync { get; } = new object();

		/// <summary>True after configurationDone: the client has sent its breakpoints.</summary>
		public bool IsConfigured { get; private set; }
		public bool StopOnEntry { get; private set; }
		public bool StopOnAllErrors { get; private set; }
		public bool StopOnUncaughtErrors { get; private set; }

		// ---- called by the host --------------------------------------------------------------------------

		public bool HasScript(Script script)
		{
			lock (Sync)
				return FindDebugger(script) != null;
		}

		public List<KeyValuePair<int, string>> GetAttachedDebuggersByIdAndName()
		{
			lock (Sync)
				return DebuggersInOrder().Select(d => new KeyValuePair<int, string>(d.ThreadId, d.Name)).ToList();
		}

		public AsyncDebugger FindDebugger(Script script)
		{
			lock (Sync)
				return m_Debuggers.Values.FirstOrDefault(d => d.Script == script);
		}

		public void AddDebugger(AsyncDebugger debugger)
		{
			lock (Sync)
			{
				int threadId = m_NextThreadId++;
				AddDebugger(debugger, threadId);

				if (m_Attached)
					SendEvent(new ThreadEvent("started", threadId));
			}
		}

		public void ReplaceDebugger(AsyncDebugger previous, AsyncDebugger debugger)
		{
			lock (Sync)
			{
				if (FindDebugger(debugger.Script) != null)
					throw new ArgumentException("Replacement script already attached to this debug server.");

				RemoveDebugger(previous);
				AddDebugger(debugger, previous.ThreadId);
			}
		}

		public bool RemoveDebugger(Script script)
		{
			lock (Sync)
			{
				AsyncDebugger debugger = FindDebugger(script);

				if (debugger == null)
					return false;

				RemoveDebugger(debugger);
				SendEvent(new ThreadEvent("exited", debugger.ThreadId));
				return true;
			}
		}

		public bool RequestPause(Script script)
		{
			lock (Sync)
			{
				AsyncDebugger debugger = FindDebugger(script);
				debugger?.RequestPause();
				return debugger != null;
			}
		}

		/// <summary>
		/// Detaches all scripts and ends the session. False when a thread still held the lock after this many
		/// milliseconds: nothing has been done then.
		/// </summary>
		public bool Terminate(int timeout)
		{
			if (!Monitor.TryEnter(Sync, timeout))
				return false;

			try
			{
				foreach (AsyncDebugger debugger in m_Debuggers.Values.ToList())
					RemoveDebugger(debugger);

				SendEvent(new TerminatedEvent());
				Stop();
				return true;
			}
			finally
			{
				Monitor.Exit(Sync);
			}
		}

		void AddDebugger(AsyncDebugger debugger, int threadId)
		{
			m_Debuggers[threadId] = debugger;

			if (m_Attached)
				debugger.Connect();

			debugger.Attach(this, threadId);
		}

		void RemoveDebugger(AsyncDebugger debugger)
		{
			debugger.Detach();
			ClearReferences(debugger);
			m_Debuggers.Remove(debugger.ThreadId);

			foreach (SourceBreakpoint breakpoint in m_Breakpoints.Values.SelectMany(b => b))
				breakpoint.RemovePlaces(debugger);
		}

		// ---- called on the threads of the scripts, with the lock held ------------------------------------

		public void OnStopped(AsyncDebugger debugger, string reason)
		{
			string description = reason == "exception" ? "Paused on exception" : reason == "breakpoint" ? "Paused on breakpoint" : "Paused";
			m_SelectedThreadId = debugger.ThreadId;
			SendEvent(new StoppedEvent(debugger.ThreadId, reason, description, debugger.Error?.Message));
		}

		public bool IsBreakpointHit(AsyncDebugger debugger, SourceRef line)
		{
			bool hit = false;

			foreach (SourceBreakpoint breakpoint in m_Breakpoints.Values.SelectMany(b => b))
				hit |= breakpoint.IsHit(debugger, line.SourceIdx, line.FromLine, Print);

			return hit;
		}

		public void OnSourceLoaded(AsyncDebugger debugger, LoadedSource source)
		{
			source.Resolve(m_ClientBasePath);

			if (source.Name != source.Code.Name)
				SendText("[{0}] Loaded source '{1}' -> '{2}'", debugger.Name, source.Code.Name, source.Name);
			else
				SendText("[{0}] Loaded source '{1}'", debugger.Name, source.Name);

			foreach (List<SourceBreakpoint> breakpoints in m_Breakpoints.Where(b => source.HasPath(b.Key)).Select(b => b.Value))
			{
				List<Breakpoint> before = breakpoints.Select(Describe).ToList();
				PlaceBreakpoints(debugger, source, breakpoints);

				for (int i = 0; i < before.Count; i++)
				{
					Breakpoint now = Describe(breakpoints[i]);

					if (now.verified != before[i].verified || now.line != before[i].line || now.message != before[i].message)
						SendEvent(new BreakpointEvent("changed", now));
				}
			}
		}

		public void OnExecutionEnded(AsyncDebugger debugger)
		{
			if (m_NotifyExecutionEnd)
				SendText("[{0}] Execution ended.", debugger.Name);
		}

		// ---- the connection ------------------------------------------------------------------------------

		protected override void OnConnected()
		{
			base.OnConnected();

			lock (Sync)
			{
				m_ClientBasePath = null;
				m_SelectedThreadId = 0;
				m_NotifyExecutionEnd = false;
				IsConfigured = false;
				StopOnEntry = true;
				StopOnAllErrors = false;
				StopOnUncaughtErrors = true;
			}
		}

		// Also when the client vanishes without a disconnect request.
		protected override void OnDisconnected()
		{
			lock (Sync)
				ReleaseScripts();
		}

		void ReleaseScripts()
		{
			m_Attached = false;
			m_Breakpoints.Clear();
			m_References.Clear();
			m_SentSources.Clear();

			foreach (AsyncDebugger debugger in m_Debuggers.Values)
				debugger.Disconnect();
		}

		protected override void DispatchRequest(string command, Table args, Response response)
		{
			lock (Sync)
				base.DispatchRequest(command, args, response);
		}

		public override void Initialize(Response response, Table args)
		{
			SendResponse(response, new Capabilities(
				supportsConfigurationDoneRequest: true,
				supportsFunctionBreakpoints: false,
				supportsConditionalBreakpoints: true,
				supportsEvaluateForHovers: true,
				exceptionBreakpointFilters: new[]
				{
					ProtocolObject.Object("filter", "all", "label", "All errors", "default", false),
					ProtocolObject.Object("filter", "uncaught", "label", "Uncaught errors", "default", true),
				},
				supportsExceptionInfoRequest: true,
				supportsDelayedStackTraceLoading: true,
				supportsSourceRequest: true,
				supportsHitConditionalBreakpoints: true,
				supportsLogPoints: true,
				supportsSetVariable: true
			));

#if DOTNET_CORE || UNITY_5_3_OR_NEWER // IL2CPP has no process name on phones: it throws
			SendText("Connected to MoonSharp {0} [{1}]",
					 Script.VERSION,
					 Script.GlobalOptions.Platform.GetPlatformName());
#else
			SendText("Connected to MoonSharp {0} [{1}] on process {2} (PID {3})",
					 Script.VERSION,
					 Script.GlobalOptions.Platform.GetPlatformName(),
					 System.Diagnostics.Process.GetCurrentProcess().ProcessName,
					 System.Diagnostics.Process.GetCurrentProcess().Id);
#endif

			SendText("Debugging multiple Lua scripts via DAP threads.");
			SendText("Type '!help' in the Debug Console for available commands.");

		}

		public override void Launch(Response response, Table arguments)
		{
			Attach(response, arguments);
		}

		public override void Attach(Response response, Table arguments)
		{
			m_ClientBasePath = ConvertClientPathToDebugger(getString(arguments, "path"));

			// VS Code sends the open file when it has no folder.
			if (File.Exists(m_ClientBasePath))
				m_ClientBasePath = Path.GetDirectoryName(m_ClientBasePath);

			StopOnEntry = arguments.Get("stopOnEntry").Type != DataType.Boolean || arguments.Get("stopOnEntry").Boolean;
			m_Attached = true;
			SendResponse(response);

			foreach (AsyncDebugger debugger in DebuggersInOrder())
			{
				debugger.Connect();

				foreach (LoadedSource source in debugger.Sources)
					OnSourceLoaded(debugger, source);
			}

			SendEvent(new InitializedEvent());
		}

		public override void Disconnect(Response response, Table arguments)
		{
			ReleaseScripts();
			Stop(); // before the response: the client may connect again as soon as it has it
			SendResponse(response);
		}

		public override void ConfigurationDone(Response response, Table arguments)
		{
			IsConfigured = true;
			Monitor.PulseAll(Sync);
			SendResponse(response);
		}

		// ---- running -------------------------------------------------------------------------------------

		public override void Continue(Response response, Table arguments)
		{
			if (getInt(arguments, "threadId", 0) > 0)
			{
				Resume(response, arguments, DebuggerAction.ActionType.Run, new ContinueResponseBody(false));
				return;
			}

			foreach (AsyncDebugger debugger in m_Debuggers.Values.Where(d => d.IsStopped))
				Resume(debugger, DebuggerAction.ActionType.Run);

			SendResponse(response, new ContinueResponseBody(true));
		}

		public override void Next(Response response, Table arguments)
		{
			Resume(response, arguments, DebuggerAction.ActionType.StepOver);
		}

		public override void StepIn(Response response, Table arguments)
		{
			Resume(response, arguments, DebuggerAction.ActionType.StepIn);
		}

		public override void StepOut(Response response, Table arguments)
		{
			Resume(response, arguments, DebuggerAction.ActionType.StepOut);
		}

		void Resume(Response response, Table arguments, DebuggerAction.ActionType action, ResponseBody body = null)
		{
			Resume(GetStoppedDebugger(arguments), action);
			// The script goes on when the lock is released, so the client gets this before the next stop.
			SendResponse(response, body);
		}

		void Resume(AsyncDebugger debugger, DebuggerAction.ActionType action)
		{
			ClearReferences(debugger);
			debugger.Resume(action);
		}

		public override void Pause(Response response, Table arguments)
		{
			if (getInt(arguments, "threadId", 0) > 0)
			{
				GetDebugger(arguments).RequestPause();
			}
			else
			{
				foreach (AsyncDebugger debugger in m_Debuggers.Values)
					debugger.RequestPause();
			}

			SendResponse(response);
			SendText("Pause pending -- will pause at first script statement.");
		}

		public override void Threads(Response response, Table arguments)
		{
			SendResponse(response, new ThreadsResponseBody(DebuggersInOrder().Select(d => new Thread(d.ThreadId, d.Name)).ToList()));
		}

		// ---- breakpoints ---------------------------------------------------------------------------------

		public override void SetExceptionBreakpoints(Response response, Table arguments)
		{
			List<string> filters = arguments.Get("filters").Table?.Values.Select(v => v.String).ToList() ?? new List<string>();
			StopOnAllErrors = filters.Contains("all");
			StopOnUncaughtErrors = filters.Contains("uncaught");
			SendResponse(response);
		}

		public override void SetBreakpoints(Response response, Table args)
		{
			Table source = args.Get("source").Table ?? new Table(null);
			string path = GetSentSource(source)?.Path ?? ConvertClientPathToDebugger(getString(source, "path"));

			if (path == null)
				throw new ArgumentException("the source has no path");

			// All breakpoints of a file come in one request.
			foreach (string known in m_Breakpoints.Keys.Where(k => LoadedSource.IsSamePath(k, path)).ToList())
				m_Breakpoints.Remove(known);

			var breakpoints = new List<SourceBreakpoint>();
			m_Breakpoints[path] = breakpoints;

			foreach (DynValue requested in args.Get("breakpoints").Table?.Values ?? Enumerable.Empty<DynValue>())
			{
				breakpoints.Add(new SourceBreakpoint(m_NextId++, ConvertClientLineToDebugger(getInt(requested.Table, "line", 0)),
					getString(requested.Table, "condition"), getString(requested.Table, "hitCondition"), getString(requested.Table, "logMessage")));
			}

			foreach (AsyncDebugger debugger in m_Debuggers.Values)
			{
				foreach (LoadedSource loaded in debugger.Sources.Where(s => s.HasPath(path)))
					PlaceBreakpoints(debugger, loaded, breakpoints);
			}

			SendResponse(response, new SetBreakpointsResponseBody(breakpoints.Select(Describe).ToList()));
		}

		static void PlaceBreakpoints(AsyncDebugger debugger, LoadedSource source, List<SourceBreakpoint> breakpoints)
		{
			List<int> lines = debugger.DebugService.GetBreakpointLines(source.Code);

			foreach (SourceBreakpoint breakpoint in breakpoints)
				breakpoint.AddPlace(debugger, source.Code.SourceID, lines);

			debugger.SetBreakpointLines(source, breakpoints.SelectMany(b => b.LinesIn(debugger, source.Code.SourceID)));
		}

		Breakpoint Describe(SourceBreakpoint breakpoint)
		{
			return new Breakpoint(breakpoint.Id, breakpoint.Verified, ConvertDebuggerLineToClient(breakpoint.Line), breakpoint.Message);
		}

		// ---- the stopped script --------------------------------------------------------------------------

		public override void StackTrace(Response response, Table args)
		{
			AsyncDebugger debugger = GetStoppedDebugger(args);
			List<WatchItem> stack = debugger.CallStack;
			WatchItem coroutine = debugger.Coroutines.LastOrDefault();
			int startFrame = Math.Max(0, getInt(args, "startFrame", 0));
			int levels = getInt(args, "levels", 0);
			int total = stack.Count + 2;
			int end = levels > 0 && levels < total - startFrame ? startFrame + levels : total;
			var frames = new List<StackFrame>();

			for (int level = startFrame; level < end; level++)
			{
				if (level < stack.Count)
				{
					frames.Add(DescribeFrame(debugger, stack[level]));
				}
				else
				{
					string name = level > stack.Count ? "(native)" : coroutine != null ? "(" + coroutine.Name + ")" : "(main coroutine)";
					frames.Add(new StackFrame(CreateReference(debugger, ReferenceKind.Frame, NO_FRAME), name, null, 0, 0, hint: StackFrame.HINT_LABEL));
				}
			}

			SendResponse(response, new StackTraceResponseBody(frames, total));
		}

		StackFrame DescribeFrame(AsyncDebugger debugger, WatchItem frame)
		{
			int id = CreateReference(debugger, ReferenceKind.Frame, frame.FrameIndex < 0 ? NO_FRAME : frame.FrameIndex);
			SourceRef location = frame.Location;
			LoadedSource loaded = location == null || location.IsClrLocation ? null : debugger.GetSource(location.SourceIdx);

			if (loaded == null)
				return new StackFrame(id, frame.Name ?? "?", null, 0, 0, hint: StackFrame.HINT_LABEL);

			// Characters count from zero, and the range ends before ToChar.
			return new StackFrame(id, frame.Name ?? "?", DescribeSource(loaded),
				ConvertDebuggerLineToClient(location.FromLine), ConvertDebuggerColumnToClient(location.FromChar),
				ConvertDebuggerLineToClient(location.ToLine), ConvertDebuggerColumnToClient(location.ToChar), StackFrame.HINT_NORMAL);
		}

		Source DescribeSource(LoadedSource source)
		{
			int reference = 0;

			if (!source.IsOnDisk)
			{
				if (!m_SentSources.Contains(source))
					m_SentSources.Add(source);

				reference = m_SentSources.IndexOf(source) + 1;
			}

			string path = ConvertDebuggerPathToClient(source.Path) ?? source.Path;
			return new Source(path.Substring(path.LastIndexOfAny(new[] { '/', '\\' }) + 1), path, reference);
		}

		LoadedSource GetSentSource(Table source)
		{
			int reference = getInt(source, "sourceReference", 0);
			return reference > 0 && reference <= m_SentSources.Count ? m_SentSources[reference - 1] : null;
		}

		public override void Source(Response response, Table arguments)
		{
			LoadedSource source = GetSentSource(arguments) ?? GetSentSource(arguments.Get("source").Table ?? new Table(null));

			if (source == null)
				throw new ArgumentException("unknown sourceReference");

			SendResponse(response, new SourceResponseBody(source.Code.Code, "text/x-lua"));
		}

		public override void Scopes(Response response, Table arguments)
		{
			Reference frame = GetReference(getInt(arguments, "frameId", 0));
			AsyncDebugger debugger = frame.Debugger;
			var scopes = new List<Scope>();

			debugger.Invoke(() =>
			{
				if (frame.Frame != NO_FRAME)
				{
					scopes.Add(new Scope("Local", CreateReference(debugger, ReferenceKind.Locals, frame.Frame)));
					scopes.Add(new Scope("Closure", CreateReference(debugger, ReferenceKind.Upvalues, frame.Frame)));
				}

				scopes.Add(new Scope("Global", CreateReference(debugger, ReferenceKind.Value, frame.Frame, debugger.Evaluate("_G", frame.Frame)), true));

				DynValue self = debugger.Evaluate("self", frame.Frame);

				if (self.Type != DataType.Nil)
					scopes.Add(new Scope("Self", CreateReference(debugger, ReferenceKind.Value, frame.Frame, self)));
			});

			SendResponse(response, new ScopesResponseBody(scopes));
		}

		public override void Variables(Response response, Table arguments)
		{
			Reference reference = GetReference(getInt(arguments, "variablesReference", 0));
			var variables = new List<Variable>();

			reference.Debugger.Invoke(() =>
			{
				if (reference.Kind == ReferenceKind.Value)
				{
					VariableInspector.InspectVariable(reference.Value, reference.Debugger.Script, variables, v => CreateValueReference(reference, v));
					return;
				}

				foreach (WatchItem item in GetVariablesInScope(reference))
					variables.Add(new Variable(item.Name, VariableInspector.Format(item.Value, reference.Debugger.Script), VariableInspector.TypeOf(item.Value, reference.Debugger.Script), CreateValueReference(reference, item.Value)));
			});

			SendResponse(response, new VariablesResponseBody(variables));
		}

		/// <summary>
		/// The locals or the upvalues that the code of a frame sees: those that have a value, the innermost of each name.
		/// </summary>
		static List<WatchItem> GetVariablesInScope(Reference reference)
		{
			DebugService service = reference.Debugger.DebugService;
			List<WatchItem> items = reference.Kind == ReferenceKind.Locals ? service.GetLocals(reference.Frame) : service.GetUpvalues(reference.Frame);
			items.RemoveAll(i => i.Value == null);
			return items.Where((item, index) => items.FindLastIndex(i => i.Name == item.Name) == index).ToList();
		}

		public override void SetVariable(Response response, Table arguments)
		{
			Reference reference = GetReference(getInt(arguments, "variablesReference", 0));
			AsyncDebugger debugger = reference.Debugger;
			string name = getString(arguments, "name");
			DynValue value = null;
			int valueReference = 0;

			debugger.Invoke(() =>
			{
				value = debugger.Evaluate(getString(arguments, "value") ?? "", reference.Frame);

				if (reference.Kind == ReferenceKind.Value)
				{
					VariableInspector.SetField(reference.Value, debugger.Script, name, value);
				}
				else
				{
					WatchItem item = GetVariablesInScope(reference).Find(i => i.Name == name);

					if (item == null || item.Value.Type == DataType.Tuple)
						throw new ArgumentException("cannot assign '" + name + "'");

					debugger.DebugService.SetVariable(item.LValue, value, reference.Frame);
				}

				valueReference = CreateValueReference(reference, value);
			});

			SendResponse(response, new SetVariableResponseBody(VariableInspector.Format(value, debugger.Script), VariableInspector.TypeOf(value, debugger.Script), valueReference));
		}

		public override void Evaluate(Response response, Table args)
		{
			string expression = getString(args, "expression") ?? "";
			int frameId = getInt(args, "frameId", 0);

			if (getString(args, "context") == "repl" && expression.StartsWith("!"))
			{
				SendResponse(response, new EvaluateResponseBody(""));
				ExecuteRepl(expression.Substring(1));
				return;
			}

			// Without a frame: the innermost one of the script that stopped last.
			Reference frame = frameId > 0 ? GetReference(frameId) : new Reference(GetStoppedDebugger(args), ReferenceKind.Frame, -1, null);
			DynValue value = null;
			int valueReference = 0;

			frame.Debugger.Invoke(() =>
			{
				value = frame.Debugger.Evaluate(expression, frame.Frame);
				valueReference = CreateValueReference(frame, value);
			});

			SendResponse(response, new EvaluateResponseBody(VariableInspector.Format(value, frame.Debugger.Script), valueReference)
			{
				type = VariableInspector.TypeOf(value, frame.Debugger.Script)
			});
		}

		public override void ExceptionInfo(Response response, Table arguments)
		{
			ScriptRuntimeException error = GetStoppedDebugger(arguments).Error;

			if (error == null)
				throw new InvalidOperationException("the script did not stop at an error");

			// An exception of a C# function, with the C# lines it came through.
			Exception clr = error.InnerException is InterpreterException ? null : error.InnerException;

			SendResponse(response, new ExceptionInfoResponseBody(clr?.GetType().FullName ?? error.Kind.ToString().ToLowerInvariant(), error.Message, StopOnAllErrors ? "always" : "unhandled",
				new ExceptionDetails(error.DecoratedMessage ?? error.Message, clr?.GetType().Name, clr?.GetType().FullName, null, clr?.StackTrace, null)));
		}

		void ExecuteRepl(string cmd)
		{
			bool showHelp = false;
			cmd = cmd.Trim();

			if (cmd == "help")
			{
				showHelp = true;
			}
			else if (cmd.StartsWith("execendnotify"))
			{
				string val = cmd.Substring("execendnotify".Length).Trim();
				if (val == "off")
				{
					m_NotifyExecutionEnd = false;
				}
				else if (val == "on")
				{
					m_NotifyExecutionEnd = true;
				}
				else if (val.Length > 0)
				{
					SendText("Error : expected 'on' or 'off'");
				}

				SendText("Notifications of execution end are : {0}", m_NotifyExecutionEnd ? "enabled" : "disabled");
			}
			else
			{
				SendText("Syntax error : {0}\n", cmd);
				showHelp = true;
			}

			if (showHelp)
			{
				SendText("Available commands : ");
				SendText("    !help - gets this help");
				SendText("    !execendnotify [on|off] - sets execution end notification on/off");
				SendText("    ... or type an expression to evaluate it on the fly.");
			}
		}

		void SendText(string msg, params object[] args)
		{
			Print(string.Format(msg, args));
		}

		void Print(string text)
		{
			SendEvent(new OutputEvent("console", text + "\n"));
		}

		// ---- lookups -------------------------------------------------------------------------------------

		IEnumerable<AsyncDebugger> DebuggersInOrder()
		{
			return m_Debuggers.Values.OrderBy(d => d.ThreadId);
		}

		/// <summary>
		/// The script of a request, or the one that stopped last when the request names none.
		/// </summary>
		AsyncDebugger GetDebugger(Table args)
		{
			if (!m_Debuggers.TryGetValue(getInt(args, "threadId", m_SelectedThreadId), out AsyncDebugger debugger))
				throw new ArgumentException("unknown thread");

			return debugger;
		}

		AsyncDebugger GetStoppedDebugger(Table args)
		{
			AsyncDebugger debugger = GetDebugger(args);

			if (!debugger.IsStopped)
				throw new InvalidOperationException("the script is not stopped");

			return debugger;
		}

		// The frame index of what has no frame of a script function: only globals are visible there.
		const int NO_FRAME = int.MaxValue;

		enum ReferenceKind
		{
			Frame,
			Locals,
			Upvalues,
			Value,
		}

		/// <summary>
		/// What an id given to the client stands for, until the script goes on.
		/// </summary>
		sealed class Reference
		{
			public readonly AsyncDebugger Debugger;
			public readonly ReferenceKind Kind;
			public readonly int Frame;
			public readonly DynValue Value;

			public Reference(AsyncDebugger debugger, ReferenceKind kind, int frame, DynValue value)
			{
				Debugger = debugger;
				Kind = kind;
				Frame = frame;
				Value = value;
			}
		}

		int CreateReference(AsyncDebugger debugger, ReferenceKind kind, int frame, DynValue value = null)
		{
			m_References[m_NextId] = new Reference(debugger, kind, frame, value);
			return m_NextId++;
		}

		/// <summary>A reference for a value that was found through another one, or 0 when it has nothing to show.</summary>
		int CreateValueReference(Reference parent, DynValue value)
		{
			return VariableInspector.HasChildren(value) ? CreateReference(parent.Debugger, ReferenceKind.Value, parent.Frame, value) : 0;
		}

		Reference GetReference(int id)
		{
			if (!m_References.TryGetValue(id, out Reference reference))
				throw new ArgumentException("unknown reference: the script has gone on");

			return reference;
		}

		void ClearReferences(AsyncDebugger debugger)
		{
			foreach (int id in m_References.Where(r => r.Value.Debugger == debugger).Select(r => r.Key).ToList())
				m_References.Remove(id);
		}

		static string getString(Table args, string property)
		{
			string s = args.Get(property).CastToString()?.Trim();
			return string.IsNullOrEmpty(s) ? null : s;
		}

		static int getInt(Table args, string propName, int defaultValue)
		{
			DynValue value = args.Get(propName);
			return value.Type == DataType.Number ? value.ToObject<int>() : defaultValue;
		}
	}
}

#endif
