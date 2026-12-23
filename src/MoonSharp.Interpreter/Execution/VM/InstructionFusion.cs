using System.Collections.Generic;

namespace MoonSharp.Interpreter.Execution.VM
{
	/// <summary>
	/// Finds common instruction sequences after a chunk is compiled or a dump is loaded, and gives the FIRST
	/// instruction of each a fused opcode (<see cref="Instruction.FusedOpCode"/>). Nothing else changes: the
	/// first instruction keeps its own opcode and fields, and the others stay where they are, so no address
	/// moves and every jump into the middle of a sequence still lands on the original instructions. When its
	/// operands are what it expects, plain numbers for most, the fused opcode does the work of the whole
	/// sequence and goes on after it; otherwise it changes nothing and the original opcode runs (string
	/// coercion, metamethods, error messages and their source locations stay those of the unfused code).
	/// While a debugger is attached only the original opcodes run. A dump holds only them, so fused opcodes
	/// can change without a new dump format.
	///
	/// A fused opcode finds its operands in fields that the original opcode leaves free, listed in OpCode.cs.
	///
	/// Ideas from Luau's JUMPIFLT/JUMPXEQK* compare-and-branch and ADDK..POWK opcodes
	/// (Bytecode.h#L214-L245), no code copied.
	/// </summary>
	internal static class InstructionFusion
	{
		// Where the operands of a fused comparison or arithmetic instruction are (NumVal3). NumVal and NumVal2
		// hold the slot of a local, or the distance from the top of the stack; without a flag for it the
		// operand is on the stack.
		internal const int LeftLocal = 1;
		internal const int RightLocal = 2;
		internal const int LeftConst = 4;    // Value, a number
		internal const int RightConst = 8;
		internal const int OtherConst = 16;  // with one of the two above: Value is no number (JEq only)
		internal const int PopShift = 5;     // the number of operands on the stack

		/// <summary>
		/// Fuses the instructions in [from, code.Count).
		/// </summary>
		internal static void Fuse(List<Instruction> code, int from)
		{
			for (int p = from; p < code.Count; p++)
			{
				if (code[p].OpCode == OpCode.Meta)
					FuseFunctionStart(code, p);
				else
					FuseBinary(code, p);
			}
		}

		static void FuseFunctionStart(List<Instruction> code, int p)
		{
			if (OpAt(code, p + 1) != OpCode.BeginFn)
				return;

			int next = p + 2;
			int parameters = 0;

			// A function that Script.LoadFunction compiled loads _ENV before Args.
			if (OpAt(code, p + 5) == OpCode.Args)
				return;

			if (OpAt(code, next) == OpCode.Args)
			{
				SymbolRef[] symbols = code[next++].SymbolList;
				parameters = symbols.Length;

				if (symbols[parameters - 1].i_Name == WellKnownSymbols.VARARGS)
					return;

				for (int k = 0; k < parameters; k++)
				{
					if (symbols[k].i_Index != k)
						return;
				}
			}

			Instruction i = code[p];
			i.FusedOpCode = OpCode.FunctionF;
			i.SymbolList = code[p + 1].SymbolList;
			i.NumVal3 = parameters;
			i.Target = code[p + 1].NumVal;
			i.Next = next;
		}

		/// <summary>
		/// A comparison that a condition consumes, or arithmetic, with the instructions that load its operands.
		/// </summary>
		static void FuseBinary(List<Instruction> code, int p)
		{
			// The operator is up to two loads away. A sequence with more loads replaces more instructions.
			int loads = 0;

			while (loads < 2 && p + loads < code.Count && (IsLocal(code[p + loads]) || code[p + loads].OpCode == OpCode.Literal))
				loads++;

			if (loads == 2 && code[p].OpCode == OpCode.Literal)
			{
				// Two constants, which the compiler folds, or a constant and a local: 5 - x, 'a' == s.
				if (code[p + 1].OpCode == OpCode.Literal)
					return;
			}

			for (; loads >= 0; loads--)
			{
				if (FuseBinary(code, p, loads))
					return;
			}
		}

