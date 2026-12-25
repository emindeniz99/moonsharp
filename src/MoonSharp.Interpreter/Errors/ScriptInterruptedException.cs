namespace MoonSharp.Interpreter
{
	/// <summary>
	/// Thrown when <see cref="ScriptOptions.InterruptHandler"/> stops a running script. It is not a
	/// <see cref="ScriptRuntimeException"/>, so pcall, xpcall and coroutine.resume cannot catch it: the script
	/// unwinds to the host. The Script stays usable for later calls.
	/// </summary>
	public class ScriptInterruptedException : InterpreterException
	{
		internal ScriptInterruptedException(long instructions)
			: base("script interrupted by the host after {0} instructions", instructions)
		{
			Instructions = instructions;
		}

		// A call into the script while the stop is on its way out, from a C# __close function.
		internal ScriptInterruptedException(System.Exception stop)
			: base(stop, "the script is being stopped: " + stop.Message)
		{
			ScriptInterruptedException interrupt = stop as ScriptInterruptedException;
			Instructions = interrupt != null ? interrupt.Instructions : 0;
		}

		/// <summary>
		/// Gets the number of instructions the script had run in the interrupted call. The same script can have another number
		/// in another version of the library.
		/// </summary>
		public long Instructions { get; private set; }
	}
}
