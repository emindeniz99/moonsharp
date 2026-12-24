using System;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Tree;

namespace MoonSharp.Interpreter
{
	/// <summary>
	/// Exception for all parsing/lexing errors.
	/// </summary>
	[Serializable]
	public class SyntaxErrorException : InterpreterException
	{
		internal Token Token { get; private set; }

		/// <summary>
		/// Gets or sets a value indicating whether this exception was caused by premature stream termination (that is, unexpected EOF).
		/// This can be used in REPL interfaces to tell between unrecoverable errors and those which can be recovered by extra input.
		/// </summary>
		public bool IsPrematureStreamTermination { get; set; }

		internal SyntaxErrorException(Token t, string format, params object[] args)
			: base(format, args)
		{
			Token = t;
		}

		internal SyntaxErrorException(Token t, string message)
			: base(message)
		{
			Token = t;
		}

		internal SyntaxErrorException(Script script, SourceRef sref, string format, params object[] args)
			: base(format, args)
		{
			DecorateMessage(script, sref);
		}

		internal SyntaxErrorException(Script script, SourceRef sref, string message)
			: base(message)
		{
			DecorateMessage(script, sref);
		}

		private SyntaxErrorException(SyntaxErrorException syntaxErrorException)
			: base(syntaxErrorException, syntaxErrorException.DecoratedMessage)
		{
			this.Token = syntaxErrorException.Token;
			this.DecoratedMessage = Message;
			CopyDetails(syntaxErrorException);
		}

		internal void DecorateMessage(Script script)
		{
			if (Token.HasValue)
			{
				SourceRef sref = Token.GetSourceRef(false);

				// Lua's line is the one its lexer has read to, the last of a string over several lines.
				if (script.Options.UseLuaErrorLocations && sref.FromLine != sref.ToLine)
					sref = new SourceRef(sref.SourceIdx, 0, 0, sref.ToLine, sref.ToLine, false);

				DecorateMessage(script, sref);

				// now: the Script drops the source of a chunk that did not compile (Script.DropSource)
				if (StackFirst == null && ScriptStackTrace.IsUserCode(script, sref))
					StackFirst = new ScriptStackFrame(null, script, sref);
			}
		}

		/// <summary>
		/// Rethrows this instance if
		/// </summary>
		/// <returns></returns>
		public override void Rethrow()
		{
			if (Script.GlobalOptions.RethrowExceptionNested)
				throw new SyntaxErrorException(this);
		}

	}
}
