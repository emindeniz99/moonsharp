using System.Collections.Generic;

namespace MoonSharp.Interpreter.Execution.VM
{
	// The variable a runtime error blames, as Lua 5.2 names it (ldebug.c: getobjname, luaG_typeerror). The
	// name comes from the bytecode when the error is raised, so code that raises none pays nothing.
	sealed partial class Processor
	{
		/// <summary>
		/// "attempt to index local 'x' (a nil value)" for the operand <paramref name="depth"/> values below
		/// the top of the stack when the instruction at <paramref name="address"/> runs, or null when no
		/// variable, field, method or string constant gave that value.
		/// </summary>
		private ScriptRuntimeException NamedTypeError(string operation, DataType type, int address, int depth)
		{
			string kind;
			string name = VariableName(address, depth, m_ExecutionStack.Peek().Debug_EntryPoint, out kind);

			// The operands of a + b can be constants of the function in Lua, which have no name.
			if (name == null || (kind == "constant" && operation == ArithmeticOperation && UnfusedOpCode(m_RootChunk.Code[address]) != OpCode.Neg))
				return null;

			return new ScriptRuntimeException("attempt to {0} {1} '{2}' (a {3} value)", operation, kind, name, type.ToLuaTypeString());
		}

		/// <summary>
		/// The name of the variable, field, method or string constant that gave the operand
		/// <paramref name="depth"/> values below the top of the stack when the instruction at
		/// <paramref name="address"/> runs, in the function at <paramref name="entryPoint"/>, or null.
		/// <paramref name="kind"/> is what Lua calls it: "global", "local", "method", "field", "upvalue" or
		/// "constant".
		/// </summary>
		private string VariableName(int address, int depth, int entryPoint, out string kind)
		{
			List<Instruction> code = m_RootChunk.Code;
			int p = FindProducer(address, depth, entryPoint);

			kind = null;

			if (p < 0)
				return null;

			Instruction i = code[p];
			string name;

			switch (UnfusedOpCode(i))
			{
				case OpCode.Local:
					name = i.Symbol.i_Name;

					if (name == WellKnownSymbols.VARARGS)
						return null;

					// A chunk copies its _ENV upvalue to its first local (ChunkStatement).
					kind = (name == WellKnownSymbols.ENV && i.Symbol.i_Index == 0
						&& code[entryPoint].NumVal2 == (int)OpCodeMetadataType.ChunkEntrypoint) ? "upvalue" : "local";
					break;
				case OpCode.Upvalue:
					name = i.Symbol.i_Name;
					kind = "upvalue";
					break;
				case OpCode.Literal:
					name = StringConstant(i);
					kind = "constant";
					break;
				case OpCode.Index:
				case OpCode.IndexN:
					bool constantKey = i.Value != null;
					int table = FindProducer(p, constantKey ? 0 : 1, entryPoint);
					OpCode op = table < 0 ? OpCode.Invalid : UnfusedOpCode(code[table]);

					int key = constantKey ? p : FindProducer(p, 0, entryPoint);

					// Lua names a key it knows, a string constant, and writes '?' for any other.
					name = (key >= 0 && (constantKey || code[key].OpCode == OpCode.Literal) ? StringConstant(code[key]) : null) ?? "?";

					if (code[address].OpCode == OpCode.ThisCall)
						kind = "method";
					else if ((op == OpCode.Local || op == OpCode.Upvalue) && code[table].Symbol.i_Name == WellKnownSymbols.ENV)
						kind = "global";
					else
						kind = "field";
					break;
				default:
					return null;
			}

			return name;
		}

		// Lua's MAXTAGLOOP: how many values an index operation follows through __index or __newindex.
		const int MaxIndexLoop = 100;

		/// <summary>
		/// The error of an Index or IndexSet that met a value it cannot index. Only the first value of the
		/// loop is the instruction's operand; the ones after it come from metatables and have no name.
		/// </summary>
		private ScriptRuntimeException IndexError(Instruction i, LuaValue obj, int address, int loopsLeft)
		{
			ScriptRuntimeException named = loopsLeft == MaxIndexLoop - 1
				? NamedTypeError("index", obj.Type, address, i.Value != null ? 0 : 1) : null;

			return named ?? ScriptRuntimeException.IndexType(obj.ToDynValue());
		}

