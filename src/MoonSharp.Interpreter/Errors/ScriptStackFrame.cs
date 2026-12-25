using System;
using MoonSharp.Interpreter.Debugging;

namespace MoonSharp.Interpreter
{
	/// <summary>
	/// A call in <see cref="InterpreterException.ScriptStack"/>: a function and the place in it that ran.
	/// </summary>
	[Serializable]
	public sealed class ScriptStackFrame
	{
		internal ScriptStackFrame(string functionName, Script script, SourceRef location)
		{
			FunctionName = functionName;

			if (location != null)
			{
				int column, endColumn;
				location.GetColumns(script, out column, out endColumn);
				ChunkName = script.GetSourceCode(location.SourceIdx).Name;
				Line = location.FromLine;
				EndLine = location.ToLine;
				Column = column;
				EndColumn = endColumn;
			}
		}

		/// <summary>
		/// The name of the function, or null for the main chunk. A Lua function without a name has "&lt;chunk:line&gt;".
		/// </summary>
		public string FunctionName { get; private set; }

		/// <summary>The name of the chunk, or null for a C# function, which has no line and no column either.</summary>
		public string ChunkName { get; private set; }

		/// <summary>The line, from 1, or 0 for a C# function.</summary>
		public int Line { get; private set; }

		/// <summary>The first column, as <see cref="InterpreterException.Column"/>.</summary>
		public int Column { get; private set; }

		/// <summary>The line of <see cref="EndColumn"/>.</summary>
		public int EndLine { get; private set; }

		/// <summary>The column after the last, as <see cref="InterpreterException.EndColumn"/>.</summary>
		public int EndColumn { get; private set; }

		/// <summary>
		/// 0 for a call. A stack of more than 200 calls has the first 100 and the last 100, and between them an item without a
		/// name and a chunk that says here how many are left out.
		/// </summary>
		public int Omitted { get; internal set; }

		/// <summary>The call as a line of a stack trace, "name () (at chunk:line)". The form may change in any version.</summary>
		public override string ToString()
		{
			return ToString(ChunkName);
		}

		internal string ToString(string chunk)
		{
			if (Omitted > 0)
				return ScriptStackTrace.Omitted(Omitted);

			string name = (FunctionName ?? "main chunk") + " ()";
			return chunk == null ? name : name + " (at " + chunk + ":" + Line.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")";
		}
	}
}
