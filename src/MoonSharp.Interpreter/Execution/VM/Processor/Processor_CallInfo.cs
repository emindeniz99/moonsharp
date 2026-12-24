using System.Collections.Generic;
using MoonSharp.Interpreter.Debugging;

namespace MoonSharp.Interpreter.Execution.VM
{
	/// <summary>
	/// What debug.getinfo reports of a call: Lua's lua_Debug without the fields of the function itself.
	/// </summary>
	internal struct CallInfo
	{
		// Nil for a C# function that waits for the result of the call it asked for (pcall): the frame does
		// not keep it.
		public DynValue Function;
		public int CurrentLine;
		public SourceRef Location; // of CurrentLine, null in C#
		public string Name;
		public string NameWhat;
		public bool IsTailCall;
	}

	/// <summary>
	/// Where a function comes from.
	/// </summary>
	internal struct FunctionSource
	{
		public string What;
		public string Name;
		public SourceRef Begin;
		public int FirstLine;
		public int LastLine;
	}

	// The data of debug.getinfo. All of it is read from the frames and the bytecode when a script asks.
	sealed partial class Processor
	{
		/// <summary>
		/// The call <paramref name="level"/> levels below the top; false when the stack is not that deep. A C#
		/// function that waits for the result of a call (pcall) is a level of its own. A running Lua function on
		/// top, which only a message handler written in C# sees, is at <paramref name="location"/>.
		/// </summary>
		internal bool GetCallInfo(int level, out CallInfo info, SourceRef location = null)
		{
			info = new CallInfo() { Function = DynValue.Nil, CurrentLine = -1, NameWhat = "" };

			if (level < 0)
				return false;

			if (State == CoroutineState.Suspended || State == CoroutineState.ForceSuspended)
				location = GetCoroutineSuspendedLocation();

			for (int i = 0; i < m_ExecutionStack.Count; i++)
			{
				ref CallStackItem c = ref CompleteFrame(i);
				bool caller = c.Continuation != null;

				// As in Lua, a function that ended in a tail call is no level: the one it called says so. What is
				// left of a frame that pcall made is pcall.
				if (EndedInTailCall(i))
				{
					if (!caller)
					{
						location = CallLocation(ref c);
						continue;
					}

					level++;
				}

				if (level == 0)
				{
					if (c.ClrFunction != null)
					{
						info.Function = DynValue.NewCallback(c.ClrFunction);
					}
					else
					{
						info.Function = DynValue.NewClosure(c.Function);
						info.CurrentLine = LineOf(location);
						info.Location = location;
					}

					info.IsTailCall = (c.Flags & CallStackItemFlags.TailCall) != 0 || EndedInTailCall(i + 1);
				}

				if (level == (caller ? 1 : 0))
				{
					if (!info.IsTailCall && c.ReturnAddress > 0 && i + 1 < m_ExecutionStack.Count && m_ExecutionStack.Peek(i + 1).ClrFunction == null)
						info.Name = CalleeName(StackAddress(c.ReturnAddress - 1, i + 1), m_ExecutionStack.Peek(i + 1).Debug_EntryPoint, ref info.NameWhat);

					return true;
				}

				if (level == 0)
					return true;

				level -= caller ? 2 : 1;
				location = CallLocation(ref c);
			}

			return false;
		}

		internal int CountCallLevels()
		{
			int levels = 0;

			for (int i = 0; i < m_ExecutionStack.Count; i++)
				levels += (m_ExecutionStack.Peek(i).Continuation != null ? 2 : 1) - (EndedInTailCall(i) ? 1 : 0);

			return levels;
		}