		const string ArithmeticOperation = "perform arithmetic on";

		private static string StringConstant(Instruction i)
		{
			return i.Value != null && i.Value.Type == DataType.String ? i.Value.String : null;
		}

		/// <summary>
		/// The address of the instruction that pushed the value <paramref name="depth"/> values below the top
		/// of the stack when the instruction at <paramref name="address"/> runs, or -1 when that is not one
		/// instruction of the same expression: 'and' and 'or' leave the value of either operand.
		/// </summary>
		private int FindProducer(int address, int depth, int entryPoint)
		{
			List<Instruction> code = m_RootChunk.Code;
			int p = address;

			while (true)
			{
				Instruction i = code[--p];
				int pops = 0;
				int pushes = 0;

				switch (UnfusedOpCode(i))
				{
					case OpCode.Literal:
					case OpCode.Local:
					case OpCode.Upvalue:
					case OpCode.Closure:
					case OpCode.NewTable:
						pushes = 1;
						break;
					case OpCode.Not:
					case OpCode.Len:
					case OpCode.Neg:
					case OpCode.ToBool:
						pops = pushes = 1;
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
					case OpCode.CNot:
						pops = 2;
						pushes = 1;
						break;
					case OpCode.LessEq:
						pops = pushes = 2;
						break;
					case OpCode.Index:
					case OpCode.IndexN:
					case OpCode.IndexL:
						pops = i.Value != null ? 1 : 2;
						pushes = 1;
						break;
					case OpCode.IndexSet:
					case OpCode.IndexSetN:
					case OpCode.IndexSetL:
						pops = i.Value != null ? 1 : 2;
						break;
					case OpCode.Call:
					case OpCode.ThisCall:
						pops = i.NumVal + 1;
						pushes = 1;
						break;
					case OpCode.MkTuple:
						pops = i.NumVal;
						pushes = 1;
						break;
					case OpCode.TblInitN:
						pops = 2;
						break;
					case OpCode.TblInitI:
					case OpCode.JtOrPop:
					case OpCode.JfOrPop:
						pops = 1;
						break;
					case OpCode.Scalar:
					case OpCode.StoreLcl:
					case OpCode.StoreUpv:
					case OpCode.Jump:
						break;
					case OpCode.Copy:
						if (depth == 0)
						{
							depth = i.NumVal;
							continue;
						}
						pushes = 1;
						break;
					case OpCode.Swap:
						if (depth == i.NumVal)
							depth = i.NumVal2;
						else if (depth == i.NumVal2)
							depth = i.NumVal;
						continue;
					case OpCode.Ret:
						// The code of a function written inside the expression: go on before it.
						int end = p;

						while (code[p].OpCode != OpCode.Meta || p + code[p].NumVal != end)
						{
							if (--p < 0)
								return -1;
						}
						continue;
					default:
						return -1;
				}

				if (depth < pushes)
					break;

				depth += pops - pushes;
			}

			for (int j = p - 1; j > entryPoint; j--)
			{
				if ((code[j].OpCode == OpCode.JtOrPop || code[j].OpCode == OpCode.JfOrPop) && code[j].NumVal > p && code[j].NumVal <= address)
					return -1;
			}

			return p;
		}

		/// <summary>
		/// The instruction whose work a fused instruction does when it takes its unfused path.
		/// </summary>
		private static OpCode UnfusedOpCode(Instruction i)
		{
			if (i.OpCode < OpCode.JLt)
				return i.OpCode;

			switch (i.NumVal2 & InstructionFusion.ModeMask)
			{
				case InstructionFusion.RightOnStack:
					switch (i.OpCode)
					{
						case OpCode.JLt: return OpCode.Less;
						case OpCode.JLe: return OpCode.LessEq;
						case OpCode.JEq:
						case OpCode.JNe: return OpCode.Eq;
						case OpCode.JGt:
						case OpCode.JGe: return OpCode.Invalid; // a Swap whose operands the fusion overwrote
						default: return UnfusedArithmetic(i.OpCode);
					}
				case InstructionFusion.RightConst: return OpCode.Literal;
				default: return OpCode.Local;
			}
		}
	}
}
