using System;
using System.Collections.Generic;

namespace MoonSharp.Interpreter.Execution.VM
{
	/// <summary>
	/// Checks the code of a dump before any of it runs, so that it keeps what the instruction loop relies on and
	/// the compiler always keeps. A dump that does not prove it is refused; nothing is repaired.
	/// See docs/research/2026-12-24-checked-bytecode.md.
	///
	/// - Functions lie inside each other, each made by one CLOSURE of the function around it, and start as the
	///   compiler starts them (META, BEGINFN, ARGS).
	/// - Every local, upvalue, constant and jump exists in the function that uses it.
	/// - On every way to an instruction the value stack has the same depth, and never less than the instruction
	///   takes. The values that an instruction changes or reads without looking are of the kind it needs: the
	///   numbers of a numeric for, the table of a constructor, what LESSEQ leaves for CNOT, '...' for VARARGTBL.
	/// - What the loop or the fusion pass knows by a name or by the instruction beside it is where the compiler
	///   puts it: '...', the call of an iterator, TOBOOL after a comparison, TOCLOSE before ITERPREP.
	///
	/// - A function that makes a value wait to be closed closes it on every way to a return.
	///
	/// One pass over each function in the order of the addresses, and one more from each jump that goes back to
	/// code no way had reached: linear in the size of the dump. What the check needs is counted against the memory
	/// limit, bounded by a multiple of the number of instructions, and the interrupt handler is asked while it runs.
	/// </summary>
	internal sealed partial class DumpCheck
	{
		// What is known of a value on the stack.
		const byte Any = 0;      // a value or the results of a call
		const byte Num = 1;      // a number: what the instructions of a numeric for change in place
		const byte VarArgs = 2;  // '...', which names a part of the value stack
		const byte Tbl = 3;      // a table that a constructor made
		const byte LeFlag = 4;   // what LessEq leaves for CNot
		const byte Hidden = 5;   // the iterator that IterPrepLuau makes for a table, a function no script can name: only the loop calls it
		const int Kinds = 6;

		// What one shape of the stack takes in the four arrays below.
		const int ShapeBytes = 4 + 4 + 4 + 1 + 4 * Kinds;

		const int FunctionBytes = 28;

		// The interrupt handler is asked once for this many instructions.
		const int WorkUnit = 4096;

		struct Function
		{
			public int Start, End, Parent, Upvalues, Locals, VarArgs;
			public bool Closes; // has a ToClose
			public bool Registers; // has register code
		}

		readonly Processor m_Processor;
		readonly ByteCode m_ByteCode;
		readonly CodeInstruction[] m_Code;
		readonly int m_First, m_Last;
		readonly bool m_Lua55, m_Luau;

		Function[] m_Functions = new Function[4];
		int m_FunctionCount;
		readonly int[] m_FunctionOf;   // per instruction, from m_First
		readonly int[] m_State;        // per instruction: the shape of the stack before it, plus one; 0 not reached
		readonly bool[] m_Done;

		// The shapes of the stack as a tree: a shape is its parent with one more value.
		int[] m_Parent = new int[64], m_Depth = new int[64];

		// A shape further down, so that a look at a value deep in the stack takes the logarithm of its depth in steps:
		// a table constructor keeps its values on the stack, and Copy reads the table below them for each.
		int[] m_Jump = new int[64];
		byte[] m_Kind = new byte[64];
		int[] m_Child = new int[64 * Kinds];
		int m_Shapes = 1;
		readonly long m_MaxShapes;

		// Per instruction of a function that has a ToClose: the lowest key that may wait to be closed before it,
		// plus one; 0 when nothing waits.
		int[] m_Open;
		int m_OpenNow;

		// Where the pass in the order of the addresses is; behind the last address in the passes after it.
		int m_Cursor;

		// Walks down the stack are counted: a dump that makes them long is refused, not waited for.
		long m_Work;

		internal static DumpCheck Check(Processor processor, ByteCode byteCode, int first, int length, bool hasUpvalues, bool lua55, bool luau)
		{
			DumpCheck check = new DumpCheck(processor, byteCode, first, length, lua55, luau);
			check.Run(hasUpvalues);
			return check;
		}

		DumpCheck(Processor processor, ByteCode byteCode, int first, int length, bool lua55, bool luau)
		{
			// The three arrays of the check, and the first shapes.
			byteCode.Script.ChargeLoad(9L * (length + 1) + 64 * ShapeBytes + 16 * FunctionBytes);

			m_Processor = processor;
			m_ByteCode = byteCode;
			m_Code = byteCode.Code;
			m_First = first;
			m_Last = first + length;
			m_Lua55 = lua55;
			m_Luau = luau;
			m_FunctionOf = new int[length + 1];
			m_State = new int[length + 1];
			m_Done = new bool[length + 1];
			m_Work = 64L * length + 4096;

			// Code of the compiler needs fewer shapes than it has instructions (MaxShapes in the research tool).
			m_MaxShapes = 4L * length + 1024;
		}

		static Exception Bad(int address, string message)
		{
			return new ArgumentException(string.Format("{0} at instruction {1}", message, address));
		}

