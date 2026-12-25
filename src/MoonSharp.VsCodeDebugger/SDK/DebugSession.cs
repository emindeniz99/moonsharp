#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || MOONSHARP_DEBUG_SERVER // see ReleaseBuild.cs

/*---------------------------------------------------------------------------------------------
Copyright (c) Microsoft Corporation

All rights reserved.

MIT License

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
 *--------------------------------------------------------------------------------------------*/
using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;

namespace MoonSharp.VsCodeDebugger.SDK
{
	// ---- Types -------------------------------------------------------------------------

	internal class Message : ProtocolObject
	{
		public int id { get; }
		public string format { get; }
		public Table variables { get; }
		public bool showUser { get; }
		public bool sendTelemetry { get; }

		public Message(int id, string format, Table variables = null, bool user = true, bool telemetry = false)
		{
			this.id = id;
			this.format = format;
			this.variables = variables;
			this.showUser = user;
			this.sendTelemetry = telemetry;
		}

		public override Table ToTable()
		{
			return Object("id", id, "format", format, "variables", variables, "showUser", showUser, "sendTelemetry", sendTelemetry);
		}
	}

	internal class StackFrame : ProtocolObject
	{
		public const string HINT_NORMAL = "normal";
		public const string HINT_LABEL = "label";
		public const string HINT_SUBTLE = "subtle";

		public int id { get; }
		public Source source { get; }
		public int line { get; }
		public int column { get; }
		public string name { get; }

		public int? endLine { get; }

		public int? endColumn { get; }

		public string presentationHint { get; }

		public StackFrame(int id, string name, Source source, int line, int column = 0, int? endLine = null, int? endColumn = null, string hint = HINT_LABEL)
		{
			this.id = id;
			this.name = name;
			this.source = source;

			// These should NEVER be negative
			this.line = Math.Max(0, line);
			this.column = Math.Max(0, column);

			this.endLine = endLine;
			this.endColumn = endColumn;

			this.presentationHint = hint;
		}

		public override Table ToTable()
		{
			return Object("id", id, "source", source, "line", line, "column", column, "name", name, "endLine", endLine, "endColumn", endColumn,
				"presentationHint", presentationHint);
		}
	}

	internal class Scope : ProtocolObject
	{
		public string name { get; }
		public int variablesReference { get; }
		public bool expensive { get; }

		public Scope(string name, int variablesReference, bool expensive = false)
		{
			this.name = name;
			this.variablesReference = variablesReference;
			this.expensive = expensive;
		}

		public override Table ToTable()
		{
			return Object("name", name, "variablesReference", variablesReference, "expensive", expensive);
		}
	}

	internal class Variable : ProtocolObject
	{
		public string name { get; }
		public string value { get; }
		public string type { get; }
		public int variablesReference { get; }

		public Variable(string name, string value, string type, int variablesReference = 0)
		{
			this.name = name;
			this.value = value;
			this.type = type;
			this.variablesReference = variablesReference;
		}

		public override Table ToTable()
		{
			return Object("name", name, "value", value, "type", type, "variablesReference", variablesReference);
		}
	}

	internal class Thread : ProtocolObject
	{
		public int id { get; }
		public string name { get; }

		public Thread(int id, string name)
		{
			this.id = id;
			if (name == null || name.Length == 0)
			{
				this.name = string.Format("Thread #{0}", id);
			}
			else
			{
				this.name = name;
			}
		}

		public override Table ToTable()
		{
			return Object("id", id, "name", name);
		}
	}

	internal class Source : ProtocolObject
	{
		public const string HINT_NORMAL = "normal";
		public const string HINT_EMPHASIZE = "emphasize";
		public const string HINT_DEEMPHASIZE = "deemphasize";

		public string name { get; }
		public string path { get; }
		public int sourceReference { get; }
		public string presentationHint { get; }

		public Source(string name, string path, int sourceReference, string hint = HINT_NORMAL)
		{
			this.name = name;
			this.path = path;
			this.sourceReference = sourceReference;
			this.presentationHint = hint;
		}

		public override Table ToTable()
		{
			return Object("name", name, "path", path, "sourceReference", sourceReference, "presentationHint", presentationHint);
		}
	}

