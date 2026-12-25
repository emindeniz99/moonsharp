using System;
using System.Collections.Generic;
using System.Text;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.Debugging
{
	/// <summary>
	/// Class providing services specific to debugger implementations.
	/// </summary>
	/// <seealso cref="MoonSharp.Interpreter.IScriptPrivateResource" />
	public sealed class DebugService : IScriptPrivateResource
	{
		Processor m_Processor;

		internal DebugService(Script script, Processor processor)
		{
			OwnerScript = script;
			m_Processor = processor;
		}

		/// <summary>
		/// Gets the script owning this resource.
		/// </summary>
		/// <value>
		/// The script owning this resource.
		/// </value>
		public Script OwnerScript { get; private set;  }

		/// <summary>
		/// Resets the break points for a given file. Supports only line-based breakpoints.
		/// </summary>
		/// <param name="src">The source.</param>
		/// <param name="breakpointLines">The breakpoint lines, each associated an optional breakpoint condition.</param>
		/// <returns>The lines for which breakpoints have been set</returns>
		public Dictionary<int, DynamicExpression> ResetBreakPoints(SourceCode src, Dictionary<int, DynamicExpression> breakpointLines)
		{
			return m_Processor.ResetBreakPoints(src, breakpointLines);
		}

		/// <summary>
		/// Asks the script to stop in the debugger at its next statement, as when <see cref="IDebugger.IsPauseRequested"/>
		/// answers true. Any thread may call it. A script that runs sees it at once, or within 10,000 instructions when
		/// the call comes from another thread in the same moment as an instruction; when no script runs, the next call
		/// of the host stops at its first statement. Nothing happens after the debugger was detached.
		/// </summary>
		public void RequestPause()
		{
			m_Processor.RequestDebuggerPause();
		}

		/// <summary>
		/// The lines of a file that can have a breakpoint, in order.
		/// </summary>
		public List<int> GetBreakpointLines(SourceCode src)
		{
			var lines = new List<int>();

			foreach (SourceRef place in src.Refs)
			{
				int at = place.CannotBreakpoint ? 0 : lines.BinarySearch(place.FromLine);

				if (at < 0)
					lines.Insert(~at, place.FromLine);
			}

			return lines;
		}

		/// <summary>
		/// Decides whether the script stops at a breakpoint that it has reached, in place of the breakpoint's condition.
		/// Called on the script's thread, also when a step ends at the same statement. It must not throw.
		/// </summary>
		public Func<SourceRef, bool> BreakpointFilter { get; set; }

		/// <summary>
		/// The locals of a frame. The value of one that is out of scope is null. Several can have the same name: the last
		/// one that has a value is the one the code sees. Call this only while the script is stopped, as all methods below.
		/// </summary>
		/// <param name="frameIndex">The <see cref="WatchItem.FrameIndex"/> of the frame in the call stack.</param>
		public List<WatchItem> GetLocals(int frameIndex)
		{
			return m_Processor.Debugger_Running.Debugger_RefreshLocals(frameIndex);
		}

		/// <summary>
		/// The upvalues of the function of a frame.
		/// </summary>
		public List<WatchItem> GetUpvalues(int frameIndex)
		{
			return m_Processor.Debugger_Running.Debugger_RefreshClosure(frameIndex);
		}

		/// <summary>
		/// Assigns a local or an upvalue of a frame.
		/// </summary>
		/// <param name="variable">The <see cref="WatchItem.LValue"/> of an item of GetLocals or GetUpvalues.</param>
		public void SetVariable(SymbolRef variable, DynValue value, int frameIndex)
		{
			m_Processor.Debugger_Running.AssignGenericSymbol(variable, value, frameIndex);
		}

		/// <summary>
		/// True when a pcall, an xpcall or a coroutine.resume catches an error that is raised here.
		/// </summary>
		public bool IsErrorCaught()
		{
			return m_Processor.Debugger_IsErrorCaught();
		}
	}
}