		Exception Bad(int address, string message, OpCode op)
		{
			return Bad(address - m_First, op.ToString().ToUpperInvariant() + ": " + message);
		}

		void Run(bool hasUpvalues)
		{
			FindFunctions();

			m_Functions[0].Upvalues = hasUpvalues ? 1 : 0;

			if (!hasUpvalues && m_Code[m_First].NumVal2 != (int)OpCodeMetadataType.FunctionEntrypoint)
				throw Bad(0, "a chunk without _ENV");

			// A function comes before the functions inside it, so its Closure instructions are read first.
			for (int f = 0; f < m_FunctionCount; f++)
			{
				if (m_Functions[f].Upvalues < 0)
					throw Bad(m_Functions[f].Start - m_First, "a function that no CLOSURE makes");

				CheckOperands(f);
				CheckFlow(f);
			}
		}

		// Counts the instructions that were looked at, so that a time limit of the host stops a long check too.
		int m_Looked;

		void Looked()
		{
			if (++m_Looked == WorkUnit)
			{
				m_Looked = 0;
				m_Processor.CheckWork(WorkUnit);
			}
		}

		// ---- functions ----

		void FindFunctions()
		{
			int current = -1;

			for (int p = m_First; p <= m_Last; p++)
			{
				while (current >= 0 && p > m_Functions[current].End)
					current = m_Functions[current].Parent;

				ref CodeInstruction i = ref m_Code[p];

				if (i.OpCode == OpCode.Meta)
				{
					// Addresses are compared as longs: the length comes from the dump.
					long end = (long)p + i.NumVal;

					if (i.NumVal < 2 || end > (current < 0 ? m_Last : m_Functions[current].End - 1))
						throw Bad(p - m_First, "META: a function that does not end in its parent");

					if (current >= 0 && i.NumVal2 != (int)OpCodeMetadataType.FunctionEntrypoint)
						throw Bad(p - m_First, "META: a chunk inside a function");

					if (current < 0 && i.NumVal2 != (int)OpCodeMetadataType.FunctionEntrypoint && i.NumVal2 != (int)OpCodeMetadataType.ChunkEntrypoint)
						throw Bad(p - m_First, "META: unknown kind");

					if (i.Slot >= 0 && (current >= 0 || m_ByteCode.Constants[i.Slot].Type != DataType.Table))
						throw Bad(p - m_First, "META: a value");

					if (m_FunctionCount == m_Functions.Length)
					{
						m_ByteCode.Script.ChargeLoad((long)m_FunctionCount * FunctionBytes);
						Array.Resize(ref m_Functions, m_FunctionCount * 2);
					}

					m_Functions[m_FunctionCount] = new Function { Start = p, End = (int)end, Parent = current, Upvalues = -1, VarArgs = -1 };
					current = m_FunctionCount++;
				}
				else if (current < 0)
				{
					throw Bad(p - m_First, "code outside a function");
				}

				m_FunctionOf[p - m_First] = current;
			}

			// The reader has compared the first instruction with the length of the dump.
			if (m_FunctionCount == 0 || m_Functions[0].End != m_Last)
				throw Bad(0, "META: the length of the dump");
		}

		int FunctionAt(int address)
		{
			// The first instruction of a function is the only one whose function starts there.
			if (address < m_First || address > m_Last)
				return -1;

			int f = m_FunctionOf[address - m_First];
			return m_Functions[f].Start == address ? f : -1;
		}

		// ---- operands: every instruction of the function, reached or not ----

