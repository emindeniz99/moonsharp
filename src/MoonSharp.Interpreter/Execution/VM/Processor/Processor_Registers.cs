using System;
using System.Runtime.CompilerServices;
using MoonSharp.Interpreter.Debugging;

namespace MoonSharp.Interpreter.Execution.VM
{
	// Runs the register code of RegisterProto.cs (ScriptOptions.RegisterVm).
	//
	// The stack loop enters it at the Meta of a function (OpCode.RegEnter), and at the return address that all
	// calls out of register code have (OpCode.RegResume). An instruction that meets anything but its usual
	// operands runs the stack code's method for it (ExecIndex, ExecArithmetic, Internal_ExecCall, ...), with the
	// operands pushed above the frame. So metamethods, coercions and errors are those of the stack code. The
	// frame keeps the address of its next instruction in SavedPc from then on.
	//
	// The value stack ends above the registers (Count is the base + FrameSize), except in a call: its function and
	// arguments are then the top values, as the stack code has them, and the result takes the function's place.
	sealed partial class Processor
	{
		const int NO_ADDRESS = int.MinValue;

		// The end of the part of the value stack that register frames have used. What is above Count there is cleared
		// when the call from C# ends, not at every return.
		int m_RegisterTop;

		// For the methods of the stack code that do not look at their instruction.
		CodeInstruction m_AnyInstruction;

		private void ClearRegisters()
		{
			int count = m_ValueStack.Count;

			if (m_RegisterTop > count)
			{
				LuaValue[] items = m_ValueStack.Items;
				int length = Math.Min(m_RegisterTop, items.Length) - count;

				// Array.Clear costs more than a few values, and a callback ends here every time.
				if (length > 16)
				{
					Array.Clear(items, count, length);
				}
				else
				{
					for (int k = count; k < count + length; k++)
						items[k].StoreObject(null); // as when a value is popped
				}
			}

			// The functions that still run go on with their registers, and nothing says so again. Those of an outer one can end after those
			// of all that it called: the search ends where not even the largest frame would. Values with an open end lie below the count.
			int top = count;

			for (int level = 0; level < m_ExecutionStack.Count; level++)
			{
				ref CallStackItem frame = ref m_ExecutionStack.Peek(level);

				if ((frame.Flags & CallStackItemFlags.RegisterFrame) != 0)
					top = Math.Max(top, frame.BasePointer + frame.Function.Register.FrameSize);

				// -1 and less: a C# function
				if (frame.BasePointer >= 0 && frame.BasePointer + m_Script.LargestFrame <= top)
					break;
			}

			m_RegisterTop = m_ExecutionStack.Count == 0 ? 0 : top;
		}

		/// <summary>
		/// The position of the register instruction that runs or waits for a call in the frame at <paramref name="level"/>
		/// or the first register frame below, when <paramref name="address"/> is one of the return addresses of register
		/// code or the one before it; else null.
		/// </summary>
		private SourceRef RegisterSource(int address, int level = 0)
		{
			if ((uint)address >= ByteCode.RegisterReturns)
				return null;

			for (; level < m_ExecutionStack.Count; level++)
			{
				ref CallStackItem frame = ref m_ExecutionStack.Peek(level);

				if ((frame.Flags & CallStackItemFlags.RegisterFrame) != 0)
					return frame.Function.Chunk.SourceAt(frame.Function.Register.SourceNumber(Math.Max(frame.SavedPc - 1, 0)));
			}

			return null;
		}

		/// <summary>
		/// An address for the position of the register instruction, or of the statement that a debugger looks at (ByteCode.AddressOfPosition),
		/// when <paramref name="address"/> is one of the return addresses of register code (ByteCode.EmitRegisterReturns) or the one before
		/// it; else <paramref name="address"/>. The frame is the one at <paramref name="level"/> or the first script function below.
		/// </summary>
		private int PlaceAddress(int address, int level = 0)
		{
			if ((uint)address >= ByteCode.RegisterReturns)
				return address;

			for (; level < m_ExecutionStack.Count; level++)
			{
				ref CallStackItem frame = ref m_ExecutionStack.Peek(level);

				if ((frame.Flags & CallStackItemFlags.RegisterFrame) != 0)
				{
					RegisterProto p = frame.Function.Register;

					return ByteCode.AddressOfPosition(frame.BasePointer == m_StatementBase ? p.Statements[m_Statement].Source : p.SourceNumber(Math.Max(frame.SavedPc - 1, 0)));
				}
			}

			return address;
		}

		/// <summary>
		/// The frame at <paramref name="level"/>, with what a call out of register code leaves out of the frame of the callee.
		/// </summary>
		private ref CallStackItem CompleteFrame(int level)
		{
			ref CallStackItem frame = ref m_ExecutionStack.Peek(level);

			if ((frame.Flags & CallStackItemFlags.RegisterFrame) != 0 && frame.Debug_Symbols == 0)
			{
				frame.Debug_Symbols = frame.Function.Register.SymbolList + 1;
				frame.SetFunction(frame.Function);
			}

			// CallLocation looks at the frame on top for the address of register code.
			if (frame.CallingSourceRef == null && (uint)frame.ReturnAddress < ByteCode.RegisterReturns)
				frame.CallingSourceRef = RegisterSource(0, level + 1) ?? ChunkAt(level + 1).SourceOf(PlaceAddress(0, level + 1));

			return ref frame;
		}

		/// <summary>
		/// Gives the frame on top, which a call has pushed, its registers.
		/// </summary>
		private void RegisterStart(RegisterProto p)
		{
			ref CallStackItem frame = ref m_ExecutionStack.Peek();
			int arguments = frame.ArgCount;
			int from = frame.BasePointer - arguments;
			bool varArgs = p.VarArgs >= 0; // the parameters are copies then
			int bp = varArgs ? frame.BasePointer : from;
			int top = bp + p.FrameSize;

			if (top > m_ValueStack.Items.Length)
				m_ValueStack.Resize(top);

			LuaValue[] items = m_ValueStack.Items;
			int parameters = p.Parameters;
			int parameter = 0;

			for (; parameter < arguments && parameter < parameters; parameter++)
			{
				if (varArgs || !items[from + parameter].IsSingle)
					RegisterResults(from + parameter, bp + parameter, 1);
			}

			for (; parameter < parameters; parameter++)
				items[bp + parameter].SetNil();

			if (varArgs)
			{
				RegisterStartVarArgs(p, from, bp, arguments);
			}
			else
			{
				frame.BasePointer = bp;
				frame.ArgCount = 0;
			}

			if (p.IsChunk)
			{
				if (frame.Function.Chunk.Hot != null)
					BeginHotChunk(ref frame, p);

				items[bp].Set(frame.Function.Upvalues[0].Slot);
			}

			frame.Flags |= CallStackItemFlags.RegisterFrame;
			frame.SavedPc = 0;
			frame.Results = 0;

			if (WriteBarrier.IsFree || !ReferenceEquals(frame.Function.Register, p))
				frame.Function.Register = p;

			m_ValueStack.Count = top;

			// More arguments than the function takes can lie above its registers, as in an event whose handler ignores them.
			for (int k = top; k < from + arguments; k++)
				items[k].StoreObject(null);

			if (top > m_RegisterTop)
				m_RegisterTop = top;
		}

		// ScriptOptions.HotReload: each run of a file has its own variables at the top.
		private void BeginHotChunk(ref CallStackItem frame, RegisterProto p)
		{
			DynValue arguments = m_ValueStack.Items[frame.BasePointer + p.VarArgs].ToDynValue();
			frame.SetFunction(frame.Function.Chunk.Hot.File.Begin(frame.Function, frame.Function.Chunk.Hot, arguments.Type == DataType.Tuple ? arguments.Tuple
				: arguments.Type == DataType.Void ? new DynValue[0] : new DynValue[] { arguments }));
		}

		/// <summary>
		/// The functions of the file that this coroutine is in end with the code that they have, when the file gets another text.
		/// </summary>
		internal void KeepCode(Reload.HotFile file)
		{
			for (int k = 0; k < m_ExecutionStack.Count; k++)
			{
				ref CallStackItem frame = ref m_ExecutionStack.Peek(k);
				Closure function = frame.Function;

				if (function != null && function.Chunk.Hot != null && function.Chunk.Hot.File == file)
					frame.SetFunction(new Closure(function.Chunk, function.EntryPointByteCodeLocation, function.UpvalueSymbols, function.Upvalues) { Register = function.Register });
			}
		}

		private static bool IsInScope(RegisterProto p, int local, int pc)
		{
			foreach (RScope s in p.Scopes)
			{
				if (s.Local == local)
					return s.From <= pc && pc < s.To;
			}

			return false;
		}

		/// <summary>
		/// Whether the statement with the number <paramref name="statement"/> can name the local.
		/// </summary>
		private static bool CanName(RegisterProto p, int local, int statement)
		{
			int pc = p.Statements[statement].Pc;

			foreach (RScope s in p.Scopes)
			{
				if (s.Local == local)
					return (s.From < pc || (s.From == pc && s.FromStatement < statement)) && (pc < s.To || (pc == s.To && statement <= s.ToStatement));
			}

			return false;
		}

		/// <summary>
		/// Whether local <paramref name="index"/> of a script function's frame has a value now.
		/// </summary>
		private bool IsDeclared(ref CallStackItem frame, int index)
		{
			if ((frame.Flags & CallStackItemFlags.RegisterFrame) == 0)
				return !m_ValueStack[frame.BasePointer + index].IsUndeclared;

			if (frame.BasePointer + index >= m_ValueStack.Count)
				return false;

			RegisterProto p = frame.Function.Register;

			if (frame.BasePointer != m_StatementBase)
				return IsInScope(p, index, frame.SavedPc - 1);

			return CanName(p, index, m_Statement);
		}

		// While a debugger looks at a statement of register code: the first register of the frame and the statement, for
		// the views. More than one statement can start at an instruction, and the instruction can be of another line.
		int m_StatementBase = -1, m_Statement;

		/// <summary>
		/// Shows a statement that is about to start in register code to the debugger that looks, or notes it for the
		/// breakpoints of a debugger that rests. The debugger can stop here: the frame stays a register frame.
		/// </summary>
		private void AtStatement(RegisterProto p, int statement)
		{
			m_StatementBase = m_ExecutionStack.Peek().BasePointer;
			m_Statement = statement;

			try
			{
				AttachedDebugger watcher = m_Debug.Watcher;
				RStatement s = p.Statements[statement];

				if (watcher != null)
					ListenDebugger(watcher, ByteCode.AddressOfPosition(s.Source), statement, true, s.Pc == p.FirstStatement);
				else
					TrapNote(ByteCode.AddressOfPosition(s.Source), statement, s.Pc == p.FirstStatement);
			}
			finally
			{
				m_StatementBase = -1;
			}
		}

		/// <summary>
		/// The slow path of the countdown: <see cref="ExecutionCheckpoint"/>, and a debugger that looks at each statement
		/// (<see cref="ListenDebugger"/>). Returns NO_ADDRESS, or YIELD_SPECIAL_TRAP.
		/// </summary>
		private int RegisterCheckpoint(RegisterProto p, int pc, int open)
		{
			ref CallStackItem frame = ref m_ExecutionStack.Peek();
			frame.SavedPc = pc;
			frame.Results = Math.Max(open, 0) + 1; // between two instructions, not in one: see ForgetDeadRegisters

			if (ExecutionCheckpoint(ByteCode.RegisterContinue))
			{
				m_ValueStack.Push(DynValue.NewForcedYieldReq().ToLuaValue());
				return YIELD_SPECIAL_TRAP;
			}

			AttachedDebugger watcher = m_Debug.Watcher;
			int statement = watcher != null ? (p.StatementAt ?? BreakpointTraps.Statements(p))[pc] : -1;

			if (statement >= 0)
			{
				// As at a trap: the views take the instruction before SavedPc for the place.
				m_ExecutionStack.Peek().SavedPc = pc + 1;
				m_Debug.Listened = true; // and its trap does not note it again: the loop takes this instruction from Code
				RStatement[] statements = p.Statements;

				// Statements without code start where the next one does.
				for (; statement < statements.Length && statements[statement].Pc == pc; statement++)
					AtStatement(p, statement);

				m_ExecutionStack.Peek().SavedPc = pc;

				// Breakpoints that were set during a stop.
				if (m_Debug.TrapsStale)
					ApplyTraps();

				// It rests after a stop whose answer was to run. The next checkpoint, after this instruction, gives the loop
				// its traps back and sets the countdown.
				if (!watcher.Watching && m_Debug.AutoYielding == 0)
				{
					m_Debug.Rearm(1);
					m_Debug.AfterTrap = true;
				}
			}

			m_ExecutionStack.Peek().Results = 0;
			return NO_ADDRESS;
		}

