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
		public int InstructionPtr { get { return Math.Max(Address, -1); } }

		// An address of the running chunk, or a position of it (ByteCode.AddressOfPosition).
		internal int Address;

		/// <summary>
		/// Gets the interpreter call stack, the innermost call first. Of more than 200 calls the first 100 and the last 100, and
		/// between them one item with a name like "... 130872 more" and no location.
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
			get { return ErrorObject != null ? Decoration : m_NamedMessage ?? base.Message; }
		}

		// Where the name of the function goes into the message; 0 when it has a name, or needs none.
		internal int NameAt;

		private string m_NamedMessage;

		// The conversion of an argument does not know the function. What calls it adds the name, only when it failed: this is
		// for a filter, so it returns false.
		internal bool NameTheFunction(string name)
		{
			// The compiler names a lambda '<Start>b__0'.
			if (NameAt > 0 && Decoration == null && !string.IsNullOrEmpty(name) && name[0] != '<')
				m_NamedMessage = base.Message.Insert(NameAt, " to '" + name + "'");

			NameAt = 0;
			return false;
		}

		/// <summary>
		/// The key in <see cref="Exception.Data"/> of an exception that a C# function threw, and that passed a script on its
		/// way: the calls of the script as text, in the form of <see cref="StackTrace"/>. The exception is not changed otherwise.
		/// </summary>
		public const string ScriptStackTraceKey = "MoonSharp.ScriptStackTrace";

		/// <summary>
		/// The key in <see cref="Exception.Data"/> of the same calls as a list of <see cref="ScriptStackFrame"/>
		/// (<c>IReadOnlyList&lt;ScriptStackFrame&gt;</c>), as in <see cref="ScriptStack"/>.
		/// </summary>
		public const string ScriptStackKey = "MoonSharp.ScriptStack";

		// For ScriptStack: the script of CallStack.
		internal Script StackScript;

		// The place of an error in a chunk that did not compile, kept because the Script forgets its source.
		internal ScriptStackFrame StackFirst;

		private ScriptStackFrame[] m_ScriptStack;

		/// <summary>
		/// The calls of the script, the innermost first: what <see cref="StackTrace"/> shows as text. A syntax error is in a
		/// chunk that did not run: its place comes first, then the calls that loaded it. Of more than 200 calls the first 100 and
		/// the last 100 are there (<see cref="ScriptStackFrame.Omitted"/>). Empty for an exception that no script
		/// raised. An exception of C# that passed a script has them in its Data (<see cref="ScriptStackKey"/>).
		/// </summary>
		public IReadOnlyList<ScriptStackFrame> ScriptStack
		{
			get
			{
				if (m_ScriptStack != null)
					return m_ScriptStack;

				ScriptStackFrame[] frames = ScriptStackTrace.Frames(StackScript, StackFirst, CallStack);

				// the calls come when the error leaves the function that raised it
				if (CallStack != null)
					m_ScriptStack = frames;

				return frames;
			}
		}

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
			return StackScript == null ? null : ScriptStackTrace.Format(StackScript, ScriptStack);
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
		/// The name of the chunk with the error: the position that the interpreter put in front of the message. An error value
		/// that is not a string and an interrupt have no position in the message; they have the place where the script was.
		/// Null when there is none: an error with level 0, such as a message that a script caught and raises again, or an
		/// error outside a script. A host reads the position here, not from the text of the message, which a script writes.
		/// </summary>
		public string ChunkName { get; internal set; }

		/// <summary>
		/// The line in <see cref="ChunkName"/>, from 1, or 0 without one.
		/// </summary>
		public int Line { get; internal set; }

		/// <summary>
		/// The first column of the code with the error in <see cref="Line"/>, in UTF-16 characters from 1 as in an editor, or 0
		/// when it is not known. The columns in the text of a message count from 0.
		/// </summary>
		public int Column { get; internal set; }

		/// <summary>
		/// The line of <see cref="EndColumn"/>, or 0 without a position.
		/// </summary>
		public int EndLine { get; internal set; }

		/// <summary>
		/// The column after the last one of the code with the error, from 1, or 0 when it is not known.
		/// </summary>
		public int EndColumn { get; internal set; }

		/// <summary>
		/// What went wrong. The text of a message and the form "main.lua:(3,5-9): " in front of it may change in any version;
		/// this, the position, the variable and <see cref="ScriptStack"/> do not.
		/// </summary>
		public ScriptErrorKind Kind
		{
			get
			{
				return this is SyntaxErrorException ? ScriptErrorKind.Syntax
					: this is ScriptInterruptedException ? ScriptErrorKind.Interrupted : m_Kind;
			}
			internal set { m_Kind = value; }
		}

		private ScriptErrorKind m_Kind;

		/// <summary>
		/// For an error like "attempt to index a nil value (field 'x')", what the variable is, in Lua's words: "global",
		/// "local", "upvalue", "field", "method" or "constant". Null when the error blames no variable.
		/// </summary>
		public string VariableKind { get; internal set; }

		/// <summary>
		/// The name of that variable, 'x', or null when it has none that is known: the field in <c>t[i].name</c>.
		/// </summary>
		public string VariableName { get; internal set; }

		// What an exception made from this one keeps, besides the text.
		internal void CopyDetails(InterpreterException from)
		{
			Kind = from.Kind;
			VariableKind = from.VariableKind;
			VariableName = from.VariableName;
			ChunkName = from.ChunkName;
			Line = from.Line;
			Column = from.Column;
			EndLine = from.EndLine;
			EndColumn = from.EndColumn;
			Address = from.Address;
			CallStack = from.CallStack;
			StackScript = from.StackScript;
			StackFirst = from.StackFirst;
		}

		internal void SetPosition(Script script, SourceRef at)
		{
			int column, endColumn;
			at.GetColumns(script, out column, out endColumn);
			ChunkName = script.GetSourceCode(at.SourceIdx).Name;
			Line = at.FromLine;
			EndLine = at.ToLine;
			Column = column;
			EndColumn = endColumn;
		}

		/// <summary>
		/// Gets or sets a value indicating whether the message should not be decorated
		/// </summary>
		public bool DoNotDecorateMessage { get; set; }


		internal void DecorateMessage(Script script, SourceRef sref, int ip = -1)
		{
			StackScript = StackScript ?? script; // the innermost one, whose calls CallStack has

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
					this.DecoratedMessage = sref.FormatLocation(script) + ": " + this.Message;

					if (sref.SourceIdx >= 0 && !sref.IsClrLocation)
						SetPosition(script, sref);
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
