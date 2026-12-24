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
		/// Gets the decorated message (error message plus error location in script) if possible.
		/// </summary>
		public string DecoratedMessage { get; internal set; }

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
			get { return ErrorObject ?? DynValue.NewString(DecoratedMessage ?? Message); }
		}

		/// <summary>
		/// Gets the message that describes the error. For an error value that is not a string, the text its
		/// __tostring gave when the error left the script for the host, else "(error object is a table value)".
		/// </summary>
		public override string Message
		{
			get { return ErrorObject != null ? DecoratedMessage : base.Message; }
		}

		/// <summary>
		/// The text of <see cref="Exception.ToString"/> with <see cref="DecoratedMessage"/> in the place of the
		/// message, so that a log shows where in the Lua code the error was raised.
		/// </summary>
		public override string ToString()
		{
			string text = base.ToString();
			string decorated = DecoratedMessage, message = Message;

			if (decorated == null || decorated == message)
				return text;

			string start = GetType().ToString() + ": ";

			if (message != null && text.StartsWith(start + message, StringComparison.Ordinal))
				return start + decorated + text.Substring(start.Length + message.Length);

			return start + decorated + Environment.NewLine + text;
		}

		internal void SetErrorValue(DynValue value)
		{
			ErrorObject = value.Type == DataType.String ? null : value;
			DecoratedMessage = ErrorValueText(value);
		}

		internal static string ErrorValueText(DynValue value)
		{
			return value.CastToString() ?? "(error object is a " + value.Type.ToLuaTypeString() + " value)";
		}

		/// <summary>
		/// Gets or sets a value indicating whether the message should not be decorated
		/// </summary>
		public bool DoNotDecorateMessage { get; set; }


		internal void DecorateMessage(Script script, SourceRef sref, int ip = -1)
		{
			if (this.DecoratedMessage == null) // "" is the message of error("", 2) in a function that C# called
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