		/// <summary>
		/// A statement is about to start in register code of a function with a breakpoint. The debugger can stop
		/// here: the frame stays a register frame, and the views read it as they read one for an error.
		/// </summary>
		private void RegisterTrap(RegisterProto p, int pc, int open)
		{
			ref CallStackItem frame = ref m_ExecutionStack.Peek();

			// As in a call that this instruction makes: the views take the instruction before SavedPc for the place and
			// for the locals that have a value (IsDeclared, PlaceAddress).
			frame.SavedPc = pc + 1;
			frame.Results = Math.Max(open, 0) + 1;
			RStatement[] statements = p.Statements;

			// Statements without code start where the next one does. After a stop whose answer was a step, the debugger
			// looks at the others here.
			for (int statement = p.StatementAt[pc]; statement < statements.Length && statements[statement].Pc == pc; statement++)
				AtStatement(p, statement);

			m_ExecutionStack.Peek().Results = 0;
		}

		/// <summary>
		/// <see cref="LibraryWork"/> for register code, which holds the array of the value stack and references into it:
		/// the interrupt handler can call Lua, so it waits for the checkpoint before the next instruction.
		/// </summary>
		private void RegisterWork(int units)
		{
			if ((m_Debug.LibraryWork += units) >= INTERRUPT_INTERVAL)
				m_Debug.Rearm(1);
		}

		private void RegisterStringWork(int length)
		{
			if (length > CoreLib.StringModule.MaxStringLength)
				throw new ScriptRuntimeException("string length overflow");

			if (length >= 1024)
				RegisterWork(length >> 4);
		}

		private void RegisterStringWork(ref LuaValue value)
		{
			string s = value.Object as string;

			if (s != null)
				RegisterStringWork(s.Length);
		}

		// A yield and the interrupt check look at so many calls: in a deep recursion all would take longer than what runs between.
		const int LET_GO_LEVELS = 16;

		/// <summary>
		/// Drops what the locals of register code held that are not in use now, in the last <paramref name="levels"/> calls: stack code
		/// clears the variables of a block at its end, and a coroutine can wait for long after it.
		/// </summary>
		private void ForgetDeadLocals(int levels)
		{
			levels = Math.Min(levels, m_ExecutionStack.Count);

			// The open upvalues are in the order of their slots, the highest first, and so are the calls: the last one above the
			// call at hand is where the search for its own begins. From the top each time, 13,000 calls took a second.
			Upvalue above = null;

			for (int level = 0; level < levels; level++)
			{
				ref CallStackItem frame = ref m_ExecutionStack.Peek(level);

				if ((frame.Flags & CallStackItemFlags.RegisterFrame) == 0)
					continue;

				RegisterProto p = frame.Function.Register;

				// SavedPc is after the instruction that runs. At a checkpoint that instruction is done, its result
				// written, and the next one has not begun.
				int pc = frame.Results > 0 ? frame.SavedPc + 1 : frame.SavedPc;

				foreach (RScope s in p.Scopes)
				{
					if (pc > s.Written && pc <= s.To)
						continue;

					// Closures keep the value of a block that has ended. Its Close comes only at the end of the loop.
					if (m_OpenUpvalues != null)
						CloseUpvalue(frame.BasePointer + s.Local, above);

					m_ValueStack.Items[frame.BasePointer + s.Local].SetUndeclared();
				}

				for (Upvalue u = above == null ? m_OpenUpvalues : above.NextOpen; u != null && u.Index >= frame.BasePointer; u = u.NextOpen)
					above = u;
			}
		}

		/// <summary>
		/// At a checkpoint in register code: drops what the temporaries of earlier statements held, in the function that runs. In one
		/// that waits for a call they lie where the called function has its registers, or above the count.
		/// </summary>
		private void ForgetDeadTemporaries()
		{
			ref CallStackItem frame = ref m_ExecutionStack.Peek();
			RegisterProto p = frame.Function.Register;

			for (int k = LiveRegisters(p, frame.SavedPc); k < p.FrameSize; k++)
				m_ValueStack.Items[frame.BasePointer + k].SetNil();
		}

		/// <summary>
		/// The registers that the code from <paramref name="pc"/> on can still read are below this one: the locals, the temporaries that
		/// the statement started with, and those that it has written since.
		/// </summary>
		internal static int LiveRegisters(RegisterProto p, int pc)
		{
			// The last statement that starts there or before.
			int statement = -1, high = p.Statements.Length;

			while (high - statement > 1)
			{
				int middle = (statement + high) >> 1;

				if (p.Statements[middle].Pc <= pc)
					statement = middle;
				else
					high = middle;
			}

			int live = p.Locals + (statement < 0 ? 0 : p.Statements[statement].Temporaries);

			for (int k = statement < 0 ? 0 : p.Statements[statement].Pc; k < pc; k++)
				live = Math.Max(live, ResultEnd(ref p.Code[k], p.FrameSize));

			return live;
		}

		/// <summary>
		/// For a measurement of the memory: drops what is not in use, and says which registers are not to be counted.
		/// </summary>
		private void ForgetDeadRegisters()
		{
			// What calls that have returned left above the running one: it is not counted, so it must not stay.
			if (m_RegisterTop != 0)
				ClearRegisters();

			m_ValueStack.DeadFrom = m_ValueStack.DeadTo = 0;

			if (m_ValueStack.Count == 0)
				return; // the frames of a coroutine that died of an error have no registers any more

			ForgetDeadLocals(int.MaxValue);

			// Temporaries of the running instruction: it has read its operands when it asks for memory, and the stack
			// code has popped them there. Not cleared, only not counted: the instruction can still go on with them.
			if (m_ExecutionStack.Count > 0 && (m_ExecutionStack.Peek().Flags & CallStackItemFlags.RegisterFrame) != 0)
			{
				ref CallStackItem frame = ref m_ExecutionStack.Peek();
				RegisterProto p = frame.Function.Register;

				if (frame.SavedPc > 0 && frame.Results == 0)
				{
					m_ValueStack.DeadFrom = frame.BasePointer + UsedRegisters(p, frame.SavedPc - 1);
					m_ValueStack.DeadTo = Math.Max(m_ValueStack.DeadFrom, frame.BasePointer + p.FrameSize);
				}
			}
		}

		/// <summary>
		/// How many registers are in use while the instruction at <paramref name="pc"/> makes its result. Temporaries are taken
		/// and given back like a stack, so whatever puts a value into one says that those above it are free.
		/// </summary>
		private static int UsedRegisters(RegisterProto p, int pc)
		{
			RInstr[] code = p.Code;
			int statement = Array.FindLastIndex(p.Statements, s => s.Pc <= pc);
			int used = statement < 0 ? p.Locals : p.Locals + p.Statements[statement].Temporaries;
			int start = statement < 0 ? 0 : p.Statements[statement].Pc;

			switch (code[pc].Op)
			{
				case ROp.Call:
				case ROp.CallT:
				case ROp.IterCall:
					return p.FrameSize; // the count of the stack says it
				case ROp.Concat:
				case ROp.ToStr:
				case ROp.JoinStr:
				case ROp.NewTable:
				case ROp.Closure:
				case ROp.GetField:
				case ROp.GetTabUp:
				case ROp.GetTable:
				case ROp.GetTableI:
				case ROp.GetTableM:
					return Math.Max(used, (int)code[pc].A);
			}

			for (int k = pc - 1; k >= start; k--)
			{
				int end = ResultEnd(ref code[k], p.FrameSize);

				if (end > p.Locals)
					return Math.Max(used, end);
			}

			return used;
		}

		/// <summary>
		/// The register after the results of an instruction, 0 for one that has none. <paramref name="all"/> is that of a call or
		/// '...' that leaves all it has.
		/// </summary>
		internal static int ResultEnd(ref RInstr i, int all)
		{
			switch (i.Op)
			{
				case ROp.Call:
				case ROp.IterCall:
					return i.C < 0 ? all : i.B + i.C;
				case ROp.VarArg:
				case ROp.VarArgTbl:
					return i.C < 0 ? all : i.A + i.C;
				case ROp.Self:
					return i.A + 2;
				case ROp.ForEach:
					return i.A + 6; // the copies for the IterCall
				case ROp.Move:
				case ROp.LoadK:
				case ROp.LoadKX:
				case ROp.LoadN:
				case ROp.LoadNil:
				case ROp.GetUpval:
				case ROp.GetTabUp:
				case ROp.GetField:
				case ROp.GetTable:
				case ROp.GetTableM:
				case ROp.Unm:
				case ROp.Not:
				case ROp.Len:
				case ROp.Concat:
				case ROp.ToStr:
				case ROp.JoinStr:
				case ROp.TestSet:
				case ROp.Closure:
				case ROp.NewTable:
				case ROp.NewObject:
				case ROp.LastArgs:
				case ROp.Pack:
				case ROp.PowI:
				case ROp.LenI:
				case ROp.GetTableI:
				case ROp.Bits:
				case ROp.BitNot:
					return i.A + 1;
				default:
					return (i.Op >= ROp.AddRR && i.Op <= ROp.FloorDivKR) || (i.Op >= ROp.AddI && i.Op <= ROp.FloorDivIK) ? i.A + 1 : 0;
			}
		}

		private bool HasOpenUpvalue(int index)
		{
			Upvalue upvalue = m_OpenUpvalues;

			while (upvalue != null && upvalue.Index > index)
				upvalue = upvalue.NextOpen;

			return upvalue != null && upvalue.Index == index;
		}

		private static FieldCache RegisterCache(RegisterProto p, int index)
		{
			return p.Caches[index] = new FieldCache(p.Keys[index]);
		}

		/// <summary>
		/// Two values are equal: 1, or not: 0. -1 when a metamethod could say it.
		/// </summary>
		private int RegisterEquals(ref LuaValue l, ref LuaValue r)
		{
			if (l.Type != r.Type)
			{
				if (IsNumber(l.Type) && IsNumber(r.Type))
					return LuaValue.RawEquals(ref l, ref r) ? 1 : 0;

				return l.Type == DataType.UserData || r.Type == DataType.UserData ? -1 : 0;
			}

			switch (l.Type)
			{
				case DataType.String:
					return StringEquals((string)l.Object, (string)r.Object) ? 1 : 0;
				case DataType.Table:
					return ReferenceEquals(l.Object, r.Object) ? 1 : -1;
				case DataType.UserData:
					return ReferenceEquals(l.Object, r.Object) ? 1 : ObjectsEqual(ref l, ref r);
				default:
					return LuaValue.RawEquals(ref l, ref r) ? 1 : 0;
			}
		}

		private bool RegisterGetTable(Table table, ref LuaValue key, ref LuaValue value)
		{
			if (key.Type == DataType.Number && table.TryGetArrayValue(key.Number, ref value))
				return true;

			RegisterStringWork(ref key);
			LuaValue v = table.RawGetValue(ref key);

			if (v.Type == DataType.Nil)
			{
				if (table.MetaTable != null)
					return false;

				v = LuaValue.Nil;
			}

			value.Set(ref v);
			return true;
		}

		private bool RegisterSetTable(Table table, ref LuaValue key, ref LuaValue value)
		{
			if (key.Type == DataType.Number && value.Type != DataType.Nil && table.TrySetArrayValue(key.Number, ref value))
				return true;

			if (table.MetaTable != null)
				return false;

			if (key.Type == LuaValue.IntegerType && value.Type != DataType.Nil && table.TryAppend(key.Integer, ref value))
				return true;

			RegisterStringWork(ref key);
			table.SetValue(ref key, value);
			return true;
		}

		private bool RegisterSetField(FieldCache cache, Table table, ref LuaValue value)
		{
			if (value.Type != DataType.Nil && cache.TrySet(table, ref value))
				return true;

			if (table.MetaTable != null)
				return false;

			cache.Add(table, value);
			return true;
		}

		/// <summary>
		/// The general way of an assignment, with the values where the stack instruction looks for them.
		/// </summary>
		// Of an access without a cache.
		private static IndexKind KindOfIndex(RegisterProto p, int pc, ROp many)
		{
			return !p.IsFlagged(pc) ? IndexKind.Value : p.Code[pc].Op == many ? IndexKind.Several : IndexKind.Name;
		}

		private int RegisterIndexSet(RegisterProto p, int pc, ref LuaValue table, ref LuaValue key, ref LuaValue value, int resume)
		{
			IndexKind kind = KindOfIndex(p, pc - 1, ROp.SetTableM);
			bool name = kind == IndexKind.Name;
			LuaValue k = key;
			m_ValueStack.PushCopies(ref value, ref table);

			if (!name)
				m_ValueStack.Push(k);

			return IndexSet(kind, name ? k.ToDynValue() : null, null, 0, 0, resume);
		}

		private int RegisterIndex(RegisterProto p, int pc, ref LuaValue table, ref LuaValue key, int resume)
		{
			IndexKind kind = KindOfIndex(p, pc - 1, ROp.GetTableM);

			// A name whose access has no cache, in a very long function.
			if (kind == IndexKind.Name)
			{
				DynValue constant = key.ToDynValue();
				m_ValueStack.PushCopy(ref table);
				return Index(kind, constant, null, false, resume);
			}

			m_ValueStack.PushCopies(ref table, ref key);
			return Index(kind, null, null, false, resume);
		}

		// RegisterLoop holds no LuaValue of its own and passes none by value: .NET and Mono clear the room of every
		// such copy at each entry, which is each call from C#. These methods have the copies that it needs.

