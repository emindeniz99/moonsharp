using System.Collections.Generic;

namespace MoonSharp.Interpreter.Debugging
{
	/// <summary>
	/// Interface for debuggers to implement, in order to provide debugging facilities to Scripts.
	/// </summary>
	public interface IDebugger
	{
		/// <summary>
		/// Gets the debugger caps.
		/// </summary>
		DebuggerCaps GetDebuggerCaps();
		/// <summary>
		/// Sets the debug service for this debugger
		/// </summary>
		/// <param name="debugService">The debug service.</param>
		void SetDebugService(DebugService debugService);
		/// <summary>
		/// Called by the script engine  when a source code is added or changed.
		/// </summary>
		/// <param name="sourceCode">The source code object.</param>
		void SetSourceCode(SourceCode sourceCode);
		/// <summary>
		/// Called by the script engine when a chunk was loaded, and for each chunk there is when the debugger attaches.
		/// </summary>
		/// <param name="byteCode">The bytecode of that chunk. Its addresses count from 0.</param>
		void SetByteCode(string[] byteCode);
		/// <summary>
		/// Called by the script engine to check if a break has been requested: before every statement while a step is
		/// under way or a breakpoint is set, else only when a call of the host begins and every 10,000 instructions.
		/// A debugger that wants the stop at the next statement calls <see cref="DebugService.RequestPause"/>, and may
		/// then answer false here. Should return fast.
		/// </summary>
		bool IsPauseRequested();
		/// <summary>
		/// Called by the script engine when a runtime error occurs. 
		/// The debugger can return true to signal the engine that it wants to break 
		/// into the source of the error. If it does so, it should also return true 
		/// to subsequent calls to IsPauseRequested().
		/// An exception that is not an InterpreterException (a C# function threw a NullReferenceException) comes
		/// as the InnerException of <paramref name="ex"/>. After this call it goes on to the host: no pcall catches it.
		/// </summary>
		/// <param name="ex">The runtime exception.</param>
		/// <returns>True if this error should break execution.</returns>
		bool SignalRuntimeException(ScriptRuntimeException ex);
		/// <summary>
		/// Called by the script engine to get what action to do next.
		/// </summary>
		/// <param name="ip">The instruction that is next: its number in what <see cref="SetByteCode"/> got for the chunk.</param>
		/// <param name="sourceref">The source reference.</param>
		/// <returns>T</returns>
		DebuggerAction GetAction(int ip, SourceRef sourceref);
		/// <summary>
		/// Called by the script engine when a call from the host ends, with or without an error. A coroutine that
		/// yields to the host has not ended.
		/// </summary>
		void SignalExecutionEnded();
		/// <summary>
		/// Called by the script engine to update watches of a given type. Note 
		/// that this method is not called only for watches in the strictest term, 
		/// but also for the stack, etc.
		/// </summary>
		/// <param name="watchType">Type of the watch.</param>
		/// <param name="items">The items.</param>
		/// <param name="stackFrameIndex">Stack frame the watch items pertain to (presently only supports local variables).</param>
		void Update(WatchType watchType, IEnumerable<WatchItem> items, int stackFrameIndex);
		/// <summary>
		/// Called by the script engine to get which expressions are active 
		/// watches in the debugger.
		/// </summary>
		/// <returns>A list of watches</returns>
		List<DynamicExpression> GetWatchItems();
		/// <summary>
		/// Called by the script engine to refresh the breakpoint list.
		/// </summary>
		void RefreshBreakpoints(IEnumerable<SourceRef> refs);
	}
}
