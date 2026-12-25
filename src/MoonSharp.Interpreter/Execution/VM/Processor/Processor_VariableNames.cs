using System;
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
		private ScriptRuntimeException NamedTypeError(string operation, DataType type, int address, int depth, string typeName = null)
		{
			string kind, name, of;
			bool negation;
			Closure function = (uint)address < ByteCode.RegisterReturns ? RegisterFunction() : null;

			// Register code names an operand by its register, as Lua does; stack code by the instruction that pushed it.
			if (function != null)
			{
				name = RegisterOperandName(function, depth, out kind, out negation, out of);
			}
			else
			{
				name = VariableName(m_RunningChunk, address, depth, m_ExecutionStack.Peek().Debug_EntryPoint, out kind, out of);
				negation = m_RunningChunk.Code[address].OpCode == OpCode.Neg;
			}

			// The operands of a + b can be constants of the function in Lua, which have no name.
			if (name == null || (kind == "constant" && operation == ArithmeticOperation && !negation))
				return null;

			typeName = typeName ?? type.ToLuaTypeString();

			// Lua 5.4 put the type first. Joined: string.Format took a sixth of an error that a pcall catches.
			string message = m_Lua55 ? "attempt to " + operation + " a " + typeName + " value (" + kind + " '" + name + "')"
				: "attempt to " + operation + " " + kind + " '" + name + "' (a " + typeName + " value)";

			return new ScriptRuntimeException(type == DataType.Nil ? message + MissingModule(kind, name, of) : message)
				{ VariableKind = kind, VariableName = name == UnknownKey ? null : name };
		}

		// io, and the functions of os that a script has only when the host asked for them.
		private string MissingModule(string kind, string name, string of)
		{
			if (kind == "global" && name == "io")
				return m_Script.WhyWithout(CoreModules.IO);

			if (kind == "global" && name == "os")
				return m_Script.WhyWithout(CoreModules.OS_System);

			return kind == "field" && of == "os" && Array.IndexOf(s_SystemFunctions, name) >= 0 ? m_Script.WhyWithout(CoreModules.OS_System) : "";
		}

		static readonly string[] s_SystemFunctions = { "execute", "exit", "getenv", "remove", "rename", "setlocale", "tmpname" };
		// The function of the register frame on top, as StackAddress finds it.
		private Closure RegisterFunction()
		{
			for (int level = 0; level < m_ExecutionStack.Count; level++)
			{
				ref CallStackItem frame = ref m_ExecutionStack.Peek(level);

				if ((frame.Flags & CallStackItemFlags.RegisterFrame) != 0)
				{
					m_NamePc = Math.Max(frame.SavedPc - 1, 0);
					return frame.Function;
				}
			}

			return null;
		}

		int m_NamePc;

		/// <summary>
		/// The name of the operand of the register instruction that failed: the left one of two for
		/// <paramref name="depth"/> 1. Lua's varinfo.
		/// </summary>
		private string RegisterOperandName(Closure function, int depth, out string kind, out bool negation, out string of)
		{
			RegisterProto p = function.Register;
			int pc = m_NamePc;
			RInstr i = p.Code[pc];
			int r;

			kind = of = null;
			negation = i.Op == ROp.Unm;

			switch (i.Op)
			{
				case ROp.Call:
				case ROp.CallT:
					r = i.A;
					break;
				case ROp.GetField:
				case ROp.GetTable:
				case ROp.GetTableI:
				case ROp.GetTableM:
				case ROp.Self:
				case ROp.Len:
				case ROp.LenI:
				case ROp.Unm:
				case ROp.BitNot:
					r = i.B;
					break;
				case ROp.SetField:
				case ROp.SetTable:
				case ROp.SetTableI:
				case ROp.SetTableM:
					r = i.A;
					break;
				case ROp.GetTabUp:
					kind = "upvalue";
					return function.GetUpvalueName(i.B);
				case ROp.SetTabUp:
					kind = "upvalue";
					return function.GetUpvalueName(i.A);
				case ROp.Concat:
				case ROp.Bits:
				case ROp.PowI:
					r = depth == 1 ? i.B : i.C;
					break;
				default:
					if ((i.Op >= ROp.AddRR && i.Op <= ROp.FloorDivRR) || (i.Op >= ROp.AddI && i.Op <= ROp.FloorDivI))
						r = depth == 1 ? i.B : i.C;
					else if ((i.Op >= ROp.AddRK && i.Op <= ROp.FloorDivRK) || (i.Op >= ROp.AddIK && i.Op <= ROp.FloorDivIK))
						r = depth == 1 ? i.B : -1; // a constant has no name
					else if (i.Op >= ROp.AddKR && i.Op <= ROp.FloorDivKR)
						r = depth == 1 ? -1 : i.C;
					else
						return null;
					break;
			}

			return r < 0 ? null : RegisterName(function, p, pc, r, out kind, out of);
		}

		/// <summary>
		/// What gave register <paramref name="r"/> the value it has before the instruction at <paramref name="pc"/>
		/// runs: a local, or for a temporary the instruction that wrote it last. Lua's getobjname.
		/// <paramref name="of"/> as for VariableName.
		/// </summary>
		private string RegisterName(Closure function, RegisterProto p, int pc, int r, out string kind, out string of)
		{
			string name;
			kind = of = null;

			if (r < p.Locals)
			{
				name = function.Chunk.SymbolLists[p.SymbolList][r].i_Name;

				if (name == WellKnownSymbols.VARARGS)
					return null;

				// A chunk has its _ENV upvalue in its first local.
				kind = p.IsChunk && r == 0 && name == WellKnownSymbols.ENV ? "upvalue" : "local";
				return name;
			}

			int writer = FindWriter(p, pc, r);

			if (writer < 0)
				return null;

			RInstr i = p.Code[writer];

			switch (i.Op)
			{
				case ROp.Move:
					return i.B < i.A ? RegisterName(function, p, writer, i.B, out kind, out of) : null;
				case ROp.LoadK:
				case ROp.LoadKX:
					kind = "constant";
					return p.K[i.Op == ROp.LoadK ? i.B : i.Wide].Object as string;
				case ROp.GetUpval:
					kind = "upvalue";
					return function.GetUpvalueName(i.B);
				case ROp.GetTabUp:
					kind = function.GetUpvalueName(i.B) == WellKnownSymbols.ENV ? "global" : "field";
					return p.Keys[i.C];
				case ROp.Self:
					kind = "method";
					return p.Keys[i.C];
				case ROp.GetField:
					name = p.Keys[i.C];
					break;
				case ROp.GetTable:
				case ROp.GetTableI:
					// Lua names a key it knows, a string constant, and writes '?' for any other.
					name = (i.C < 0 ? p.K[~i.C].Object as string
						: writer > 0 && p.Code[writer - 1].Op == ROp.LoadKX && p.Code[writer - 1].A == i.C ? p.K[p.Code[writer - 1].Wide].Object as string : null) ?? UnknownKey;
					break;
				case ROp.GetTableM:
					name = UnknownKey;
					break;
				default:
					return null;
			}

			string tableKind;
			string table = RegisterName(function, p, writer, i.B, out tableKind, out _);
			kind = table == WellKnownSymbols.ENV && (tableKind == "local" || tableKind == "upvalue") ? "global" : "field";
			of = kind == "field" && tableKind == "global" ? table : null;
			return name;
		}

		// The last instruction before pc that wrote register r, or -1 when a jump can have gone around it (Lua's findsetreg).
		private static int FindWriter(RegisterProto p, int pc, int r)
		{
			RInstr[] code = p.Code;
			int writer = -1, target = 0;

			for (int k = 0; k < pc; k++)
			{
				RInstr i = code[k];
				bool writes = false;
				int to = 0;

				switch (i.Op)
				{
					case ROp.Jmp: case ROp.JmpIf: case ROp.JmpIfNot:
					case ROp.LtJf: case ROp.LtJt: case ROp.LeJf: case ROp.LeJt: case ROp.EqJf: case ROp.EqJt:
					case ROp.LtIJf: case ROp.LtIJt: case ROp.LeIJf: case ROp.LeIJt: case ROp.EqIJf: case ROp.EqIJt:
					case ROp.ForPrep: case ROp.ForLoop: case ROp.ForPrepI: case ROp.ForLoopI: case ROp.ForEach: case ROp.IterTest:
						to = k + 1 + i.C;
						break;
					case ROp.JmpX:
						to = i.Wide;
						break;
					case ROp.TestSet:
						to = k + 1 + i.C;
						writes = i.A == r;
						break;
					case ROp.Self:
						writes = r == i.A || r == i.A + 1;
						break;
					case ROp.Call:
						// Its frame, and the C results in B; with none B is 0 and says nothing.
						writes = r >= i.A || (r >= i.B && r < i.B + i.C);
						break;
					case ROp.IterCall:
						writes = r >= Math.Min(i.A, i.B);
						break;
					case ROp.VarArg:
					case ROp.VarArgTbl:
						writes = r >= i.A;
						break;
					case ROp.Move: case ROp.LoadK: case ROp.LoadKX: case ROp.LoadN: case ROp.LoadNil: case ROp.GetUpval: case ROp.GetTabUp:
					case ROp.GetField: case ROp.GetTable: case ROp.GetTableM: case ROp.GetTableI: case ROp.Unm: case ROp.Not:
					case ROp.Len: case ROp.LenI: case ROp.Concat: case ROp.ToStr: case ROp.JoinStr: case ROp.Bits: case ROp.BitNot:
					case ROp.PowI: case ROp.Closure: case ROp.NewTable: case ROp.NewObject:
						writes = i.A == r;
						break;
					default:
						writes = i.A == r && ((i.Op >= ROp.AddRR && i.Op <= ROp.FloorDivKR) || (i.Op >= ROp.AddI && i.Op <= ROp.FloorDivIK));
						break;
				}

				if (to > k && to <= pc && to > target)
					target = to;

				if (writes)
					writer = k < target ? -1 : k;
			}

			return writer;
		}

		/// <summary>
		/// "number (field 'x') has no integer representation" for the operand of a bitwise operator of Lua 5.5,
		/// <paramref name="depth"/> values below the top of the stack; without the name when no variable gave it.
		/// </summary>
		private ScriptRuntimeException NoIntegerError(int address, int depth)
		{
			string kind, of;
			bool negation;
			Closure function = (uint)address < ByteCode.RegisterReturns ? RegisterFunction() : null;
			string name = function != null ? RegisterOperandName(function, depth, out kind, out negation, out of)
				: VariableName(m_RunningChunk, address, depth, m_ExecutionStack.Peek().Debug_EntryPoint, out kind, out of);

			return name == null || kind == "constant" ? new ScriptRuntimeException("number has no integer representation")
				: new ScriptRuntimeException("number ({0} '{1}') has no integer representation", kind, name) { VariableKind = kind, VariableName = name == UnknownKey ? null : name };
		}

		// The type of a value for a message: by its __name in a Lua 5.5 script.
		private string TypeName(ref LuaValue value)
		{
			return m_Lua55 && (value.Type == DataType.Table || value.Type == DataType.UserData)
				? ScriptRuntimeException.TypeName(value.ToDynValue(), true) : value.Type.ToLuaTypeString();
		}

		// What Lua writes for a key that is not a string constant.
		const string UnknownKey = "?";

		/// <summary>
		/// The name of the variable, field, method or string constant that gave the operand
		/// <paramref name="depth"/> values below the top of the stack when the instruction at
		/// <paramref name="address"/> runs, in the function at <paramref name="entryPoint"/>, or null.
		/// <paramref name="kind"/> is what Lua calls it: "global", "local", "method", "field", "upvalue" or
		/// "constant". <paramref name="of"/> is the global variable that holds the table of a field, if it is one.
		/// </summary>
		private static string VariableName(ByteCode chunk, int address, int depth, int entryPoint, out string kind, out string of)
		{
			CodeInstruction[] code = chunk.Code;
			int p = FindProducer(chunk, address, depth, entryPoint);

			kind = of = null;

			if (p < 0)
				return null;

			ref CodeInstruction i = ref code[p];
			string name;

			switch (i.OpCode)
			{
				case OpCode.Local:
					name = chunk.Symbols[i.Ref].i_Name;

					if (name == WellKnownSymbols.VARARGS)
						return null;

					// A chunk copies its _ENV upvalue to its first local (ChunkStatement).
					kind = (name == WellKnownSymbols.ENV && i.Slot == 0
						&& code[entryPoint].NumVal2 == (int)OpCodeMetadataType.ChunkEntrypoint) ? "upvalue" : "local";
					break;
				case OpCode.Upvalue:
					name = chunk.Symbols[i.Ref].i_Name;
					kind = "upvalue";
					break;
				case OpCode.Literal:
					name = StringConstant(chunk, ref i);
					kind = "constant";
					break;
				case OpCode.Index:
				case OpCode.IndexN:
					bool constantKey = i.Ref >= 0;
					int table = FindProducer(chunk, p, constantKey ? 0 : 1, entryPoint);
					OpCode op = table < 0 ? OpCode.Invalid : code[table].OpCode;

					int key = constantKey ? p : FindProducer(chunk, p, 0, entryPoint);

					// Lua names a key it knows, a string constant, and writes '?' for any other.
					name = (key >= 0 && (constantKey || code[key].OpCode == OpCode.Literal) ? StringConstant(chunk, ref code[key]) : null) ?? UnknownKey;

					if (code[address].OpCode == OpCode.ThisCall)
						kind = "method";
					else if ((op == OpCode.Local || op == OpCode.Upvalue) && chunk.Symbols[code[table].Ref].i_Name == WellKnownSymbols.ENV)
						kind = "global";
					else
					{
						kind = "field";
						of = op == OpCode.Index || op == OpCode.IndexN ? GlobalName(chunk, table, entryPoint) : null;
					}
					break;
				default:
					return null;
			}

			return name;
		}

		// The global variable that the Index at the address reads, or null.
		private static string GlobalName(ByteCode chunk, int address, int entryPoint)
		{
			ref CodeInstruction i = ref chunk.Code[address];
			int table = i.Ref >= 0 ? FindProducer(chunk, address, 0, entryPoint) : -1;
			OpCode op = table < 0 ? OpCode.Invalid : chunk.Code[table].OpCode;

			return (op == OpCode.Local || op == OpCode.Upvalue) && chunk.Symbols[chunk.Code[table].Ref].i_Name == WellKnownSymbols.ENV
				? StringConstant(chunk, ref i) : null;
		}

		// Lua's MAXTAGLOOP: how many values an index operation follows through __index or __newindex.
		internal const int MaxIndexLoop = 100;

		/// <summary>
		/// The error of an Index or IndexSet that met a value it cannot index. Only the first value of the
		/// loop is the instruction's operand; the ones after it come from metatables and have no name.
		/// </summary>
		private ScriptRuntimeException IndexError(ref CodeInstruction i, LuaValue obj, int address, int loopsLeft)
		{
			ScriptRuntimeException named = loopsLeft == MaxIndexLoop - 1
				? NamedTypeError("index", obj.Type, address, i.Ref >= 0 ? 0 : 1, TypeName(ref obj)) : null;

			return named ?? ScriptRuntimeException.IndexType(obj.ToDynValue());
		}

		const string ArithmeticOperation = "perform arithmetic on";

		// Of a Literal or of the key of an Index.
		private static string StringConstant(ByteCode chunk, ref CodeInstruction i)
		{
			if (i.OpCode == OpCode.Literal)
				return chunk.Constants[i.Ref].Object as string;

			DynValue key = chunk.Fields[i.Ref].Key;
			return key.Type == DataType.String ? key.String : null;
		}

		/// <summary>
		/// The address of the instruction that pushed the value <paramref name="depth"/> values below the top
		/// of the stack when the instruction at <paramref name="address"/> runs, or -1 when that is not one
		/// instruction of the same expression: 'and', 'or' and an if expression leave the value of one of their parts.
		/// </summary>
		private static int FindProducer(ByteCode chunk, int address, int depth, int entryPoint)
		{
			CodeInstruction[] code = chunk.Code;
			int p = address;

			while (true)
			{
				ref CodeInstruction i = ref code[--p];
				int pops = 0;
				int pushes = 0;

				switch (i.OpCode)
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
					case OpCode.BNot:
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
					case OpCode.FloorDiv:
					case OpCode.Mod:
					case OpCode.Power:
					case OpCode.Mod55:
					case OpCode.IDiv:
					case OpCode.BAnd:
					case OpCode.BOr:
					case OpCode.BXor:
					case OpCode.Shl:
					case OpCode.Shr:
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
						pops = i.Ref >= 0 ? 1 : 2;
						pushes = 1;
						break;
					case OpCode.IndexSet:
					case OpCode.IndexSetN:
					case OpCode.IndexSetL:
						pops = i.Ref >= 0 ? 1 : 2;
						break;
					case OpCode.Call:
					case OpCode.IterCall:
					case OpCode.ThisCall:
						pops = i.NumVal + 1;
						pushes = 1;
						break;
					case OpCode.MkTuple:
						pops = i.NumVal;
						pushes = 1;
						break;
					case OpCode.ToStr:
						pops = Math.Max(i.NumVal, 1);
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
					case OpCode.Jump:
						// Over the code of a function, or else over a branch of an if expression.
						if (code[p + 1].OpCode != OpCode.Meta)
							return -1;
						break;
					case OpCode.Scalar:
					case OpCode.StoreLcl:
					case OpCode.StoreUpv:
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
				if ((code[j].OpCode == OpCode.JtOrPop || code[j].OpCode == OpCode.JfOrPop || code[j].OpCode == OpCode.Jump) && code[j].NumVal > p && code[j].NumVal <= address)
					return -1;
			}

			return p;
		}
	}
}