		/// <summary>
		/// <see cref="RegisterIndexField"/> for a member of an object, mostly: gives its value to <paramref name="register"/> and
		/// returns NO_ADDRESS, or the address where the code goes on when the value is not there yet or is not a single one.
		/// </summary>
		private int RegisterMember(RegisterProto p, int pc, int register, ref LuaValue table, int resume)
		{
			ValueStack stack = m_ValueStack;

			if (table.Type == DataType.UserData)
			{
				int read = RegisterReadMember(p, pc, register, (UserData)table.Object, resume);

				if (read != NOT_READ)
					return read;
			}

			int top = stack.Count;
			stack.PushCopy(ref table); // not PushSlot().Set: growing clears the array that table can be in
			int site = p.Code[pc - 1].C;
			FieldCache cache = p.Caches[site] ?? RegisterCache(p, site);
			int address = Index(p.IsFlagged(pc - 1) ? IndexKind.Value : IndexKind.Name, cache.KeyValue, cache, false, resume);

			if (address != resume || stack.Count != top + 1)
				return address;

			ref LuaValue result = ref stack.Items[top];

			if (!result.IsSingle)
				return address;

			stack.Items[register].Set(ref result);
			result.StoreObject(null);
			stack.Count = top;
			return NO_ADDRESS;
		}

		private int RegisterIndexSelf(RegisterProto p, int pc, ref LuaValue self, ref LuaValue argument, int resume)
		{
			LuaValue o = self; // the method can go where the object is
			argument.Set(ref o);
			m_ValueStack.Push(o);
			FieldCache cache = p.Caches[p.Code[pc - 1].C];
			return Index(IndexKind.Name, cache.KeyValue, cache, true, resume);
		}

		/// <summary>
		/// t.name = value for what is no table with that field. NO_ADDRESS when it is done, else where the code goes on.
		/// </summary>
		private int RegisterIndexSetField(RegisterProto p, int pc, ref LuaValue table, ref LuaValue value, int resume)
		{
			if (table.Type == DataType.UserData && RegisterWriteMember(p, pc, (UserData)table.Object, ref value))
				return NO_ADDRESS;

			int site = p.Code[pc - 1].B;
			FieldCache cache = p.Caches[site] ?? RegisterCache(p, site);
			m_ValueStack.PushCopies(ref value, ref table);
			return IndexSet(p.IsFlagged(pc - 1) ? IndexKind.Value : IndexKind.Name, cache.KeyValue, cache, 0, 0, resume);
		}

		private int RegisterIndexMany(RegisterProto p, int pc, int bp, int count, ref LuaValue table, int resume)
		{
			ref RInstr ins = ref p.Code[pc - 1];
			LuaValue keys = ins.N != 0 ? m_ValueStack.Items[bp + ins.C] : RegisterKeys(bp + ins.C, count);
			m_ValueStack.Count = bp + p.FrameSize;
			return RegisterIndex(p, pc, ref table, ref keys, resume);
		}

		private int RegisterIndexSetMany(RegisterProto p, int pc, int bp, int count, ref LuaValue table, ref LuaValue value, int resume)
		{
			ref RInstr ins = ref p.Code[pc - 1];
			LuaValue keys = ins.N != 0 ? m_ValueStack.Items[bp + ins.B] : RegisterKeys(bp + ins.B, count);
			m_ValueStack.Count = bp + p.FrameSize;
			return RegisterIndexSet(p, pc, ref table, ref keys, ref value, resume);
		}

		/// <summary>
		/// Copies values that came from C# or from a call, each as one value.
		/// </summary>
		private void RegisterResults(int from, int to, int count)
		{
			LuaValue[] items = m_ValueStack.Items;

			for (int k = 0; k < count; k++)
			{
				if (!items[from + k].IsSingle)
					items[to + k].Set(ParameterValue(items[from + k]));
				else if (from != to)
					items[to + k].Set(ref items[from + k]);
			}
		}

		/// <summary>
		/// The return of one value to C# or to stack code, from a frame without handlers.
		/// </summary>
		private int RegisterReturnOne(ref LuaValue result)
		{
			// The return clears the registers of this frame. Without a frame above it that is all of them.
			bool all = (m_ExecutionStack.Peek().Flags & CallStackItemFlags.EntryPoint) != 0 && m_RegisterTop <= m_ValueStack.Count;
			int address = ReturnValue(ref result);

			// Nothing for LeaveProcessor to do. Call and CallFromHost then put the number of the caller's registers back.
			if (all)
				m_RegisterTop = 0;

			return address;
		}

		private void RegisterStartVarArgs(RegisterProto p, int from, int bp, int count)
		{
			// The arguments stay where they are, below the frame, as in ExecArgs.
			LuaValue[] items = m_ValueStack.Items;

			if (count > 0 && items[from + count - 1].Type == DataType.Void)
				count--;

			if (count > p.Parameters)
				RegisterResults(from + p.Parameters, from + p.Parameters, count - p.Parameters);

			items[bp + p.VarArgs].Set(m_ValueStack.VarArgs(from + p.Parameters, Math.Max(0, count - p.Parameters)));
		}

		// Not inlined: the compilers of .NET stop inlining in a method that has inlined so much, and the instructions that run
		// all the time come after many that rarely do.
#if ENABLE_IL2CPP
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
#else
		[MethodImpl(MethodImplOptions.NoInlining)]
#endif
		private void SavePc(int pc)
		{
			m_ExecutionStack.Peek().SavedPc = pc;
		}

		private void RegisterToNumber(ref LuaValue v, int stage)
		{
			RegisterStringWork(ref v);
			double? number = v.CastToNumber();

			if (!number.HasValue)
				throw ScriptRuntimeException.ConvertToNumberFailed(stage);

			v.SetNumber(number.Value);
		}

		private int RegisterReturnNone()
		{
			LuaValue none = LuaValue.Void;
			return RegisterReturnOne(ref none);
		}

		/// <summary>
		/// t[f()]: the results of f from <paramref name="first"/> on, as the stack code gives them to a userdata.
		/// </summary>
		private LuaValue RegisterKeys(int first, int count)
		{
			if (count == 0)
				return LuaValue.Void;

			LuaValue[] items = m_ValueStack.Items;

			if (count == 1)
				return items[first];

			DynValue[] keys = new DynValue[count];

			for (int k = 0; k < count; k++)
				keys[k] = items[first + k].ToDynValue();

			return DynValue.NewTuple(keys).ToLuaValue();
		}

		/// <summary>
		/// The open values from <paramref name="first"/> on as one value, which no other instruction takes than the one it is for:
		/// the values that the code evaluates next need the registers after it.
		/// </summary>
		private void RegisterPack(int register, int first, int count, int top)
		{
			LuaValue values = RegisterKeys(first, count);

			if (count >= 64)
				RegisterWork(count >> 2);

			m_ValueStack.Items[register].Set(ref values);
			m_ValueStack.Count = top;
		}

		/// <summary>
		/// The method of a string or a userdata, as FusedSelf finds it.
		/// </summary>
		private bool RegisterSelf(FieldCache cache, ref LuaValue self, ref LuaValue method)
		{
			if (self.Type == DataType.UserData)
			{
				UserData ud = (UserData)self.Object;
				CallbackFunction callback = cache.MethodOf(ud);

				if (callback == null)
				{
					var descriptor = ud.Descriptor as Interop.BasicDescriptors.DispatchingUserDataDescriptor;
					callback = descriptor != null ? cache.LookupMethod(descriptor) : null;
				}

				if (callback == null)
					return false;

				method.SetObject(DataType.ClrFunction, callback);
				return true;
			}

			Table table = self.Type == DataType.String ? StringIndexTable() : null;
			return table != null && cache.TryGet(table, ref method);
		}

		private bool RegisterConcat(ref LuaValue l, ref LuaValue r, ref LuaValue result)
		{
			string joined = JoinNumber(ref l, ref r);

			if (joined != null)
			{
				m_Script.Charge(MemoryMeter.StringBytes(joined.Length));
				RegisterStringWork(joined.Length);
				result.SetObject(DataType.String, joined);
				return true;
			}

			string ls = RegisterText(ref l);
			string rs = RegisterText(ref r);

			if (ls == null || rs == null)
				return false;

			// As ExecConcat counts it.
			if (m_Script.MemoryLimit != 0 && (ls.Length == 0 || rs.Length == 0))
				RegisterStringWork(ls.Length + rs.Length);
			else
			{
				m_Script.Charge(MemoryMeter.StringBytes(ls.Length + rs.Length));
				RegisterStringWork(ls.Length + rs.Length);
			}

			result.SetObject(DataType.String, CoreLib.StringLib.LongText.Concat(ls, rs));
			return true;
		}

		private void RegisterClosure(ref RFunction function, int bp, int register)
		{
			SymbolRef[] symbols = function.Upvalues;
			Upvalue[] upvalues = null;
			m_Script.Charge(MemoryMeter.ClosureBytes + (MemoryMeter.UpvalueBytes + 8) * symbols.Length);

			if (symbols.Length > 0)
			{
				Upvalue[] enclosing = m_ExecutionStack.Peek().Function.Upvalues;
				upvalues = new Upvalue[symbols.Length];

				for (int k = 0; k < symbols.Length; k++)
					upvalues[k] = symbols[k].i_Type == SymbolRefType.Local ? FindUpvalue(bp + symbols[k].i_Index) : enclosing[symbols[k].i_Index];
			}

			Closure closure = new Closure(m_RunningChunk, function.Address, symbols, upvalues) { Register = function.Code };
			m_ValueStack.Items[bp + register].SetObject(DataType.Function, closure);

			if (m_RunningChunk.Hot != null)
				m_RunningChunk.Hot.File.Made(closure);
		}

		private void RegisterNewTable(ref RInstr ins, ref LuaValue result)
		{
			Table table = new Table(ins.N == 0 || m_Script.MemoryLimit != 0 ? m_Script : null);

			if (ins.N != 0)
				table.EnterScript(m_Script); // a table without a script: this one may put integers into it

			if ((ins.B | ins.C) != 0)
				table.ReserveFields(Math.Min((int)ins.B, 4095), Math.Min((int)ins.C, 4095));

			result.SetObject(DataType.Table, table);
		}

		private void RegisterNewObject(ref RInstr ins, ref RNames names, LuaValue[] items, int bp)
		{
			Table table = new Table(ins.N == 0 || m_Script.MemoryLimit != 0 ? m_Script : null);

			if (ins.N != 0)
				table.EnterScript(m_Script); // a table without a script: this one may put integers into it

			if (names.Site == 0)
				names.Site = ConstructorSites.NextId() | int.MinValue;

			table.InitFields(names.Keys, names.Hashes, items, bp + ins.B, names.Positional, names.Site);
			items[bp + ins.A].SetObject(DataType.Table, table);
		}

		[MethodImpl(MethodImplOptions.NoInlining)] // rare: not in the loop
		private void RegisterInitField(Table table, ref LuaValue key, ref LuaValue value)
		{
			RegisterStringWork(ref key);
			TableSet(table, ref key, value);
		}

		private void RegisterInitArray(Table table, int first, int count, bool open, bool last)
		{
			LuaValue[] items = m_ValueStack.Items;

			if (last && !open && count > 0 && !items[first + count - 1].IsSingle)
			{
				// { f(), x = g() }: the last one is a Pack, all the values of f or none.
				for (int k = first; k < first + count - 1; k++)
					table.InitNextArrayKeys(items[k], false);

				if (items[first + count - 1].Type != DataType.Void)
					table.InitNextArrayKeys(items[first + count - 1], true);
			}
			else if (open || last)
			{
				table.InitLastArrayKeys(items, first, count);
			}
			else
			{
				for (int k = first; k < first + count; k++)
					table.InitNextArrayKeys(items[k], false);
			}

			if (last)
				table.EndArrayKeys();
		}

		/// <summary>
		/// What a generic for keeps in three registers, the iterator, its state and the control variable, from its values there.
		/// </summary>
		private void RegisterForEachPrep(int at, bool luau, int closeKey)
		{
			DataType type = m_ValueStack.Items[at].Type;

			if (type == DataType.Function || type == DataType.ClrFunction)
				return;

			if (luau && type == DataType.Table && ((Table)m_ValueStack.Items[at].Object).MetaTable == null)
			{
				m_ValueStack.Items[at + 1].Set(ref m_ValueStack.Items[at]);
				m_ValueStack.Items[at + 2].SetNil();
				m_ValueStack.Items[at].Set(CoreLib.TableIteratorsModule.InOrder.ToLuaValue());
				return;
			}

			for (int k = 0; k < 3; k++)
				m_ValueStack.Push(m_ValueStack.Items[at + k]);

			ExecIterPrep(luau, 3, closeKey);

			for (int k = 2; k >= 0; k--)
				m_ValueStack.Items[at + k].Set(m_ValueStack.Pop());
		}