		void CheckOperands(int f)
		{
			ref Function fn = ref m_Functions[f];
			int start = fn.Start;

			if (m_Code[start + 1].OpCode != OpCode.BeginFn)
				throw Bad(start + 1 - m_First, "a function without BEGINFN");

			ref CodeInstruction begin = ref m_Code[start + 1];
			SymbolRef[] names = m_ByteCode.SymbolLists[begin.Ref];

			// One slot per local the function declares; the list has their names, one for each or more.
			if (begin.NumVal < 0 || begin.NumVal > names.Length + 1)
				throw Bad(start + 1, "more locals than names", OpCode.BeginFn);

			fn.Locals = begin.NumVal;

			// A debugger reads a local through its name.
			for (int k = 0; k < names.Length; k++)
				if (names[k] == null || names[k].i_Type != SymbolRefType.Local || names[k].i_Index != k)
					throw Bad(start + 1, "a name that is no local", OpCode.BeginFn);

			// Args is where the compiler puts it: first, or after the three instructions that store _ENV. It runs
			// before anything reads '...'.
			int args = -1;

			if (m_Code[start + 2].OpCode == OpCode.Args)
				args = start + 2;
			else if (fn.End - start >= 5 && m_Code[start + 5].OpCode == OpCode.Args && m_Code[start + 2].OpCode == OpCode.Upvalue
				&& m_Code[start + 3].OpCode == OpCode.StoreLcl && m_Code[start + 4].OpCode == OpCode.Pop)
				args = start + 5;

			if (args >= 0)
			{
				SymbolRef[] parameters = m_ByteCode.SymbolLists[m_Code[args].Ref];

				// A function without parameters has no Args.
				if (parameters.Length == 0)
					throw Bad(args, "no parameter", OpCode.Args);

				for (int k = 0; k < parameters.Length; k++)
				{
					SymbolRef s = parameters[k];

					if (s == null || s.i_Type != SymbolRefType.Local || (uint)s.i_Index >= (uint)fn.Locals)
						throw Bad(args, "a parameter that is no local of the function", OpCode.Args);

				}

				// Only the last parameter takes the arguments that are left. A '...' before it (Lua 5.2 here lets
				// parameters follow it) is a parameter like any other.
				if (parameters[parameters.Length - 1].i_VarArgs)
					fn.VarArgs = parameters[parameters.Length - 1].i_Index;

				// A parameter in the slot of '...' would be read as '...'.
				for (int k = 0; k < parameters.Length - 1; k++)
					if (parameters[k].i_Index == fn.VarArgs)
						throw Bad(args, "a parameter in the place of '...'", OpCode.Args);
			}

			for (int p = start + 1; p <= fn.End; p++)
			{
				if (m_FunctionOf[p - m_First] != f)
				{
					p = InnerEnd(f, p);
					continue;
				}

				ref CodeInstruction i = ref m_Code[p];
				OpCode op = i.OpCode;
				Looked();

				switch (op)
				{
					case OpCode.BeginFn:
						if (p != start + 1)
							throw Bad(p, "inside a function", op);
						break;
					case OpCode.Args:
						if (p != args)
							throw Bad(p, "not at the start of the function", op);
						break;
					case OpCode.Local:
					case OpCode.StoreLcl:
						CheckLocal(ref fn, ref i, p, op == OpCode.StoreLcl);

						if (op == OpCode.StoreLcl && (i.NumVal < 0 || i.NumVal2 < 0))
							throw Bad(p, "a negative place", op);
						break;
					case OpCode.Upvalue:
					case OpCode.StoreUpv:
						{
							SymbolRef s = m_ByteCode.Symbols[i.Ref];

							if (s.i_Type != SymbolRefType.Upvalue || (uint)i.Slot >= (uint)fn.Upvalues)
								throw Bad(p, "an upvalue the function does not have", op);

							if (op == OpCode.StoreUpv && (i.NumVal < 0 || i.NumVal2 < 0))
								throw Bad(p, "a negative place", op);
						}
						break;
					case OpCode.ForLoop:
					case OpCode.ForLoop55:
						CheckLocal(ref fn, ref i, p, true);
						CheckJump(f, p, i.NumVal);
						CheckClean(ref fn, p, i.NumVal2, i.NumVal3);
						break;
					case OpCode.Clean:
						CheckClean(ref fn, p, i.NumVal, i.NumVal2);
						break;
					case OpCode.Jump:
					case OpCode.Jf:
					case OpCode.JNil:
					case OpCode.JFor:
					case OpCode.ForPrep:
					case OpCode.JtOrPop:
					case OpCode.JfOrPop:
						CheckJump(f, p, i.NumVal);
						break;
					case OpCode.Closure:
						{
							int inner = FunctionAt(i.NumVal);

							if (inner < 0 || m_Functions[inner].Parent != f || m_Functions[inner].Upvalues >= 0)
								throw Bad(p, "not one function of this function", op);

							SymbolRef[] upvalues = m_ByteCode.SymbolLists[i.Ref];

							foreach (SymbolRef s in upvalues)
							{
								// '...' does not outlive its function.
								bool local = s != null && s.i_Type == SymbolRefType.Local && (uint)s.i_Index < (uint)fn.Locals && s.i_Index != fn.VarArgs;
								bool upvalue = s != null && s.i_Type == SymbolRefType.Upvalue && (uint)s.i_Index < (uint)fn.Upvalues;

								if (!local && !upvalue)
									throw Bad(p, "an upvalue that is no variable of the function", op);
							}

							m_Functions[inner].Upvalues = upvalues.Length;
						}
						break;
					case OpCode.Literal:
						CheckConstant(m_ByteCode.Constants[i.Ref].Type, p);
						break;
					case OpCode.Index:
					case OpCode.IndexN:
					case OpCode.IndexL:
					case OpCode.IndexSet:
					case OpCode.IndexSetN:
					case OpCode.IndexSetL:
						if (i.Ref >= 0)
						{
							DynValue key = m_ByteCode.Fields[i.Ref].Key;
							CheckConstant(key.IsInteger ? LuaValue.IntegerType : key.Type, p);
						}

						if ((op == OpCode.IndexSet || op == OpCode.IndexSetN || op == OpCode.IndexSetL) && (i.NumVal < 0 || i.NumVal2 < 0))
							throw Bad(p, "a negative place", op);
						break;
					case OpCode.Ret:
						if (i.NumVal != 0 && i.NumVal != 1)
							throw Bad(p, "more than one value", op);

						// A call that returns to a Ret hands its results on to the caller of this function, whatever
						// the Ret says; the compiler puts a Pop between a call and a return of nothing.
						if (i.NumVal == 0 && IsCall(Op(ref fn, p - 1)))
							throw Bad(p, "returns nothing after a call", op);
						break;
					case OpCode.MkTuple:
						// The compiler makes a list of two expressions or more. The return of a list (RETURNMANYF) takes
						// one value at least for granted; without it, it would give its caller what lies above the stack.
						if (i.NumVal < 2)
							throw Bad(p, "a list of fewer than two values", op);
						break;
					case OpCode.Pop:
					case OpCode.Copy:
					case OpCode.Call:
					case OpCode.ThisCall:
					case OpCode.NewTable:
					case OpCode.Close:
						if (i.NumVal < 0)
							throw Bad(p, "a negative count", op);

						break;
					case OpCode.IterCall:
						CheckForEach(ref fn, p);
						break;
					case OpCode.Swap:
						if (i.NumVal < 0 || i.NumVal2 < 0)
							throw Bad(p, "a negative place", op);

						// The method of a call, as the fusion pass reads it.
						if (Op(ref fn, p - 2) == OpCode.Copy && m_Code[p - 2].NumVal == 0 && Op(ref fn, p - 1) == OpCode.IndexN && (i.NumVal != 0 || i.NumVal2 != 1))
							throw Bad(p, "not the one of a method call", op);
						break;
					case OpCode.Less:
					case OpCode.Eq:
						// The fusion pass reads a comparison with the instruction that makes its result a boolean.
						if (Op(ref fn, p + 1) != OpCode.ToBool)
							throw Bad(p, "without TOBOOL", op);
						break;
					case OpCode.LessEq:
						if (Op(ref fn, p + 1) != OpCode.CNot)
							throw Bad(p, "without CNOT", op);
						break;
					case OpCode.IterPrep:
					case OpCode.IterPrepLuau:
						if (i.NumVal != 1 && i.NumVal != 3)
							throw Bad(p, "neither one value nor three", op);

						if (op == OpCode.IterPrepLuau && !m_Luau)
							throw Bad(p, "not an instruction of this format", op);

						// It names what it leaves to be closed with the instruction before it.
						if (m_Lua55 && i.NumVal == 1 && (Op(ref fn, p - 1) != OpCode.ToClose || m_Code[p - 1].NumVal2 != -1))
							throw Bad(p, "without TOCLOSE", op);
						break;
					case OpCode.ToClose:
						// The key is twice a slot, or one more.
						if (i.NumVal < 0 || i.NumVal > 2L * fn.Locals + 1 || i.NumVal2 < -2 || i.NumVal2 >= fn.Locals || (i.NumVal2 >= 0 && i.NumVal2 == fn.VarArgs))
							throw Bad(p, "not a local of the function", op);

						fn.Closes = true;

						if (!m_Lua55)
							throw Bad(p, "not an instruction of this format", op);

						// The values of a generic for: a call that returns to this instruction runs the next one with it.
						if (i.NumVal2 == -1 && Op(ref fn, p + 1) != OpCode.IterPrep && Op(ref fn, p + 1) != OpCode.IterPrepLuau)
							throw Bad(p, "without ITERPREP", op);
						break;
					case OpCode.VarArgTbl:
						if (i.NumVal != 0 && i.NumVal != 1)
							throw Bad(p, "unknown kind", op);

						if (!m_Lua55)
							throw Bad(p, "not an instruction of this format", op);
						break;
					case OpCode.ToStr:
						if (i.NumVal < 0)
							throw Bad(p, "a negative count", op);

						if (!m_Luau)
							throw Bad(p, "not an instruction of this format", op);
						break;
					case OpCode.FloorDiv:
						if (!m_Luau)
							throw Bad(p, "not an instruction of this format", op);
						break;
					case OpCode.Mod55:
					case OpCode.IDiv:
					case OpCode.BAnd:
					case OpCode.BOr:
					case OpCode.BXor:
					case OpCode.Shl:
					case OpCode.Shr:
					case OpCode.BNot:
					case OpCode.GlobalDef:
						if (!m_Lua55)
							throw Bad(p, "not an instruction of this format", op);
						break;
					case OpCode.Nop:
					case OpCode.Debug:
					case OpCode.TblInitN:
					case OpCode.TblInitI:
					case OpCode.Concat:
					case OpCode.Add:
					case OpCode.Sub:
					case OpCode.Mul:
					case OpCode.Div:
					case OpCode.Mod:
					case OpCode.Not:
					case OpCode.Len:
					case OpCode.Neg:
					case OpCode.Power:
					case OpCode.CNot:
					case OpCode.Scalar:
					case OpCode.ToNum:
					case OpCode.ToBool:
					case OpCode.IterUpd:
						break;
					default:
						// Meta inside a function, the fused ones and Invalid.
						throw Bad(p, "not an instruction of a dump", op);
				}

				// The numeric for of each language version has its own instructions.
				if (m_Lua55 ? (op == OpCode.JFor || op == OpCode.ForLoop) : (op == OpCode.ForPrep || op == OpCode.ForLoop55))
					throw Bad(p, "not an instruction of this format", op);
			}
		}

