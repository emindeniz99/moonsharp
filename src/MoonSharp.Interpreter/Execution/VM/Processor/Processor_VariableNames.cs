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
		private ScriptRuntimeException NamedTypeError(string operation, DataType type, int depth, string typeName = null)
		{
			string kind, name, of;
			bool negation;
			name = RegisterOperandName(RegisterFunction(), depth, out kind, out negation, out of);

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
		// The function of the register frame on top, as RegisterSource finds it.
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
		private ScriptRuntimeException NoIntegerError(int depth)
		{
			string kind, of;
			bool negation;
			string name = RegisterOperandName(RegisterFunction(), depth, out kind, out negation, out of);

			return name == null || kind == "constant" ? new ScriptRuntimeException("number has no integer representation")
				: new ScriptRuntimeException("number ({0} '{1}') has no integer representation", kind, name) { VariableKind = kind, VariableName = name == UnknownKey ? null : name };
		}

		// The type of a value for a message: by its __name in a Lua 5.5 script.
		private string TypeName(ref LuaValue value)
		{
			return m_Lua55 && (value.Type == DataType.Table || value.Type == DataType.UserData)
				? ScriptRuntimeException.TypeName(value.ToDynValue(), true) : value.Type.ToLuaTypeString();
		}

		const string ArithmeticOperation = "perform arithmetic on";

		// What Lua writes for a key that is not a string constant.
		const string UnknownKey = "?";


		// Lua's MAXTAGLOOP: how many values an index operation follows through __index or __newindex.
		internal const int MaxIndexLoop = 100;

		/// <summary>
		/// The error of an Index or IndexSet that met a value it cannot index. Only the first value of the
		/// loop is the instruction's operand; the ones after it come from metatables and have no name.
		/// </summary>
		private ScriptRuntimeException IndexError(bool constantKey, LuaValue obj, int loopsLeft)
		{
			ScriptRuntimeException named = loopsLeft == MaxIndexLoop - 1
				? NamedTypeError("index", obj.Type, constantKey ? 0 : 1, TypeName(ref obj)) : null;

			return named ?? ScriptRuntimeException.IndexType(obj.ToDynValue());
		}
	}
}