	internal class Breakpoint : ProtocolObject
	{
		public int? id { get; }
		public bool verified { get; }
		public int line { get; }
		public string message { get; }
		public string reason { get; }

		public Breakpoint(int line)
		{
			this.verified = true;
			this.line = line;
		}

		public Breakpoint(int id, bool verified, int line, string message)
		{
			this.id = id;
			this.verified = verified;
			this.line = line;
			this.message = message;
		}

		public Breakpoint(string failureMessage)
		{
			this.verified = false;
			this.line = line;
			this.message = failureMessage;
			this.reason = "failed";
		}

		public override Table ToTable()
		{
			return Object("id", id, "verified", verified, "line", line, "message", message, "reason", reason);
		}
	}

	// ---- Events -------------------------------------------------------------------------

	internal class InitializedEvent : Event
	{
		public InitializedEvent()
			: base("initialized")
		{
		}
	}

	internal class ContinuedEvent : Event
	{
		public ContinuedEvent(int threadId)
			: base("continued", Object("threadId", threadId))
		{
		}
	}

	internal class StoppedEvent : Event
	{
		public StoppedEvent(int threadId, string reason, string description, string text = null)
			: base("stopped", Object("threadId", threadId, "reason", reason, "description", description, "text", text))
		{
		}
	}

	internal class ExitedEvent : Event
	{
		public ExitedEvent(int exCode)
			: base("exited", Object("exitCode", exCode))
		{
		}
	}

	internal class TerminatedEvent : Event
	{
		public TerminatedEvent(string restart = null)
			: base("terminated", Object("restart", restart))
		{
		}
	}

	internal class ThreadEvent : Event
	{
		public ThreadEvent(string reasn, int tid)
			: base("thread", Object("reason", reasn, "threadId", tid))
		{
		}
	}

	internal class BreakpointEvent : Event
	{
		public BreakpointEvent(string reasn, Breakpoint bpt)
			: base("breakpoint", Object("reason", reasn, "breakpoint", bpt))
		{
		}
	}

	internal class OutputEvent : Event
	{
		public OutputEvent(string cat, string outpt)
			: base("output", Object("category", cat, "output", outpt))
		{
		}
	}

	// ---- Response -------------------------------------------------------------------------

	internal class Capabilities : ResponseBody
	{
		public bool supportsConfigurationDoneRequest { get; }
		public bool supportsFunctionBreakpoints { get; }
		public bool supportsConditionalBreakpoints { get; }
		public bool supportsEvaluateForHovers { get; }
		public Table[] exceptionBreakpointFilters { get; }
		public bool supportsExceptionInfoRequest { get; }
		public bool supportsDelayedStackTraceLoading { get; }
		public bool supportsSourceRequest { get; }
		public bool supportsHitConditionalBreakpoints { get; }
		public bool supportsLogPoints { get; }
		public bool supportsSetVariable { get; }

		public Capabilities(bool supportsConfigurationDoneRequest, bool supportsFunctionBreakpoints, bool supportsConditionalBreakpoints, bool supportsEvaluateForHovers, Table[] exceptionBreakpointFilters, bool supportsExceptionInfoRequest, bool supportsDelayedStackTraceLoading, bool supportsSourceRequest = false,
			bool supportsHitConditionalBreakpoints = false, bool supportsLogPoints = false, bool supportsSetVariable = false)
		{
			this.supportsConfigurationDoneRequest = supportsConfigurationDoneRequest;
			this.supportsFunctionBreakpoints = supportsFunctionBreakpoints;
			this.supportsConditionalBreakpoints = supportsConditionalBreakpoints;
			this.supportsEvaluateForHovers = supportsEvaluateForHovers;
			this.exceptionBreakpointFilters = exceptionBreakpointFilters;
			this.supportsExceptionInfoRequest = supportsExceptionInfoRequest;
			this.supportsDelayedStackTraceLoading = supportsDelayedStackTraceLoading;
			this.supportsSourceRequest = supportsSourceRequest;
			this.supportsHitConditionalBreakpoints = supportsHitConditionalBreakpoints;
			this.supportsLogPoints = supportsLogPoints;
			this.supportsSetVariable = supportsSetVariable;
		}