		// A constant is what a script can write. The table of a dump is the environment it is loaded with, and
		// belongs to META.
		void CheckConstant(DataType type, int p)
		{
			switch (type)
			{
				case DataType.Nil:
				case DataType.Boolean:
				case DataType.Number:
				case DataType.String:
					return;
				default:
					if (type != LuaValue.IntegerType || !m_Lua55)
						throw Bad(p, "a constant that no script writes", m_Code[p].OpCode);

					return;
			}
		}

		void Opens(int key)
		{
			m_OpenNow = m_OpenNow == 0 ? key + 1 : Math.Min(m_OpenNow, key + 1);
		}

		static bool IsCall(OpCode op)
		{
			return op == OpCode.Call || op == OpCode.ThisCall || op == OpCode.IterCall;
		}

		// The instruction at p when it is one of the function's own, behind BeginFn.
		OpCode Op(ref Function fn, int p)
		{
			return p > fn.Start + 1 && p <= fn.End ? m_Code[p].OpCode : OpCode.Invalid;
		}

		// The call of an iterator has its own instruction, and the fusion pass and the short way to next read the
		// instructions around it as the compiler writes them: three copies, the call, a store for each variable, and the test of the first one.
		void CheckForEach(ref Function fn, int call)
		{
			bool ok = m_Code[call].NumVal == 2;

			for (int k = 1; k <= 3; k++)
				ok &= Op(ref fn, call - k) == OpCode.Copy && m_Code[call - k].NumVal == 2;

			int q = call + 1;

			while (ok && Op(ref fn, q) == OpCode.StoreLcl && m_Code[q].NumVal == 0 && m_Code[q].NumVal2 == q - call - 1)
				q++;

			ok = ok && q > call + 1
				&& Op(ref fn, q) == OpCode.Pop && m_Code[q].NumVal == 1
				&& Op(ref fn, q + 1) == OpCode.Local && m_Code[q + 1].Slot == m_Code[call + 1].Slot
				&& Op(ref fn, q + 2) == OpCode.IterUpd
				&& Op(ref fn, q + 3) == OpCode.JNil;

			if (!ok)
				throw Bad(call, "the call of an iterator outside its loop", OpCode.IterCall);
		}