		/// <summary>
		/// A step of a generic for over next or the iterator of ipairs: 1, 0 at its end, or -1 for any other iterator and
		/// for what the library reports (see FusedIteratorStep).
		/// </summary>
		private int RegisterForEach(int state, int first, int variables)
		{
			LuaValue[] items = m_ValueStack.Items;

			if (items[state].Type != DataType.ClrFunction)
				return -1;

			int id = ((CallbackFunction)items[state].Object).BuiltinId;

			if (id == BuiltinGMatch)
				return RegisterMatchStep(state, first, variables);

			if (items[state + 1].Type != DataType.Table)
				return -1;

			Table table = (Table)items[state + 1].Object;
			ref LuaValue key = ref items[state + 2];
			LuaValue value = default(LuaValue);

			if (id == BuiltinNext)
			{
				LuaValue next = default(LuaValue);
				int steps;

				if (!table.Next(key, ref next, ref value, out steps, ref NextPosition))
					return -1;

				if (steps >= 64)
					RegisterWork(steps);

				if (next.Type == DataType.Nil)
					return 0;

				if (m_Lua55)
					Table.ToIntegerKey(ref next);

				key.Set(ref next);
				items[first].Set(ref next);

				if (variables > 1)
					items[first + 1].Set(ref value);
			}
			else if (id == BuiltinNextIndex)
			{
				if (key.Type == LuaValue.IntegerType)
				{
					// The index of ipairs in a Lua 5.5 script, which looks for a missing element with __index.
					int next = (int)key.Integer + 1;

					if (variables < 2 || !table.TryGetArrayValue(next, ref items[first + 1]))
					{
						value = table.RawGetValue(next);

						if (value.Type == DataType.Nil)
							return table.MetaTable != null ? -1 : 0;

						if (variables > 1)
							items[first + 1].Set(ref value);
					}

					key.SetInteger(next);
					items[first].SetInteger(next);
					goto rest;
				}

				if (key.Type != DataType.Number)
					return -1;

				int index = (int)key.Number + 1;

				if (index <= 1) // see FusedIteratorStep
					index = Interop.Converters.NumericConversions.TruncateToInt32(key.Number) + 1;

				if (variables < 2 || !table.TryGetArrayValue(index, ref items[first + 1]))
				{
					value = table.RawGetValue(index);

					if (value.Type == DataType.Nil)
						return 0;

					if (variables > 1)
						items[first + 1].Set(ref value);
				}

				key.SetNumber(index);
				items[first].SetNumber(index);
			}
			else
			{
				LuaValue next = default(LuaValue);

				if (id != BuiltinInOrder || !StepInOrder(items, state, ref next, ref value))
					return -1;

				if (next.Type == DataType.Nil)
					return 0;

				key.Set(ref next);
				items[first].Set(ref next);

				if (variables > 1)
					items[first + 1].Set(ref value);
			}

			rest:
			if (variables > 2)
				ClearVariables(first, 2, variables);

			return 1;
		}

		/// <summary>
		/// Nil for the variables of a generic for that a step has no value for. SavedPc is that of the IterCall.
		/// </summary>
		private void ClearVariables(int first, int from, int variables)
		{
			if (variables == RInstr.ManyVariables)
			{
				ref CallStackItem frame = ref m_ExecutionStack.Peek();
				variables = frame.Function.Register.Code[frame.SavedPc].C;
				RegisterWork(variables >> 2);
			}

			LuaValue[] items = m_ValueStack.Items;

			for (int k = from; k < variables; k++)
				items[first + k].SetNil();
		}

		/// <summary>
		/// The values of a '...' into the registers from <paramref name="to"/> on; -1 for all. Returns their number.
		/// </summary>
		private int RegisterVarArg(double varArgs, int to, int count, int top)
		{
			int first = ValueStack.VarArgsStart(varArgs);
			int available = ValueStack.VarArgsCount(varArgs);

			if (count < 0)
			{
				count = available;

				if (to + count > top)
				{
					if (to + count > m_ValueStack.Items.Length)
						m_ValueStack.Resize(to + count);

					m_ValueStack.Count = to + count;
					m_RegisterTop = Math.Max(m_RegisterTop, to + count);
				}

				if (count >= 64)
					RegisterWork(count >> 2);
			}

			LuaValue[] items = m_ValueStack.Items;

			for (int k = 0; k < count; k++)
			{
				if (k < available)
					items[to + k].Set(ref items[first + k]);
				else
					items[to + k].SetNil();
			}

			return count;
		}

		/// <summary>
		/// function f(...t): its table, or the values that '...' gives, which are those of the table. Returns their number
		/// when all are wanted.
		/// </summary>
		private int RegisterVarArgTable(RegisterProto p, int pc, int bp)
		{
			RInstr ins = p.Code[pc - 1];
			int top = bp + p.FrameSize;

			// All of the values go to R(A), which is above all that is in use. A number of them can go to locals.
			int at = ins.C < 0 ? bp + ins.A : top;
			LuaValue source = m_ValueStack.Items[bp + ins.B];
			m_ValueStack.Count = at;
			m_ValueStack.Push(source);
			ExecVarArgTable(ins.N != 0);
			int count = RegisterSpread(at);

			if (ins.C < 0)
			{
				m_ValueStack.Resize(Math.Max(top, at + count));
				return count;
			}

			LuaValue[] items = m_ValueStack.Items;

			for (int k = 0; k < ins.C; k++)
			{
				if (k < count)
					items[bp + ins.A + k].Set(ref items[at + k]);
				else
					items[bp + ins.A + k].SetNil();
			}

			m_ValueStack.Resize(top);
			return 0;
		}

		/// <summary>
		/// Puts the values that the result of a call stands for in its place and after it. Returns their number.
		/// </summary>
		private int RegisterSpread(int at)
		{
			ref LuaValue result = ref m_ValueStack.Items[at];

			if (result.IsSingle)
				return 1;

			if (result.Type == DataType.Void)
				return 0;

			m_ValueStack.Count = at + 1;
			int count = ExpandLastArgument(1);
			m_RegisterTop = Math.Max(m_RegisterTop, at + count);

			for (int k = 0; k < count; k++)
			{
				if (!m_ValueStack.Items[at + k].IsSingle)
					m_ValueStack.Items[at + k].Set(ParameterValue(m_ValueStack.Items[at + k]));
			}

			if (count >= 64)
				RegisterWork(count >> 2);

			return count;
		}

		/// <summary>
		/// The values from <paramref name="first"/> on leave a function that stack code or C# called, or that has
		/// handlers. Returns the address to go on at.
		/// </summary>
		private int RegisterReturn(RegisterProto p, int pc, int first, int count, ref int errorPtr)
		{
			ref CallStackItem frame = ref m_ExecutionStack.Peek();
			CallStackItemHandlers handlers = frame.Handlers;

			if (handlers != null && !handlers.ReturnsToPending)
			{
				if (handlers.ProtectedLuaCall && frame.ReturnAddress == ByteCode.RegisterResume)
				{
					// pcall of register code: true and the results take the place of the function.
					LuaValue[] items = m_ValueStack.Items;
					int function = frame.BasePointer - frame.ArgCount - 1;

					if (count >= 64)
						RegisterWork(count >> 2);

					if (m_OpenUpvalues != null)
						CloseUpvalues(frame.BasePointer);

					for (int k = 0; k < count; k++)
						items[function + 1 + k].Set(ref items[first + k]);

					items[function].SetBoolean(true);
					m_ExecutionStack.RemoveLast();
					m_ExecutionStack.Peek().Results = count + 2;
					m_ValueStack.CropAtCount(function + 1 + count);
					return ByteCode.RegisterResume;
				}

				if (handlers.Metamethod && handlers.Continuation == null)
				{
					// The one value of a metamethod.
					LuaValue value = count > 0 ? m_ValueStack.Items[first] : LuaValue.Nil;
					return ReturnValue(ref value);
				}
			}

			if (count == 0)
				m_ValueStack.Push(p.Code[pc - 1].Op == ROp.RetN ? DynValue.EmptyTuple.ToLuaValue() : LuaValue.Void); // return ... is an empty tuple
			else if (count == 1 && handlers == null)
				return ReturnValue(ref m_ValueStack.Items[first]);

			for (int k = 0; k < count; k++)
				m_ValueStack.Push(m_ValueStack.Items[first + k]);

			if (count > 1)
			{
				int next = FusedReturnMany(count, -1, ref errorPtr);

				if (next != NOT_FUSED)
					return next;

				CodeInstruction tuple = new CodeInstruction() { NumVal = count };
				ExecMkTuple(ref tuple);
			}

			// A handler of the return can fail when this frame is gone: at the return, in this chunk.
			errorPtr = ByteCode.AddressOfPosition(p.SourceNumber(pc - 1));
			return ExecRet(p.Code[pc - 1].Op == ROp.Ret0 ? 0 : 1, errorPtr, ref errorPtr);
		}

