using System;
using System.Collections.Generic;
using MoonSharp.Interpreter.Debugging;

namespace MoonSharp.Interpreter.Execution.VM
{
	/// <summary>
	/// Breakpoints as traps in the code of a chunk, so that a script that reaches none pays nothing for them, and a
	/// function without one nothing either.
	///
	/// A breakpoint is hit where its line begins (Processor.ListenDebugger): at an instruction of the line that the frame
	/// comes to from another line, or by a jump back. Where the frame comes from is known only when it runs, so a function
	/// with a breakpoint gets a trap at each place where a line can begin, and each trap keeps the same record of the frame
	/// that a debugger which looks at every instruction keeps (Processor.TrapNote).
	///
	/// A trap is ROp.Trap at the start of each statement in RegisterProto.Run, a copy of Code that only the loop reads. Only the script's
	/// thread writes them (Processor.ApplyTraps).
	/// </summary>
	internal static class BreakpointTraps
	{
		/// <summary>
		/// Takes the traps of <paramref name="chunk"/> away.
		/// </summary>
		public static void Clear(ByteCode chunk)
		{
			foreach (RegisterProto p in chunk.Registers)
				p.Run = p.Code;
		}

		/// <summary>
		/// Sets the traps of <paramref name="chunk"/> anew from the breakpoints of its source.
		/// </summary>
		public static void Set(ByteCode chunk)
		{
			Clear(chunk);

			if (!chunk.HasBreakpoint())
				return;

			foreach (RegisterProto p in chunk.Registers)
				if (HasBreakpoint(chunk, p))
					SetTraps(p);
		}

		static bool HasBreakpoint(ByteCode chunk, RegisterProto p)
		{
			SourceRef header = p.IsChunk ? null : chunk.SourceAt(p.FirstSource);

			if (header != null && header.Breakpoint)
				return true;

			foreach (RStatement s in p.Statements)
			{
				SourceRef here = chunk.SourceAt(s.Source);

				if (CanStop(here, header) && here.Breakpoint)
					return true;
			}

			return false;
		}

		/// <summary>
		/// A function stops where a statement starts: its copy for the loop gets a trap at each.
		/// </summary>
		static void SetTraps(RegisterProto p)
		{
			var run = (RInstr[])p.Code.Clone();
			int[] statements = Statements(p);

			for (int pc = 0; pc < run.Length; pc++)
			{
				if (statements[pc] >= 0)
					run[pc].Op = ROp.Trap;
			}

			p.Run = run;
		}

		/// <summary>
		/// <see cref="RegisterProto.StatementAt"/>, made at the first call.
		/// </summary>
		public static int[] Statements(RegisterProto p)
		{
			if (p.StatementAt != null)
				return p.StatementAt;

			var at = new int[p.Code.Length];

			for (int k = 0; k < at.Length; k++)
				at[k] = -1;

			p.FirstStatement = -1;

			for (int k = 0; k < p.Statements.Length; k++)
			{
				int pc = p.Statements[k].Pc;

				if (pc >= at.Length)
					continue;

				if (p.FirstStatement < 0)
					p.FirstStatement = pc;

				if (at[pc] < 0)
					at[pc] = k;
			}

			return p.StatementAt = at;
		}

		static bool CanStop(SourceRef here, SourceRef header)
		{
			return here != null && !here.CannotBreakpoint && here != header;
		}
	}
}
