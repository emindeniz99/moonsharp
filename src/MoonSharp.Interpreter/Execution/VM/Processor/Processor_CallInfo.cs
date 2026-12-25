using System;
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
		// With tailCallers: a function that ended in the tail call of the level above. Lua has no such level.
		public bool TailCaller;
		// The frame of the call in the execution stack, counted from its top.
		public int Frame;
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
		/// top, which only a message handler written in C# sees, is at <paramref name="location"/>. A Lua function
		/// that ended in a tail call is a level only with <paramref name="tailCallers"/>.
		/// </summary>
		internal bool GetCallInfo(int level, out CallInfo info, SourceRef location = null, bool tailCallers = false)
		{
			info = new CallInfo() { Function = DynValue.Nil, CurrentLine = -1, NameWhat = "" };

			if (level < 0)
				return false;

			if (State == CoroutineState.Suspended || State == CoroutineState.ForceSuspended || State == CoroutineState.Dead)
				location = GetCoroutineSuspendedLocation();

			for (int i = 0; i < m_ExecutionStack.Count; i++)
			{
				ref CallStackItem c = ref CompleteFrame(i);
				bool caller = c.Continuation != null;
				bool ended = EndedInTailCall(i);

				// As in Lua, a function that ended in a tail call is no level: the one it called says so. What is
				// left of a frame that pcall made is pcall.
				if (ended && !tailCallers)
				{
					if (!caller)
					{
						location = CallLocation(ref c, i + 1);
						continue;
					}

					level++;
				}

				if (level == 0)
				{
					if (c.ClrFunction != null)
					{
						info.Function = DynValue.NewCallback(c.ClrFunction.ForScripts);
					}
					else
					{
						info.Function = DynValue.NewClosure(c.Function);
						info.CurrentLine = LineOf(location);
						info.Location = location;
					}

					info.Frame = i;
					info.IsTailCall = (c.Flags & CallStackItemFlags.TailCall) != 0 || (!tailCallers && EndedInTailCall(i + 1));
					info.TailCaller = ended;
				}

				if (level == (caller ? 1 : 0))
				{
					if (!info.IsTailCall && c.ReturnAddress > 0 && i + 1 < m_ExecutionStack.Count && m_ExecutionStack.Peek(i + 1).ClrFunction == null)
					{
						ref CallStackItem callerFrame = ref m_ExecutionStack.Peek(i + 1);

						if ((uint)(c.ReturnAddress - 1) < ByteCode.RegisterReturns && (callerFrame.Flags & CallStackItemFlags.RegisterFrame) != 0)
							info.Name = RegisterCalleeName(callerFrame.Function, Math.Max(callerFrame.SavedPc - 1, 0), ref info.NameWhat);
						else
							info.Name = CalleeName(callerFrame.Function.Chunk, c.ReturnAddress - 1, callerFrame.Debug_EntryPoint, ref info.NameWhat);
					}

					return true;
				}

				if (level == 0)
					return true;

				level -= caller ? 2 : 1;
				location = CallLocation(ref c, i + 1);
			}

			return false;
		}

		/// <summary>
		/// The level of debug.getinfo, which does not count a function that ended in a tail call, as a level that
		/// counts those too: what debug.traceback lists.
		/// </summary>
		internal int LevelWithTailCallers(int level)
		{
			int all = 0;

			for (int i = 0; i < m_ExecutionStack.Count && level >= 0; i++)
			{
				int levels = m_ExecutionStack.Peek(i).Continuation != null ? 2 : 1;
				int skipped = EndedInTailCall(i) ? 1 : 0;

				if (level < levels - skipped)
					return all + skipped + level;

				level -= levels - skipped;
				all += levels;
			}

			return all + level;
		}

		internal int CountCallLevels()
		{
			int levels = 0;

			for (int i = 0; i < m_ExecutionStack.Count; i++)
				levels += m_ExecutionStack.Peek(i).Continuation != null ? 2 : 1;

			return levels;
		}

		/// <summary>
		/// The name of the function that the instruction at <paramref name="address"/> of <paramref name="chunk"/> called, or null; Lua's
		/// getfuncname.
		/// </summary>
		private string CalleeName(ByteCode chunk, int address, int entryPoint, ref string kind)
		{
			CodeInstruction[] code = chunk.Code;
			string metamethod;

			switch (code[address].OpCode)
			{
				case OpCode.IterCall:
					return kind = "for iterator";
				case OpCode.Call:
				case OpCode.ThisCall:
					string nameKind;
					string name = VariableName(chunk, address, code[address].NumVal, entryPoint, out nameKind, out _);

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

		// In the order of AddRR .. FloorDivRR; no array, a static field costs every method of this class a check on il2cpp.
		private static string ArithmeticEvent(int op)
		{
			switch (op)
			{
				case 0: return "__add";
				case 1: return "__sub";
				case 2: return "__mul";
				case 3: return "__div";
				case 4: return "__mod";
				case 5: return "__pow";
				default: return "__idiv";
			}
		}

		// In the order of the N of Bits.
		private static string BitEvent(int op)
		{
			switch (op)
			{
				case 0: return "__band";
				case 1: return "__bor";
				case 2: return "__bxor";
				case 3: return "__shl";
				default: return "__shr";
			}
		}

		/// <summary>
		/// The name of the function that the register instruction at <paramref name="pc"/> of <paramref name="function"/>
		/// called, or null: CalleeName for register code.
		/// </summary>
		private string RegisterCalleeName(Closure function, int pc, ref string kind)
		{
			RegisterProto p = function.Register;
			RInstr i = p.Code[pc];
			string metamethod;

			switch (i.Op)
			{
				case ROp.IterCall:
					return kind = "for iterator";
				case ROp.Call:
				case ROp.CallT:
					string nameKind;
					string name = RegisterName(function, p, pc, i.A, out nameKind, out _);

					if (name != null)
						kind = nameKind;

					return name;
				case ROp.GetField: case ROp.GetTabUp: case ROp.GetTable: case ROp.GetTableI: case ROp.GetTableM: case ROp.Self:
					metamethod = "__index";
					break;
				case ROp.SetField: case ROp.SetTabUp: case ROp.SetTable: case ROp.SetTableI: case ROp.SetTableM:
					metamethod = "__newindex";
					break;
				case ROp.EqJf: case ROp.EqJt: case ROp.EqIJf: case ROp.EqIJt: metamethod = "__eq"; break;
				case ROp.LtJf: case ROp.LtJt: case ROp.LtIJf: case ROp.LtIJt: metamethod = "__lt"; break;
				case ROp.LeJf: case ROp.LeJt: case ROp.LeIJf: case ROp.LeIJt: metamethod = "__le"; break;
				case ROp.Bits: metamethod = BitEvent(i.N); break;
				case ROp.BitNot: metamethod = "__bnot"; break;
				case ROp.PowI: metamethod = "__pow"; break;
				case ROp.Unm: metamethod = "__unm"; break;
				case ROp.Len: case ROp.LenI: metamethod = "__len"; break;
				case ROp.Concat: metamethod = "__concat"; break;
				case ROp.ToStr: case ROp.JoinStr: metamethod = "__tostring"; break;
				default:
					if (i.Op >= ROp.AddRR && i.Op <= ROp.FloorDivKR)
						metamethod = ArithmeticEvent((i.Op - ROp.AddRR) % 7);
					else if (i.Op >= ROp.AddI && i.Op <= ROp.FloorDivIK)
						metamethod = ArithmeticEvent((i.Op - ROp.AddI) % 6 == 5 ? 6 : (i.Op - ROp.AddI) % 6); // these have no power
					else
						return null;
					break;
			}

			kind = "metamethod";
			return metamethod;
		}

		/// <summary>
		/// Lua 5.5's error for a metamethod that cannot be called, "attempt to call a number value (metamethod 'add')",
		/// when the instruction before <paramref name="returnAddress"/> is an operator; else null.
		/// </summary>
		private ScriptRuntimeException MetamethodIsNoFunction(DataType type, int returnAddress)
		{
			int address = returnAddress - 1;
			string kind = null, name;

			if (!m_Lua55 || address < 0 || address >= m_RunningChunk.Count)
				return null;

			if (address < ByteCode.RegisterReturns && (m_ExecutionStack.Peek().Flags & CallStackItemFlags.RegisterFrame) != 0)
				name = RegisterCalleeName(m_ExecutionStack.Peek().Function, Math.Max(m_ExecutionStack.Peek().SavedPc - 1, 0), ref kind);
			else
				name = CalleeName(m_RunningChunk, address, 0, ref kind);

			return kind != "metamethod" ? null
				: new ScriptRuntimeException("attempt to call a {0} value (metamethod '{1}')", type.ToErrorTypeString(), name.Substring(2));
		}

		// The address of the Meta instruction of a closure's function. Closures start at it, or at the Nop
		// before it for a chunk; the ones Script.LoadFunction makes start at the BeginFn after it.
		private int MetaAddress(Closure closure)
		{
			if (closure.OwnerScript != m_Script)
				throw FunctionOfAnotherScript();

			int address = closure.EntryPointByteCodeLocation;
			return closure.Chunk.FindMeta(ref address) ? address : address - 1;
		}

		internal FunctionSource GetFunctionSource(Closure closure)
		{
			RegisterProto p = closure.Register;

			// A function with register code knows where it stands; the stack code of the others is read.
			if (p != null)
			{
				if (closure.OwnerScript != m_Script)
					throw FunctionOfAnotherScript();

				SourceRef start = closure.Chunk.SourceAt(p.FirstSource);

				return new FunctionSource()
				{
					What = p.IsChunk ? "main" : "Lua",
					Name = start != null ? m_Script.GetSourceCode(start.SourceIdx).Name : "=?",
					Begin = start,
					FirstLine = p.IsChunk ? 0 : LineOf(start),
					LastLine = p.IsChunk ? 0 : LineOf(closure.Chunk.SourceAt(p.LastSource)),
				};
			}

			ByteCode chunk = closure.Chunk;
			CodeInstruction[] code = chunk.Code;
			int first = MetaAddress(closure);
			int last = first + code[first].NumVal;
			bool main = code[first].NumVal2 == (int)OpCodeMetadataType.ChunkEntrypoint;
			SourceRef begin = chunk.SourceOf(first);
			SourceRef end = chunk.SourceOf(last);

			// A chunk's own instructions have no location, those of its statements do.
			for (int i = first; begin == null && i < last; i++)
				begin = chunk.SourceOf(i);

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
			if (closure.Register != null)
			{
				if (closure.OwnerScript != m_Script)
					throw FunctionOfAnotherScript();

				isVarArg = closure.Register.VarArgs >= 0;
				return closure.Register.Parameters;
			}


			ByteCode chunk = closure.Chunk;
			CodeInstruction[] code = chunk.Code;
			int meta = MetaAddress(closure);
			isVarArg = false;

			// Args follows BeginFn, after the three instructions that load _ENV in a function that
			// Script.LoadFunction compiled; a function without parameters has none.
			for (int i = meta + 2; i <= meta + 5 && i < meta + code[meta].NumVal; i++)
			{
				if (code[i].OpCode == OpCode.Args)
				{
					SymbolRef[] symbols = chunk.SymbolLists[code[i].Ref];
					isVarArg = symbols[symbols.Length - 1].i_VarArgs;
					return isVarArg ? symbols.Length - 1 : symbols.Length;
				}
			}

			return 0;
		}
	}
}