		/// <summary>
		/// Runs the register frame on top from its SavedPc on, and the functions that it calls and returns to as long
		/// as they have register code. With <paramref name="finishes"/> the instruction before SavedPc first takes its
		/// result from the top of the value stack. Returns the address where the stack code goes on, or a trap.
		/// </summary>
		private int RegisterLoop(ref int errorPtr, bool finishes)
		{
			int resume = ByteCode.RegisterResume;
			DebugContext debug = m_Debug;
			RegisterProto p;
			RInstr[] code;
			LuaValue[] K;
			LuaValue[] items;
			Upvalue[] upvalues;
			int bp, pc;
			// The number of values that the last instruction left, when it left all of them. Until one takes them the count of the
			// stack is their end: a checkpoint can come before every instruction, and what is above the count is gone then.
			int open = 0;
			int address;        // where a method of the stack code goes on
			int first, count;   // the results of a return

			// The operands of the instruction. One set for all: .NET and Mono have a place for each such variable in the
			// frame of the method and clear all of them at every entry, which is every call from C#.
			ref LuaValue l = ref m_ValueStack.Items[0];
			ref LuaValue r = ref l;
			ref LuaValue v = ref l;
			ref LuaValue table = ref l;
			ref LuaValue key = ref l;
			ref LuaValue value = ref l;

			errorPtr = resume;

			if (finishes)
				goto finish_top;

			goto load_top;

		load_top:
			{
				ref CallStackItem frame = ref m_ExecutionStack.Peek();
				EnterChunk(frame.Function);
				p = frame.Function.Register;
				bp = frame.BasePointer;
				pc = frame.SavedPc;
				open = frame.Results - 1;
				frame.Results = 0;
				code = p.Run;
				K = p.K;
				items = m_ValueStack.Items;
				upvalues = frame.Function.Upvalues;
			}

		next:
			while (true)
			{
				if (--debug.Countdown <= 0)
				{
					address = RegisterCheckpoint(p, pc, open);

					if (address != NO_ADDRESS)
						return address;

					items = m_ValueStack.Items;
					code = debug.Listened ? p.Code : p.Run; // a breakpoint may have come
				}

				ref RInstr ins = ref code[pc++];

				switch (ins.Op)
				{
					case ROp.Move:
						items[bp + ins.A].Set(ref items[bp + ins.B]);
						continue;
					case ROp.LoadK:
						items[bp + ins.A].Set(ref K[ins.B]);
						continue;
					case ROp.LoadN:
						items[bp + ins.A].SetNumber(K[ins.B].Number);
						continue;
					case ROp.LoadNil:
						items[bp + ins.A].SetNil();
						continue;
					case ROp.GetUpval:
						items[bp + ins.A].Set(ref upvalues[ins.B].Slot);
						continue;
					case ROp.SetUpval:
						upvalues[ins.B].Slot.Set(ref (ins.A >= 0 ? ref items[bp + ins.A] : ref K[~ins.A]));
						continue;

					case ROp.AddRR:
						{
							l = ref items[bp + ins.B];
							r = ref items[bp + ins.C];

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(l.Number + r.Number);
								continue;
							}
						}
						goto arithmetic;
					case ROp.SubRR:
						{
							l = ref items[bp + ins.B];
							r = ref items[bp + ins.C];

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(l.Number - r.Number);
								continue;
							}
						}
						goto arithmetic;
					case ROp.MulRR:
						{
							l = ref items[bp + ins.B];
							r = ref items[bp + ins.C];

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(l.Number * r.Number);
								continue;
							}
						}
						goto arithmetic;
					case ROp.DivRR:
						{
							l = ref items[bp + ins.B];
							r = ref items[bp + ins.C];

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(l.Number / r.Number);
								continue;
							}
						}
						goto arithmetic;
					case ROp.ModRR:
						{
							l = ref items[bp + ins.B];
							r = ref items[bp + ins.C];

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(Modulo(l.Number, r.Number));
								continue;
							}
						}
						goto arithmetic;
					case ROp.PowRR:
						{
							l = ref items[bp + ins.B];
							r = ref items[bp + ins.C];

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(Power(l.Number, r.Number));
								continue;
							}
						}
						goto arithmetic;
					case ROp.FloorDivRR:
						{
							l = ref items[bp + ins.B];
							r = ref items[bp + ins.C];

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(Math.Floor(l.Number / r.Number));
								continue;
							}
						}
						goto arithmetic;
					case ROp.AddRK:
						{
							l = ref items[bp + ins.B];

							if (l.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(l.Number + K[ins.C].Number);
								continue;
							}
						}
						goto arithmetic;
					case ROp.SubRK:
						{
							l = ref items[bp + ins.B];

							if (l.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(l.Number - K[ins.C].Number);
								continue;
							}
						}
						goto arithmetic;
					case ROp.MulRK:
						{
							l = ref items[bp + ins.B];

							if (l.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(l.Number * K[ins.C].Number);
								continue;
							}
						}
						goto arithmetic;
					case ROp.DivRK:
						{
							l = ref items[bp + ins.B];

							if (l.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(l.Number / K[ins.C].Number);
								continue;
							}
						}
						goto arithmetic;
					case ROp.ModRK:
						{
							l = ref items[bp + ins.B];

							if (l.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(Modulo(l.Number, K[ins.C].Number));
								continue;
							}
						}
						goto arithmetic;
					case ROp.PowRK:
						{
							l = ref items[bp + ins.B];

							if (l.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(Power(l.Number, K[ins.C].Number));
								continue;
							}
						}
						goto arithmetic;
					case ROp.FloorDivRK:
						{
							l = ref items[bp + ins.B];

							if (l.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(Math.Floor(l.Number / K[ins.C].Number));
								continue;
							}
						}
						goto arithmetic;
					case ROp.AddKR:
						{
							r = ref items[bp + ins.C];

							if (r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(K[ins.B].Number + r.Number);
								continue;
							}
						}
						goto arithmetic;
					case ROp.SubKR:
						{
							r = ref items[bp + ins.C];

							if (r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(K[ins.B].Number - r.Number);
								continue;
							}
						}
						goto arithmetic;
					case ROp.MulKR:
						{
							r = ref items[bp + ins.C];

							if (r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(K[ins.B].Number * r.Number);
								continue;
							}
						}
						goto arithmetic;
					case ROp.DivKR:
						{
							r = ref items[bp + ins.C];

							if (r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(K[ins.B].Number / r.Number);
								continue;
							}
						}
						goto arithmetic;
					case ROp.ModKR:
						{
							r = ref items[bp + ins.C];

							if (r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(Modulo(K[ins.B].Number, r.Number));
								continue;
							}
						}
						goto arithmetic;
					case ROp.PowKR:
						{
							r = ref items[bp + ins.C];

							if (r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(Power(K[ins.B].Number, r.Number));
								continue;
							}
						}
						goto arithmetic;
					case ROp.FloorDivKR:
						{
							r = ref items[bp + ins.C];

							if (r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(Math.Floor(K[ins.B].Number / r.Number));
								continue;
							}
						}
						goto arithmetic;
					case ROp.AddI:
						{
							l = ref items[bp + ins.B];
							r = ref items[bp + ins.C];

							if (l.Type == LuaValue.IntegerType && r.Type == LuaValue.IntegerType)
							{
								items[bp + ins.A].SetInteger(unchecked(l.Integer + r.Integer));
								continue;
							}

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(l.Number + r.Number);
								continue;
							}
						}
						goto arithmetic_of_integers;
					case ROp.SubI:
						{
							l = ref items[bp + ins.B];
							r = ref items[bp + ins.C];

							if (l.Type == LuaValue.IntegerType && r.Type == LuaValue.IntegerType)
							{
								items[bp + ins.A].SetInteger(unchecked(l.Integer - r.Integer));
								continue;
							}

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(l.Number - r.Number);
								continue;
							}
						}
						goto arithmetic_of_integers;
					case ROp.MulI:
						{
							l = ref items[bp + ins.B];
							r = ref items[bp + ins.C];

							if (l.Type == LuaValue.IntegerType && r.Type == LuaValue.IntegerType)
							{
								items[bp + ins.A].SetInteger(unchecked(l.Integer * r.Integer));
								continue;
							}

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(l.Number * r.Number);
								continue;
							}
						}
						goto arithmetic_of_integers;
					case ROp.DivI:
						{
							l = ref items[bp + ins.B];
							r = ref items[bp + ins.C];

							if (l.Type == LuaValue.IntegerType && r.Type == LuaValue.IntegerType)
							{
								items[bp + ins.A].SetNumber((double)l.Integer / (double)r.Integer);
								continue;
							}

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(l.Number / r.Number);
								continue;
							}
						}
						goto arithmetic_of_integers;
					case ROp.ModI:
						{
							l = ref items[bp + ins.B];
							r = ref items[bp + ins.C];

							// Of two numbers that are not negative, C#'s result is Lua's.
							if (l.Type == LuaValue.IntegerType && r.Type == LuaValue.IntegerType && l.Integer >= 0 && r.Integer > 0)
							{
								items[bp + ins.A].SetInteger(l.Integer % r.Integer);
								continue;
							}
						}
						goto arithmetic_of_integers;
					case ROp.FloorDivI:
						{
							l = ref items[bp + ins.B];
							r = ref items[bp + ins.C];

							// Of two numbers that are not negative, C#'s result is Lua's.
							if (l.Type == LuaValue.IntegerType && r.Type == LuaValue.IntegerType && l.Integer >= 0 && r.Integer > 0)
							{
								items[bp + ins.A].SetInteger(l.Integer / r.Integer);
								continue;
							}
						}
						goto arithmetic_of_integers;
					case ROp.AddIK:
						{
							l = ref items[bp + ins.B];
							r = ref K[ins.C];

							if (l.Type == LuaValue.IntegerType && r.Type == LuaValue.IntegerType)
							{
								items[bp + ins.A].SetInteger(unchecked(l.Integer + r.Integer));
								continue;
							}

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(l.Number + r.Number);
								continue;
							}
						}
						goto arithmetic_of_integers;
					case ROp.SubIK:
						{
							l = ref items[bp + ins.B];
							r = ref K[ins.C];

							if (l.Type == LuaValue.IntegerType && r.Type == LuaValue.IntegerType)
							{
								items[bp + ins.A].SetInteger(unchecked(l.Integer - r.Integer));
								continue;
							}

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(l.Number - r.Number);
								continue;
							}
						}
						goto arithmetic_of_integers;
					case ROp.MulIK:
						{
							l = ref items[bp + ins.B];
							r = ref K[ins.C];

							if (l.Type == LuaValue.IntegerType && r.Type == LuaValue.IntegerType)
							{
								items[bp + ins.A].SetInteger(unchecked(l.Integer * r.Integer));
								continue;
							}

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(l.Number * r.Number);
								continue;
							}
						}
						goto arithmetic_of_integers;
					case ROp.DivIK:
						{
							l = ref items[bp + ins.B];
							r = ref K[ins.C];

							if (l.Type == LuaValue.IntegerType && r.Type == LuaValue.IntegerType)
							{
								items[bp + ins.A].SetNumber((double)l.Integer / (double)r.Integer);
								continue;
							}

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(l.Number / r.Number);
								continue;
							}
						}
						goto arithmetic_of_integers;
					case ROp.ModIK:
						{
							l = ref items[bp + ins.B];
							r = ref K[ins.C];

							// Of two numbers that are not negative, C#'s result is Lua's.
							if (l.Type == LuaValue.IntegerType && r.Type == LuaValue.IntegerType && l.Integer >= 0 && r.Integer > 0)
							{
								items[bp + ins.A].SetInteger(l.Integer % r.Integer);
								continue;
							}
						}
						goto arithmetic_of_integers;
					case ROp.FloorDivIK:
						{
							l = ref items[bp + ins.B];
							r = ref K[ins.C];

							// Of two numbers that are not negative, C#'s result is Lua's.
							if (l.Type == LuaValue.IntegerType && r.Type == LuaValue.IntegerType && l.Integer >= 0 && r.Integer > 0)
							{
								items[bp + ins.A].SetInteger(l.Integer / r.Integer);
								continue;
							}
						}
						goto arithmetic_of_integers;
					case ROp.PowI:
						{
							l = ref items[bp + ins.B];
							r = ref items[bp + ins.C];

							if (IsNumber(l.Type) && IsNumber(r.Type))
							{
								items[bp + ins.A].SetNumber(Power(ToFloat(ref l), ToFloat(ref r)));
								continue;
							}

							SavePc(pc);
							m_ValueStack.PushCopies(ref l, ref r);
							address = ExecArithmetic55(OpCode.Power, resume);
						}
						goto finish;
					case ROp.LtIJf:
						{
							l = ref (ins.A >= 0 ? ref items[bp + ins.A] : ref K[~ins.A]);
							r = ref (ins.B >= 0 ? ref items[bp + ins.B] : ref K[~ins.B]);

							if (l.Type == LuaValue.IntegerType && r.Type == LuaValue.IntegerType)
							{
								if (!(l.Integer < r.Integer))
									pc += ins.C;

								continue;
							}

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								if (!(l.Number < r.Number))
									pc += ins.C;

								continue;
							}

							if (IsNumber(l.Type) && IsNumber(r.Type))
							{
								if (!NumberLess(ref l, ref r))
									pc += ins.C;

								continue;
							}
						}
						goto comparison_of_others;
					case ROp.LtIJt:
						{
							l = ref (ins.A >= 0 ? ref items[bp + ins.A] : ref K[~ins.A]);
							r = ref (ins.B >= 0 ? ref items[bp + ins.B] : ref K[~ins.B]);

							if (l.Type == LuaValue.IntegerType && r.Type == LuaValue.IntegerType)
							{
								if ((l.Integer < r.Integer))
									pc += ins.C;

								continue;
							}

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								if ((l.Number < r.Number))
									pc += ins.C;

								continue;
							}

							if (IsNumber(l.Type) && IsNumber(r.Type))
							{
								if (NumberLess(ref l, ref r))
									pc += ins.C;

								continue;
							}
						}
						goto comparison_of_others;
					case ROp.LeIJf:
						{
							l = ref (ins.A >= 0 ? ref items[bp + ins.A] : ref K[~ins.A]);
							r = ref (ins.B >= 0 ? ref items[bp + ins.B] : ref K[~ins.B]);

							if (l.Type == LuaValue.IntegerType && r.Type == LuaValue.IntegerType)
							{
								if (!(l.Integer <= r.Integer))
									pc += ins.C;

								continue;
							}

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								if (!(l.Number <= r.Number))
									pc += ins.C;

								continue;
							}

							if (IsNumber(l.Type) && IsNumber(r.Type))
							{
								if (!NumberLessEq(ref l, ref r))
									pc += ins.C;

								continue;
							}
						}
						goto comparison_of_others;
					case ROp.LeIJt:
						{
							l = ref (ins.A >= 0 ? ref items[bp + ins.A] : ref K[~ins.A]);
							r = ref (ins.B >= 0 ? ref items[bp + ins.B] : ref K[~ins.B]);

							if (l.Type == LuaValue.IntegerType && r.Type == LuaValue.IntegerType)
							{
								if ((l.Integer <= r.Integer))
									pc += ins.C;

								continue;
							}

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								if ((l.Number <= r.Number))
									pc += ins.C;

								continue;
							}

							if (IsNumber(l.Type) && IsNumber(r.Type))
							{
								if (NumberLessEq(ref l, ref r))
									pc += ins.C;

								continue;
							}
						}
						goto comparison_of_others;
					case ROp.EqIJf:
					case ROp.EqIJt:
						{
							l = ref (ins.A >= 0 ? ref items[bp + ins.A] : ref K[~ins.A]);
							r = ref (ins.B >= 0 ? ref items[bp + ins.B] : ref K[~ins.B]);
							int equal;

							if (l.Type == LuaValue.IntegerType && r.Type == LuaValue.IntegerType)
							{
								equal = l.Integer == r.Integer ? 1 : 0;
							}
							else
							{
								SavePc(pc);
								equal = RegisterEquals(ref l, ref r);
							}

							if (equal >= 0)
							{
								if (equal == ins.Op - ROp.EqIJf)
									pc += ins.C;

								continue;
							}

							m_ValueStack.PushCopies(ref l, ref r);
							address = ExecEq(ref m_AnyInstruction, resume);
						}
						goto finish;
					case ROp.LenI:
						{
							v = ref items[bp + ins.B];

							if (v.Type == DataType.Table && ((Table)v.Object).MetaTable == null)
								items[bp + ins.A].SetInteger(((Table)v.Object).Length);
							else if (v.Type == DataType.String)
								items[bp + ins.A].SetInteger(((string)v.Object).Length);
							else
								goto case ROp.Len;
						}
						continue;
					case ROp.GetTableI:
						{
							table = ref items[bp + ins.B];
							key = ref (ins.C >= 0 ? ref items[bp + ins.C] : ref K[~ins.C]);

							if (table.Type != DataType.Table || key.Type != LuaValue.IntegerType
								|| !((Table)table.Object).TryGetArrayValue(key.Integer, ref items[bp + ins.A]))
								goto case ROp.GetTable;
						}
						continue;
					case ROp.SetTableI:
						{
							table = ref items[bp + ins.A];
							key = ref (ins.B >= 0 ? ref items[bp + ins.B] : ref K[~ins.B]);
							value = ref (ins.C >= 0 ? ref items[bp + ins.C] : ref K[~ins.C]);

							// Storing the value can raise an error.
							m_ExecutionStack.Peek().SavedPc = pc;

							if (table.Type != DataType.Table || key.Type != LuaValue.IntegerType || value.Type == DataType.Nil
								|| !((Table)table.Object).TrySetArrayValue(key.Integer, ref value))
								goto case ROp.SetTable;
						}
						continue;
					case ROp.Bits:
						{
							l = ref items[bp + ins.B];
							r = ref items[bp + ins.C];

							if (l.Type == LuaValue.IntegerType && r.Type == LuaValue.IntegerType)
							{
								items[bp + ins.A].SetInteger(BitsOf(ins.N, l.Integer, r.Integer));
								continue;
							}

							SavePc(pc);
							m_ValueStack.PushCopies(ref l, ref r);
							address = ExecArithmetic55((OpCode)((int)OpCode.BAnd + ins.N), resume);
						}
						goto finish;
					case ROp.BitNot:
						SavePc(pc);
						m_ValueStack.PushCopy(ref items[bp + ins.B]);
						address = ExecUnary55(OpCode.BNot, resume);
						goto finish;
					case ROp.ForPrepI:
						{
							int a = bp + ins.A;
							l = ref items[a];
							r = ref items[a + 1];
							v = ref items[a + 2];

							// Nearly every loop. ForIntegers would do the same, 64 machine instructions later.
							if (l.Type == LuaValue.IntegerType && r.Type == LuaValue.IntegerType && v.Type == LuaValue.IntegerType && v.Integer == 1)
							{
								long start = l.Integer, to = r.Integer;

								if (start > to)
								{
									pc += ins.C;
									continue;
								}

								l.Integer = unchecked(to - start);
								r.Integer = 1;
								v.Integer = start;
								items[bp + ins.B].SetInteger(start);
								continue;
							}

							int runs = ForIntegers(ref l, ref r, ref v);

							if (runs < 0)
							{
								SavePc(pc);
								address = ForPrep(a, resume, NO_ADDRESS);

								if (address != resume && address != NO_ADDRESS)
									goto transfer; // an error

								items = m_ValueStack.Items;
								runs = address == resume ? 1 : 0;
							}

							if (runs != 0)
								items[bp + ins.B].Set(ref items[a + 2]);
							else
								pc += ins.C;
						}
						continue;
					case ROp.ForLoopI:
						{
							int a = bp + ins.A;
							ref LuaValue counter = ref items[a + 2];

							if (counter.Type == LuaValue.IntegerType)
							{
								// The first of the three is the number of iterations left.
								ulong left = unchecked((ulong)items[a].Integer);

								if (left != 0)
								{
									items[a].Integer = unchecked((long)(left - 1));
									long next = unchecked(counter.Integer + items[a + 1].Integer);
									counter.Integer = next;
									items[bp + ins.B].SetInteger(next);
									pc += ins.C;
								}
							}
							else
							{
								double step = items[a + 1].Number;
								double next = counter.Number + step;

								if (step > 0 ? next <= items[a].Number : items[a].Number <= next)
								{
									counter.Number = next;
									items[bp + ins.B].SetNumber(next);
									pc += ins.C;
								}
							}
						}
						continue;
					case ROp.ToClose:
						SavePc(pc);
						AddPendingClose(ins.B, ref items[bp + ins.A]);
						continue;
					case ROp.CloseFrom:
						if (m_PendingCloseCount > 0)
						{
							// The calls run above the values that a return has ready.
							SavePc(pc);
							ExecClose(ins.A, resume);
							items = m_ValueStack.Items;
						}
						continue;
					case ROp.VarArgTbl:
						SavePc(pc);
						open = RegisterVarArgTable(p, pc, bp);
						items = m_ValueStack.Items;
						continue;
					case ROp.GlobalDef:
						SavePc(pc);
						CheckNewGlobal(ref items[bp + ins.A], (ins.B >= 0 ? items[bp + ins.B] : K[~ins.B]).Object);
						continue;

					case ROp.Unm:
						{
							v = ref items[bp + ins.B];

							if (v.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(-v.Number);
								continue;
							}

							if (v.Type == LuaValue.IntegerType)
							{
								items[bp + ins.A].SetInteger(unchecked(-v.Integer));
								continue;
							}

							SavePc(pc);
							m_ValueStack.PushCopy(ref v);
							address = ExecNeg(ref m_AnyInstruction, resume);
						}
						goto finish;
					case ROp.Not:
						items[bp + ins.A].SetBoolean(!items[bp + ins.B].CastToBool());
						continue;
					case ROp.Len:
						{
							v = ref items[bp + ins.B];

							if (v.Type == DataType.Table && ((Table)v.Object).MetaTable == null)
							{
								items[bp + ins.A].SetNumber(((Table)v.Object).Length);
								continue;
							}

							if (v.Type == DataType.String && ins.Op == ROp.Len)
							{
								items[bp + ins.A].SetNumber(((string)v.Object).Length);
								continue;
							}

							SavePc(pc);
							m_ValueStack.PushCopy(ref v);
							address = ExecLen(ref m_AnyInstruction, resume);
						}
						goto finish;
					case ROp.Concat:
						if (ins.N != 0)
						{
							SavePc(pc);

							if (RegisterJoin(p, pc, bp))
							{
								// The instructions that it did count as before.
								debug.Countdown -= ins.N;
								pc += ins.N;
								continue;
							}
						}

						{
							l = ref (ins.B >= 0 ? ref items[bp + ins.B] : ref K[~ins.B]);
							r = ref (ins.C >= 0 ? ref items[bp + ins.C] : ref K[~ins.C]);
							SavePc(pc);

							if (RegisterConcat(ref l, ref r, ref items[bp + ins.A]))
								continue;

							m_ValueStack.PushCopies(ref l, ref r);
							address = ExecConcat(ref m_AnyInstruction, resume);
						}
						goto finish;
					case ROp.ToStr:
						{
							v = ref items[bp + ins.B];

							if (v.Type == DataType.String || v.Type == DataType.Number)
							{
								items[bp + ins.A].Set(ref v);
								continue;
							}

							SavePc(pc);
							m_ValueStack.PushCopy(ref v);
							address = ExecToStr(0, resume);
						}
						goto finish;
					case ROp.JoinStr:
						SavePc(pc);

						for (int k = 0; k < ins.C; k++)
							m_ValueStack.PushCopy(ref m_ValueStack.Items[bp + ins.B + k]);

						address = ExecToStr(ins.C, resume);
						goto finish;

					case ROp.Jmp:
						pc += ins.C;
						continue;
					case ROp.JmpIf:
						if (items[bp + ins.A].CastToBool())
							pc += ins.C;
						continue;
					case ROp.JmpIfNot:
						if (!items[bp + ins.A].CastToBool())
							pc += ins.C;
						continue;
					case ROp.TestSet:
						if (items[bp + ins.B].CastToBool() == (ins.N != 0))
						{
							items[bp + ins.A].Set(ref items[bp + ins.B]);
							pc += ins.C;
						}
						continue;
					case ROp.LtJf:
						{
							l = ref (ins.A >= 0 ? ref items[bp + ins.A] : ref K[~ins.A]);
							r = ref (ins.B >= 0 ? ref items[bp + ins.B] : ref K[~ins.B]);

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								if (!(l.Number < r.Number))
									pc += ins.C;

								continue;
							}
						}
						goto comparison_of_others;
					case ROp.LtJt:
						{
							l = ref (ins.A >= 0 ? ref items[bp + ins.A] : ref K[~ins.A]);
							r = ref (ins.B >= 0 ? ref items[bp + ins.B] : ref K[~ins.B]);

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								if ((l.Number < r.Number))
									pc += ins.C;

								continue;
							}
						}
						goto comparison_of_others;
					case ROp.LeJf:
						{
							l = ref (ins.A >= 0 ? ref items[bp + ins.A] : ref K[~ins.A]);
							r = ref (ins.B >= 0 ? ref items[bp + ins.B] : ref K[~ins.B]);

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								if (!(l.Number <= r.Number))
									pc += ins.C;

								continue;
							}
						}
						goto comparison_of_others;
					case ROp.LeJt:
						{
							l = ref (ins.A >= 0 ? ref items[bp + ins.A] : ref K[~ins.A]);
							r = ref (ins.B >= 0 ? ref items[bp + ins.B] : ref K[~ins.B]);

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								if ((l.Number <= r.Number))
									pc += ins.C;

								continue;
							}
						}
						goto comparison_of_others;
					case ROp.EqJf:
					case ROp.EqJt:
						{
							l = ref (ins.A >= 0 ? ref items[bp + ins.A] : ref K[~ins.A]);
							r = ref (ins.B >= 0 ? ref items[bp + ins.B] : ref K[~ins.B]);
							int equal;

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								equal = l.Number == r.Number ? 1 : 0;
							}
							else if (l.Type != r.Type && l.Type < DataType.UserData && r.Type < DataType.UserData)
							{
								equal = 0; // x == nil
							}
							else
							{
								SavePc(pc);
								equal = RegisterEquals(ref l, ref r);
							}

							if (equal >= 0)
							{
								if (equal == ins.Op - ROp.EqJf)
									pc += ins.C;

								continue;
							}

							m_ValueStack.PushCopies(ref l, ref r);
							address = ExecEq(ref m_AnyInstruction, resume);
						}
						goto finish;

					case ROp.GetField:
						{
							table = ref items[bp + ins.B];

							if (table.Type == DataType.Table
								&& (p.Caches[ins.C] ?? RegisterCache(p, ins.C)).TryGet((Table)table.Object, ref items[bp + ins.A]))
								continue;

							SavePc(pc);
							address = RegisterMember(p, pc, bp + ins.A, ref table, resume);
							items = m_ValueStack.Items; // a getter can call Lua, which can need a larger stack

							if (address == NO_ADDRESS)
								continue;
						}
						goto finish;
					case ROp.GetTabUp:
						{
							table = ref upvalues[ins.B].Slot;

							if (table.Type == DataType.Table
								&& (p.Caches[ins.C] ?? RegisterCache(p, ins.C)).TryGet((Table)table.Object, ref items[bp + ins.A]))
								continue;

							SavePc(pc);
							address = RegisterMember(p, pc, bp + ins.A, ref table, resume);
							items = m_ValueStack.Items; // a getter can call Lua, which can need a larger stack

							if (address == NO_ADDRESS)
								continue;
						}
						goto finish;
					case ROp.GetTable:
						{
							table = ref items[bp + ins.B];
							key = ref (ins.C >= 0 ? ref items[bp + ins.C] : ref K[~ins.C]);

							if (table.Type == DataType.Table)
							{
								if (key.Type == DataType.Number && ((Table)table.Object).TryGetArrayValue(key.Number, ref items[bp + ins.A]))
									continue;

								m_ExecutionStack.Peek().SavedPc = pc;

								if (RegisterGetTable((Table)table.Object, ref key, ref items[bp + ins.A]))
									continue;
							}

							m_ExecutionStack.Peek().SavedPc = pc;
							address = RegisterIndex(p, pc, ref table, ref key, resume);
						}
						goto finish;
					case ROp.GetTableM:
						{
							SavePc(pc);
							address = RegisterIndexMany(p, pc, bp, open, ref items[bp + ins.B], resume);
						}
						goto finish;
					case ROp.SetTableM:
						{
							SavePc(pc);
							address = RegisterIndexSetMany(p, pc, bp, open, ref items[bp + ins.A], ref (ins.C >= 0 ? ref items[bp + ins.C] : ref K[~ins.C]), resume);
						}
						goto finish;
					case ROp.SetField:
					case ROp.SetTabUp:
						{
							table = ref (ins.Op == ROp.SetField ? ref items[bp + ins.A] : ref upvalues[ins.A].Slot);
							value = ref (ins.C >= 0 ? ref items[bp + ins.C] : ref K[~ins.C]);

							if (table.Type == DataType.Table)
							{
								FieldCache cache = p.Caches[ins.B] ?? RegisterCache(p, ins.B);

								if (value.Type != DataType.Nil && cache.TrySetCached((Table)table.Object, ref value))
									continue;

								SavePc(pc);

								if (RegisterSetField(cache, (Table)table.Object, ref value))
									continue;
							}

							SavePc(pc);
							address = RegisterIndexSetField(p, pc, ref table, ref value, resume);
							items = m_ValueStack.Items; // as a getter, a setter can call Lua

							if (address == NO_ADDRESS)
								continue;
						}
						goto finish;
					case ROp.SetTable:
						{
							table = ref items[bp + ins.A];
							key = ref (ins.B >= 0 ? ref items[bp + ins.B] : ref K[~ins.B]);
							value = ref (ins.C >= 0 ? ref items[bp + ins.C] : ref K[~ins.C]);
							m_ExecutionStack.Peek().SavedPc = pc;

							if (table.Type == DataType.Table && RegisterSetTable((Table)table.Object, ref key, ref value))
								continue;

							address = RegisterIndexSet(p, pc, ref table, ref key, ref value, resume);
						}
						goto finish;
					case ROp.Self:
						{
							ref LuaValue self = ref items[bp + ins.B];
							FieldCache cache = p.Caches[ins.C] ?? RegisterCache(p, ins.C);

							if (self.Type == DataType.Table ? cache.TryGet((Table)self.Object, ref items[bp + ins.A])
								: RegisterSelf(cache, ref self, ref items[bp + ins.A]))
							{
								if (ins.B != ins.A + 1)
									items[bp + ins.A + 1].Set(ref self);

								continue;
							}

							SavePc(pc);
							address = RegisterIndexSelf(p, pc, ref self, ref items[bp + ins.A + 1], resume);
						}
						goto finish;

					case ROp.ForNum:
						{
							v = ref items[bp + ins.A];

							if (v.Type == DataType.Number)
								continue;

							SavePc(pc);
							RegisterToNumber(ref v, ins.B);
						}
						continue;
					case ROp.ForPrep:
						{
							int a = bp + ins.A;
							double counter = items[a + 2].Number;

							if (items[a + 1].Number > 0 ? counter <= items[a].Number : counter >= items[a].Number)
								items[bp + ins.B].SetNumber(counter);
							else
								pc += ins.C;
						}
						continue;
					case ROp.ForLoop:
						{
							// References, so that the bounds of the array are checked once per value.
							int a = bp + ins.A;
							double step = items[a + 1].Number;
							double limit = items[a].Number;
							ref LuaValue counter = ref items[a + 2];
							double next = counter.Number + step;
							counter.Number = next;

							if (step > 0 ? next <= limit : next >= limit)
							{
								items[bp + ins.B].SetNumber(next);
								pc += ins.C;
							}
						}
						continue;
					case ROp.ForEachPrep:
						SavePc(pc);
						RegisterForEachPrep(bp + ins.A, ins.N != 0, ins.B);
						items = m_ValueStack.Items;
						continue;
					case ROp.ForEach:
						{
							m_ExecutionStack.Peek().SavedPc = pc;
							int state = bp + ins.A;
							int step = RegisterForEach(state, bp + ins.B, ins.N);

							if (step > 0)
							{
								pc += 2;
							}
							else if (step == 0)
							{
								pc += ins.C;
							}
							else
							{
								items[state + 3].Set(ref items[state]);
								items[state + 4].Set(ref items[state + 1]);
								items[state + 5].Set(ref items[state + 2]);
							}
						}
						continue;
					case ROp.IterTest:
						if (items[bp + ins.B].Type == DataType.Nil)
							pc += ins.C;
						else
							items[bp + ins.A + 2].Set(ref items[bp + ins.B]);
						continue;

					case ROp.Closure:
						SavePc(pc);
						RegisterClosure(ref p.Functions[ins.Wide], bp, ins.A);
						continue;
					case ROp.Close:
						if (m_OpenUpvalues != null)
							CloseUpvalues(bp + ins.A);
						continue;
					case ROp.NewTable:
						m_ExecutionStack.Peek().SavedPc = pc;
						RegisterNewTable(ref ins, ref items[bp + ins.A]);
						continue;
					case ROp.InitField:
						SavePc(pc);
						RegisterInitField((Table)items[bp + ins.A].Object, ref (ins.B >= 0 ? ref items[bp + ins.B] : ref K[~ins.B]),
							ref (ins.C >= 0 ? ref items[bp + ins.C] : ref K[~ins.C]));
						continue;
					case ROp.NewObject:
						m_ExecutionStack.Peek().SavedPc = pc;
						RegisterNewObject(ref ins, ref p.Names[ins.C], items, bp);
						continue;
					case ROp.InitName:
						SavePc(pc);
						(p.Caches[ins.B] ?? RegisterCache(p, ins.B))
							.Add((Table)items[bp + ins.A].Object, ref (ins.C >= 0 ? ref items[bp + ins.C] : ref K[~ins.C]));
						continue;
					case ROp.InitArray:
						SavePc(pc);
						RegisterInitArray((Table)items[bp + ins.A].Object, bp + ins.B, ins.C >= 0 ? ins.C : open - 1 - ins.C, ins.C < 0, ins.N != 0);

						// { f(), [k] = v, ... }: the values of the '...' are there before the f() goes in, and stay until their turn.
						if (ins.C < 0)
							m_ValueStack.Count = bp + p.FrameSize;

						continue;
					case ROp.VarArg:
						SavePc(pc);
						open = RegisterVarArg(items[bp + ins.B].Number, bp + ins.A, ins.C, bp + p.FrameSize);
						items = m_ValueStack.Items;
						continue;

					case ROp.LastArgs:
						items[bp + ins.A].Set(ref items[bp + ins.B]);
						open = 1;
						continue;

					case ROp.Open:
						open = ins.N == 0 ? ins.B : open + ins.B;
						continue;

					case ROp.LoadKX:
						items[bp + ins.A].Set(ref K[ins.Wide]);
						continue;
					case ROp.JmpX:
						pc = ins.Wide;
						continue;

					case ROp.Pack:
						RegisterPack(bp + ins.A, bp + ins.B, open, bp + p.FrameSize);
						continue;

					case ROp.Call:
					case ROp.IterCall:
					case ROp.CallT:
						{
							int a = bp + ins.A;
							int arguments = ins.N >= 0 ? ins.N : open - 1 - ins.N;
							ref LuaValue function = ref items[a];
							RegisterProto callee = function.Type == DataType.Function ? RegisterCodeOf((Closure)function.Object) : null;
							m_ExecutionStack.Peek().SavedPc = pc;

							if (callee == null && function.Type == DataType.Table)
							{
								callee = RegisterCallable(a, ref arguments, bp + p.FrameSize);
								items = m_ValueStack.Items;
								function = ref items[a];
							}

							if (callee == null || (ins.Op == ROp.CallT && (a > m_Script.Options.TailCallOptimizationThreshold
								|| m_ExecutionStack.Count > m_Script.Options.TailCallOptimizationThreshold)))
							{
								m_ValueStack.Count = a + 1 + arguments;

								if (ins.N < 0 && arguments > 0 && !items[a + arguments].IsSingle)
								{
									// The last argument is '...' (LastArgs).
									if (arguments == 2 && function.Type == DataType.ClrFunction && SelectVarArgs())
									{
										address = ins.Op == ROp.CallT ? resume + 2 : resume;
										goto finish;
									}

									arguments = RegisterExpand(arguments);
									items = m_ValueStack.Items;
								}

								if (items[a].Type == DataType.ClrFunction)
								{
									int id = ((CallbackFunction)items[a].Object).BuiltinId;

									if (id >= BuiltinLen && id < BuiltinNext && ins.Op == ROp.Call && ins.C >= 0 && ins.N >= 0
										&& RegisterLibrary(id, a + 1, arguments, bp + ins.B, ins.C))
									{
										m_ValueStack.Count = bp + p.FrameSize;
										continue;
									}

									address = RegisterClrFunction(p, pc, bp, a, arguments, resume);

									if (address == CALL_DONE)
									{
										items = m_ValueStack.Items;
										continue;
									}

									if (address != NOT_DIRECT)
										goto finish;
								}

								int depth = m_ExecutionStack.Count;

								// The tail call can remove this frame before it fails, and another one is on top then.
								if (ins.Op == ROp.CallT)
									errorPtr = ByteCode.AddressOfPosition(p.SourceNumber(pc - 1));

								address = Internal_ExecCall(arguments, ins.Op == ROp.CallT ? resume + 2 : resume, null, null, p.IsFlagged(pc - 1), ByteCode.RegisterCall);
								errorPtr = resume;

								if (address == RESULTS_TRAP && m_ResultsFunction == a && m_ExecutionStack.Count == depth && debug.Watcher == null)
								{
									// The results of a C# function are above its arguments.
									first = m_FirstResult;
									count = m_ValueStack.Count - first;
									m_RegisterTop = Math.Max(m_RegisterTop, m_ValueStack.Count);
									items = m_ValueStack.Items;

									if (count >= 64)
										RegisterWork(count >> 2);

									RegisterResults(first, a, count);

									first = a;
									goto returned;
								}

								// The tail call optimisation has removed this frame.
								if (ins.Op == ROp.CallT && m_ExecutionStack.Count < depth)
									goto transfer;

								goto finish;
							}

							// From register code to register code.
							Closure closure = (Closure)function.Object;

							if (ins.N < 0 && arguments > 0 && !items[a + arguments].IsSingle)
							{
								arguments += RegisterVarArg(items[a + arguments].Number, a + arguments, -1, bp + p.FrameSize) - 1;
								items = m_ValueStack.Items;
							}

							int cCalls = m_ExecutionStack.Peek().CCalls;
							int top = a + 1 + callee.FrameSize;

							if (arguments >= 64)
								RegisterWork(arguments >> 2);

							if (callee.VarArgs >= 0)
								top += arguments;

							// Before the call has a frame: Grow measures the memory, and looks at the registers of every frame.
							if (top > items.Length)
							{
								m_ValueStack.Resize(top);
								items = m_ValueStack.Items;
							}

							{
								ref CallStackItem frame = ref m_ExecutionStack.Push();
								frame.BasePointer = a + 1;
								frame.ArgCount = 0;
								frame.ReturnAddress = ins.Op == ROp.CallT ? resume + 2 : resume;
								frame.Debug_EntryPoint = closure.EntryPointByteCodeLocation;
								frame.Function = closure;
								frame.Flags = CallStackItemFlags.RegisterCall | CallStackItemFlags.RegisterFrame;
								frame.CCalls = cCalls;

								if (callee.VarArgs >= 0)
								{
									frame.BasePointer = a + 1 + arguments;
									frame.ArgCount = arguments;
									m_ValueStack.Count = a + 1 + arguments;
									RegisterStart(callee);
									goto load_top;
								}
							}

							EnterChunk(closure);
							bp = a + 1;
							p = callee;
							code = p.Run;
							K = p.K;
							pc = 0;
							upvalues = closure.Upvalues;

							for (int k = arguments; k < p.Parameters; k++)
								items[bp + k].SetNil();

							m_ValueStack.Count = top;

							if (top > m_RegisterTop)
								m_RegisterTop = top;
						}
						continue;

					case ROp.Ret1:
						{
							ref CallStackItem frame = ref m_ExecutionStack.Peek();

							// One value, the usual return, goes straight to where the caller wants it.
							ref LuaValue result = ref (ins.A >= 0 ? ref items[bp + ins.A] : ref K[~ins.A]);

							if ((frame.Flags & CallStackItemFlags.RegisterCall) == 0)
							{
								if (frame.Handlers == null)
								{
									address = RegisterReturnOne(ref result);
									goto transfer;
								}

								frame.SavedPc = pc;
								m_ValueStack.PushCopy(ref result);
								first = m_ValueStack.Count - 1;
								items = m_ValueStack.Items;
								count = 1;
								goto leave;
							}

							if (m_OpenUpvalues != null && m_OpenUpvalues.Index >= bp)
								CloseUpvalues(bp);

							int function = bp - frame.ArgCount - 1;
							m_ExecutionStack.RemoveRegisterCall();
							frame = ref m_ExecutionStack.Peek();
							EnterChunk(frame.Function);
							p = frame.Function.Register;
							pc = frame.SavedPc;
							bp = frame.BasePointer;
							code = p.Run;
							K = p.K;
							upvalues = frame.Function.Upvalues;
							m_ValueStack.Count = bp + p.FrameSize;
							ref RInstr call = ref code[pc - 1];

							if (call.C == 1 && call.Op != ROp.CallT)
							{
								items[bp + call.B].Set(ref result);
								continue;
							}

							items[function].Set(ref result);
							first = function;
							count = 1;
						}
						goto returned;
					case ROp.Ret0:
						{
							ref CallStackItem frame = ref m_ExecutionStack.Peek();

							if ((frame.Flags & CallStackItemFlags.RegisterCall) == 0 && frame.Handlers == null)
							{
								address = RegisterReturnNone();
								goto transfer;
							}

							frame.SavedPc = pc;
							first = bp;
							count = 0;
						}
						goto leave;
					case ROp.RetN:
						SavePc(pc);
						first = bp + ins.A;
						count = ins.C >= 0 ? ins.C : open - 1 - ins.C;
						goto leave;

					default:
						// Not a case of its own, and no way back into the switch: either made every script slower.
						if (ins.Op != ROp.Trap)
							throw new InternalErrorException("register opcode {0}", ins.Op);

						RegisterTrap(p, pc - 1, open);

						// The instruction that the trap stands for, from Code. The checkpoint after it gives the loop Run back.
						items = m_ValueStack.Items;
						code = p.Code;
						pc--;
						debug.PassTrap();
						continue;
				}

			arithmetic:
				{
					// Not two numbers: strings, metamethods and errors.
					int op = ins.Op - ROp.AddRR;
					SavePc(pc);
					m_ValueStack.PushCopies(ref (op >= 14 ? ref K[ins.B] : ref items[bp + ins.B]),
						ref (op >= 7 && op < 14 ? ref K[ins.C] : ref items[bp + ins.C]));
					address = ExecArithmetic(StackArithmetic(op % 7), resume);
				}
				goto finish;

			comparison_of_others:
				{
					// One place for the eight instructions keeps this method small.
					int op = ins.Op - (ins.Op <= ROp.LeIJt ? ROp.LtIJf : ROp.LtJf);

					if (l.Type == DataType.String && r.Type == DataType.String)
					{
						if (CompareTexts((string)l.Object, (string)r.Object, op >= 2) == ((op & 1) != 0))
							pc += ins.C;

						continue;
					}

					SavePc(pc);
					m_ValueStack.PushCopies(ref l, ref r);
					address = op < 2 ? ExecLess(ref m_AnyInstruction, resume) : ExecLessEq(ref m_AnyInstruction, resume);
				}
				goto finish;

			arithmetic_of_integers:
				{
					// An integer and a float, or as above.
					int op = ins.Op - ROp.AddI;
					l = ref items[bp + ins.B];
					r = ref (op >= 6 ? ref K[ins.C] : ref items[bp + ins.C]);
					op %= 6;

					if (MixedArithmetic(op, ref l, ref r, ref items[bp + ins.A]))
						continue;

					SavePc(pc);
					m_ValueStack.PushCopies(ref l, ref r);
					address = ExecArithmetic55(StackArithmeticOfIntegers(op), resume);
				}
				goto finish;

			leave:
				{
					ref CallStackItem frame = ref m_ExecutionStack.Peek();

					if ((frame.Flags & CallStackItemFlags.RegisterCall) == 0)
					{
						address = RegisterReturn(p, pc, first, count, ref errorPtr);
						goto transfer;
					}

					if (m_OpenUpvalues != null && m_OpenUpvalues.Index >= bp)
						CloseUpvalues(bp);

					int function = bp - frame.ArgCount - 1;

					// As ExecRet: return n, f(n - 1) copies all of them again at every level.
					if (count >= 64)
						RegisterWork(count >> 2);

					for (int k = 0; k < count; k++)
						items[function + k].Set(ref items[first + k]);

					first = function;
					m_ExecutionStack.RemoveRegisterCall();
					frame = ref m_ExecutionStack.Peek();
					EnterChunk(frame.Function);
					p = frame.Function.Register;
					pc = frame.SavedPc;
					bp = frame.BasePointer;
					code = p.Run;
					K = p.K;
					upvalues = frame.Function.Upvalues;
				}

			returned:
				{
					// The caller has the results in the place of the function and after it.
					ref RInstr call = ref code[pc - 1];
					int top = bp + p.FrameSize;

					if (call.Op == ROp.CallT)
					{
						m_ValueStack.Count = Math.Max(top, first + count);
						goto leave;
					}

					if (call.C < 0)
					{
						open = count;
						m_ValueStack.Count = Math.Max(top, first + count);
						continue;
					}

					m_ValueStack.Count = top;

					for (int k = 0; k < call.C; k++)
					{
						if (k < count)
							items[bp + call.B + k].Set(ref items[first + k]);
						else
							items[bp + call.B + k].SetNil();
					}
				}
				continue;

			finish:
				// A method of the stack code ran for the instruction before pc. When it is done its result is on top.
				if (address == resume)
					goto finish_instruction;

				if (address == resume + 2)
				{
					// return f() of a C# function
					first = m_ValueStack.Count - 1;
					count = RegisterSpread(first);
					items = m_ValueStack.Items;
					goto leave;
				}

			transfer:
				if (address == RESULTS_TRAP)
					address = UseResults(ref errorPtr);

				if (address == resume)
					goto finish_top;

				if (address >= 0)
				{
					RegisterProto entered = m_ExecutionStack.Peek().Function.Chunk.RegisterCodeAt(address);

					if (entered != null)
					{
						errorPtr = resume;
						RegisterStart(entered);
						goto load_top;
					}
				}

				return address;
			}

		finish_top:
			{
				errorPtr = resume;
				ref CallStackItem frame = ref m_ExecutionStack.Peek();
				EnterChunk(frame.Function);
				p = frame.Function.Register;
				bp = frame.BasePointer;
				pc = frame.SavedPc;
				code = p.Run;
				K = p.K;
				upvalues = frame.Function.Upvalues;
			}
			goto finish_instruction;

		finish_instruction:
			{
				ref RInstr done = ref code[pc - 1];

				if (done.Op != ROp.Call || (uint)done.C > 1u || !RegisterFinishCall(ref done, bp, bp + p.FrameSize))
				{
					// Copies: a variable whose address goes to a method stays in memory for the whole loop, on .NET and in the C++
					// of il2cpp, and each instruction then waits for the one before it to store pc.
					int finishedPc = pc, finishedOpen = open;
					RegisterFinish(p, bp, ref finishedPc, ref finishedOpen);
					pc = finishedPc;
					open = finishedOpen;
				}

				items = m_ValueStack.Items;
			}
			goto next;
		}

		/// <summary>
		/// <see cref="ExpandLastArgument"/> for a call out of register code. The values count here: math.max(...) goes over them
		/// and is no call for <see cref="Internal_ExecCall"/>.
		/// </summary>
		private int RegisterExpand(int arguments)
		{
			arguments = ExpandLastArgument(arguments);
			m_RegisterTop = Math.Max(m_RegisterTop, m_ValueStack.Count);

			if (arguments >= 64)
				RegisterWork(arguments >> 2);

			return arguments;
		}

		/// <summary>
		/// A call of a table whose __call is a function with register code: puts that function in the table's place and
		/// the table before the arguments, and returns the code. Null, with nothing changed, for all others.
		/// </summary>
		private RegisterProto RegisterCallable(int at, ref int arguments, int top)
		{
			LuaValue function;

			if (!GetMetamethodRaw(m_ValueStack.Items[at], "__call", MetaCall, out function) || function.Type != DataType.Function)
				return null;

			RegisterProto callee = RegisterCodeOf((Closure)function.Object);

			if (callee == null)
				return null;

			// The last argument can be '...' (LastArgs).
			if (arguments > 0 && !m_ValueStack.Items[at + arguments].IsSingle)
				arguments += RegisterVarArg(m_ValueStack.Items[at + arguments].Number, at + arguments, -1, top) - 1;

			arguments++;

			if (at + arguments >= m_ValueStack.Items.Length)
			{
				m_ValueStack.Resize(at + arguments + 1);
			}

			// The last argument can come to lie one above the registers, and the call that follows can measure the memory.
			if (m_ValueStack.Count < at + arguments + 1)
				m_ValueStack.Count = at + arguments + 1;

			LuaValue[] items = m_ValueStack.Items;

			for (int k = at + arguments; k > at; k--)
				items[k].Set(ref items[k - 1]);

			items[at].Set(function);
			m_RegisterTop = Math.Max(m_RegisterTop, at + arguments + 1);
			return callee;
		}

		/// <summary>
		/// Register code goes from function to function without the stack loop, which does this too: the running chunk is
		/// that of the frame on top. Comparing first saves the write of a reference.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private void EnterChunk(Closure function)
		{
			ByteCode chunk = function.Chunk;

			if (chunk != m_RunningChunk)
				m_RunningChunk = chunk;
		}

		// null for one that has none yet, or that another script owns: the general call finds that out.
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private RegisterProto RegisterCodeOf(Closure closure)
		{
			return closure.OwnerScript == m_Script ? closure.Register : null;
		}

		// Not inlined, and asks for the types itself: in the loop its variables cost each call 2%, and what it inlines makes .NET
		// stop inlining in the instructions of a call.

		/// <summary>
		/// The operators from ROp.AddI on. False when one of the two is no number, and for an integer division by zero.
		/// </summary>
		[MethodImpl(MethodImplOptions.NoInlining)]
		private static bool MixedArithmetic(int op, ref LuaValue l, ref LuaValue r, ref LuaValue result)
		{
			if (!IsNumber(l.Type) || !IsNumber(r.Type))
				return false;

			if (l.Type == LuaValue.IntegerType && r.Type == LuaValue.IntegerType)
				return NumberArithmetic(StackArithmeticOfIntegers(op), ref l, ref r, ref result);

			double x = l.Type == LuaValue.IntegerType ? (double)l.Integer : l.Number;
			double y = r.Type == LuaValue.IntegerType ? (double)r.Integer : r.Number;

			switch (op)
			{
				case 0: x += y; break;
				case 1: x -= y; break;
				case 2: x *= y; break;
				case 3: x /= y; break;
				case 4: x = LuaInteger.Modulo(x, y); break;
				default: x = Math.Floor(x / y); break;
			}

			result.SetNumber(x);
			return true;
		}

		private static OpCode StackArithmeticOfIntegers(int op)
		{
			switch (op)
			{
				case 0: return OpCode.Add;
				case 1: return OpCode.Sub;
				case 2: return OpCode.Mul;
				case 3: return OpCode.Div;
				case 4: return OpCode.Mod55;
				default: return OpCode.IDiv;
			}
		}

		private static long BitsOf(int op, long l, long r)
		{
			switch (op)
			{
				case 0: return l & r;
				case 1: return l | r;
				case 2: return l ^ r;
				case 3: return LuaInteger.ShiftLeft(l, r);
				default: return LuaInteger.ShiftRight(l, r);
			}
		}

		private static OpCode StackArithmetic(int op)
		{
			switch (op)
			{
				case 0: return OpCode.Add;
				case 1: return OpCode.Sub;
				case 2: return OpCode.Mul;
				case 3: return OpCode.Div;
				case 4: return OpCode.Mod;
				case 5: return OpCode.Power;
				default: return OpCode.FloorDiv;
			}
		}

		/// <summary>
		/// <see cref="RegisterFinish"/> for a call that wants no result or one, as most calls of a C# function do. False, with
		/// nothing changed, when what is there is not that.
		/// </summary>
		/// <remarks>Apart, and without a LuaValue of its own: RegisterFinish clears the room of its copies at each entry.</remarks>
		private bool RegisterFinishCall(ref RInstr ins, int bp, int top)
		{
			ValueStack stack = m_ValueStack;
			ref LuaValue result = ref stack.Items[stack.Count - 1];

			if (!result.IsSingle || m_ExecutionStack.Peek().Results != 0)
				return false;

			if (ins.C != 0)
				stack.Items[bp + ins.B].Set(ref result);

			// Resize, without two calls. The room for the registers is there.
			for (int k = stack.Count - 1; k >= top; k--)
				stack.Items[k].StoreObject(null);

			stack.Count = top;
			return true;
		}

		/// <summary>
		/// Gives the instruction before <paramref name="pc"/> the result that a method of the stack code, or a function
		/// that it called, left on top of the value stack.
		/// </summary>
		private void RegisterFinish(RegisterProto p, int bp, ref int pc, ref int open)
		{
			ref RInstr ins = ref p.Code[pc - 1];
			int top = bp + p.FrameSize;

			switch (ins.Op)
			{
				case ROp.SetField:
				case ROp.SetTable:
				case ROp.SetTableI:
				case ROp.SetTabUp:
				case ROp.SetTableM:
					break;
				case ROp.LtJf:
				case ROp.LtJt:
				case ROp.LtIJf:
				case ROp.LtIJt:
					if (m_ValueStack.Peek().CastToBool() == (ins.Op == ROp.LtJt || ins.Op == ROp.LtIJt))
						pc += ins.C;
					break;
				case ROp.EqJf:
				case ROp.EqJt:
				case ROp.EqIJf:
				case ROp.EqIJt:
					if (m_ValueStack.Peek().CastToBool() == (ins.Op == ROp.EqJt || ins.Op == ROp.EqIJt))
						pc += ins.C;
					break;
				case ROp.LeJf:
				case ROp.LeJt:
				case ROp.LeIJf:
				case ROp.LeIJt:
					// ExecLessEq leaves true below the result of an __lt with the operands swapped.
					if ((m_ValueStack.Peek().CastToBool() != m_ValueStack.Peek(1).CastToBool()) == (ins.Op == ROp.LeJt || ins.Op == ROp.LeIJt))
						pc += ins.C;
					break;
				case ROp.Call:
				case ROp.IterCall:
					{
						ref CallStackItem frame = ref m_ExecutionStack.Peek();
						int from = bp + ins.A;
						int wanted = ins.C;
						int count = frame.Results - 1;
						frame.Results = 0;

						if (count < 0)
						{
							ref LuaValue result = ref m_ValueStack.Peek();

							if (wanted == 0)
								break;

							if (wanted == 1 && result.IsSingle)
							{
								m_ValueStack.Items[bp + ins.B].Set(ref result);
								break;
							}

							if (wanted > 0 && result.Object == m_ValueStack)
							{
								// The part of '...' that select gives: only what is asked for.
								RegisterVarArg(result.Number, bp + ins.B, wanted, top);
								break;
							}

							DynValue tuple = result.Type == DataType.Tuple ? result.Object as DynValue : null;

							if (wanted > 0 && tuple != null)
							{
								// The results of a library function, without a copy in between.
								DynValue[] values = tuple.Tuple;

								for (int k = 0; k < wanted; k++)
									m_ValueStack.Items[bp + ins.B + k].Set(k < values.Length ? ParameterValue(values[k].ToLuaValue()) : LuaValue.Nil);

								break;
							}

							count = RegisterSpread(m_ValueStack.Count - 1);
						}

						if (wanted < 0)
						{
							open = count;
							m_ValueStack.Resize(Math.Max(top, from + count));
							return;
						}

						LuaValue[] items = m_ValueStack.Items;

						for (int k = 0; k < wanted; k++)
						{
							if (k < count)
								items[bp + ins.B + k].Set(ref items[from + k]);
							else
								items[bp + ins.B + k].SetNil();
						}
					}
					break;
				default:
					{
						ref LuaValue v = ref m_ValueStack.Peek();

						if (v.IsSingle)
							m_ValueStack.Items[bp + ins.A].Set(ref v);
						else
							m_ValueStack.Items[bp + ins.A].Set(ParameterValue(v));
					}
					break;
			}

			m_ValueStack.Resize(top);
		}
	}
}
