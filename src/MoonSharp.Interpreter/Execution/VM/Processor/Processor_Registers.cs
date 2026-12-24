using System;
using MoonSharp.Interpreter.Debugging;

namespace MoonSharp.Interpreter.Execution.VM
{
	// SPIKE (branch spike/register-vm-2): runs the register code of RegisterProto.cs.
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

		readonly Instruction m_ReturnMany = new Instruction(null) { OpCode = OpCode.MkTuple };

		private void ClearRegisters()
		{
			int count = m_ValueStack.Count;

			if (m_RegisterTop > count)
				Array.Clear(m_ValueStack.Items, count, Math.Min(m_RegisterTop, m_ValueStack.Items.Length) - count);

			m_RegisterTop = 0;

			// A callback from C# has ended, or a coroutine waits: the frame below goes on with its registers.
			for (int level = 0; level < m_ExecutionStack.Count; level++)
			{
				ref CallStackItem frame = ref m_ExecutionStack.Peek(level);

				if ((frame.Flags & CallStackItemFlags.RegisterFrame) != 0)
				{
					m_RegisterTop = frame.BasePointer + frame.Function.Register.FrameSize;
					break;
				}
			}
		}

		/// <summary>
		/// The address of the stack instruction that register code stands for at <paramref name="address"/>, when that
		/// is one of the return addresses of register code (ByteCode.EmitRegisterReturns) or the one before it; else
		/// <paramref name="address"/>. The frame is the one at <paramref name="level"/> or the first script function below.
		/// </summary>
		private int StackAddress(int address, int level = 0)
		{
			if ((uint)(address - m_RootChunk.RegisterBase) >= 6u)
				return address;

			for (; level < m_ExecutionStack.Count; level++)
			{
				ref CallStackItem frame = ref m_ExecutionStack.Peek(level);

				if ((frame.Flags & CallStackItemFlags.RegisterFrame) != 0)
					return frame.Function.Register.Stack[Math.Max(frame.SavedPc - 1, 0)];
			}

			return address;
		}

