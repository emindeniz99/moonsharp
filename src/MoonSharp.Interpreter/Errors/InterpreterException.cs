using System;
using System.Collections.Generic;
using MoonSharp.Interpreter.Debugging;

namespace MoonSharp.Interpreter
{
	/// <summary>
	/// Base type of all exceptions thrown in MoonSharp
	/// </summary>
	[Serializable]
	public class InterpreterException : Exception
	{
		// Captured once where the processor first catches this exception, so each nested processor loop
		// rethrows with the original .NET stack trace without copying the trace again at every level.
		internal System.Runtime.ExceptionServices.ExceptionDispatchInfo DispatchInfo;

		/// <summary>
		/// Initializes a new instance of the <see cref="InterpreterException"/> class.
		/// </summary>
		/// <param name="ex">The ex.</param>
		protected InterpreterException(Exception ex, string message)
			: base(message, ex)
		{

		}

		/// <summary>
		/// Initializes a new instance of the <see cref="InterpreterException"/> class.
		/// </summary>
		/// <param name="ex">The ex.</param>
		protected InterpreterException(Exception ex)
			: base(ex.Message, ex)
		{

		}

		/// <summary>
		/// Initializes a new instance of the <see cref="InterpreterException"/> class.
		/// </summary>
		/// <param name="message">The message that describes the error.</param>
		protected InterpreterException(string message)
			: base(message)
		{

		}

		/// <summary>
		/// Initializes a new instance of the <see cref="InterpreterException"/> class.
		/// </summary>
		/// <param name="format">The format.</param>
		/// <param name="args">The arguments.</param>
		protected InterpreterException(string format, params object[] args)
			: base(string.Format(format, args))
		{

		}

		/// <summary>
		/// Gets the instruction pointer of the execution (if it makes sense)
		/// </summary>
		public int InstructionPtr { get; internal set; }

		/// <summary>
		/// Gets the interpreter call stack.
		/// </summary>
		public IList<MoonSharp.Interpreter.Debugging.WatchItem> CallStack { get; internal set; }

		/// <summary>
		/// Gets the decorated message (error message plus error location in script) if possible, else <see cref="Message"/>:
		/// an error of a call from C# has no location.
		/// </summary>
		public string DecoratedMessage
		{
			get { return Decoration ?? Message; }
			internal set { Decoration = value; }
		}

		// The decorated message; null when the exception has none (yet).
		internal string Decoration;

		// Raised while a C# function runs, by what Lua calls from C without a position: luaG_runerror (a comparison
		// in table.sort, a key that next does not find) or a C function that another one called.
		internal bool NoLuaPosition;

		// The error value when it is not a string, else null: the message is the value then.
		internal DynValue ErrorObject;

		/// <summary>
		/// Gets the error value, which is what a script's pcall returns for this error: the value the script gave
		/// to error (a table, nil, ...), or the message as a string.
		/// </summary>
		public DynValue ErrorValue
		{
			get { return ErrorObject ?? DynValue.NewString(DecoratedMessage); }
		}

		/// <summary>
		/// Gets the message that describes the error. For an error value that is not a string, the text its
		/// __tostring gave when the error left the script for the host, else "(error object is a table value)".
		/// </summary>
		public override string Message
		{
			get { return ErrorObject != null ? Decoration : base.Message; }
		}

		/// <summary>
		/// The key in <see cref="Exception.Data"/> of an exception that a C# function threw, and that passed a script on its
		/// way: the calls of the script as text, in the form of <see cref="StackTrace"/>. The exception is not changed otherwise.
		/// </summary>
		public const string ScriptStackTraceKey = "MoonSharp.ScriptStackTrace";

		// For StackTrace: the script of CallStack, and the first place the error was given.
		internal Script StackScript;
		internal SourceRef StackLocation;

		// The line of StackLocation, for an error in a chunk that did not compile: the Script forgets its source.
		internal string StackFirstLine;

