#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || JSENGINE_DEBUGGER // not in a finished game: Engine.Debugger.cs
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace JsEngine.Debugging
{
	// A runtime that an editor can debug over a socket. Make it before the scripts are compiled, and only in a development build: who can connect can run any code in the
	// game. It listens on this machine only. Without a client the scripts run at full speed.
	sealed class DebugServer : IDisposable
	{
		const int SendTimeoutMs = 10000;
		readonly TcpListener m_Listener;
		readonly Session m_Session;
		volatile Socket m_Client;
		readonly Thread m_Listening;

		// port 0: a free one.
		public DebugServer(Runtime runtime, int port)
		{
			m_Listener = new TcpListener(IPAddress.Loopback, port);
			m_Listener.Start(); // raises an error when the port is taken
			m_Session = new Session(new Runtime.ScriptDebugger(runtime));
			m_Listening = Start("JsDebugServer", Listen);
		}

		public int Port { get { return ((IPEndPoint)m_Listener.LocalEndpoint).Port; } }
		public Action<string> Log;

		// Another runtime takes the place of the one so far, which loads its files again: an editor stays connected and keeps its breakpoints. On the thread of both, while neither runs.
		public void Follow(Runtime runtime) { m_Session.Follow(runtime.Debugger as Runtime.ScriptDebugger ?? new Runtime.ScriptDebugger(runtime)); }

		// Waits until an editor has connected and sent its breakpoints. False: the time is over.
		public bool WaitForClient(int ms) { return m_Session.WaitForClient(ms); }

		// For lines that somebody types while the game runs. Null: they are answered only while a script is stopped.
		public ScriptConsole Console { set { m_Session.SetConsole(value); } }

		// Runs those lines, on the thread of the scripts and between two of them.
		public void RunLines() { m_Session.RunLines(); }

		// A line for the console of the editor.
		public void Print(string text) { m_Session.Print(text); }

		public void Dispose()
		{
			m_Listener.Stop();
			Close(m_Client);
			m_Listening.Join(500); // the port is free when nobody polls it any more, and the next engine may want the same one
		}

		void Listen()
		{
			try
			{
				while (true)
				{
					// AcceptSocket needs memory, and the script has to give way for that: see GivesWay.
					while (!HasInput(m_Listener.Server)) { }

					m_Session.Works(true);
					Socket client = m_Listener.AcceptSocket();

					if (m_Session.HasClient || m_Client != null)
					{
						// One that restarts connects again as soon as its disconnect request is answered.
						for (int k = 0; k < 20 && m_Client != null; k++)
							Thread.Sleep(10);

						if (m_Client != null)
						{
							Say("a second client was refused");
							Close(client);
							m_Session.Works(false);
							continue;
						}
					}

					client.NoDelay = true; // a response and the event after it are two small packets
					client.SendTimeout = SendTimeoutMs;
					m_Client = client;
					Start("JsDebugSession", () => Serve(client));
				}
			}
			catch (SocketException) { } // the listener was stopped
			catch (ObjectDisposedException) { }
			catch (InvalidOperationException) { }
		}

		void Serve(Socket client)
		{
			try
			{
				using (var stream = new NetworkStream(client, true))
					m_Session.Serve(stream, () => HasInput(client));
			}
			catch (Exception e) { Say(e.Message); } // it has gone, or it sent nonsense: the next one can connect

			Close(client);
			m_Client = null;
		}

		// A program that ends with this server still there: IL2CPP ends its threads first, and can do that only while they sleep or wait for each other. A thread that waits for a
		// socket would keep the program from ending.
		static bool HasInput(Socket s)
		{
			if (s.Poll(200000, SelectMode.SelectRead))
				return true;

			Thread.Sleep(1);
			return false;
		}

		void Say(string text)
		{
			if (Log != null)
				Log(text);
		}

		static void Close(Socket s)
		{
			if (s == null)
				return;

			try { s.Shutdown(SocketShutdown.Both); }
			catch (SocketException) { }
			catch (ObjectDisposedException) { }

			s.Close();
		}

		static Thread Start(string name, ThreadStart what)
		{
			var thread = new Thread(what) { IsBackground = true, Name = name };
			thread.Start();
			return thread;
		}
	}

	// The requests of an editor. One lock, which a stopped script gives back while it waits. What looks at the script runs on the script's thread (m_Waiting).
	sealed class Session : ProtocolServer
	{
		sealed class Reference
		{
			public int Frame;
			public string Scope; // Local, Closure or Script, "frame" for the frame itself, or null: Value
			public Value Value;
		}

		const int ThreadId = 1;
		readonly object m_Lock = new object();
		Runtime.ScriptDebugger m_Debugger;
		readonly Queue<Fields> m_Waiting = new Queue<Fields>(), m_Lines = new Queue<Fields>(); // m_Lines: for m_Console, while no script is stopped
		ScriptConsole m_Console;
		readonly Dictionary<int, Reference> m_References = new Dictionary<int, Reference>();
		readonly Dictionary<string, Breakpoint[]> m_Breakpoints = new Dictionary<string, Breakpoint[]>();
		readonly List<string> m_Sent = new List<string>(); // files that the editor does not have, by their reference - 1
		bool m_IsConfigured, m_IsStopped, m_GoesOn, m_LinesFrom0, m_ColumnsFrom0;
		string m_Folder, m_Error;
		StepKind m_Next;
		int m_NextId = 1;

		public Session(Runtime.ScriptDebugger debugger)
		{
			m_Debugger = debugger;
			debugger.Stopped = Stopped;
			debugger.FileLoaded = FileLoaded;
		}

		public void Follow(Runtime.ScriptDebugger next)
		{
			lock (m_Lock)
			{
				Runtime.ScriptDebugger before = m_Debugger;
				before.Stopped = null;
				before.FileLoaded = null;
				next.StopsAtAll = before.StopsAtAll;
				next.StopsAtUncaught = before.StopsAtUncaught;
				next.IsOn = before.IsOn;
				before.ClearBreakpoints();
				before.IsOn = false;
				m_Debugger = next;
				next.Stopped = Stopped;
				next.FileLoaded = FileLoaded;

				// New ones: the old have places in the old code.
				foreach (string path in new List<string>(m_Breakpoints.Keys))
				{
					m_Breakpoints[path] = Array.ConvertAll(m_Breakpoints[path], b => new Breakpoint { Id = b.Id, Line = b.Line, Column = b.Column, Condition = b.Condition });
					next.SetBreakpoints(path, m_Breakpoints[path]);
				}
			}
		}

		public bool WaitForClient(int ms)
		{
			DateTime end = DateTime.UtcNow.AddMilliseconds(ms);

			lock (m_Lock)
				while (!m_IsConfigured)
				{
					double left = (end - DateTime.UtcNow).TotalMilliseconds;

					if (left <= 0)
						return false;

					Monitor.Wait(m_Lock, (int)Math.Ceiling(left));
				}

			return true;
		}

		public void Print(string text)
		{
			lock (m_Lock)
				Event("output", new Fields { { "category", "stdout" }, { "output", text + "\n" } });
		}

		// ---- the thread of the script ----

		StepKind Stopped(string reason, Value error)
		{
			lock (m_Lock)
			{
				if (!HasClient || !m_IsConfigured)
					return StepKind.None;

				m_IsStopped = true;
				m_GoesOn = false;
				m_Next = StepKind.None;
				m_Error = reason == "exception" ? m_Debugger.Show(error) : null;
				var body = new Fields { { "reason", reason == "debugger statement" ? "pause" : reason }, { "threadId", ThreadId }, { "allThreadsStopped", true } };

				if (reason == "debugger statement")
					body["description"] = "Paused on debugger statement";

				if (m_Error != null)
					body["text"] = m_Error;

				Event("stopped", body);

				while (!m_GoesOn)
				{
					if (m_Waiting.Count == 0)
						Monitor.Wait(m_Lock);
					else
						Answer(m_Waiting.Dequeue(), Look);
				}

				m_IsStopped = false;
				m_References.Clear();

				while (m_Waiting.Count > 0)
					Respond(m_Waiting.Dequeue(), null, NotStopped);

				return m_Next;
			}
		}

		void FileLoaded(string file)
		{
			lock (m_Lock)
				foreach (KeyValuePair<string, Breakpoint[]> one in m_Breakpoints)
					if (Runtime.ScriptDebugger.IsSameFile(one.Key, file))
						foreach (Breakpoint b in one.Value)
							Event("breakpoint", new Fields { { "reason", "changed" }, { "breakpoint", Describe(b) } });
		}

		// ---- the thread of the client ----

		const string NotStopped = "the script is not stopped";

		protected override void Request(string command, Fields a, Fields request)
		{
			lock (m_Lock)
				switch (command)
				{
					case "evaluate" when !m_IsStopped && m_Console != null && !a.ContainsKey("frameId") && (a.Text("context") ?? "repl") == "repl":
					case "completions" when !m_IsStopped && m_Console != null:
						m_Lines.Enqueue(request);
						break;
					case "completions":
						Respond(request, new Fields { { "targets", new List<object>() } });
						break;
					case "stackTrace": case "scopes": case "variables": case "setVariable": case "evaluate": case "exceptionInfo":
						if (!m_IsStopped || m_GoesOn)
							Respond(request, null, NotStopped);
						else
						{
							m_Waiting.Enqueue(request);
							Monitor.PulseAll(m_Lock);
						}
						break;
					default: Answer(request, Control); break;
				}
		}

		public void SetConsole(ScriptConsole console)
		{
			lock (m_Lock)
				m_Console = console;
		}

		public void RunLines()
		{
			while (true)
			{
				Fields request;

				lock (m_Lock)
				{
					if (m_Lines.Count == 0 || m_Console == null)
						return;

					request = m_Lines.Dequeue();
				}

				// Without the lock: the line can stop at a breakpoint, and an await answers later.
				Fields a = request.Object("arguments");
				Action<object, string> answer = (body, error) => { lock (m_Lock) Respond(request, body, error); };

				try
				{
					if (request.Text("command") == "completions")
						answer(Complete(a), null);
					else
						m_Console.Run(a.Text("expression") ?? "", (text, isError) => answer(isError ? null : new Fields { { "result", text }, { "variablesReference", 0 } }, isError ? text : null));
				}
				catch (Exception e)
				{
					answer(null, e.Message);
				}
			}
		}

		Fields Complete(Fields a)
		{
			string text = a.Text("text") ?? "";
			int from, first = m_ColumnsFrom0 ? 0 : 1, end = Math.Max(0, Math.Min(text.Length, a.Int("column") - first));
			List<string> names = m_Console.Complete(text.Substring(0, end), out from);
			return new Fields { { "targets", names.ConvertAll(n => (object)new Fields { { "label", n }, { "start", from + first }, { "length", end - from } }) } };
		}

		public override void Works(bool now) { m_Debugger.GivesWay = now; }

		protected override void Disconnected()
		{
			lock (m_Lock)
			{
				m_IsConfigured = false;
				m_Breakpoints.Clear();
				m_Sent.Clear();
				m_Folder = null;
				m_Debugger.ClearBreakpoints();
				m_Debugger.IsOn = false;
				m_Waiting.Clear();
				m_Lines.Clear();
				GoOn(StepKind.None);
			}
		}

		void GoOn(StepKind step)
		{
			m_Next = step;
			m_GoesOn = true;
			Monitor.PulseAll(m_Lock);
		}

		// Any mistake in a request is an answer, not the end of the session or an error in the game.
		void Answer(Fields request, Func<string, Fields, Fields> handler)
		{
			Fields body;
			string command = request.Text("command");

			try { body = handler(command, request.Object("arguments")); }
			catch (Exception e)
			{
				Respond(request, null, e.Message);
				return;
			}

			// The script goes on when this thread gives the lock back, so the client has this answer before the next stop.
			Respond(request, body);

			if (command == "attach" || command == "launch")
				Event("initialized", new Fields());
		}

		Fields Control(string command, Fields a)
		{
			switch (command)
			{
				case "initialize":
					m_LinesFrom0 = !a.Bool("linesStartAt1", true);
					m_ColumnsFrom0 = !a.Bool("columnsStartAt1", true);
					return new Fields
					{
						{ "supportsConfigurationDoneRequest", true }, { "supportsConditionalBreakpoints", true }, { "supportsEvaluateForHovers", true }, { "supportsSetVariable", true },
						{ "supportsExceptionInfoRequest", true }, { "supportsDelayedStackTraceLoading", true }, { "supportsCompletionsRequest", m_Console != null },
						{ "exceptionBreakpointFilters", new List<object>
							{
								new Fields { { "filter", "all" }, { "label", "All errors" }, { "default", false } },
								new Fields { { "filter", "uncaught" }, { "label", "Uncaught errors" }, { "default", true } }
							}
						}
					};
				case "launch":
				case "attach":
					m_Folder = a.Text("path");
					m_Debugger.StopsAtAll = false;
					m_Debugger.StopsAtUncaught = true;
					m_Debugger.IsOn = true;
					return null;
				case "configurationDone":
					m_IsConfigured = true;
					Monitor.PulseAll(m_Lock);
					return null;
				case "disconnect":
				case "terminate":
					End();
					return null;
				case "threads": return new Fields { { "threads", new List<object> { new Fields { { "id", ThreadId }, { "name", "JavaScript" } } } } };
				case "setBreakpoints": return SetBreakpoints(a);
				case "setExceptionBreakpoints":
					m_Debugger.StopsAtAll = a.List("filters").Contains("all");
					m_Debugger.StopsAtUncaught = a.List("filters").Contains("uncaught");
					return null;
				case "pause":
					m_Debugger.Pause();
					return null;
				case "source":
					{
						int reference = a.Int("sourceReference", a.Object("source").Int("sourceReference"));

						if (reference < 1 || reference > m_Sent.Count)
							throw new ArgumentException("unknown sourceReference");

						return new Fields { { "content", m_Debugger.SourceOf(m_Sent[reference - 1]) }, { "mimeType", "text/javascript" } };
					}
				case "continue": return Resume(StepKind.None);
				case "next": return Resume(StepKind.Over);
				case "stepIn": return Resume(StepKind.Into);
				case "stepOut": return Resume(StepKind.Out);
				default: throw new ArgumentException("unknown request: " + command);
			}
		}

		Fields Resume(StepKind step)
		{
			if (!m_IsStopped || m_GoesOn)
				throw new InvalidOperationException(NotStopped);

			GoOn(step);
			return step == StepKind.None ? new Fields { { "allThreadsContinued", true } } : null;
		}

		Fields SetBreakpoints(Fields a)
		{
			Fields source = a.Object("source");
			int reference = source.Int("sourceReference");
			string path = reference > 0 && reference <= m_Sent.Count ? m_Sent[reference - 1] : source.Text("path") ?? throw new ArgumentException("the source has no path");
			var all = new List<Breakpoint>();

			foreach (object one in a.List("breakpoints"))
			{
				var b = one as Fields ?? new Fields();
				string condition = b.Text("condition");
				all.Add(new Breakpoint { Id = m_NextId++, Line = b.Int("line") + (m_LinesFrom0 ? 1 : 0), Column = b.ContainsKey("column") ? b.Int("column") + (m_ColumnsFrom0 ? 1 : 0) : 0, Condition = string.IsNullOrWhiteSpace(condition) ? null : condition });
			}

			m_Breakpoints[path] = all.ToArray();
			m_Debugger.SetBreakpoints(path, m_Breakpoints[path]);
			return new Fields { { "breakpoints", all.ConvertAll(b => (object)Describe(b)) } };
		}

		int LineOut(int line) { return m_LinesFrom0 ? line - 1 : line; }
		int ColumnOut(int column) { return m_ColumnsFrom0 ? column - 1 : column; }

		Fields Describe(Breakpoint b)
		{
			return b.Position >= 0 ? new Fields { { "id", b.Id }, { "verified", true }, { "line", LineOut(b.ActualLine) }, { "column", ColumnOut(b.ActualColumn) } }
				: new Fields { { "id", b.Id }, { "verified", false }, { "line", LineOut(b.Line) }, { "message", "no loaded script has code at or after this line" } };
		}

		// ---- the stopped script, on its own thread ----

		Fields Look(string command, Fields a)
		{
			switch (command)
			{
				case "stackTrace":
					{
						int first = Math.Max(0, a.Int("startFrame")), count = a.Int("levels");
						var frames = new List<object>();

						foreach (DebugFrame f in m_Debugger.Frames(first, count > 0 ? count : int.MaxValue))
							frames.Add(new Fields { { "id", Refer(new Reference { Frame = first + frames.Count, Scope = "frame" }) }, { "name", f.Function }, { "source", SourceOf(f.File) }, { "line", LineOut(f.Line) }, { "column", ColumnOut(f.Column) } });

						return new Fields { { "stackFrames", frames }, { "totalFrames", m_Debugger.Depth } };
					}
				case "scopes":
					{
						int frame = Referred(a.Int("frameId")).Frame;
						var scopes = new List<object>();

						foreach (string name in new[] { "Local", "Closure", "Script" })
							if (name == "Local" || VariablesOf(new Reference { Frame = frame, Scope = name }).Count > 0)
								scopes.Add(new Fields { { "name", name }, { "variablesReference", Refer(new Reference { Frame = frame, Scope = name }) }, { "expensive", false } });

						scopes.Add(new Fields { { "name", "Global" }, { "variablesReference", Refer(new Reference { Frame = frame, Value = m_Debugger.Global }) }, { "expensive", true } });
						return new Fields { { "scopes", scopes } };
					}
				case "variables":
					{
						Reference of = Referred(a.Int("variablesReference"));
						return new Fields { { "variables", VariablesOf(of).ConvertAll(v => (object)Describe(v, of.Frame)) } };
					}
				case "setVariable":
					{
						Reference of = Referred(a.Int("variablesReference"));
						Value v = Evaluate(of.Frame, a.Text("value") ?? "");
						DebugVariable one = VariablesOf(of).Find(x => x.Name == a.Text("name"));

						if (one == null || one.Set == null || !one.Set(v))
							throw new ArgumentException("'" + a.Text("name") + "' cannot be set");

						return Shown(v, of.Frame, "value");
					}
				case "evaluate":
					{
						int frame = a.ContainsKey("frameId") ? Referred(a.Int("frameId")).Frame : 0;
						return Shown(Evaluate(frame, a.Text("expression") ?? ""), frame, "result");
					}
				default: // exceptionInfo
					if (m_Error == null)
						throw new InvalidOperationException("the script did not stop at an error");

					return new Fields { { "exceptionId", "error" }, { "description", m_Error }, { "breakMode", m_Debugger.StopsAtAll ? "always" : "unhandled" } };
			}
		}

		Value Evaluate(int frame, string text)
		{
			Value v;
			string error;
			return m_Debugger.Evaluate(frame, text, out v, out error) ? v : throw new ArgumentException(error);
		}

		List<DebugVariable> VariablesOf(Reference of)
		{
			switch (of.Scope)
			{
				case null: return m_Debugger.Children(of.Value);
				case "Local": return m_Debugger.Locals(of.Frame);
				case "Closure": return m_Debugger.Captured(of.Frame);
				case "Script": return m_Debugger.Scripts();
				default: throw new ArgumentException("a frame has no variables, its scopes do");
			}
		}

		Fields Describe(DebugVariable v, int frame)
		{
			Fields f = v.Accessor != null ? new Fields { { "value", v.Accessor.Getter != null ? "(getter)" : "(setter)" }, { "variablesReference", 0 } } : Shown(v.Value, frame, "value");
			f["name"] = v.Name;
			return f;
		}

		Fields Shown(Value v, int frame, string name)
		{
			return new Fields { { name, m_Debugger.Show(v) }, { "type", m_Debugger.TypeOf(v) }, { "variablesReference", v.HasProperties ? Refer(new Reference { Frame = frame, Value = v }) : 0 } };
		}

		int Refer(Reference r)
		{
			m_References[m_NextId] = r;
			return m_NextId++;
		}

		Reference Referred(int id) { return m_References.TryGetValue(id, out Reference r) ? r : throw new ArgumentException("unknown reference: the script has gone on"); }

		// The path that the editor has: from its breakpoints, or under its folder. Else it asks for the text.
		Fields SourceOf(string file)
		{
			string name = file.Substring(file.LastIndexOfAny(new[] { '/', '\\' }) + 1), path = null;

			foreach (string known in m_Breakpoints.Keys)
				if (Runtime.ScriptDebugger.IsSameFile(known, file))
					path = known;

			if (path == null && !m_Sent.Contains(file))
				try
				{
					string whole = Path.IsPathRooted(file) || m_Folder == null ? file : Path.Combine(m_Folder, file);

					if (Path.IsPathRooted(whole) && File.Exists(whole))
						path = Path.GetFullPath(whole);
				}
				catch (ArgumentException) { } // a name that no file can have

			if (path != null)
				return new Fields { { "name", name }, { "path", path } };

			if (!m_Sent.Contains(file))
				m_Sent.Add(file);

			return new Fields { { "name", name }, { "path", file }, { "sourceReference", m_Sent.IndexOf(file) + 1 } };
		}
	}
}
#endif