		// The last instruction of the function directly inside f that holds p.
		int InnerEnd(int f, int p)
		{
			int inner = m_FunctionOf[p - m_First];

			while (m_Functions[inner].Parent != f)
				inner = m_Functions[inner].Parent;

			return m_Functions[inner].End;
		}

		void CheckLocal(ref Function fn, ref CodeInstruction i, int p, bool stores)
		{
			SymbolRef s = m_ByteCode.Symbols[i.Ref];

			if (s.i_Type != SymbolRefType.Local || (uint)i.Slot >= (uint)fn.Locals)
				throw Bad(p, "a local the function does not have", i.OpCode);

			if (stores && i.Slot == fn.VarArgs)
				throw Bad(p, "a store into '...'", i.OpCode);

			// The fusion pass takes a local without the mark of '...' for one value.
			if (i.Slot == fn.VarArgs && !s.i_VarArgs)
				throw Bad(p, "'...' without its mark", i.OpCode);
		}

		// The locals that an instruction ends: none when the range ends before it starts. Clean looks at the range
		// itself, the instructions of a numeric for do not.
		void CheckClean(ref Function fn, int p, int from, int to)
		{
			bool none = to < from;

			if (none && from >= 0 && from <= fn.Locals)
				return;

			if (none ? m_Code[p].OpCode != OpCode.Clean : from < 0 || to >= fn.Locals || (fn.VarArgs >= from && fn.VarArgs <= to))
				throw Bad(p, "locals the function does not have", m_Code[p].OpCode);
		}

		void CheckJump(int f, int p, int target)
		{
			if (target <= m_Functions[f].Start + 1 || target > m_Functions[f].End || m_FunctionOf[target - m_First] != f)
				throw Bad(p, "a jump out of the function", m_Code[p].OpCode);
		}

		// ---- the value stack ----

		int Push(int shape, byte kind)
		{
			int child = m_Child[shape * Kinds + kind];

			if (child != 0)
				return child;

			if (m_Shapes >= m_MaxShapes)
				throw Bad(m_Cursor == int.MaxValue ? 0 : m_Cursor - m_First, "the dump takes too much to check");

			if (m_Shapes == m_Parent.Length)
			{
				m_ByteCode.Script.ChargeLoad((long)m_Shapes * ShapeBytes);
				Array.Resize(ref m_Parent, m_Shapes * 2);
				Array.Resize(ref m_Depth, m_Shapes * 2);
				Array.Resize(ref m_Jump, m_Shapes * 2);
				Array.Resize(ref m_Kind, m_Shapes * 2);
				Array.Resize(ref m_Child, m_Shapes * 2 * Kinds);
			}

			m_Parent[m_Shapes] = shape;
			m_Depth[m_Shapes] = m_Depth[shape] + 1;

			// Two jumps of the same length below make one of both lengths and one more.
			int jump = m_Jump[shape];
			m_Jump[m_Shapes] = m_Depth[shape] - m_Depth[jump] == m_Depth[jump] - m_Depth[m_Jump[jump]] ? m_Jump[jump] : shape;
			m_Kind[m_Shapes] = kind;
			m_Child[shape * Kinds + kind] = m_Shapes;
			return m_Shapes++;
		}