		/// <summary>
		/// Gets the stack trace: the calls of the script, one a line as "  at name () (at chunk:line)", then those of C#.
		/// Unity's console, test runners and crash reports show it, so the position in the script is there although
		/// <see cref="Message"/> does not have it. Null for an exception that was not thrown.
		/// </summary>
		public override string StackTrace
		{
			get
			{
				string script = GetScriptStackTrace();
				return script == null ? base.StackTrace : script + base.StackTrace;
			}
		}

		private string GetScriptStackTrace()
		{
			if (StackScript == null)
				return null;

			// A syntax error is in a chunk that did not run: its line comes before the calls that loaded it.
			SourceRef first = StackFirstLine == null && (CallStack == null || this is SyntaxErrorException) ? StackLocation : null;
			string calls = ScriptStackTrace.Format(StackScript, first, CallStack);
			return StackFirstLine == null ? calls : StackFirstLine + calls;
		}

		/// <summary>
		/// The text of the exception, for example when nothing catches it: <see cref="DecoratedMessage"/> in the place of
		/// the message, and <see cref="StackTrace"/>.
		/// </summary>
		public override string ToString()
		{
			string text = base.ToString();
			string head = GetType() + ": " + Message;
			string script = GetScriptStackTrace();

			// Mono, IL2CPP and .NET Framework print their own trace here, not the property.
			if (script != null && base.StackTrace != null && !text.Contains(script))
			{
				int trace = text.LastIndexOf(base.StackTrace, StringComparison.Ordinal);

				if (trace >= 0)
					text = text.Insert(trace, script);
			}

			return Decoration != null && text.StartsWith(head, StringComparison.Ordinal)
				? GetType() + ": " + DecoratedMessage + text.Substring(head.Length)
				: text;
		}

		internal void SetErrorValue(DynValue value)
		{
			ErrorObject = value.Type == DataType.String ? null : value;
			DecoratedMessage = ErrorValueText(value);
		}

		internal static string ErrorValueText(DynValue value)
		{
			return value.CastToStringPlain() ?? "(error object is a " + value.Type.ToLuaTypeString() + " value)";
		}

		/// <summary>
		/// The name of the chunk whose position the interpreter put in front of the message, or null when it put
		/// none: an error with level 0, such as a message that a script caught and raises again, or an error that
		/// a host's C# code raised. A host reads the position here, not from the text of the message, which a
		/// script writes.
		/// </summary>
		public string ChunkName { get; internal set; }

		/// <summary>
		/// The line in <see cref="ChunkName"/>, from 1, or 0 without one.
		/// </summary>
		public int Line { get; internal set; }

		/// <summary>
		/// Gets or sets a value indicating whether the message should not be decorated
		/// </summary>
		public bool DoNotDecorateMessage { get; set; }


		internal void DecorateMessage(Script script, SourceRef sref, int ip = -1)
		{
			StackScript = script;
			StackLocation = StackLocation ?? sref;

			if (Decoration == null) // "" is the message of error("", 2) in a function that C# called
			{
				// error with the level of a C# function: Lua adds no position.
				if (DoNotDecorateMessage || (script.Options.UseLuaErrorLocations && (NoLuaPosition || (sref != null
					&& (sref.IsClrLocation || (sref.SourceIdx >= 0 && script.GetSourceCode(sref.SourceIdx).IsLibraryCode)))))) // -1: a dynamic expression
				{
					this.DecoratedMessage = this.Message;
					return;
				}
				else if (sref != null)
				{
					this.DecoratedMessage = string.Format("{0}: {1}", sref.FormatLocation(script), this.Message);

					if (sref.SourceIdx >= 0 && !sref.IsClrLocation)
					{
						ChunkName = script.GetSourceCode(sref.SourceIdx).Name;
						Line = sref.FromLine;
					}
				}
				else
				{
					this.DecoratedMessage = string.Format("bytecode:{0}: {1}", ip, this.Message);
				}
			}
		}


		/// <summary>
		/// Rethrows this instance if
		/// </summary>
		/// <returns></returns>
		public virtual void Rethrow()
		{
		}



	}
}
