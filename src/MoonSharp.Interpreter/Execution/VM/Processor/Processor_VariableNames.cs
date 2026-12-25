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
		private ScriptRuntimeException NamedTypeError(string operation, DataType type, int address, int depth)
		{
			address = StackAddress(address);
			string kind, of;
			string name = VariableName(m_RunningChunk, address, depth, m_ExecutionStack.Peek().Debug_EntryPoint, out kind, out of);

			// The operands of a + b can be constants of the function in Lua, which have no name.
			if (name == null || (kind == "constant" && operation == ArithmeticOperation && m_RunningChunk.Code[address].OpCode != OpCode.Neg))
				return null;

			// Lua 5.4 put the type first.
			return new ScriptRuntimeException(m_Lua55 ? "attempt to {0} a {3} value ({1} '{2}'){4}" : "attempt to {0} {1} '{2}' (a {3} value){4}", operation, kind, name, type.ToLuaTypeString(),
				type == DataType.Nil ? MissingModule(kind, name, of) : "")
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
		const int MaxIndexLoop = 100;

		/// <summary>
		/// The error of an Index or IndexSet that met a value it cannot index. Only the first value of the
		/// loop is the instruction's operand; the ones after it come from metatables and have no name.
		/// </summary>
		private ScriptRuntimeException IndexError(ref CodeInstruction i, LuaValue obj, int address, int loopsLeft)
		{
			ScriptRuntimeException named = loopsLeft == MaxIndexLoop - 1
				? NamedTypeError("index", obj.Type, address, i.Ref >= 0 ? 0 : 1) : null;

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