		// The shape below the n topmost values, which the instruction takes. Only the loop takes its hidden iterator.
		int Below(int shape, int n, int p, bool takesHidden = false)
		{
			if (n < 0 || n > m_Depth[shape])
				throw Bad(p, "takes more values than the stack has", m_Code[p].OpCode);

			if ((m_Work -= n) < 0)
				throw Bad(p - m_First, "the dump takes too long to check");

			while (n-- > 0)
			{
				if (m_Kind[shape] == Hidden && !takesHidden)
					throw Bad(p, "takes the iterator of a loop", m_Code[p].OpCode);

				shape = m_Parent[shape];
			}

			return shape;
		}

		// The same for a look at what is below: nothing is taken.
		int Under(int shape, int n, int p)
		{
			if (n < 0 || n > m_Depth[shape])
				throw Bad(p, "takes more values than the stack has", m_Code[p].OpCode);

			int depth = m_Depth[shape] - n;

			while (m_Depth[shape] > depth)
			{
				if (--m_Work < 0)
					throw Bad(p - m_First, "the dump takes too long to check");

				shape = m_Depth[m_Jump[shape]] >= depth ? m_Jump[shape] : m_Parent[shape];
			}

			return shape;
		}

		// The kind of the value n places below the top.
		byte KindAt(int shape, int n, int p)
		{
			if (n < 0 || n >= m_Depth[shape])
				throw Bad(p, "takes more values than the stack has", m_Code[p].OpCode);

			return m_Kind[Under(shape, n, p)];
		}

		// The same for a value that the instruction copies to where a script can read it.
		void RequireOpen(int shape, int n, int p)
		{
			if (KindAt(shape, n, p) == Hidden)
				throw Bad(p, "takes the iterator of a loop", m_Code[p].OpCode);
		}

		int RequireDepth(int shape, int n, int p)
		{
			if (n < 0 || n > m_Depth[shape])
				throw Bad(p, "takes more values than the stack has", m_Code[p].OpCode);

			return shape;
		}

		// The shape that both ways to an instruction arrive with, or -1 when they cannot meet.
		int Meet(int a, int b)
		{
			if (a == b)
				return a;

			if (m_Depth[a] != m_Depth[b])
				return -1;

			// Iterative: the depth comes from the dump.
			int depth = 0;
			int x = a, y = b;

			while (x != y)
			{
				x = m_Parent[x];
				y = m_Parent[y];
				depth++;
			}

			if ((m_Work -= 2 * depth) < 0)
				return -1;

			byte[] kinds = new byte[depth];
			int common = x;
			x = a;
			y = b;

			for (int k = depth - 1; k >= 0; k--)
			{
				byte kx = m_Kind[x], ky = m_Kind[y];

				if (kx == ky)
					kinds[k] = kx;
				else if (kx == LeFlag || ky == LeFlag || kx == Hidden || ky == Hidden)
					return -1;
				else
					kinds[k] = Any;

				x = m_Parent[x];
				y = m_Parent[y];
			}

			for (int k = 0; k < depth; k++)
				common = Push(common, kinds[k]);

			return common;
		}

		// A way of the function f arrives at an instruction with a shape.
		void Flow(int f, int from, int target, int shape, List<int> pending)
		{
			ref Function fn = ref m_Functions[f];

			if (target > fn.End || m_FunctionOf[target - m_First] != f)
				throw Bad(from, "runs into another function", m_Code[from].OpCode);

			// Args runs once, where the function starts.
			if (m_Code[target].OpCode == OpCode.Args && from != target - 1)
				throw Bad(from, "a jump to the start of the function", m_Code[from].OpCode);

			int at = target - m_First;
			int known = m_State[at] - 1;

			// Of two ways, the one that has more waiting counts: a break arrives with what its block has not closed.
			if (fn.Closes && m_OpenNow != 0 && (known < 0 || m_Open[at] == 0 || m_OpenNow < m_Open[at]))
			{
				m_Open[at] = m_OpenNow;

				// Looked at already with less: once more from there.
				if (m_Done[at])
				{
					m_Done[at] = false;
					pending.Add(target);
				}
			}

			if (known < 0)
			{
				m_State[at] = shape + 1;

				// Not ahead of the pass in the order of the addresses: looked at when that pass is through.
				if (target <= m_Cursor)
					pending.Add(target);

				return;
			}

			int met = Meet(known, shape);

			if (met < 0 || (m_Done[at] && met != known))
				throw Bad(from, "the stack differs from the one of another way to instruction " + at, m_Code[from].OpCode);

			m_State[at] = met + 1;
		}

		void CheckFlow(int f)
		{
			int start = m_Functions[f].Start;
			int end = m_Functions[f].End;
			List<int> pending = new List<int>();

			if (m_Functions[f].Closes && m_Open == null)
			{
				m_ByteCode.Script.ChargeLoad(4L * m_State.Length);
				m_Open = new int[m_State.Length];
			}

			// Meta and BeginFn: the locals are below the values this pass counts.
			m_State[start + 2 - m_First] = 1;
			Run(f, start + 2, end, pending, true);
			m_Cursor = int.MaxValue;

			while (pending.Count > 0)
			{
				int p = pending[pending.Count - 1];
				pending.RemoveAt(pending.Count - 1);
				Run(f, p, end, pending, false);
			}

			// Whatever a way leads to has been looked at: the check itself, checked.
			for (int p = start + 2; p <= end; p++)
			{
				// The functions inside this one have their own turn: each instruction is looked at once here.
				if (m_FunctionOf[p - m_First] != f)
					p = InnerEnd(f, p);
				else if (m_State[p - m_First] != 0 && !m_Done[p - m_First])
					throw Bad(p - m_First, "an instruction that was not checked");
			}
		}

