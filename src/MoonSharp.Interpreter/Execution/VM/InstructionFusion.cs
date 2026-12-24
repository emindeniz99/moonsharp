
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

		// Where the operands of the other fused instructions are. A table, a key or a value without a flag is on
		// the stack.
		internal const int TableLocal = 1;
		internal const int TableUpvalue = 2;
		internal const int KeyLocal = 4;
		internal const int KeyConst = 8;     // the key itself, an integer
		internal const int ValueLocal = 16;
		internal const int ValueConst = 32;  // Value
		internal const int ToBranch = 64;    // a condition takes the result

		/// <summary>
		/// Fuses the instructions from <paramref name="from"/> on.
		/// </summary>
		internal static void Fuse(ByteCode byteCode, int from)
		{
			Instruction[] code = byteCode.GetCodeArray();
			int count = byteCode.Code.Count;

			for (int p = from; p < count; p++)
			{
				if ((p & 4095) == 4095)
					byteCode.Script.MainProcessor.CountLoadWork(1024);

				switch (code[p].OpCode)
				{
					case OpCode.Meta:
						FuseFunctionStart(code, p);
						break;
					case OpCode.Nop:
					case OpCode.Debug:
					case OpCode.Clean:
					case OpCode.Jump:
						FuseJump(code, p);
						break;
					case OpCode.StoreLcl:
						if (StoreAt(code, p) >= 0)
							Fuse(code, p, OpCode.MoveF, 0, p + 2, StoreAt(code, p));
						else if (p == from || code[p - 1].OpCode != OpCode.StoreLcl)
							FuseStores(code, p); // of a long list, the first one looks at the others
						break;
					case OpCode.MkTuple:
						if (OpAt(code, p + 1) == OpCode.Ret && code[p + 1].NumVal == 1)
							Fuse(code, p, OpCode.ReturnManyF, 0, p + 1, 0);
						break;
					case OpCode.Not:
						if (Branch(code, p, true) >= 0 && Branch(code, p, false) >= 0)
							Fuse(code, p, OpCode.TestF, ToBranch, Branch(code, p, true), Branch(code, p, false));
						break;
					case OpCode.IndexSet:
					case OpCode.IndexSetN:
					case OpCode.IndexSetL:
						if (OpAt(code, p + 1) == OpCode.Pop && code[p + 1].NumVal == 2)
							Fuse(code, p, OpCode.SetPopF, 0, p + 2, 0);
						break;
					case OpCode.ExpTuple:
						FuseForEach(code, p);
						break;
					case OpCode.Local:
					case OpCode.Literal:
						if (!FuseInitField(code, p) && !FuseTableAccess(code, p) && !FuseBinary(code, p))
							FuseLoad(code, p);
						break;
					case OpCode.Upvalue:
					case OpCode.Copy:
					case OpCode.Index:
					case OpCode.IndexN:
						FuseTableAccess(code, p);
						break;
					case OpCode.Less:
					case OpCode.LessEq:
					case OpCode.Eq:
					case OpCode.Add:
					case OpCode.Sub:
					case OpCode.Mul:
					case OpCode.Div:
					case OpCode.Mod:
					case OpCode.Mod55:
					case OpCode.Power:
						FuseBinary(code, p, 0);
						break;
				}
			}

			if (byteCode.Script.Lua55)
			{
				for (int p = from; p < count; p++)
					IntegerFirst(code[p]);
			}
		}

		// What a Lua 5.5 script compares and adds are integers more often than floats.
		static void IntegerFirst(Instruction i)
		{
			switch (i.FusedOpCode)
			{
				case OpCode.JLt: i.FusedOpCode = OpCode.JLtI; break;
				case OpCode.JLe: i.FusedOpCode = OpCode.JLeI; break;
				case OpCode.JEq:
					// Two variables are as often strings or tables; a constant says what is compared.
					if (i.Value != null && i.Value.IsInteger)
						i.FusedOpCode = OpCode.JEqI;
					break;
				case OpCode.DivF: i.FusedOpCode = OpCode.DivI; break;
				case OpCode.AddF: i.FusedOpCode = OpCode.AddI; break;
				case OpCode.SubF: i.FusedOpCode = OpCode.SubI; break;
				case OpCode.MulF: i.FusedOpCode = OpCode.MulI; break;
			}
		}

		static void Fuse(Instruction[] code, int p, OpCode op, int flags, int next, int target)
		{
			Instruction i = code[p];
			i.FusedOpCode = op;
			i.NumVal3 = flags;
			i.Next = Follow(code, next);
			i.Target = target;
		}

		/// <summary>
		/// The instruction that execution reaches from <paramref name="q"/>, past jumps and instructions that do
		/// nothing.
		/// </summary>
		static int Follow(Instruction[] code, int q)
		{
			// A loop without a body jumps to itself.
			for (int steps = 0; steps < 16; steps++)
			{
				if (OpAt(code, q) == OpCode.Jump)
					q = code[q].NumVal;
				else if (OpAt(code, q) == OpCode.Nop || OpAt(code, q) == OpCode.Debug || (OpAt(code, q) == OpCode.Clean && !ClearsLocals(code[q])))
					q++;
				else
					break;
			}

			return q;
		}

		static bool ClearsLocals(Instruction clean)
		{
			return clean.NumVal >= 0 && clean.NumVal2 >= clean.NumVal;
		}

		static void FuseJump(Instruction[] code, int p)
		{
			bool clears = code[p].OpCode == OpCode.Clean && ClearsLocals(code[p]);
			int next = Follow(code, clears ? p + 1 : p);

			if (OpAt(code, next) != OpCode.Invalid && next != p && (!clears || next != p + 1))
			{
				code[p].FusedOpCode = clears ? OpCode.CleanF : OpCode.JumpF;
				code[p].Next = next;
			}
		}

		/// <summary>
		/// Fuses instruction <paramref name="p"/> with what consumes its value at <paramref name="q"/>: a condition,
		/// an assignment to a local, or nothing that can be fused.
		/// </summary>
		static void FuseResult(Instruction[] code, int p, OpCode op, int flags, int q)
		{
			int whenTrue = Branch(code, q, true);
			int whenFalse = Branch(code, q, false);
			int store = StoreAt(code, q);

			if (whenTrue >= 0 && whenFalse >= 0)
				Fuse(code, p, op, flags | ToBranch, whenTrue, Follow(code, whenFalse));
			else
				Fuse(code, p, op, flags, store >= 0 ? q + 2 : q, store);
		}

		/// <summary>
		/// { x = v } with the load of v.
		/// </summary>
		static bool FuseInitField(Instruction[] code, int p)
		{
			if (OpAt(code, p + 2) != OpCode.TblInitN || code[p].OpCode != OpCode.Literal || code[p].Value.Type != DataType.String)
				return false;

			Instruction value = code[p + 1];
			bool isLocal = value.OpCode == OpCode.Local && IsSingleLocal(value);

			if (!isLocal && value.OpCode != OpCode.Literal)
				return false;

			Fuse(code, p, OpCode.InitFieldF, isLocal ? ValueLocal : ValueConst, p + 3, 0);
			code[p].Name = code[p].Value.String;

			if (isLocal)
				code[p].NumVal = value.Symbol.i_Index;

			return true;
		}

		/// <summary>
		/// A local or a constant with what consumes it.
		/// </summary>
		static void FuseLoad(Instruction[] code, int p)
		{
			Instruction i = code[p];
			int store = StoreAt(code, p + 1);
			OpCode next = OpAt(code, p + 1);

			if (i.OpCode == OpCode.Literal)
			{
				int branch = Branch(code, p + 1, i.Value.CastToBool());

				if (next == OpCode.Ret && code[p + 1].NumVal == 1)
					Fuse(code, p, OpCode.ReturnF, ValueConst, p + 1, 0);
				else if (store >= 0)
					Fuse(code, p, OpCode.ConstF, 0, p + 3, store);
				else if (branch >= 0)
					Fuse(code, p, OpCode.JumpF, 0, branch, 0);
			}
			else if (IsSingleLocal(i))
			{
				if (next == OpCode.Ret && code[p + 1].NumVal == 1)
					Fuse(code, p, OpCode.ReturnF, ValueLocal, p + 1, 0);
				else if (store >= 0)
					Fuse(code, p, OpCode.MoveF, TableLocal, p + 3, store);
				else if (Branch(code, p + 1, true) >= 0 && Branch(code, p + 1, false) >= 0)
					FuseResult(code, p, OpCode.TestF, TableLocal, p + 1);
				else if (next == OpCode.JtOrPop || next == OpCode.JfOrPop)
				{
					Fuse(code, p, OpCode.AndOrF, 0, p + 2, code[p + 1].NumVal);
					i.NumVal2 = next == OpCode.JtOrPop ? 1 : 0;
				}
				else
					return;

				i.NumVal = i.Symbol.i_Index;
			}
		}

		/// <summary>
		/// a, b = f() with locals: a StoreLcl of one of the results for each, and Pop.
		/// </summary>
		static void FuseStores(Instruction[] code, int p)
		{
			int q = p;

			while (OpAt(code, q) == OpCode.StoreLcl && code[q].NumVal == 0 && code[q].Symbol.Type == SymbolRefType.Local)
				q++;

			if (q > p + 1 && OpAt(code, q) == OpCode.Pop && code[q].NumVal == 1)
				Fuse(code, p, OpCode.StoreManyF, q - p, q + 1, 0);
		}

		/// <summary>
		/// The start of an iteration as ForEachLoopStatement compiles it, with one or two variables: ExpTuple, Call,
		/// a StoreLcl for each variable, Pop, Local, IterUpd and JNil.
		/// </summary>
		static void FuseForEach(Instruction[] code, int p)
		{
			int q = p + 2;

			if (OpAt(code, p + 1) != OpCode.Call || code[p + 1].Name != Processor.IteratorCallName)
				return;

			while (OpAt(code, q) == OpCode.StoreLcl)
				q++;

			int variables = q - p - 2;

			if (variables < 1 || variables > 2 || OpAt(code, q + 3) != OpCode.JNil)
				return;

			Fuse(code, p, OpCode.ForEachF, 0, q + 4, code[q + 3].NumVal);
			code[p].NumVal2 = code[p + 2].Symbol.i_Index;
			code[p].NumVal3 = variables == 2 ? code[p + 3].Symbol.i_Index : -1;
		}

		/// <summary>
		/// t.x, t[k] and o:m() with the loads of t and k, and assignments to t.x and t[k] with those of the value.
		/// </summary>
		static bool FuseTableAccess(Instruction[] code, int p)
		{
			Instruction i = code[p];
			int q = p;
			int flags = 0;
			int value = 0;

			// t.x = v and t[k] = v: v, a nil (AssignmentStatement's scratch slot), t, k, the assignment and Pop 2.
			if (IsSingleLocal(i) && IsNil(code, p + 1))
			{
				flags = ValueLocal;
				value = i.Symbol.i_Index;
				q++;
			}
			else if (i.OpCode == OpCode.Literal && IsNil(code, p + 1))
			{
				flags = ValueConst;
				q++;
			}

			bool stores = IsNil(code, q);

			if (stores)
				q++;

			int table = Table(code, ref q, ref flags);

			if (stores && table < 0)
				return false;

			OpCode op = OpAt(code, q);
			OpCode fused = OpCode.Invalid;
			int key = 0;

			if (IsFieldName(code, q))
			{
				if (stores ? op == OpCode.IndexSet || op == OpCode.IndexSetN : op == OpCode.Index || op == OpCode.IndexN)
					fused = stores ? OpCode.SetFieldF : OpCode.GetFieldF;
			}
			else if (!stores && op == OpCode.Copy && code[q].NumVal == 0 && OpAt(code, q + 1) == OpCode.IndexN && IsFieldName(code, q + 1)
				&& OpAt(code, q + 2) == OpCode.Swap)
			{
				Fuse(code, p, OpCode.SelfF, flags, q + 3, 0);
				i.Name = code[q + 1].Value.String;

				if (table >= 0)
					i.NumVal = table;

				return true;
			}
			else
			{
				if (op == OpCode.Local && IsSingleLocal(code[q]))
				{
					flags |= KeyLocal;
					key = code[q++].Symbol.i_Index;
				}

				op = OpAt(code, q);

				if (op == (stores ? OpCode.IndexSet : OpCode.Index))
				{
					DynValue constant = code[q].Value;

					if (constant == null && (flags & KeyLocal) != 0)
					{
						fused = stores ? OpCode.SetIndexF : OpCode.GetIndexF;
					}
					else if (constant != null && (flags & KeyLocal) == 0 && constant.Type == DataType.Number && constant.Number == (int)constant.Number)
					{
						fused = stores ? OpCode.SetIndexF : OpCode.GetIndexF;
						flags |= KeyConst;
						key = (int)constant.Number;
					}
				}
			}

			if (fused == OpCode.Invalid)
				return false;

			if (stores)
			{
				if (code[q].NumVal != 1 || code[q].NumVal2 != 0 || OpAt(code, q + 1) != OpCode.Pop || code[q + 1].NumVal != 2)
					return false;

				Fuse(code, p, fused, flags, q + 2, value);
				i.Next = q + 2; // the address before it is where an error of the assignment is
			}
			else
			{
				// A field or an element of a table on the stack, alone, is one instruction already.
				if (p == q && StoreAt(code, q + 1) < 0 && (Branch(code, q + 1, true) < 0 || Branch(code, q + 1, false) < 0))
					return false;

				FuseResult(code, p, fused, flags, q + 1);
			}

			if (table >= 0)
				i.NumVal = table;

			i.NumVal2 = key;

			if (fused == OpCode.GetFieldF || fused == OpCode.SetFieldF)
				i.Name = code[q].Value.String;

			return true;
		}

		/// <summary>
		/// The local slot or the upvalue that <paramref name="q"/> loads, which it then goes past; -1 for anything
		/// else.
		/// </summary>
		static int Table(Instruction[] code, ref int q, ref int flags)
		{
			OpCode op = OpAt(code, q);

			if (op == OpCode.Upvalue || (op == OpCode.Local && IsSingleLocal(code[q])))
			{
				// A local before an Index is the key, of a table on the stack.
				if (op == OpCode.Local && OpAt(code, q + 1) == OpCode.Index && code[q + 1].Value == null)
					return -1;

				flags |= op == OpCode.Local ? TableLocal : TableUpvalue;
				return code[q++].Symbol.i_Index;
			}

			return -1;
		}

		static bool IsNil(Instruction[] code, int q)
		{
			return OpAt(code, q) == OpCode.Literal && code[q].Value.Type == DataType.Nil;
		}

		static bool IsFieldName(Instruction[] code, int q)
		{
			return OpAt(code, q) != OpCode.Invalid && code[q].Value != null && code[q].Value.Type == DataType.String && code[q].OpCode != OpCode.Literal;
		}

		static void FuseFunctionStart(Instruction[] code, int p)
		{
			if (OpAt(code, p + 1) != OpCode.BeginFn)
				return;

			int next = p + 2;
			int parameters = 0;
			bool hasVarArgs = false;

			// A function that Script.LoadFunction compiled loads _ENV before Args.
			if (OpAt(code, p + 5) == OpCode.Args)
				return;

			if (OpAt(code, next) == OpCode.Args)
			{
				SymbolRef[] symbols = code[next++].SymbolList;
				parameters = symbols.Length;

				for (int k = 0; k < parameters; k++)
				{
					if (symbols[k].i_Index != k)
						return;
				}

				if (symbols[parameters - 1].i_Name == WellKnownSymbols.VARARGS)
				{
					hasVarArgs = true;
					parameters--;
				}
			}

			Instruction i = code[p];
			i.FusedOpCode = OpCode.FunctionF;
			i.SymbolList = code[p + 1].SymbolList;
			i.NumVal3 = hasVarArgs ? ~parameters : parameters;
			i.Target = code[p + 1].NumVal;
			i.Next = next;
		}

		/// <summary>
		/// A comparison that a condition consumes, or arithmetic, with the instructions that load its operands.
		/// </summary>
		static bool FuseBinary(Instruction[] code, int p)
		{
			// The operator is up to two loads away. A sequence with more loads replaces more instructions.
			int loads = 0;

			while (loads < 2 && OpAt(code, p + loads) != OpCode.Invalid && (IsLocal(code[p + loads]) || code[p + loads].OpCode == OpCode.Literal))
				loads++;

			if (loads == 2 && code[p].OpCode == OpCode.Literal)
			{
				// Two constants, which the compiler folds, or a constant and a local: 5 - x, 'a' == s.
				if (code[p + 1].OpCode == OpCode.Literal)
					return false;
			}

			for (; loads >= 0; loads--)
			{
				if (FuseBinary(code, p, loads))
					return true;
			}

			return false;
		}

		static bool FuseBinary(Instruction[] code, int p, int loads)
		{
			int q = p + loads;

			if (OpAt(code, q) == OpCode.Invalid)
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
				case OpCode.Mod55: op = OpCode.ModI; break;
				case OpCode.Power: op = OpCode.PowF; break;
				default: return false;
			}

			Instruction constant = left != null && left.OpCode == OpCode.Literal ? left
				: right != null && right.OpCode == OpCode.Literal ? right : null;
			bool isNumber = constant == null || constant.Value.Type == DataType.Number;
			// An integer (Lua 5.5) is not what the short path of the fused instruction reads: OtherConst sends it
			// to the path that knows integers.
			bool isFloat = isNumber && (constant == null || !constant.Value.IsInteger);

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

			Fuse(code, p, op, flags | (isFloat ? 0 : OtherConst) | (stack << PopShift), next, op <= OpCode.JEq ? Follow(code, target) : target);
			i.NumVal = leftAt;
			i.NumVal2 = rightAt;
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
		static int Branch(Instruction[] code, int q, bool value)
		{
			// Each part of a long chain of 'and's looks at the rest of it, and a damaged dump can go round.
			for (int steps = 0; steps < 32; steps++)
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
					case OpCode.JfOrPop: // 'and': a false value stays, and jumps to where the whole condition is consumed
					case OpCode.JtOrPop:
						if (value != (code[q].OpCode == OpCode.JtOrPop))
							return q + 1;
						q = code[q].NumVal;
						break;
					default:
						return -1;
				}
			}

			return -1;
		}

		/// <summary>
		/// The local slot that `local = value` stores the value at the top of the stack in (StoreLcl of the
		/// top, then Pop 1, as AssignmentStatement emits a single assignment), or -1.
		/// </summary>
		static int StoreAt(Instruction[] code, int q)
		{
			if (OpAt(code, q) == OpCode.StoreLcl && code[q].Symbol.Type == SymbolRefType.Local
				&& code[q].NumVal == 0 && code[q].NumVal2 == 0 && OpAt(code, q + 1) == OpCode.Pop && code[q + 1].NumVal == 1)
				return code[q].Symbol.i_Index;

			return -1;
		}

		static bool IsLocal(Instruction i)
		{
			return i.OpCode == OpCode.Local && i.Symbol.Type == SymbolRefType.Local;
		}

		/// <summary>
		/// A local that holds one value: not '...'.
		/// </summary>
		static bool IsSingleLocal(Instruction i)
		{
			return IsLocal(i) && i.Symbol.i_Name != WellKnownSymbols.VARARGS;
		}

		static OpCode OpAt(Instruction[] code, int q)
		{
			// The array can be longer than the code, and a jump that was never given its target has -1.
			return (uint)q < (uint)code.Length && code[q] != null ? code[q].OpCode : OpCode.Invalid;
		}
	}
}