		static bool FuseBinary(List<Instruction> code, int p, int loads)
		{
			int q = p + loads;

			if (q >= code.Count)
				return false;

			Instruction i = code[p];
			Instruction left = loads == 2 ? i : null;
			Instruction right = loads > 0 ? code[q - 1] : null;
			int next, target;
			OpCode op;
			bool swapped = false; // a > b is b < a

			if (OpAt(code, q) == OpCode.Swap && code[q].NumVal == 0 && code[q].NumVal2 == 1 && loads > 0)
			{
				swapped = true;
				q++;
			}

			switch (OpAt(code, q))
			{
				case OpCode.Less: op = OpCode.JLt; break;
				case OpCode.LessEq: op = OpCode.JLe; break;
				case OpCode.Eq: op = OpCode.JEq; break;
				case OpCode.Add: op = OpCode.AddF; break;
				case OpCode.Sub: op = OpCode.SubF; break;
				case OpCode.Mul: op = OpCode.MulF; break;
				case OpCode.Div: op = OpCode.DivF; break;
				case OpCode.Mod: op = OpCode.ModF; break;
				case OpCode.Power: op = OpCode.PowF; break;
				default: return false;
			}

			Instruction constant = left != null && left.OpCode == OpCode.Literal ? left
				: right != null && right.OpCode == OpCode.Literal ? right : null;
			bool isNumber = constant == null || constant.Value.Type == DataType.Number;

			if (op <= OpCode.JEq)
			{
				// Less and Eq are followed by ToBool, LessEq by CNot: they leave a boolean.
				if (!isNumber && op != OpCode.JEq)
					return false;

				next = Branch(code, q + 2, true);
				target = Branch(code, q + 2, false);

				if (next < 0 || target < 0)
					return false;
			}
			else
			{
				// Two operands on the stack are fused only to skip the store: the operation alone is one instruction.
				next = OpAt(code, q + 1) == OpCode.Scalar ? q + 2 : q + 1; // of parentheses, nothing to a number
				target = StoreAt(code, next);

				if (!isNumber || (loads == 0 && target < 0))
					return false;

				if (target >= 0)
					next += 2;
			}

			int flags = 0;
			int stack = 0;
			int rightAt = Operand(right, RightLocal, RightConst, ref flags, ref stack);
			int leftAt = Operand(left, LeftLocal, LeftConst, ref flags, ref stack);

			if (swapped)
			{
				int at = leftAt;
				leftAt = rightAt;
				rightAt = at;
				flags = ((flags & (LeftLocal | LeftConst)) << 1) | ((flags & (RightLocal | RightConst)) >> 1);
			}

			if (constant != null)
				i.Value = constant.Value;

			i.FusedOpCode = op;
			i.NumVal = leftAt;
			i.NumVal2 = rightAt;
			i.NumVal3 = flags | (isNumber ? 0 : OtherConst) | (stack << PopShift);
			i.Next = next;
			i.Target = target;
			return true;
		}

		/// <summary>
		/// The slot of an operand that <paramref name="load"/> pushes, or its distance from the top of the stack
		/// when no load does.
		/// </summary>
		static int Operand(Instruction load, int localFlag, int constFlag, ref int flags, ref int stack)
		{
			if (load == null)
				return -(++stack);

			flags |= load.OpCode == OpCode.Local ? localFlag : constFlag;
			return load.OpCode == OpCode.Local ? load.Symbol.i_Index : 0;
		}

		/// <summary>
		/// Where execution goes on when <paramref name="value"/> is on top of the stack at <paramref name="q"/> and a
		/// condition consumes it, or -1 when something else does.
		/// </summary>
		static int Branch(List<Instruction> code, int q, bool value)
		{
			while (true)
			{
				switch (OpAt(code, q))
				{
					case OpCode.Scalar: // a parenthesized expression: nothing to do for a boolean
						q++;
						break;
					case OpCode.Not:
						value = !value;
						q++;
						break;
					case OpCode.Jf:
						return value ? q + 1 : code[q].NumVal;
					default:
						return -1;
				}
			}
		}

		/// <summary>
		/// The local slot that `local = value` stores the value at the top of the stack in (StoreLcl of the
		/// top, then Pop 1, as AssignmentStatement emits a single assignment), or -1.
		/// </summary>
		static int StoreAt(List<Instruction> code, int q)
		{
			if (q + 1 < code.Count && code[q].OpCode == OpCode.StoreLcl && code[q].Symbol.Type == SymbolRefType.Local
				&& code[q].NumVal == 0 && code[q].NumVal2 == 0 && code[q + 1].OpCode == OpCode.Pop && code[q + 1].NumVal == 1)
				return code[q].Symbol.i_Index;

			return -1;
		}

		static bool IsLocal(Instruction i)
		{
			return i.OpCode == OpCode.Local && i.Symbol.Type == SymbolRefType.Local;
		}

		static OpCode OpAt(List<Instruction> code, int q)
		{
			return q < code.Count ? code[q].OpCode : OpCode.Invalid;
		}
	}
}