		// From p on in the order of the addresses. The first pass goes on behind an instruction that ends a way, to
		// the next one that another way has reached; a later one stops there.
		void Run(int f, int p, int end, List<int> pending, bool first)
		{
			for (; p <= end; p++)
			{
				int at = p - m_First;

				if (first)
					m_Cursor = p;

				if (m_FunctionOf[at] != f)
				{
					if (!first)
						return;

					// a function inside this one: no way leads into it
					p = InnerEnd(f, p);
					continue;
				}

				if (m_State[at] == 0 || m_Done[at])
				{
					if (!first)
						return;

					continue;
				}

				m_Done[at] = true;
				Looked();

				if (--m_Work < 0)
					throw Bad(at, "the dump takes too long to check");

				if (!Step(f, p, m_State[at] - 1, pending))
					continue;

				if (p == end)
					throw Bad(p, "the function does not end here", m_Code[p].OpCode);
			}
		}

		// One instruction: what it takes and leaves. False when the next instruction does not follow it.
		// '...' and the results of a call are one value here, as they are one slot of the stack: every
		// instruction that takes a value takes them as the compiler lets it.
		bool Step(int f, int p, int s, List<int> pending)
		{
			ref CodeInstruction i = ref m_Code[p];
			ref Function fn = ref m_Functions[f];
			OpCode op = i.OpCode;

			if (fn.Closes)
				m_OpenNow = m_Open[p - m_First];

			switch (op)
			{
				case OpCode.Nop:
				case OpCode.Debug:
				case OpCode.Clean:
				case OpCode.Args:
					break;
				case OpCode.Close:
					// It closes what this function has waiting from its key up: all of it when nothing lower waits.
					if (m_OpenNow != 0 && i.NumVal < m_OpenNow)
						m_OpenNow = 0;
					break;
				case OpCode.Pop:
					s = Below(s, i.NumVal, p, true);
					break;
				case OpCode.Copy:
					s = Push(s, KindAt(s, i.NumVal, p));
					break;
				case OpCode.Swap:
					s = Swap(s, i.NumVal, i.NumVal2, p);
					break;
				case OpCode.Literal:
					{
						DataType type = m_ByteCode.Constants[i.Ref].Type;
						s = Push(s, type == DataType.Number || type == LuaValue.IntegerType ? Num : Any);
					}
					break;
				case OpCode.Closure:
				case OpCode.Upvalue:
					s = Push(s, Any);
					break;
				case OpCode.NewTable:
					s = Push(s, Tbl);
					break;
				case OpCode.Local:
					s = Push(s, i.Slot == fn.VarArgs ? VarArgs : Any);
					break;
				case OpCode.StoreLcl:
				case OpCode.StoreUpv:
					// The value stays; of several values it is the NumVal2-th.
					RequireOpen(s, i.NumVal, p);
					break;
				case OpCode.TblInitN:
					s = Below(s, 2, p);
					RequireTable(s, p);
					break;
				case OpCode.TblInitI:
					s = Below(s, 1, p);
					RequireTable(s, p);
					break;
				case OpCode.Index:
				case OpCode.IndexN:
				case OpCode.IndexL:
					s = Push(Below(s, i.Ref >= 0 ? 1 : 2, p), Any);
					break;
				case OpCode.IndexSet:
				case OpCode.IndexSetN:
				case OpCode.IndexSetL:
					{
						// the values, the table and the key: the value stays, the table and the key go
						int taken = i.Ref >= 0 ? 1 : 2;

						if (i.NumVal >= m_Depth[s])
							throw Bad(p, "takes more values than the stack has", op);

						RequireOpen(s, i.NumVal + taken, p);
						s = Below(s, taken, p);
					}
					break;
				case OpCode.Call:
				case OpCode.ThisCall:
					// the arguments and the function
					s = Push(Below(Below(s, i.NumVal, p), 1, p), Any);
					break;
				case OpCode.IterCall:
					s = Push(Below(Below(s, i.NumVal, p), 1, p, true), Any);
					break;
				case OpCode.Ret:
					RequireDepth(s, i.NumVal, p);

					if (i.NumVal == 1)
						RequireOpen(s, 0, p);

					// A frame that ends takes nothing from the values that wait: its caller could not close its own.
					if (fn.Closes && m_OpenNow != 0)
						throw Bad(p, "a value still waits to be closed", op);

					return false;
				case OpCode.Jump:
					Flow(f, p, i.NumVal, s, pending);
					return false;
				case OpCode.Jf:
				case OpCode.JNil:
					s = Below(s, 1, p);
					Flow(f, p, i.NumVal, s, pending);
					break;
				case OpCode.JtOrPop:
				case OpCode.JfOrPop:
					// The value stays where the jump goes: 'a or b' can be the result of the script.
					RequireOpen(s, 0, p);
					Flow(f, p, i.NumVal, s, pending);
					s = Below(s, 1, p);
					break;
				case OpCode.JFor:
				case OpCode.ForLoop:
				case OpCode.ForLoop55:
					RequireNumbers(s, 3, p);
					Flow(f, p, i.NumVal, s, pending);
					break;
				case OpCode.ForPrep:
					{
						// The loop that does not run leaves the three values as they were.
						int below = Below(s, 3, p);
						Flow(f, p, i.NumVal, s, pending);
						s = Push(Push(Push(below, Num), Num), Num);
					}
					break;
				case OpCode.Concat:
				case OpCode.Less:
				case OpCode.Eq:
				case OpCode.Add:
				case OpCode.Sub:
				case OpCode.Mul:
				case OpCode.Div:
				case OpCode.Mod:
				case OpCode.Power:
				case OpCode.FloorDiv:
				case OpCode.Mod55:
				case OpCode.IDiv:
				case OpCode.BAnd:
				case OpCode.BOr:
				case OpCode.BXor:
				case OpCode.Shl:
				case OpCode.Shr:
					s = Push(Below(s, 2, p), Any);
					break;
				case OpCode.LessEq:
					s = Push(Push(Below(s, 2, p), LeFlag), Any);
					break;
				case OpCode.CNot:
					// Only LessEq leaves its mark, and CNot is the instruction after it: no other one meets the mark.
					s = Below(s, 1, p);

					if (m_Depth[s] == 0 || m_Kind[s] != LeFlag)
						throw Bad(p, "not after LESSEQ", op);

					s = Push(m_Parent[s], Any);
					break;
				case OpCode.Not:
				case OpCode.Len:
				case OpCode.Neg:
				case OpCode.BNot:
				case OpCode.ToBool:
				case OpCode.Scalar:
					s = Push(Below(s, 1, p), Any);
					break;
				case OpCode.ToNum:
					s = Push(Below(s, 1, p), Num);
					break;
				case OpCode.MkTuple:
					s = Push(Below(s, i.NumVal, p), Any);
					break;
				case OpCode.ToStr:
					s = Push(Below(s, i.NumVal == 0 ? 1 : i.NumVal, p), Any);
					break;
				case OpCode.IterPrep:
				case OpCode.IterPrepLuau:
					// one value that can stand for several, or three
					s = Push(Push(Push(Below(s, i.NumVal, p), op == OpCode.IterPrepLuau ? Hidden : Any), Any), Any);

					// It makes what __iter gave wait under the key of the ToClose before it, also after a jump to it.
					if (Op(ref fn, p - 1) == OpCode.ToClose)
						Opens(m_Code[p - 1].NumVal);
					break;
				case OpCode.IterUpd:
					// f, s, var and the new value of var
					s = Push(Push(Below(s, 2, p), Any), Any);
					break;
				case OpCode.ToClose:
					if (i.NumVal2 == -2)
						s = Below(s, 1, p);
					else if (i.NumVal2 == -1)
						RequireDepth(s, 1, p);

					Opens(i.NumVal);
					break;
				case OpCode.VarArgTbl:
					if (i.NumVal != 0)
					{
						// It reads where '...' is from the value itself.
						if (m_Depth[s] == 0 || m_Kind[s] != VarArgs)
							throw Bad(p, "not '...'", op);

						s = Push(m_Parent[s], Any);
					}
					else
					{
						s = Push(Below(s, 1, p), Any);
					}
					break;
				case OpCode.GlobalDef:
					s = Below(s, 1, p);
					break;
				default:
					throw Bad(p, "not an instruction of a dump", op);
			}

			if (p < fn.End)
				Flow(f, p, p + 1, s, pending);

			return true;
		}

