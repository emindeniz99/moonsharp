namespace MoonSharp.Interpreter
{
	/// <summary>
	/// What went wrong, for code that must not read the text of a message: <see cref="InterpreterException.Kind"/>. The names in
	/// lowercase are the kinds of the JSON hosts (docs/hosting.md). A later version can add a kind.
	/// </summary>
	public enum ScriptErrorKind
	{
		/// <summary>The script raised an error, or did what the language or the library does not allow.</summary>
		Runtime = 0,
		/// <summary>The source does not compile.</summary>
		Syntax = 1,
		/// <summary>
		/// An exception of C# code became an error of the script, such as that of a task the script waited for: it is the
		/// InnerException. An exception that passed the script unchanged is not an <see cref="InterpreterException"/> and
		/// has no kind; it is this one.
		/// </summary>
		Host = 2,
		/// <summary>The host stopped the script (<see cref="ScriptOptions.InterruptHandler"/>).</summary>
		Interrupted = 3,
		/// <summary>The script needed more memory than <see cref="Script.MemoryLimit"/> or the runtime gives.</summary>
		Memory = 4
	}
}