		/// <summary>
		/// Fills in what a call from register code to register code leaves out of the frame of the callee.
		/// </summary>
		private ref CallStackItem CompleteFrame(int level)
		{
			ref CallStackItem frame = ref m_ExecutionStack.Peek(level);

			if ((frame.Flags & CallStackItemFlags.RegisterFrame) != 0 && frame.Debug_Symbols == null)
			{
				frame.Debug_Symbols = frame.Function.Register.Symbols;
				frame.Upvalues = frame.Function.Upvalues;

				if (frame.CallingSourceRef == null)
					frame.CallingSourceRef = m_RootChunk.Code[StackAddress(m_RootChunk.RegisterBase, level + 1)].SourceCodeRef;
			}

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
			int bp = p.VarArgs >= 0 ? frame.BasePointer : from;
			int top = bp + p.FrameSize;

			if (top > m_ValueStack.Items.Length)
				m_ValueStack.Resize(top);

			LuaValue[] items = m_ValueStack.Items;
			int parameters = p.Parameters;

			for (int k = 0; k < parameters; k++)
			{
				if (k >= arguments)
					items[bp + k] = LuaValue.Nil;
				else if (!items[from + k].IsSingle)
					items[bp + k] = ParameterValue(items[from + k]);
				else if (from != bp)
					items[bp + k] = items[from + k];
			}

			if (p.VarArgs >= 0)
			{
				// The arguments stay where they are, below the frame, as in ExecArgs.
				int count = arguments;

				if (count > 0 && items[from + count - 1].Type == DataType.Void)
					count--;

				for (int k = parameters; k < count; k++)
				{
					if (!items[from + k].IsSingle)
						items[from + k] = ParameterValue(items[from + k]);
				}

				items[bp + p.VarArgs] = m_ValueStack.VarArgs(from + parameters, Math.Max(0, count - parameters));
			}
			else
			{
				frame.BasePointer = bp;
				frame.ArgCount = 0;
			}

			if (p.IsChunk)
				items[bp] = frame.Function.Upvalues[0].Get();

			frame.Flags |= CallStackItemFlags.RegisterFrame;
			frame.SavedPc = 0;
			frame.Results = 0;
			frame.Function.Register = p;
			m_ValueStack.Count = top;

			if (top > m_RegisterTop)
				m_RegisterTop = top;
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
		/// Whether local <paramref name="index"/> of a script function's frame has a value now.
		/// </summary>
		private bool IsDeclared(ref CallStackItem frame, int index)
		{
			return (frame.Flags & CallStackItemFlags.RegisterFrame) != 0
				? IsInScope(frame.Function.Register, index, frame.SavedPc - 1)
				: !m_ValueStack[frame.BasePointer + index].IsUndeclared;
		}

		/// <summary>
		/// The slow path of the countdown: <see cref="ExecutionCheckpoint"/>, and the way out of register code for a
		/// debugger, at the start of a statement. Returns the address to leave to, or NO_ADDRESS.
		/// </summary>
		private int RegisterCheckpoint(RegisterProto p, int pc, int open)
		{
			ref CallStackItem frame = ref m_ExecutionStack.Peek();
			frame.SavedPc = pc;

			if (ExecutionCheckpoint(null, m_RootChunk.RegisterBase + 5))
			{
				m_ExecutionStack.Peek().Results = open + 1;
				m_ValueStack.Push(DynValue.NewForcedYieldReq().ToLuaValue());
				return YIELD_SPECIAL_TRAP;
			}

			if (m_Debug.ActiveDebugger != null)
			{
				foreach (RStatement s in p.Statements)
				{
					if (s.Pc == pc)
					{
						frame = ref CompleteFrame(0);
						frame.Flags &= ~(CallStackItemFlags.RegisterFrame | CallStackItemFlags.RegisterCall);
						m_ValueStack.CropAtCount(frame.BasePointer + p.Locals + s.Temporaries);

						for (int k = 0; k < p.Locals; k++)
						{
							if (!IsInScope(p, k, pc))
								m_ValueStack.Items[frame.BasePointer + k].SetUndeclared();
						}

						return s.Address;
					}
				}
			}

			return NO_ADDRESS;
		}

		private FieldCache RegisterCache(RegisterProto p, int pc, int index)
		{
			Instruction i = m_RootChunk.Code[p.Stack[pc - 1]];
			return p.Caches[index] = i.Cache ?? (i.Cache = new FieldCache(i.Value.String));
		}

		/// <summary>
		/// Two values are equal: 1, or not: 0. -1 when a metamethod could say it.
		/// </summary>
		private int RegisterEquals(ref LuaValue l, ref LuaValue r)
		{
			if (l.Type != r.Type)
				return l.Type == DataType.UserData || r.Type == DataType.UserData ? -1 : 0;

			switch (l.Type)
			{
				case DataType.String:
					return StringEquals((string)l.Object, (string)r.Object) ? 1 : 0;
				case DataType.Table:
				case DataType.UserData:
					return ReferenceEquals(l.Object, r.Object) ? 1 : -1;
				default:
					return LuaValue.RawEquals(ref l, ref r) ? 1 : 0;
			}
		}

		private bool RegisterGetTable(Table table, ref LuaValue key, ref LuaValue value)
		{
			if (key.Type == DataType.Number && table.TryGetArrayValue(key.Number, ref value))
				return true;

			StringWork(ref key);
			LuaValue v = table.RawGetValue(ref key);

			if (v.Type == DataType.Nil)
			{
				if (table.MetaTable != null)
					return false;

				v = LuaValue.Nil;
			}

			value = v;
			return true;
		}

		private bool RegisterSetTable(Table table, ref LuaValue key, ref LuaValue value)
		{
			if (key.Type == DataType.Number && value.Type != DataType.Nil && table.TrySetArrayValue(key.Number, ref value))
				return true;

			if (table.MetaTable != null)
				return false;

			StringWork(ref key);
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
		private int RegisterIndexSet(RegisterProto p, int pc, LuaValue table, LuaValue key, LuaValue value, int resume)
		{
			Instruction i = m_RootChunk.Code[p.Stack[pc - 1]];
			m_ValueStack.Push(value);

			if (i.NumVal == 1 && i.NumVal2 == 0)
				m_ValueStack.Push(LuaValue.Nil);
			else if (i.NumVal != 0 || i.NumVal2 != 0)
				i = new Instruction(i.SourceCodeRef) { OpCode = i.OpCode, Value = i.Value, Cache = i.Cache }; // one of several targets

			m_ValueStack.Push(table);

			if (i.Value == null)
				m_ValueStack.Push(key);

			return ExecIndexSet(i, resume);
		}

		private int RegisterIndex(RegisterProto p, int pc, LuaValue table, LuaValue key, int resume)
		{
			Instruction i = m_RootChunk.Code[p.Stack[pc - 1]];
			m_ValueStack.Push(table);

			if (i.Value == null)
				m_ValueStack.Push(key);

			return ExecIndex(i, resume);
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

				method = LuaValue.FromObject(DataType.ClrFunction, callback);
				return true;
			}

			Table table = self.Type == DataType.String ? StringIndexTable() : null;
			return table != null && cache.TryGet(table, ref method);
		}

		private bool RegisterConcat(ref LuaValue l, ref LuaValue r, ref LuaValue result)
		{
			string ls = l.CastToString();
			string rs = r.CastToString();

			if (ls == null || rs == null)
				return false;

			StringWork(ls.Length + rs.Length);
			result = LuaValue.FromString(CoreLib.StringLib.LongText.Concat(ls, rs));
			return true;
		}

		private void RegisterClosure(Instruction i, int bp, int register)
		{
			SymbolRef[] symbols = i.SymbolList;
			Upvalue[] upvalues = null;

			if (symbols.Length > 0)
			{
				Upvalue[] enclosing = m_ExecutionStack.Peek().Function.Upvalues;
				upvalues = new Upvalue[symbols.Length];

				for (int k = 0; k < symbols.Length; k++)
					upvalues[k] = symbols[k].i_Type == SymbolRefType.Local ? FindUpvalue(bp + symbols[k].i_Index) : enclosing[symbols[k].i_Index];
			}

			m_ValueStack.Items[bp + register] = LuaValue.FromObject(DataType.Function,
				new Closure(m_Script, i.NumVal, symbols, upvalues) { Register = m_RootChunk.Code[i.NumVal].Register });
		}

		private void RegisterNewTable(ref RInstr ins, ref LuaValue result)
		{
			Table table = new Table(ins.N == 0 ? m_Script : null);

			if ((ins.B | ins.C) != 0)
				table.ReserveFields(Math.Min((int)ins.B, 4095), Math.Min((int)ins.C, 4095));

			result = LuaValue.FromObject(DataType.Table, table);
		}

		private void RegisterInitArray(Table table, int first, int count, bool open, bool last)
		{
			if (open)
				table.ReserveArray(count);

			LuaValue[] items = m_ValueStack.Items;

			for (int k = first; k < first + count; k++)
				table.InitNextArrayKeys(items[k], false);

			if (last)
				table.EndArrayKeys();
		}

		/// <summary>
		/// The state of a generic for in R(A), from its three values there and above.
		/// </summary>
		private void RegisterForEachPrep(int at)
		{
			LuaValue[] items = m_ValueStack.Items;
			DataType type = items[at].Type;

			if (type == DataType.Function || type == DataType.ClrFunction)
			{
				LuaValue[] state = new LuaValue[] { items[at], items[at + 1], items[at + 2], LuaValue.Nil };
				items[at] = LuaValue.FromObject(DataType.Tuple, state);
				return;
			}

			m_ValueStack.Push(DynValue.NewTuple(items[at].ToDynValue(), items[at + 1].ToDynValue(), items[at + 2].ToDynValue()));
			ExecIterPrep(null);
			LuaValue prepared = m_ValueStack.Pop();
			m_ValueStack.Items[at] = prepared;
		}

		/// <summary>
		/// A step of a generic for over next or the iterator of ipairs: 1, 0 at its end, or -1 for any other iterator and
		/// for what the library reports (see FusedIteratorStep).
		/// </summary>
		private int RegisterForEach(LuaValue[] state, int first, int variables)
		{
			if (state[0].Type != DataType.ClrFunction || state[1].Type != DataType.Table)
				return -1;

			int id = ((CallbackFunction)state[0].Object).BuiltinId;
			Table table = (Table)state[1].Object;
			LuaValue[] items = m_ValueStack.Items;
			ref LuaValue key = ref state[IteratorKey];
			LuaValue value;

			if (id == BuiltinNext)
			{
				LuaValue next;
				int steps;

				if (!table.Next(key, out next, out value, out steps))
					return -1;

				if (steps >= 64)
					LibraryWork(steps);

				if (next.Type == DataType.Nil)
					return 0;

				key = next;
				items = m_ValueStack.Items; // the interrupt handler can call Lua
				items[first] = next;

				if (variables > 1)
					items[first + 1] = value;
			}
			else
			{
				if (id != BuiltinNextIndex || key.Type != DataType.Number)
					return -1;

				int index = (int)key.Number + 1;

				if (variables < 2 || !table.TryGetArrayValue(index, ref items[first + 1]))
				{
					value = table.RawGetValue(index);

					if (value.Type == DataType.Nil)
						return 0;

					if (variables > 1)
						items[first + 1] = value;
				}

				key.SetNumber(index);
				items[first].SetNumber(index);
			}

			for (int k = 2; k < variables; k++)
				items[first + k] = LuaValue.Nil;

			return 1;
		}

		/// <summary>
		/// The values of a '...' into the registers from <paramref name="to"/> on; -1 for all. Returns their number.
		/// </summary>
		private int RegisterVarArg(LuaValue varArgs, int to, int count, int top)
		{
			int first = ValueStack.VarArgsStart(varArgs.Number);
			int available = ValueStack.VarArgsCount(varArgs.Number);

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
					LibraryWork(count >> 2);
			}

			LuaValue[] items = m_ValueStack.Items;

			for (int k = 0; k < count; k++)
			{
				if (k < available)
					items[to + k] = items[first + k];
				else
					items[to + k] = LuaValue.Nil;
			}

			return count;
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

			LuaValue[] state = result.Object as LuaValue[];

			if (state != null)
			{
				// IteratorStep
				m_ValueStack.Resize(at + 2);
				m_ValueStack.Items[at] = state[IteratorKey];
				m_ValueStack.Items[at + 1] = state[IteratorValue];
				return 2;
			}

			m_ValueStack.Count = at + 1;
			int count = ExpandLastArgument(1);
			m_RegisterTop = Math.Max(m_RegisterTop, at + count);

			for (int k = 0; k < count; k++)
			{
				if (!m_ValueStack.Items[at + k].IsSingle)
					m_ValueStack.Items[at + k] = ParameterValue(m_ValueStack.Items[at + k]);
			}

			if (count >= 64)
				LibraryWork(count >> 2);

			return count;
		}