		void RequireTable(int s, int p)
		{
			if (m_Depth[s] == 0 || m_Kind[s] != Tbl)
				throw Bad(p, "no table of a constructor below", m_Code[p].OpCode);
		}

		// The n topmost values are numbers: what the instructions of a numeric for change where they are.
		void RequireNumbers(int s, int n, int p)
		{
			RequireDepth(s, n, p);

			for (int k = 0; k < n; k++, s = m_Parent[s])
				if (m_Kind[s] != Num)
					throw Bad(p, "a value that is no number", m_Code[p].OpCode);
		}

		int Swap(int s, int a, int b, int p)
		{
			int deepest = Math.Max(a, b);

			if (deepest >= m_Depth[s])
				throw Bad(p, "takes more values than the stack has", OpCode.Swap);

			int below = Under(s, deepest + 1, p);

			if ((m_Work -= deepest + 1) < 0)
				throw Bad(p - m_First, "the dump takes too long to check");

			byte[] kinds = new byte[deepest + 1];
			int x = s;

			// kinds[k] is the value k places below the top
			for (int k = 0; k <= deepest; k++, x = m_Parent[x])
				kinds[k] = m_Kind[x];

			byte t = kinds[a];
			kinds[a] = kinds[b];
			kinds[b] = t;

			for (int k = deepest; k >= 0; k--)
				below = Push(below, kinds[k]);

			return below;
		}
	}
}