		public override Table ToTable()
		{
			return Object("supportsConfigurationDoneRequest", supportsConfigurationDoneRequest,
				"supportsFunctionBreakpoints", supportsFunctionBreakpoints, "supportsConditionalBreakpoints", supportsConditionalBreakpoints,
				"supportsEvaluateForHovers", supportsEvaluateForHovers, "exceptionBreakpointFilters", exceptionBreakpointFilters,
				"supportsExceptionInfoRequest", supportsExceptionInfoRequest,
				"supportsDelayedStackTraceLoading", supportsDelayedStackTraceLoading, "supportsSourceRequest", supportsSourceRequest,
				"supportsHitConditionalBreakpoints", supportsHitConditionalBreakpoints, "supportsLogPoints", supportsLogPoints,
				"supportsSetVariable", supportsSetVariable);
		}
	}

	internal class ErrorResponseBody : ResponseBody
	{
		public Message error { get; }

		public ErrorResponseBody(Message error)
		{
			this.error = error;
		}

		public override Table ToTable()
		{
			return Object("error", error);
		}
	}

	internal class StackTraceResponseBody : ResponseBody
	{
		public StackFrame[] stackFrames { get; }
		public int totalFrames { get; }

		public StackTraceResponseBody(List<StackFrame> frames, int total)
		{
			stackFrames = frames.ToArray<StackFrame>();
			totalFrames = total;
		}

		public override Table ToTable()
		{
			return Object("stackFrames", stackFrames, "totalFrames", totalFrames);
		}
	}

	internal class ScopesResponseBody : ResponseBody
	{
		public Scope[] scopes { get; }

		public ScopesResponseBody(List<Scope> scps)
		{
			scopes = scps.ToArray<Scope>();
		}

		public override Table ToTable()
		{
			return Object("scopes", scopes);
		}
	}

	internal class VariablesResponseBody : ResponseBody
	{
		public Variable[] variables { get; }

		public VariablesResponseBody(List<Variable> vars)
		{
			variables = vars.ToArray<Variable>();
		}

		public override Table ToTable()
		{
			return Object("variables", variables);
		}
	}

	internal class ThreadsResponseBody : ResponseBody
	{
		public Thread[] threads { get; }

		public ThreadsResponseBody(List<Thread> ths)
		{
			threads = ths.ToArray<Thread>();
		}

		public override Table ToTable()
		{
			return Object("threads", threads);
		}
	}

	internal class EvaluateResponseBody : ResponseBody
	{
		public string result { get; }
		public string type { get; set;  }
		public int variablesReference { get; }

		public EvaluateResponseBody(string value, int reff = 0)
		{
			result = value;
			variablesReference = reff;
		}

		public override Table ToTable()
		{
			return Object("result", result, "type", type, "variablesReference", variablesReference);
		}
	}

	internal class ContinueResponseBody : ResponseBody
	{
		public bool allThreadsContinued { get; }

		public ContinueResponseBody(bool allThreadsContinued)
		{
			this.allThreadsContinued = allThreadsContinued;
		}

		public override Table ToTable()
		{
			return Object("allThreadsContinued", allThreadsContinued);
		}
	}

	internal class SetVariableResponseBody : ResponseBody
	{
		public string value { get; }
		public string type { get; }
		public int variablesReference { get; }

		public SetVariableResponseBody(string value, string type, int variablesReference)
		{
			this.value = value;
			this.type = type;
			this.variablesReference = variablesReference;
		}

		public override Table ToTable()
		{
			return Object("value", value, "type", type, "variablesReference", variablesReference);
		}
	}

	internal class SourceResponseBody : ResponseBody
	{
		public string content { get; }
		public string mimeType { get; }

		public SourceResponseBody(string content, string mimeType = null)
		{
			this.content = content;
			this.mimeType = mimeType;
		}

		public override Table ToTable()
		{
			return Object("content", content, "mimeType", mimeType);
		}
	}