		/// <summary>
		/// The name of the function that the instruction at <paramref name="address"/> called, or null; Lua's
		/// getfuncname.
		/// </summary>
		private string CalleeName(int address, int entryPoint, ref string kind)
		{
			CodeInstruction[] code = m_RootChunk.Code;
			string metamethod;

			switch (code[address].OpCode)
			{
				case OpCode.Call:
				case OpCode.ThisCall:
					if (m_RootChunk.NameOf(ref code[address]) == IteratorCallName)
						return kind = "for iterator";

					string nameKind;
					string name = VariableName(address, code[address].NumVal, entryPoint, out nameKind);

					if (name != null)
						kind = nameKind;

					return name;
				case OpCode.Index:
				case OpCode.IndexN:
				case OpCode.IndexL:
					metamethod = "__index";
					break;
				case OpCode.IndexSet:
				case OpCode.IndexSetN:
				case OpCode.IndexSetL:
					metamethod = "__newindex";
					break;
				case OpCode.Eq: metamethod = "__eq"; break;
				case OpCode.Less: metamethod = "__lt"; break;
				case OpCode.LessEq: metamethod = "__le"; break;
				case OpCode.Add: metamethod = "__add"; break;
				case OpCode.Sub: metamethod = "__sub"; break;
				case OpCode.Mul: metamethod = "__mul"; break;
				case OpCode.Div: metamethod = "__div"; break;
				case OpCode.Mod: case OpCode.Mod55: metamethod = "__mod"; break;
				case OpCode.IDiv: case OpCode.FloorDiv: metamethod = "__idiv"; break;
				case OpCode.BAnd: metamethod = "__band"; break;
				case OpCode.BOr: metamethod = "__bor"; break;
				case OpCode.BXor: metamethod = "__bxor"; break;
				case OpCode.Shl: metamethod = "__shl"; break;
				case OpCode.Shr: metamethod = "__shr"; break;
				case OpCode.BNot: metamethod = "__bnot"; break;
				case OpCode.Power: metamethod = "__pow"; break;
				case OpCode.Neg: metamethod = "__unm"; break;
				case OpCode.Len: metamethod = "__len"; break;
				case OpCode.Concat: metamethod = "__concat"; break;
				case OpCode.ToStr: metamethod = "__tostring"; break;
				default: return null;
			}

			kind = "metamethod";
			return metamethod;
		}

		// The address of the Meta instruction of a closure's function. Closures start at it, or at the Nop
		// before it for a chunk; the ones Script.LoadFunction makes start at the BeginFn after it.
		private int MetaAddress(Closure closure)
		{
			if (closure.OwnerScript != m_Script)
				throw FunctionOfAnotherScript();

			int address = closure.EntryPointByteCodeLocation;
			return FindMeta(ref address) ? address : address - 1;
		}

		internal FunctionSource GetFunctionSource(Closure closure)
		{
			CodeInstruction[] code = m_RootChunk.Code;
			int first = MetaAddress(closure);
			int last = first + code[first].NumVal;
			bool main = code[first].NumVal2 == (int)OpCodeMetadataType.ChunkEntrypoint;
			SourceRef begin = m_RootChunk.SourceOf(first);
			SourceRef end = m_RootChunk.SourceOf(last);

			// A chunk's own instructions have no location, those of its statements do.
			for (int i = first; begin == null && i < last; i++)
				begin = m_RootChunk.SourceOf(i);

			return new FunctionSource()
			{
				What = main ? "main" : "Lua",
				Name = begin != null ? m_Script.GetSourceCode(begin.SourceIdx).Name : "=?",
				Begin = begin,
				FirstLine = main ? 0 : LineOf(begin),
				LastLine = main ? 0 : LineOf(end),
			};
		}

		// -1, Lua's "no line", in C# and in bytecode dumped without locations, which loads as line 0.
		private static int LineOf(SourceRef location)
		{
			return location != null && location.FromLine > 0 ? location.FromLine : -1;
		}

		internal int GetParameterCount(Closure closure, out bool isVarArg)
		{
			CodeInstruction[] code = m_RootChunk.Code;
			int meta = MetaAddress(closure);
			isVarArg = false;

			// Args follows BeginFn, after the three instructions that load _ENV in a function that
			// Script.LoadFunction compiled; a function without parameters has none.
			for (int i = meta + 2; i <= meta + 5 && i < meta + code[meta].NumVal; i++)
			{
				if (code[i].OpCode == OpCode.Args)
				{
					SymbolRef[] symbols = m_RootChunk.SymbolLists[code[i].Ref];
					isVarArg = symbols[symbols.Length - 1].i_Name == WellKnownSymbols.VARARGS;
					return isVarArg ? symbols.Length - 1 : symbols.Length;
				}
			}

			return 0;
		}
	}
}
