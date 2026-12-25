using System;
using System.Collections.Generic;
using MoonSharp.Interpreter.Debugging;

namespace MoonSharp.Interpreter.Execution.VM
{
	/// <summary>
	/// What a trap replaced in the stack code of a chunk.
	/// </summary>
	internal sealed class TrapSite
	{
		public OpCode Fused;
		// A line can begin here. Else it is another instruction of a function with a breakpoint, which runs its own
		// opcode meanwhile.
		public bool IsTrap;
		// The first statement of its function, where a breakpoint on the function's own line is hit.
		public bool First;
	}

	/// <summary>
	/// Breakpoints as traps in the code of a chunk, so that a script that reaches none pays nothing for them, and a
	/// function without one nothing either.
	///
	/// A breakpoint is hit where its line begins (Processor.ListenDebugger): at an instruction of the line that the frame
	/// comes to from another line, or by a jump back. Where the frame comes from is known only when it runs, so a function
	/// with a breakpoint gets a trap at each place where a line can begin, and each trap keeps the same record of the frame
	/// that a debugger which looks at every instruction keeps (Processor.TrapNote).
	///
	/// In stack code a trap is the fused opcode of its instruction (OpCode.Trap); the instruction itself stays, so a dump
	/// and everything else that reads OpCode sees no trap. In register code it is ROp.Trap at the start of each statement
	/// in RegisterProto.Run, a copy of Code that only the loop reads. Only the script's thread writes them
	/// (Processor.ApplyTraps), since the loop itself writes fused opcodes.
	/// </summary>
	internal static class BreakpointTraps
	{
		/// <summary>
		/// Takes the traps of <paramref name="chunk"/> away.
		/// </summary>
		public static void Clear(ByteCode chunk)
		{
			if (chunk.Traps == null)
				return;

			foreach (KeyValuePair<int, TrapSite> t in chunk.Traps)
				chunk.Code[t.Key].FusedOpCode = t.Value.Fused;

			chunk.Traps = null;

			foreach (RegisterProto p in chunk.Registers)
			{
				if (p != null)
				{
					p.Run = p.Code;
					p.StackOnly = false;
				}
			}
		}

		/// <summary>
		/// Sets the traps of <paramref name="chunk"/> anew from the breakpoints of its source.
		/// </summary>
		public static void Set(ByteCode chunk, bool lineBased)
		{
			Clear(chunk);

			if (!chunk.HasBreakpoint())
				return;

			chunk.Traps = new Dictionary<int, TrapSite>();

			for (int a = 0; a < chunk.Count; a++)
			{
				if (chunk.Code[a].OpCode == OpCode.Meta)
					a = Function(chunk, a, lineBased);
			}

			if (chunk.Traps.Count == 0)
				chunk.Traps = null;
		}

		static bool Jumps(OpCode op)
		{
			switch (op)
			{
				case OpCode.Jump:
				case OpCode.Jf:
				case OpCode.JNil:
				case OpCode.JFor:
				case OpCode.JtOrPop:
				case OpCode.JfOrPop:
				case OpCode.ForLoop:
				case OpCode.ForPrep:
				case OpCode.ForLoop55:
					return true;
				default:
					return false;
			}
		}

		/// <summary>
		/// The function whose Meta is at <paramref name="meta"/>; the functions in it come first. Returns its last address.
		/// </summary>
		static int Function(ByteCode chunk, int meta, bool lineBased)
		{
			CodeInstruction[] code = chunk.Code;
			int length = code[meta].NumVal;
			int end = length > 0 ? Math.Min(meta + length, chunk.Count - 1) : chunk.Count - 1;
			SourceRef header = chunk.SourceOf(meta);
			bool breakpoint = header != null && header.Breakpoint;

			// The instructions of the function itself, and those that a jump comes to.
			var own = new bool[end - meta + 1];
			var target = new bool[end - meta + 1];

			for (int a = meta; a <= end; a++)
			{
				if (a > meta && code[a].OpCode == OpCode.Meta)
				{
					a = Function(chunk, a, lineBased);
					continue;
				}

				own[a - meta] = true;
				SourceRef here = chunk.SourceOf(a);
				breakpoint |= CanStop(here, header) && here.Breakpoint;

				if (Jumps(code[a].OpCode) && code[a].NumVal >= meta && code[a].NumVal <= end)
					target[code[a].NumVal - meta] = true;
			}

			if (!breakpoint)
				return end;

			// A fused instruction runs others with it, and a jump goes on over the jumps that follow it
			// (InstructionFusion): both would pass a trap. So the function runs its instructions one by one, as it does
			// for a debugger that looks. Its Meta too: the instructions that set the frame up can be the first statement's.
			RegisterProto registers = code[meta].FusedOpCode == OpCode.RegEnter ? chunk.Registers[code[meta].NumVal3] : null;
			bool native = true;
			SourceRef current = null;
			bool first = true;

			for (int a = meta; a <= end; a++)
			{
				if (!own[a - meta])
					continue;

				var site = new TrapSite() { Fused = code[a].FusedOpCode };
				SourceRef here = chunk.SourceOf(a);

				if (CanStop(here, header))
				{
					site.IsTrap = here != current || target[a - meta];
					site.First = first;
					first = false;

					// Register code stops where it has marked a statement. A breakpoint at a place without one, as an 'else'
					// or the 'end' of an 'if', is one for stack code: the function runs there meanwhile.
					if (site.IsTrap && here.Breakpoint && here != current && registers != null && native)
						native = HasStatement(registers, chunk, here, lineBased);

					current = here;
				}

				chunk.Traps[a] = site;

				if (site.IsTrap)
					code[a].FusedOpCode = OpCode.Trap;
				else if (code[a].FusedOpCode != OpCode.RegEnter)
					code[a].FusedOpCode = code[a].OpCode;
			}

			if (registers != null)
				Registers(registers, native);

			return end;
		}

		static bool IsSame(SourceRef a, SourceRef b, bool lineBased)
		{
			return a != null && (lineBased ? a.SourceIdx == b.SourceIdx && a.FromLine == b.FromLine : a == b);
		}

		static bool HasStatement(RegisterProto p, ByteCode chunk, SourceRef here, bool lineBased)
		{
			foreach (RStatement s in p.Statements)
			{
				if (s.Pc < p.Code.Length && IsSame(chunk.SourceOf(s.Address), here, lineBased))
					return true;
			}

			return false;
		}

		/// <summary>
		/// Register code stops where a statement starts: its copy for the loop gets a trap at each.
		/// </summary>
		static void Registers(RegisterProto p, bool native)
		{
			var run = (RInstr[])p.Code.Clone();
			int[] statements = Statements(p);

			for (int pc = 0; pc < run.Length; pc++)
			{
				if (statements[pc] >= 0)
					run[pc].Op = ROp.Trap;
			}

			p.StackOnly = !native;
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