	internal class ExceptionDetails : ProtocolObject
	{
		public string message { get; }
		public string typeName { get; }
		public string fullTypeName { get; }
		public string evaluateName { get; }
		public string stackTrace { get; }
		public ExceptionDetails innerException { get; }

		public ExceptionDetails(string message, string typeName, string fullTypeName, string evaluateName, string stackTrace, ExceptionDetails innerException)
		{
			this.message = message;
			this.typeName = typeName;
			this.fullTypeName = fullTypeName;
			this.evaluateName = evaluateName;
			this.stackTrace = stackTrace;
			this.innerException = innerException;
		}

		public override Table ToTable()
		{
			return Object("message", message, "typeName", typeName, "fullTypeName", fullTypeName, "evaluateName", evaluateName, "stackTrace", stackTrace,
				"innerException", innerException);
		}
	}

	internal class ExceptionInfoResponseBody : ResponseBody
	{
		public string exceptionId { get; }
		public string description { get; }
		public string breakMode { get; }
		public ExceptionDetails details { get; }

		public ExceptionInfoResponseBody(string exceptionId, string description, string breakMode, ExceptionDetails details)
		{
			this.exceptionId = exceptionId;
			this.description = description;
			this.breakMode = breakMode;
			this.details = details;
		}

		public override Table ToTable()
		{
			return Object("exceptionId", exceptionId, "description", description, "breakMode", breakMode, "details", details);
		}
	}

	internal class SetBreakpointsResponseBody : ResponseBody
	{
		public Breakpoint[] breakpoints { get; }

		public SetBreakpointsResponseBody(List<Breakpoint> bpts = null)
		{
			if (bpts == null)
				breakpoints = new Breakpoint[0];
			else
				breakpoints = bpts.ToArray<Breakpoint>();
		}

		public override Table ToTable()
		{
			return Object("breakpoints", breakpoints);
		}
	}

	// ---- The Session --------------------------------------------------------

	internal abstract class DebugSession : ProtocolServer
	{
		private bool _clientLinesStartAt1;
		private bool _clientColumnsStartAt1;
		private bool _clientPathsAreURI;

		private bool _initialized;

		public DebugSession()
		{
		}

		protected override void OnConnected()
		{
			_clientLinesStartAt1 = true;
			_clientColumnsStartAt1 = true;
			_clientPathsAreURI = false;
			_initialized = false;
		}

		public void SendResponse(Response response, ResponseBody body = null)
		{
			if (!_initialized)
			{
				if (response.command != "initialize")
				{
					return;
				}

				_initialized = true;
			}

			if (body != null)
			{
				response.SetBody(body);
			}

			SendMessage(response);
		}

		public override void SendEvent(Event e)
		{
			if (_initialized)
			{
				base.SendEvent(e);
			}
		}

		public void SendErrorResponse(Response response, int id, string format, Table arguments = null, bool user = true, bool telemetry = false)
		{
			var msg = new Message(id, format, arguments, user, telemetry);
			var message = Utilities.ExpandVariables(msg.format, msg.variables);
			response.SetErrorBody(message, new ErrorResponseBody(msg));
			SendMessage(response);
		}