		/// <summary>
		/// The values from <paramref name="first"/> on leave a function that stack code or C# called, or that has
		/// handlers. Returns the address to go on at.
		/// </summary>
		private int RegisterReturn(RegisterProto p, int pc, int first, int count, ref int errorPtr)
		{
			Instruction[] code = m_RootChunk.GetCodeArray();
			Instruction ret = code[p.Stack[pc - 1]];

			if (ret.OpCode != OpCode.Ret)
				ret = code[p.Stack[pc - 1] + 1]; // return f(): the Ret follows the call

			ref CallStackItem frame = ref m_ExecutionStack.Peek();
			CallStackItemHandlers handlers = frame.Handlers;

			if (handlers != null && !handlers.ReturnsToPending)
			{
				if (handlers.ProtectedLuaCall && frame.ReturnAddress == m_RootChunk.RegisterBase + 1)
				{
					// pcall of register code: true and the results take the place of the function.
					LuaValue[] items = m_ValueStack.Items;
					int function = frame.BasePointer - frame.ArgCount - 1;

					if (count >= 64)
						LibraryWork(count >> 2);

					if (m_OpenUpvalues != null)
						CloseUpvalues(frame.BasePointer);

					for (int k = 0; k < count; k++)
						items[function + 1 + k] = items[first + k];

					items[function].SetBoolean(true);
					m_ExecutionStack.RemoveLast();
					m_ExecutionStack.Peek().Results = count + 2;
					m_ValueStack.CropAtCount(function + 1 + count);
					return m_RootChunk.RegisterBase + 1;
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
				m_ReturnMany.NumVal = count;
				int next = FusedReturnMany(m_ReturnMany, code, ref errorPtr);

				if (next != NOT_FUSED)
					return next;

				ExecMkTuple(m_ReturnMany);
			}

			return ExecRet(ret, code, ref errorPtr);
		}

		/// <summary>
		/// Runs the register frame on top from its SavedPc on, and the functions that it calls and returns to as long
		/// as they have register code. With <paramref name="finishes"/> the instruction before SavedPc first takes its
		/// result from the top of the value stack. Returns the address where the stack code goes on, or a trap.
		/// </summary>
		private int RegisterLoop(ref int errorPtr, bool finishes)
		{
			int resume = m_RootChunk.RegisterBase + 1;
			DebugContext debug = m_Debug;
			RegisterProto p;
			RInstr[] code;
			LuaValue[] K;
			LuaValue[] items;
			Upvalue[] upvalues;
			int bp, pc;
			int open = 0;       // the number of values that the last instruction left, when it left all of them
			int address;        // where a method of the stack code goes on
			int first, count;   // the results of a return

			errorPtr = resume;

			if (finishes)
				goto finish_top;

			goto load_top;

		load_top:
			{
				ref CallStackItem frame = ref m_ExecutionStack.Peek();
				p = frame.Function.Register;
				bp = frame.BasePointer;
				pc = frame.SavedPc;
				open = frame.Results - 1;
				frame.Results = 0;
				code = p.Code;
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
				}

				ref RInstr ins = ref code[pc++];

				switch (ins.Op)
				{
					case ROp.Move:
						items[bp + ins.A] = items[bp + ins.B];
						continue;
					case ROp.LoadK:
						items[bp + ins.A] = K[ins.B];
						continue;
					case ROp.LoadN:
						items[bp + ins.A].SetNumber(K[ins.B].Number);
						continue;
					case ROp.LoadNil:
						items[bp + ins.A] = LuaValue.Nil;
						continue;
					case ROp.GetUpval:
						items[bp + ins.A] = upvalues[ins.B].Slot;
						continue;
					case ROp.SetUpval:
						upvalues[ins.B].Slot = ins.A >= 0 ? items[bp + ins.A] : K[~ins.A];
						continue;

					case ROp.AddRR:
						{
							ref LuaValue l = ref items[bp + ins.B];
							ref LuaValue r = ref items[bp + ins.C];

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(l.Number + r.Number);
								continue;
							}
						}
						goto arithmetic;
					case ROp.SubRR:
						{
							ref LuaValue l = ref items[bp + ins.B];
							ref LuaValue r = ref items[bp + ins.C];

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(l.Number - r.Number);
								continue;
							}
						}
						goto arithmetic;
					case ROp.MulRR:
						{
							ref LuaValue l = ref items[bp + ins.B];
							ref LuaValue r = ref items[bp + ins.C];

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(l.Number * r.Number);
								continue;
							}
						}
						goto arithmetic;
					case ROp.DivRR:
						{
							ref LuaValue l = ref items[bp + ins.B];
							ref LuaValue r = ref items[bp + ins.C];

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(l.Number / r.Number);
								continue;
							}
						}
						goto arithmetic;
					case ROp.ModRR:
						{
							ref LuaValue l = ref items[bp + ins.B];
							ref LuaValue r = ref items[bp + ins.C];

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(Modulo(l.Number, r.Number));
								continue;
							}
						}
						goto arithmetic;
					case ROp.PowRR:
						{
							ref LuaValue l = ref items[bp + ins.B];
							ref LuaValue r = ref items[bp + ins.C];

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(Math.Pow(l.Number, r.Number));
								continue;
							}
						}
						goto arithmetic;
					case ROp.AddRK:
						{
							ref LuaValue l = ref items[bp + ins.B];

							if (l.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(l.Number + K[ins.C].Number);
								continue;
							}
						}
						goto arithmetic;
					case ROp.SubRK:
						{
							ref LuaValue l = ref items[bp + ins.B];

							if (l.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(l.Number - K[ins.C].Number);
								continue;
							}
						}
						goto arithmetic;
					case ROp.MulRK:
						{
							ref LuaValue l = ref items[bp + ins.B];

							if (l.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(l.Number * K[ins.C].Number);
								continue;
							}
						}
						goto arithmetic;
					case ROp.DivRK:
						{
							ref LuaValue l = ref items[bp + ins.B];

							if (l.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(l.Number / K[ins.C].Number);
								continue;
							}
						}
						goto arithmetic;
					case ROp.ModRK:
						{
							ref LuaValue l = ref items[bp + ins.B];

							if (l.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(Modulo(l.Number, K[ins.C].Number));
								continue;
							}
						}
						goto arithmetic;
					case ROp.PowRK:
						{
							ref LuaValue l = ref items[bp + ins.B];

							if (l.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(Math.Pow(l.Number, K[ins.C].Number));
								continue;
							}
						}
						goto arithmetic;
					case ROp.AddKR:
						{
							ref LuaValue r = ref items[bp + ins.C];

							if (r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(K[ins.B].Number + r.Number);
								continue;
							}
						}
						goto arithmetic;
					case ROp.SubKR:
						{
							ref LuaValue r = ref items[bp + ins.C];

							if (r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(K[ins.B].Number - r.Number);
								continue;
							}
						}
						goto arithmetic;
					case ROp.MulKR:
						{
							ref LuaValue r = ref items[bp + ins.C];

							if (r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(K[ins.B].Number * r.Number);
								continue;
							}
						}
						goto arithmetic;
					case ROp.DivKR:
						{
							ref LuaValue r = ref items[bp + ins.C];

							if (r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(K[ins.B].Number / r.Number);
								continue;
							}
						}
						goto arithmetic;
					case ROp.ModKR:
						{
							ref LuaValue r = ref items[bp + ins.C];

							if (r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(Modulo(K[ins.B].Number, r.Number));
								continue;
							}
						}
						goto arithmetic;
					case ROp.PowKR:
						{
							ref LuaValue r = ref items[bp + ins.C];

							if (r.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(Math.Pow(K[ins.B].Number, r.Number));
								continue;
							}
						}
						goto arithmetic;
					case ROp.Unm:
						{
							ref LuaValue v = ref items[bp + ins.B];

							if (v.Type == DataType.Number)
							{
								items[bp + ins.A].SetNumber(-v.Number);
								continue;
							}

							m_ExecutionStack.Peek().SavedPc = pc;
							m_ValueStack.Push(v);
							address = ExecNeg(null, resume);
						}
						goto finish;
					case ROp.Not:
						items[bp + ins.A].SetBoolean(!items[bp + ins.B].CastToBool());
						continue;
					case ROp.Len:
						{
							ref LuaValue v = ref items[bp + ins.B];

							if (v.Type == DataType.Table && ((Table)v.Object).MetaTable == null)
							{
								items[bp + ins.A].SetNumber(((Table)v.Object).Length);
								continue;
							}

							m_ExecutionStack.Peek().SavedPc = pc;
							m_ValueStack.Push(v);
							address = ExecLen(null, resume);
						}
						goto finish;
					case ROp.Concat:
						{
							ref LuaValue l = ref (ins.B >= 0 ? ref items[bp + ins.B] : ref K[~ins.B]);
							ref LuaValue r = ref (ins.C >= 0 ? ref items[bp + ins.C] : ref K[~ins.C]);
							m_ExecutionStack.Peek().SavedPc = pc;

							if (RegisterConcat(ref l, ref r, ref items[bp + ins.A]))
								continue;

							m_ValueStack.Push(l);
							m_ValueStack.Push(r);
							address = ExecConcat(null, resume);
						}
						goto finish;

					case ROp.Jmp:
						pc = ins.C;
						continue;
					case ROp.JmpIf:
						if (items[bp + ins.A].CastToBool())
							pc = ins.C;
						continue;
					case ROp.JmpIfNot:
						if (!items[bp + ins.A].CastToBool())
							pc = ins.C;
						continue;
					case ROp.TestSet:
						if (items[bp + ins.B].CastToBool() == (ins.N != 0))
						{
							items[bp + ins.A] = items[bp + ins.B];
							pc = ins.C;
						}
						continue;
					case ROp.LtJf:
						{
							ref LuaValue l = ref (ins.A >= 0 ? ref items[bp + ins.A] : ref K[~ins.A]);
							ref LuaValue r = ref (ins.B >= 0 ? ref items[bp + ins.B] : ref K[~ins.B]);

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								if (!(l.Number < r.Number))
									pc = ins.C;

								continue;
							}

							m_ExecutionStack.Peek().SavedPc = pc;
							m_ValueStack.Push(l);
							m_ValueStack.Push(r);
							address = ExecLess(null, resume);
						}
						goto finish;
					case ROp.LtJt:
						{
							ref LuaValue l = ref (ins.A >= 0 ? ref items[bp + ins.A] : ref K[~ins.A]);
							ref LuaValue r = ref (ins.B >= 0 ? ref items[bp + ins.B] : ref K[~ins.B]);

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								if ((l.Number < r.Number))
									pc = ins.C;

								continue;
							}

							m_ExecutionStack.Peek().SavedPc = pc;
							m_ValueStack.Push(l);
							m_ValueStack.Push(r);
							address = ExecLess(null, resume);
						}
						goto finish;
					case ROp.LeJf:
						{
							ref LuaValue l = ref (ins.A >= 0 ? ref items[bp + ins.A] : ref K[~ins.A]);
							ref LuaValue r = ref (ins.B >= 0 ? ref items[bp + ins.B] : ref K[~ins.B]);

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								if (!(l.Number <= r.Number))
									pc = ins.C;

								continue;
							}

							m_ExecutionStack.Peek().SavedPc = pc;
							m_ValueStack.Push(l);
							m_ValueStack.Push(r);
							address = ExecLessEq(null, resume);
						}
						goto finish;
					case ROp.LeJt:
						{
							ref LuaValue l = ref (ins.A >= 0 ? ref items[bp + ins.A] : ref K[~ins.A]);
							ref LuaValue r = ref (ins.B >= 0 ? ref items[bp + ins.B] : ref K[~ins.B]);

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								if ((l.Number <= r.Number))
									pc = ins.C;

								continue;
							}

							m_ExecutionStack.Peek().SavedPc = pc;
							m_ValueStack.Push(l);
							m_ValueStack.Push(r);
							address = ExecLessEq(null, resume);
						}
						goto finish;
					case ROp.EqJf:
					case ROp.EqJt:
						{
							ref LuaValue l = ref (ins.A >= 0 ? ref items[bp + ins.A] : ref K[~ins.A]);
							ref LuaValue r = ref (ins.B >= 0 ? ref items[bp + ins.B] : ref K[~ins.B]);
							int equal;

							if (l.Type == DataType.Number && r.Type == DataType.Number)
							{
								equal = l.Number == r.Number ? 1 : 0;
							}
							else if (l.Type != r.Type && l.Type != DataType.UserData && r.Type != DataType.UserData)
							{
								equal = 0; // x == nil
							}
							else
							{
								m_ExecutionStack.Peek().SavedPc = pc;
								equal = RegisterEquals(ref l, ref r);
							}

							if (equal >= 0)
							{
								if (equal == ins.Op - ROp.EqJf)
									pc = ins.C;

								continue;
							}

							m_ValueStack.Push(l);
							m_ValueStack.Push(r);
							address = ExecEq(null, resume);
						}
						goto finish;

					case ROp.GetField:
						{
							ref LuaValue table = ref items[bp + ins.B];

							if (table.Type == DataType.Table
								&& (p.Caches[ins.C] ?? RegisterCache(p, pc, ins.C)).TryGet((Table)table.Object, ref items[bp + ins.A]))
								continue;

							m_ExecutionStack.Peek().SavedPc = pc;
							address = RegisterIndex(p, pc, table, default(LuaValue), resume);
						}
						goto finish;
					case ROp.GetTabUp:
						{
							ref LuaValue table = ref upvalues[ins.B].Slot;

							if (table.Type == DataType.Table
								&& (p.Caches[ins.C] ?? RegisterCache(p, pc, ins.C)).TryGet((Table)table.Object, ref items[bp + ins.A]))
								continue;

							m_ExecutionStack.Peek().SavedPc = pc;
							address = RegisterIndex(p, pc, table, default(LuaValue), resume);
						}
						goto finish;
					case ROp.GetTable:
						{
							ref LuaValue table = ref items[bp + ins.B];
							ref LuaValue key = ref (ins.C >= 0 ? ref items[bp + ins.C] : ref K[~ins.C]);

							if (table.Type == DataType.Table)
							{
								if (key.Type == DataType.Number && ((Table)table.Object).TryGetArrayValue(key.Number, ref items[bp + ins.A]))
									continue;

								m_ExecutionStack.Peek().SavedPc = pc;

								if (RegisterGetTable((Table)table.Object, ref key, ref items[bp + ins.A]))
									continue;
							}

							m_ExecutionStack.Peek().SavedPc = pc;
							address = RegisterIndex(p, pc, table, key, resume);
						}
						goto finish;
					case ROp.SetField:
					case ROp.SetTabUp:
						{
							ref LuaValue table = ref (ins.Op == ROp.SetField ? ref items[bp + ins.A] : ref upvalues[ins.A].Slot);
							ref LuaValue value = ref (ins.C >= 0 ? ref items[bp + ins.C] : ref K[~ins.C]);

							if (table.Type == DataType.Table)
							{
								FieldCache cache = p.Caches[ins.B] ?? RegisterCache(p, pc, ins.B);

								if (value.Type != DataType.Nil && cache.TrySetCached((Table)table.Object, ref value))
									continue;

								m_ExecutionStack.Peek().SavedPc = pc;

								if (RegisterSetField(cache, (Table)table.Object, ref value))
									continue;
							}

							m_ExecutionStack.Peek().SavedPc = pc;
							address = RegisterIndexSet(p, pc, table, default(LuaValue), value, resume);
						}
						goto finish;
					case ROp.SetTable:
						{
							ref LuaValue table = ref items[bp + ins.A];
							ref LuaValue key = ref (ins.B >= 0 ? ref items[bp + ins.B] : ref K[~ins.B]);
							ref LuaValue value = ref (ins.C >= 0 ? ref items[bp + ins.C] : ref K[~ins.C]);
							m_ExecutionStack.Peek().SavedPc = pc;

							if (table.Type == DataType.Table && RegisterSetTable((Table)table.Object, ref key, ref value))
								continue;

							address = RegisterIndexSet(p, pc, table, key, value, resume);
						}
						goto finish;
					case ROp.Self:
						{
							ref LuaValue self = ref items[bp + ins.B];
							FieldCache cache = p.Caches[ins.C] ?? RegisterCache(p, pc, ins.C);

							if (self.Type == DataType.Table ? cache.TryGet((Table)self.Object, ref items[bp + ins.A])
								: RegisterSelf(cache, ref self, ref items[bp + ins.A]))
							{
								if (ins.B != ins.A + 1)
									items[bp + ins.A + 1] = self;

								continue;
							}

							LuaValue o = self;
							items[bp + ins.A + 1] = o;
							m_ExecutionStack.Peek().SavedPc = pc;
							address = RegisterIndex(p, pc, o, default(LuaValue), resume);
						}
						goto finish;

					case ROp.ForNum:
						{
							ref LuaValue v = ref items[bp + ins.A];

							if (v.Type == DataType.Number)
								continue;

							m_ExecutionStack.Peek().SavedPc = pc;
							StringWork(ref v);
							double? number = v.CastToNumber();

							if (!number.HasValue)
								throw ScriptRuntimeException.ConvertToNumberFailed(ins.B);

							v.SetNumber(number.Value);
						}
						continue;
					case ROp.ForPrep:
						{
							int a = bp + ins.A;
							double counter = items[a + 2].Number;

							if (items[a + 1].Number > 0 ? counter <= items[a].Number : counter >= items[a].Number)
								items[bp + ins.B].SetNumber(counter);
							else
								pc = ins.C;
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
								pc = ins.C;
							}
						}
						continue;
					case ROp.ForEachPrep:
						m_ExecutionStack.Peek().SavedPc = pc;
						RegisterForEachPrep(bp + ins.A);
						items = m_ValueStack.Items;
						continue;
					case ROp.ForEach:
						{
							m_ExecutionStack.Peek().SavedPc = pc;
							LuaValue[] state = (LuaValue[])items[bp + ins.A].Object;
							int step = RegisterForEach(state, bp + ins.B, ins.N);

							if (step > 0)
							{
								pc += 2;
							}
							else if (step == 0)
							{
								pc = ins.C;
							}
							else
							{
								items[bp + ins.A + 1] = state[0];
								items[bp + ins.A + 2] = state[1];
								items[bp + ins.A + 3] = state[IteratorKey];
							}
						}
						continue;
					case ROp.IterTest:
						if (items[bp + ins.B].Type == DataType.Nil)
							pc = ins.C;
						else
							((LuaValue[])items[bp + ins.A].Object)[IteratorKey] = items[bp + ins.B];
						continue;

					case ROp.Closure:
						RegisterClosure(m_RootChunk.Code[p.Stack[pc - 1]], bp, ins.A);
						continue;
					case ROp.Close:
						if (m_OpenUpvalues != null)
							CloseUpvalues(bp + ins.A);
						continue;
					case ROp.NewTable:
						RegisterNewTable(ref ins, ref items[bp + ins.A]);
						continue;
					case ROp.InitField:
						m_ExecutionStack.Peek().SavedPc = pc;
						TableSet((Table)items[bp + ins.A].Object, ref (ins.B >= 0 ? ref items[bp + ins.B] : ref K[~ins.B]),
							ins.C >= 0 ? items[bp + ins.C] : K[~ins.C]);
						continue;
					case ROp.InitArray:
						m_ExecutionStack.Peek().SavedPc = pc;
						RegisterInitArray((Table)items[bp + ins.A].Object, bp + ins.B, ins.C >= 0 ? ins.C : open - 1 - ins.C, ins.C < 0, ins.N != 0);
						m_ValueStack.Count = bp + p.FrameSize;
						continue;
					case ROp.VarArg:
						m_ExecutionStack.Peek().SavedPc = pc;
						open = RegisterVarArg(items[bp + ins.B], bp + ins.A, ins.C, bp + p.FrameSize);
						items = m_ValueStack.Items;
						continue;

					case ROp.Call:
					case ROp.IterCall:
					case ROp.CallT:
						{
							int a = bp + ins.A;
							int arguments = ins.N >= 0 ? ins.N : open - 1 - ins.N;
							ref LuaValue function = ref items[a];
							RegisterProto callee = function.Type == DataType.Function ? ((Closure)function.Object).Register : null;
							m_ExecutionStack.Peek().SavedPc = pc;

							if (callee == null || (ins.Op == ROp.CallT && (a > m_Script.Options.TailCallOptimizationThreshold
								|| m_ExecutionStack.Count > m_Script.Options.TailCallOptimizationThreshold)))
							{
								m_ValueStack.Count = a + 1 + arguments;

								if (function.Type == DataType.ClrFunction)
								{
									int id = ((CallbackFunction)function.Object).BuiltinId;

									if (id != 0 && id < BuiltinNext && TryFastCall(id, arguments))
									{
										address = ins.Op == ROp.CallT ? resume + 2 : resume;
										goto finish;
									}
								}

								Instruction call = m_RootChunk.Code[p.Stack[pc - 1]];
								int depth = m_ExecutionStack.Count;
								address = Internal_ExecCall(arguments, ins.Op == ROp.CallT ? resume + 2 : resume, null, null, call.OpCode == OpCode.ThisCall, call);

								// The tail call optimisation has removed this frame.
								if (ins.Op == ROp.CallT && m_ExecutionStack.Count < depth)
									goto transfer;

								goto finish;
							}

							// From register code to register code.
							Closure closure = (Closure)function.Object;
							int cCalls = m_ExecutionStack.Peek().CCalls;
							int top = a + 1 + callee.FrameSize;

							if (arguments >= 64)
								LibraryWork(arguments >> 2);

							if (callee.VarArgs < 0 && top > items.Length)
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

							bp = a + 1;
							p = callee;
							code = p.Code;
							K = p.K;
							pc = 0;
							upvalues = closure.Upvalues;

							for (int k = arguments; k < p.Parameters; k++)
								items[bp + k] = LuaValue.Nil;

							m_ValueStack.Count = top;

							if (top > m_RegisterTop)
								m_RegisterTop = top;
						}
						continue;

					case ROp.Ret1:
						{
							ref CallStackItem frame = ref m_ExecutionStack.Peek();

							if ((frame.Flags & CallStackItemFlags.RegisterCall) == 0)
							{
								frame.SavedPc = pc;
								m_ValueStack.Push(ins.A >= 0 ? items[bp + ins.A] : K[~ins.A]);
								first = m_ValueStack.Count - 1;
								items = m_ValueStack.Items;
								count = 1;
								goto leave;
							}

							// One value, the usual return, goes straight to where the caller wants it.
							ref LuaValue result = ref (ins.A >= 0 ? ref items[bp + ins.A] : ref K[~ins.A]);

							if (m_OpenUpvalues != null && m_OpenUpvalues.Index >= bp)
								CloseUpvalues(bp);

							int function = bp - frame.ArgCount - 1;
							m_ExecutionStack.RemoveRegisterCall();
							frame = ref m_ExecutionStack.Peek();
							p = frame.Function.Register;
							pc = frame.SavedPc;
							bp = frame.BasePointer;
							code = p.Code;
							K = p.K;
							upvalues = frame.Function.Upvalues;
							m_ValueStack.Count = bp + p.FrameSize;
							ref RInstr call = ref code[pc - 1];

							if (call.C == 1 && call.Op != ROp.CallT)
							{
								items[bp + call.B] = result;
								continue;
							}

							items[function] = result;
							first = function;
							count = 1;
						}
						goto returned;
					case ROp.Ret0:
						m_ExecutionStack.Peek().SavedPc = pc;
						first = bp;
						count = 0;
						goto leave;
					case ROp.RetN:
						m_ExecutionStack.Peek().SavedPc = pc;
						first = bp + ins.A;
						count = ins.C >= 0 ? ins.C : open - 1 - ins.C;
						goto leave;

					default:
						throw new InternalErrorException("register opcode {0}", ins.Op);
				}

			arithmetic:
				{
					// Not two numbers: strings, metamethods and errors.
					int op = ins.Op - ROp.AddRR;
					m_ExecutionStack.Peek().SavedPc = pc;
					m_ValueStack.Push(op >= 12 ? K[ins.B] : items[bp + ins.B]);
					m_ValueStack.Push(op >= 6 && op < 12 ? K[ins.C] : m_ValueStack.Items[bp + ins.C]);
					address = ExecArithmetic(StackArithmetic(op % 6), resume);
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

					for (int k = 0; k < count; k++)
						items[function + k] = items[first + k];

					first = function;
					m_ExecutionStack.RemoveRegisterCall();
					frame = ref m_ExecutionStack.Peek();
					p = frame.Function.Register;
					pc = frame.SavedPc;
					bp = frame.BasePointer;
					code = p.Code;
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
							items[bp + call.B + k] = items[first + k];
						else
							items[bp + call.B + k] = LuaValue.Nil;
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
				if (address == resume)
					goto finish_top;

				if (address >= 0)
				{
					Instruction entry = m_RootChunk.Code[address];

					if (entry.FusedOpCode == OpCode.RegEnter && debug.ActiveDebugger == null)
					{
						errorPtr = resume;
						RegisterStart(entry.Register);
						goto load_top;
					}
				}

				return address;
			}

		finish_top:
			{
				errorPtr = resume;
				ref CallStackItem frame = ref m_ExecutionStack.Peek();
				p = frame.Function.Register;
				bp = frame.BasePointer;
				pc = frame.SavedPc;
				code = p.Code;
				K = p.K;
				upvalues = frame.Function.Upvalues;
			}
			goto finish_instruction;

		finish_instruction:
			RegisterFinish(p, bp, ref pc, ref open);
			items = m_ValueStack.Items;
			goto next;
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
				default: return OpCode.Power;
			}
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
				case ROp.SetTabUp:
					break;
				case ROp.LtJf:
				case ROp.LtJt:
					if (m_ValueStack.Peek().CastToBool() == (ins.Op == ROp.LtJt))
						pc = ins.C;
					break;
				case ROp.EqJf:
				case ROp.EqJt:
					if (m_ValueStack.Peek().CastToBool() == (ins.Op == ROp.EqJt))
						pc = ins.C;
					break;
				case ROp.LeJf:
				case ROp.LeJt:
					// ExecLessEq leaves true below the result of an __lt with the operands swapped.
					if ((m_ValueStack.Peek().CastToBool() != m_ValueStack.Peek(1).CastToBool()) == (ins.Op == ROp.LeJt))
						pc = ins.C;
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
								m_ValueStack.Items[bp + ins.B] = result;
								break;
							}

							DynValue tuple = result.Type == DataType.Tuple ? result.Object as DynValue : null;

							if (wanted > 0 && tuple != null)
							{
								// The results of a library function, without a copy in between.
								DynValue[] values = tuple.Tuple;

								for (int k = 0; k < wanted; k++)
									m_ValueStack.Items[bp + ins.B + k] = k < values.Length ? ParameterValue(values[k].ToLuaValue()) : LuaValue.Nil;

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
								items[bp + ins.B + k] = items[from + k];
							else
								items[bp + ins.B + k] = LuaValue.Nil;
						}
					}
					break;
				default:
					{
						LuaValue v = m_ValueStack.Peek();
						m_ValueStack.Items[bp + ins.A] = v.IsSingle ? v : ParameterValue(v);
					}
					break;
			}

			m_ValueStack.Resize(top);
		}
	}
}