		protected override void DispatchRequest(string command, Table args, Response response)
		{
			if (args == null)
			{
				args = new Table(null);
			}

			try
			{
				switch (command)
				{
					case "initialize":
						if (args["linesStartAt1"] != null)
						{
							_clientLinesStartAt1 = args.Get("linesStartAt1").ToObject<bool>();
						}

						if (args["columnsStartAt1"] != null)
						{
							_clientColumnsStartAt1 = args.Get("columnsStartAt1").ToObject<bool>();
						}

						var pathFormat = args.Get("pathFormat").ToObject<string>();
						if (pathFormat != null)
						{
							switch (pathFormat)
							{
								case "uri":
									_clientPathsAreURI = true;
									break;
								case "path":
									_clientPathsAreURI = false;
									break;
								default:
									SendErrorResponse(response, 1015, "initialize: bad value '{_format}' for pathFormat", ProtocolObject.Object("_format", pathFormat));
									return;
							}
						}

						Initialize(response, args);
						break;

					case "launch":
						Launch(response, args);
						break;

					case "attach":
						Attach(response, args);
						break;

					case "disconnect":
						Disconnect(response, args);
						break;

					case "configurationDone":
						ConfigurationDone(response, args);
						break;

					case "next":
						Next(response, args);
						break;

					case "continue":
						Continue(response, args);
						break;

					case "stepIn":
						StepIn(response, args);
						break;

					case "stepOut":
						StepOut(response, args);
						break;

					case "pause":
						Pause(response, args);
						break;

					case "stackTrace":
						StackTrace(response, args);
						break;

					case "scopes":
						Scopes(response, args);
						break;

					case "variables":
						Variables(response, args);
						break;

					case "source":
						Source(response, args);
						break;

					case "threads":
						Threads(response, args);
						break;

					case "setBreakpoints":
						SetBreakpoints(response, args);
						break;

					case "setFunctionBreakpoints":
						SetFunctionBreakpoints(response, args);
						break;

					case "setExceptionBreakpoints":
						SetExceptionBreakpoints(response, args);
						break;

					case "setVariable":
						SetVariable(response, args);
						break;

					case "evaluate":
						Evaluate(response, args);
						break;

					case "exceptionInfo":
						ExceptionInfo(response, args);
						break;

					default:
						SendErrorResponse(response, 1014, "unrecognized request: {_request}", ProtocolObject.Object("_request", command));
						break;
				}
			}
			catch (Exception e)
			{
				SendErrorResponse(response, 1104, "error while processing request '{_request}' (exception: {_exception})", ProtocolObject.Object("_request", command, "_exception", e.Message));
			}

			if (command == "disconnect")
			{
				Stop();
			}
		}

		public abstract void Initialize(Response response, Table args);

		public abstract void Launch(Response response, Table arguments);

		public abstract void Attach(Response response, Table arguments);

		public abstract void Disconnect(Response response, Table arguments);

		public abstract void ConfigurationDone(Response response, Table arguments);

		public virtual void SetFunctionBreakpoints(Response response, Table arguments)
		{
			SendResponse(response);
		}

		public virtual void SetExceptionBreakpoints(Response response, Table arguments)
		{
			SendResponse(response);
		}

		public abstract void SetBreakpoints(Response response, Table arguments);

		public abstract void Continue(Response response, Table arguments);

		public abstract void Next(Response response, Table arguments);

		public abstract void StepIn(Response response, Table arguments);

		public abstract void StepOut(Response response, Table arguments);

		public abstract void Pause(Response response, Table arguments);

		public abstract void StackTrace(Response response, Table arguments);

		public abstract void Scopes(Response response, Table arguments);

		public abstract void Variables(Response response, Table arguments);

		public abstract void SetVariable(Response response, Table arguments);

		public abstract void Source(Response response, Table arguments);

		public abstract void Threads(Response response, Table arguments);

		public abstract void Evaluate(Response response, Table arguments);

		public abstract void ExceptionInfo(Response response, Table arguments);

		// protected

		protected int ConvertDebuggerLineToClient(int line)
		{
			return _clientLinesStartAt1 ? line : line - 1;
		}

		/// <param name="column">A character position that counts from zero, as in SourceRef.</param>
		protected int ConvertDebuggerColumnToClient(int column)
		{
			return _clientColumnsStartAt1 ? column + 1 : column;
		}

		protected int ConvertClientLineToDebugger(int line)
		{
			return _clientLinesStartAt1 ? line : line + 1;
		}

		protected string ConvertDebuggerPathToClient(string path)
		{
			if (path == null || !_clientPathsAreURI)
			{
				return path;
			}

			try
			{
				var uri = new Uri(path);
				return uri.AbsoluteUri;
			}
			catch
			{
				return null;
			}
		}

		protected string ConvertClientPathToDebugger(string clientPath)
		{
			if (clientPath != null && _clientPathsAreURI)
			{
				if (Uri.IsWellFormedUriString(clientPath, UriKind.Absolute))
				{
					Uri uri = new Uri(clientPath);
					return uri.LocalPath;
				}

				Console.Error.WriteLine("path not well formed: '{0}'", clientPath);
				return null;
			}

			return clientPath;
		}
	}
}
#endif
