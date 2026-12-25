#define EMIT_DEBUG_OPS

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using MoonSharp.Interpreter.Debugging;

namespace MoonSharp.Interpreter.Execution.VM
{
	internal class ByteCode : RefIdObject
	{
		public Script Script { get; private set; }

		// The code of every chunk of the Script, one after the other, and what its instructions refer to. They are
		// only appended to: an array that the processor read earlier stays valid for every address it holds.
		internal CodeInstruction[] Code = new CodeInstruction[0];
		internal LuaValue[] Constants = new LuaValue[0];
		internal FieldSite[] Fields = new FieldSite[0];
		internal SymbolRef[] Symbols = new SymbolRef[0];
		internal SymbolRef[][] SymbolLists = new SymbolRef[0][];
		string[] m_Names = new string[0];
		SourceRef[] m_Sources = new SourceRef[0];
		int[] m_SourceOf = new int[0];
		int m_ConstantCount, m_FieldCount, m_SymbolCount, m_SymbolListCount, m_NameCount, m_SourceCount;

		/// <summary>
		/// The number of instructions in <see cref="Code"/>, which can be longer.
		/// </summary>
		internal int Count;

		// The counts above when the chunk began that is being compiled or read.
		int m_FirstConstant, m_FirstField, m_FirstSymbol, m_FirstSymbolList, m_FirstName, m_FirstSource, m_FirstLongString;
		long m_FirstStringBytes;
		// The long strings among the constants, the keys and the names. The script can hold them too, so a measurement
		// visits them. The bytes of the short ones are the chunk's: when the script holds one too, it counts twice.
		internal readonly List<string> LongStrings = new List<string>();
		long m_StringBytes;
		Dictionary<string, DynValue> m_Keys;
		// Instructions between two counts for the limits of the Script.
		const int CountInterval = 1024;
		int m_UntilCount = CountInterval;
		bool m_IsLoading;
		private List<SourceRef> m_SourceRefStack = new List<SourceRef>();
		private SourceRef m_CurrentSourceRef = null;

		internal LoopTracker LoopTracker = new LoopTracker();

		// No function has more registers (Processor.ClearRegisters).
		internal int LargestFrame;

		// The functions of the running load, for RegisterCompiler.CompileAll, and all register code.
		internal List<Tree.RegisterCandidate> RegisterCandidates = new List<Tree.RegisterCandidate>();
		// Kept for the next load, with the room of its lists.
		internal Tree.RegisterCompiler RegisterCompiler;
		internal RegisterProto[] Registers = new RegisterProto[0];
		int m_RegisterCount, m_FirstRegister;
		long m_RegisterBytes, m_BytesBeforeLoad;

		// Where the stack code goes on in register code, once for all functions. A call that
		// register code makes returns to RegisterBase + 1 (RegResume) or, a tail call, to RegisterBase + 3 (Ret);
		// a coroutine that yielded by itself goes on at RegisterBase + 5 (RegCont). The Nop before each is
		// what "the instruction before the return address" finds (Processor.StackAddress).
		internal int RegisterBase = NoRegisterBase;
		const int NoRegisterBase = int.MinValue / 2;

		internal void EmitRegisterReturns()
		{
			if (RegisterBase >= 0)
				return;

			Script.AllowRegisters();
			RegisterBase = Count;
			Emit_Nop("register call");
			Emit(OpCode.RegResume);
			Emit_Nop("register tail call");
			Emit_Ret(1);
			Emit_Nop("register yield");
			Emit(OpCode.RegCont);
		}

		/// <summary>
		/// Gives the function whose Meta is at <paramref name="meta"/> its register code.
		/// </summary>
		internal void AddRegisterCode(int meta, RegisterProto code)
		{
			LargestFrame = Math.Max(LargestFrame, code.FrameSize);
			Append(ref Registers, ref m_RegisterCount, code);
			m_RegisterBytes += code.Bytes;
			Code[meta].FusedOpCode = OpCode.RegEnter;
			Code[meta].NumVal3 = m_RegisterCount - 1;
		}

		/// <summary>
		/// The register code of the function that starts at <paramref name="address"/>, or null.
		/// </summary>
		internal RegisterProto RegisterCodeAt(int address)
		{
			return Code[address].FusedOpCode == OpCode.RegEnter ? Registers[Code[address].NumVal3] : null;
		}

		public ByteCode(Script script)
		{
			Script = script;
		}


		public IDisposable EnterSource(SourceRef sref)
		{
			return new SourceCodeStackGuard(sref, this);
		}


		private class SourceCodeStackGuard : IDisposable
		{
			ByteCode m_Bc;

			public SourceCodeStackGuard(SourceRef sref, ByteCode bc)
			{
				m_Bc = bc;
				m_Bc.PushSourceRef(sref);
			}

			public void Dispose()
			{
				m_Bc.PopSourceRef();
			}
		}


		public void PushSourceRef(SourceRef sref)
		{
			m_SourceRefStack.Add(sref);
			m_CurrentSourceRef = sref;
		}

		public void PopSourceRef()
		{
			m_SourceRefStack.RemoveAt(m_SourceRefStack.Count - 1);
			m_CurrentSourceRef = (m_SourceRefStack.Count > 0) ? m_SourceRefStack[m_SourceRefStack.Count - 1] : null;
		}

	#if !UNITY_5 || UNITY_STANDALONE
		public void Dump(string file)
		{
			StringBuilder sb = new StringBuilder();

			for (int i = 0; i < Count; i++)
			{
				if (Code[i].OpCode == OpCode.Debug)
					sb.AppendFormat("    {0}\n", GetInstruction(i));
				else
					sb.AppendFormat("{0:X8}  {1}\n", i, GetInstruction(i));
			}

			File.WriteAllText(file, sb.ToString());
		}
	#endif

		/// <summary>
		/// Ends a chunk: its instructions become code, fused from <paramref name="fuseFrom"/> on. With register code the
		/// RegisterCompiler follows, and fuses the functions that stay stack code. A dump brings its
		/// <paramref name="registers"/>, by the address of the function.
		/// </summary>
		internal void Seal(int fuseFrom, List<KeyValuePair<int, RegisterProto>> registers = null)
		{
			Script.CountCode();
			m_Keys = null;

			// Data and empty statements have more tokens than instructions.
			if (Count < Code.Length / 2)
			{
				Array.Resize(ref Code, Count + 1);
				Array.Resize(ref m_SourceOf, Count);
			}

			Reserve(ref Code, Count + 1);
			Code[Count].OpCode = OpCode.Invalid; // where fusion stops looking

			if (registers != null && registers.Count > 0)
			{
				int end = Count;
				EmitRegisterReturns();

				foreach (KeyValuePair<int, RegisterProto> function in registers)
					AddRegisterCode(function.Key, function.Value);

				Script.CountCode();

				for (int p = fuseFrom; p < end; p++)
				{
					if (Code[p].OpCode == OpCode.Meta && RegisterCodeAt(p) == null)
						InstructionFusion.FuseFunction(this, p);
				}
			}
			else if (RegisterCandidates.Count == 0)
			{
				InstructionFusion.Fuse(this, fuseFrom, Count);
			}
		}

		int Emit(OpCode opcode, int numVal = 0, int numVal2 = 0, int numVal3 = 0, int slot = -1, int reference = -1)
		{
			Reserve(ref Code, Count + 1);
			Reserve(ref m_SourceOf, Count + 1);

			ref CodeInstruction i = ref Code[Count];
			i.OpCode = i.FusedOpCode = opcode;
			i.NumVal = numVal;
			i.NumVal2 = numVal2;
			i.NumVal3 = numVal3;
			i.Slot = slot;
			i.Ref = reference;
			m_SourceOf[Count++] = AddSource(m_CurrentSourceRef);

			if (--m_UntilCount == 0)
			{
				m_UntilCount = CountInterval;
				Script.CountCode();
			}

			return GetJumpPointForLastInstruction();
		}

		/// <summary>
		/// Makes room for <paramref name="count"/> instructions, unless they would break the memory limit: a damaged dump
		/// can give any number.
		/// </summary>
		internal void Reserve(int count)
		{
			if ((long)MemoryMeter.InstructionBytes * count <= Script.MemoryLeft)
			{
				Reserve(ref Code, Count + count + 1);
				Reserve(ref m_SourceOf, Count + count);
			}
		}

		/// <summary>
		/// Appends an instruction of a dump. <see cref="SetSource"/> can give it a better position.
		/// </summary>
		internal void Add(ref Instruction i)
		{
			int slot = -1, reference = -1;

			switch (i.OpCode)
			{
				case OpCode.Literal:
					reference = AddConstant(i.Value);
					break;
				case OpCode.Index:
				case OpCode.IndexN:
				case OpCode.IndexL:
				case OpCode.IndexSet:
				case OpCode.IndexSetN:
				case OpCode.IndexSetL:
					reference = AddField(i.Value);
					slot = i.Symbol != null ? AddSymbol(i.Symbol) : -1;
					break;
				case OpCode.TblInitN:
					reference = AddInitSite();
					break;
				case OpCode.Local:
				case OpCode.Upvalue:
				case OpCode.StoreLcl:
				case OpCode.StoreUpv:
				case OpCode.ForLoop:
				case OpCode.ForLoop55:
					slot = i.Symbol.i_Index;
					reference = AddSymbol(i.Symbol);
					break;
				case OpCode.BeginFn:
				case OpCode.Args:
				case OpCode.Closure:
					reference = AddSymbolList(i.SymbolList);
					break;
				case OpCode.Meta:
					slot = i.Value != null ? AddConstant(i.Value) : -1;
					AddString(i.Name);
					reference = AddName(i.Name);
					break;
				case OpCode.Call:
				case OpCode.ThisCall:
				case OpCode.Nop:
				case OpCode.Debug:
				case OpCode.Invalid:
				case OpCode.ToClose:
				case OpCode.GlobalDef:
					AddString(i.Name);
					reference = AddName(i.Name);
					break;
			}

			Emit(i.OpCode, i.NumVal, i.NumVal2, i.NumVal3, slot, reference);
		}

		/// <summary>
		/// Gives an instruction of the chunk that is being read its position.
		/// </summary>
		internal void SetSource(int address, SourceRef source)
		{
			m_SourceOf[address] = AddSource(source);
		}

		int AddSource(SourceRef source)
		{
			if (m_SourceCount == 0 || m_Sources[m_SourceCount - 1] != source)
				Append(ref m_Sources, ref m_SourceCount, source);

			return m_SourceCount - 1;
		}

		int AddName(string name)
		{
			if (name == null)
				return -1;

			Append(ref m_Names, ref m_NameCount, name);
			return m_NameCount - 1;
		}

		int AddSymbolList(SymbolRef[] symbols)
		{
			Append(ref SymbolLists, ref m_SymbolListCount, symbols);

			// The list itself, which a dump can make as long as it is: counted with the strings, the other part of
			// the code without a size of its own.
			m_StringBytes += 8L * symbols.Length;
			return m_SymbolListCount - 1;
		}

		int AddConstant(DynValue constant)
		{
			LuaValue value = constant.ToLuaValue();

			// The same few constants follow each other: nil, 0, 1. The constants of another chunk are not looked at,
			// so that a chunk is on its own.
			for (int k = m_ConstantCount - 1; k >= m_FirstConstant && k >= m_ConstantCount - 8; k--)
			{
				if (Constants[k].Type == value.Type && Constants[k].Object == value.Object
					&& BitConverter.DoubleToInt64Bits(Constants[k].Number) == BitConverter.DoubleToInt64Bits(value.Number))
					return k;
			}

			AddString(value.Object as string);
			Append(ref Constants, ref m_ConstantCount, value);
			return m_ConstantCount - 1;
		}

		int AddField(DynValue key)
		{
			if (key == null)
				return -1;

			if (key.Type == DataType.String)
			{
				DynValue same;

				if (m_Keys.TryGetValue(key.String, out same))
					key = same;
				else
				{
					AddString(key.String);
					m_Keys.Add(key.String, key);
				}
			}

			Append(ref Fields, ref m_FieldCount, new FieldSite() { Key = key });
			return m_FieldCount - 1;
		}

		void AddString(string s)
		{
			m_StringBytes += CountString(s);
		}

		/// <summary>
		/// The bytes of a string that the code holds, when it is short. A long one goes to <see cref="LongStrings"/>.
		/// </summary>
		internal long CountString(string s)
		{
			if (s == null)
				return 0;

			if (s.Length < 64)
				return MemoryMeter.StringBytes(s.Length);

			Script.Charge(MemoryMeter.StringBytes(s.Length));
			LongStrings.Add(s);
			return 0;
		}

		// { [k] = v } has a cache for the case that k is the same string every time, as in { x = v }.
		int AddInitSite()
		{
			Append(ref Fields, ref m_FieldCount, default(FieldSite));
			return m_FieldCount - 1;
		}

		int AddSymbol(SymbolRef symbol)
		{
			int index = symbol.i_CodeIndex;

			if (index >= m_SymbolCount || Symbols[index] != symbol)
			{
				symbol.i_CodeIndex = index = m_SymbolCount;
				Append(ref Symbols, ref m_SymbolCount, symbol);
			}

			return index;
		}

		static void Append<T>(ref T[] items, ref int count, T item)
		{
			Reserve(ref items, count + 1);
			items[count++] = item;
		}

		static void Reserve<T>(ref T[] items, int count)
		{
			if (count > items.Length)
				Array.Resize(ref items, Math.Max(count, items.Length < 16 ? 16 : items.Length + (items.Length >> 1)));
		}

		/// <summary>
		/// The instruction at <paramref name="address"/> as it was compiled, for dumps and for the text of the code.
		/// </summary>
		internal Instruction GetInstruction(int address)
		{
			ref CodeInstruction code = ref Code[address];
			int usage = (int)code.OpCode.GetFieldUsage();
			Instruction i = new Instruction(SourceOf(address))
			{
				OpCode = code.OpCode, NumVal = code.NumVal, NumVal2 = code.NumVal2, NumVal3 = code.NumVal3,
			};

			if ((usage & (int)InstructionFieldUsage.SymbolList) != 0)
				i.SymbolList = SymbolLists[code.Ref];
			else if ((usage & (int)InstructionFieldUsage.Name) != 0)
				i.Name = NameOf(ref code);
			else if ((usage & (int)InstructionFieldUsage.Value) == 0 && (usage & (int)InstructionFieldUsage.Symbol) != 0)
				i.Symbol = Symbols[code.Ref];

			if (code.OpCode == OpCode.Literal)
				i.Value = Constants[code.Ref].ToDynValue();
			else if (code.OpCode == OpCode.Meta)
				i.Value = MetaValue(address);
			else if ((usage & (int)InstructionFieldUsage.Value) != 0)
			{
				i.Value = code.Ref >= 0 ? Fields[code.Ref].Key : null;
				i.Symbol = code.Slot >= 0 ? Symbols[code.Slot] : null;
			}

			return i;
		}

		/// <summary>
		/// The value of the Meta instruction at <paramref name="address"/>, or null.
		/// </summary>
		internal DynValue MetaValue(int address)
		{
			int constant = Code[address].Slot;
			return constant >= 0 ? Constants[constant].ToDynValue() : null;
		}

		/// <summary>
		/// The name that a Meta, a call or a comment holds, or null.
		/// </summary>
		internal string NameOf(ref CodeInstruction i)
		{
			return i.Ref >= 0 ? m_Names[i.Ref] : null;
		}

		internal SourceRef SourceOf(int address)
		{
			return m_Sources[m_SourceOf[address]];
		}

		// Removes everything of the chunk that began at an address.
		void RemoveFrom(int address)
		{
			m_Keys = null;
			Count = address;
			Truncate(ref Code, Count);
			Truncate(ref m_SourceOf, Count);
			Truncate(ref Constants, m_ConstantCount = m_FirstConstant);
			Truncate(ref Fields, m_FieldCount = m_FirstField);
			Truncate(ref Symbols, m_SymbolCount = m_FirstSymbol);
			Truncate(ref SymbolLists, m_SymbolListCount = m_FirstSymbolList);
			Truncate(ref m_Names, m_NameCount = m_FirstName);
			Truncate(ref m_Sources, m_SourceCount = m_FirstSource);
			Truncate(ref Registers, m_RegisterCount = m_FirstRegister);
			m_RegisterBytes = m_BytesBeforeLoad;

			if (RegisterBase >= address)
				RegisterBase = NoRegisterBase;
			LongStrings.RemoveRange(m_FirstLongString, LongStrings.Count - m_FirstLongString);
			m_StringBytes = m_FirstStringBytes;
		}

		// An array that the chunk made much longer gives its room back: nothing counts that for the memory limit.
		static void Truncate<T>(ref T[] items, int count)
		{
			if (count < items.Length / 2)
				Array.Resize(ref items, count);
			else
				Array.Clear(items, count, items.Length - count);
		}

		/// <summary>
		/// What the code holds, with the chunk that is being added, for <see cref="MemoryMeter"/>. An access with a
		/// constant key counts the cache that it gets when it runs.
		/// </summary>
		internal long Bytes
		{
			get
			{
				return (long)MemoryMeter.InstructionBytes * Count + (long)MemoryMeter.ValueBytes * m_ConstantCount
					+ (long)MemoryMeter.FieldSiteBytes * m_FieldCount + (long)MemoryMeter.SymbolBytes * (m_SymbolCount + m_SymbolListCount)
					+ (long)MemoryMeter.SourceRefBytes * m_SourceCount + 8L * m_NameCount + m_RegisterBytes + m_StringBytes;
			}
		}

		public int GetJumpPointForNextInstruction()
		{
			return Count;
		}
		public int GetJumpPointForLastInstruction()
		{
			return Count - 1;
		}

		/// <summary>
		/// Gives a jump of the chunk that is being compiled its target, or a Meta the length of its function.
		/// </summary>
		internal void SetNumVal(int address, int value)
		{
			Code[address].NumVal = value;
		}

		/// <summary>
		/// Starts to add the instructions of a chunk, and returns the address of the first one. The interrupt handler
		/// can run meanwhile. Lua code that it calls runs, but it cannot load any, whose instructions would come between.
		/// </summary>
		internal int BeginLoad()
		{
			if (m_IsLoading)
				throw new ScriptRuntimeException("cannot load a chunk while the interrupt handler runs inside another load");

			m_IsLoading = true;
			m_FirstConstant = m_ConstantCount;
			m_FirstField = m_FieldCount;
			m_FirstSymbol = m_SymbolCount;
			m_FirstSymbolList = m_SymbolListCount;
			m_FirstName = m_NameCount;
			m_FirstSource = m_SourceCount;
			m_FirstRegister = m_RegisterCount;
			m_BytesBeforeLoad = m_RegisterBytes;
			m_FirstLongString = LongStrings.Count;
			m_FirstStringBytes = m_StringBytes;
			m_Keys = new Dictionary<string, DynValue>();
			return Count;
		}

		/// <summary>
		/// Ends what <see cref="BeginLoad"/> started at <paramref name="first"/>. A load that failed leaves nothing.
		/// Calling it again with false takes back the last load, for <see cref="Script.CheckString"/>.
		/// </summary>
		internal void EndLoad(int first, bool succeeded)
		{
			m_IsLoading = false;
			RegisterCandidates.Clear();

			if (!succeeded)
			{
				LoopTracker = new LoopTracker();
				RemoveFrom(first);
				Script.UncountCode();
			}
		}

		/// <summary>
		/// With ScriptOptions.UseLuaErrorLocations, gives an instruction the line that Lua gives it.
		/// Instructions have the location of their statement, whose first line is not the line of an error in a
		/// statement over several lines.
		/// </summary>
		internal void SetLuaLine(int address, int line)
		{
			SourceRef statement = SourceOf(address);

			if (Script.Options.UseLuaErrorLocations && statement != null && statement.FromLine != line)
				m_SourceOf[address] = AddSource(new SourceRef(statement.SourceIdx, 0, 0, line, line, false).SetNoBreakPoint());
		}

		public int Emit_Nop(string comment)
		{
			return Emit(OpCode.Nop, reference: AddName(comment));
		}

		public int Emit_Invalid(string type)
		{
			return Emit(OpCode.Invalid, reference: AddName(type));
		}

		public int Emit_Pop(int num = 1)
		{
			return Emit(OpCode.Pop, num);
		}

		public void Emit_Call(int argCount, string debugName)
		{
			Emit(OpCode.Call, argCount, reference: AddName(debugName));
		}

		/// <summary>
		/// The call of a generic for's iterator with its state and its control value. An instruction of its own, so
		/// that nothing has to know this call by a name.
		/// </summary>
		public void Emit_IterCall()
		{
			Emit(OpCode.IterCall, 2);
		}

		public void Emit_ThisCall(int argCount, string debugName)
		{
			Emit(OpCode.ThisCall, argCount, reference: AddName(debugName));
		}

		public int Emit_Literal(DynValue value)
		{
			return Emit(OpCode.Literal, reference: AddConstant(value));
		}

		public int Emit_Jump(OpCode jumpOpCode, int idx, int optPar = 0)
		{
			return Emit(jumpOpCode, idx, optPar);
		}

		public int Emit_MkTuple(int cnt)
		{
			return Emit(OpCode.MkTuple, cnt);
		}

		public int Emit_Operator(OpCode opcode)
		{
			var i = Emit(opcode);

			if (opcode == OpCode.LessEq)
				Emit(OpCode.CNot);

			if (opcode == OpCode.Eq || opcode == OpCode.Less)
				Emit(OpCode.ToBool);

			return i;
		}


		[Conditional("EMIT_DEBUG_OPS")]
		public void Emit_Debug(string str)
		{
			Emit(OpCode.Debug, reference: AddName(str.Substring(0, Math.Min(32, str.Length))));
		}

		public int Emit_Enter(RuntimeScopeBlock runtimeScopeBlock)
		{
			return Emit(OpCode.Clean, runtimeScopeBlock.From, runtimeScopeBlock.ToInclusive);
		}

		public int Emit_Leave(RuntimeScopeBlock runtimeScopeBlock)
		{
			Emit_CloseBlock(runtimeScopeBlock);
			return Emit(OpCode.Clean, runtimeScopeBlock.From, runtimeScopeBlock.To);
		}

		public int Emit_Exit(RuntimeScopeBlock runtimeScopeBlock)
		{
			Emit_CloseBlock(runtimeScopeBlock);
			return Emit(OpCode.Clean, runtimeScopeBlock.From, runtimeScopeBlock.ToInclusive);
		}

		/// <summary>
		/// Clears the slots of a block from <paramref name="firstSlot"/> on, with those of its nested blocks.
		/// </summary>
		public int Emit_Clean(RuntimeScopeBlock runtimeScopeBlock, int firstSlot)
		{
			return Emit(OpCode.Clean, firstSlot, runtimeScopeBlock.ToInclusive);
		}

		// A value that waits to be closed has a key: 2 * slot + 1 for a <close> local, 2 * the first slot of the
		// loop's block for the closing value of a generic for. Close closes the running function's values from
		// a key up, last first, so a block closes its locals (and those of nested blocks, which sit in higher
		// slots) without the closing value of its own loop, and the loop's end closes that too.

		/// <summary>Closes the &lt;close&gt; locals of a block that has any, before its slots are cleared.</summary>
		public void Emit_CloseBlock(RuntimeScopeBlock runtimeScopeBlock)
		{
			if (runtimeScopeBlock.HasToBeClosed)
				runtimeScopeBlock.CloseAddress = Emit_Close(2 * runtimeScopeBlock.From + 1);
		}

		public int Emit_Close(int fromKey)
		{
			return Emit(OpCode.Close, fromKey);
		}

		/// <summary>Makes the local wait to be closed, when it holds a value that can be.</summary>
		public int Emit_ToClose(SymbolRef local)
		{
			return Emit(OpCode.ToClose, 2 * local.i_Index + 1, local.i_Index, reference: AddName(local.i_Name));
		}

		/// <summary>
		/// The same for the fourth value of a generic for: taken from the stack, where it is alone on top, or
		/// looked for in the values of the loop that are on top as one value or one tuple.
		/// </summary>
		public int Emit_ToCloseLoop(RuntimeScopeBlock loop, bool taken)
		{
			return Emit(OpCode.ToClose, 2 * loop.From, taken ? -2 : -1, reference: AddName("(for state)"));
		}

		/// <summary>The table of a named vararg parameter from the '...' on the stack, or the reverse.</summary>
		public int Emit_VarArgTable(bool pack)
		{
			return Emit(OpCode.VarArgTbl, pack ? 1 : 0);
		}

		/// <summary>'global name = value': the global on top of the stack has to be nil.</summary>
		public int Emit_GlobalDef(string name)
		{
			return Emit(OpCode.GlobalDef, reference: AddName(name));
		}

		public int Emit_Closure(SymbolRef[] symbols, int jmpnum)
		{
			return Emit(OpCode.Closure, jmpnum, reference: AddSymbolList(symbols));
		}

		public int Emit_Args(params SymbolRef[] symbols)
		{
			return Emit(OpCode.Args, reference: AddSymbolList(symbols));
		}

		public int Emit_Ret(int retvals)
		{
			return Emit(OpCode.Ret, retvals);
		}

		public int Emit_ToNum(int stage = 0)
		{
			return Emit(OpCode.ToNum, stage);
		}

		public int Emit_ToStr(int parts)
		{
			return Emit(OpCode.ToStr, parts);
		}

		/// <summary>
		/// The end of a numeric for's iteration: leaves the loop's block (as Emit_Leave), steps the counter
		/// and, while it is in range, stores it in <paramref name="loopVar"/> and jumps to <paramref name="bodyStart"/>.
		/// </summary>
		public int Emit_ForLoop(SymbolRef loopVar, RuntimeScopeBlock runtimeScopeBlock, int bodyStart, OpCode opcode = OpCode.ForLoop)
		{
			return Emit(opcode, bodyStart, runtimeScopeBlock.From, runtimeScopeBlock.To, slot: loopVar.i_Index, reference: AddSymbol(loopVar));
		}

		/// <summary>
		/// A table, prime if <paramref name="shared"/>, for the number of fields that its constructor lists. They
		/// share NumVal with the flag and stop at 4095, which also limits what a damaged dump can ask for.
		/// </summary>
		public int Emit_NewTable(bool shared, int named, int positional)
		{
			int fields = Math.Min(named, 4095) << 1 | Math.Min(positional, 4095) << 13;
			return Emit(OpCode.NewTable, fields | (shared ? 1 : 0));
		}

		/// <summary>
		/// The start of a generic for, with what its expressions left on the stack: three values, or one that can
		/// stand for several.
		/// </summary>
		public int Emit_IterPrep(bool luau, int values)
		{
			return Emit(luau ? OpCode.IterPrepLuau : OpCode.IterPrep, values);
		}

		public int Emit_IterUpd()
		{
			return Emit(OpCode.IterUpd);
		}

		public int Emit_Meta(string funcName, OpCodeMetadataType metaType, DynValue value = null)
		{
			return Emit(OpCode.Meta, numVal2: (int)metaType, reference: AddName(funcName), slot: value != null ? AddConstant(value) : -1);
		}


		public int Emit_BeginFn(RuntimeScopeFrame stackFrame)
		{
			return Emit(OpCode.BeginFn, stackFrame.Count, stackFrame.ToFirstBlock, reference: AddSymbolList(stackFrame.DebugSymbols.ToArray()));
		}

		public int Emit_Scalar()
		{
			return Emit(OpCode.Scalar);
		}

		public int Emit_Load(SymbolRef sym)
		{
			switch (sym.Type)
			{
				case SymbolRefType.Global:
					Emit_Load(sym.i_Env);
					Emit(OpCode.Index, reference: AddField(DynValue.NewString(sym.i_Name)));
					return 2;
				case SymbolRefType.Local:
					Emit(OpCode.Local, slot: sym.i_Index, reference: AddSymbol(sym));
					return 1;
				case SymbolRefType.Upvalue:
					Emit(OpCode.Upvalue, slot: sym.i_Index, reference: AddSymbol(sym));
					return 1;
				default:
					throw new InternalErrorException("Unexpected symbol type : {0}", sym);
			}
		}

		public int Emit_Store(SymbolRef sym, int stackofs, int tupleidx)
		{
			switch (sym.Type)
			{
				case SymbolRefType.Global:
					Emit_Load(sym.i_Env);
					Emit(OpCode.IndexSet, stackofs, tupleidx, slot: AddSymbol(sym), reference: AddField(DynValue.NewString(sym.i_Name)));
					return 2;
				case SymbolRefType.Local:
					Emit(OpCode.StoreLcl, stackofs, tupleidx, slot: sym.i_Index, reference: AddSymbol(sym));
					return 1;
				case SymbolRefType.Upvalue:
					Emit(OpCode.StoreUpv, stackofs, tupleidx, slot: sym.i_Index, reference: AddSymbol(sym));
					return 1;
				default:
					throw new InternalErrorException("Unexpected symbol type : {0}", sym);
			}
		}

		public int Emit_TblInitN()
		{
			return Emit(OpCode.TblInitN, reference: AddInitSite());
		}

		public int Emit_TblInitI(bool lastpos)
		{
			return Emit(OpCode.TblInitI, lastpos ? 1 : 0);
		}

		public int Emit_Index(DynValue index = null, bool isNameIndex = false, bool isExpList = false)
		{
			OpCode o;
			if (isNameIndex) o = OpCode.IndexN;
			else if (isExpList) o = OpCode.IndexL;
			else o = OpCode.Index;

			return Emit(o, reference: AddField(index));
		}

		public int Emit_IndexSet(int stackofs, int tupleidx, DynValue index = null, bool isNameIndex = false, bool isExpList = false)
		{
			OpCode o;
			if (isNameIndex) o = OpCode.IndexSetN;
			else if (isExpList) o = OpCode.IndexSetL;
			else o = OpCode.IndexSet;

			return Emit(o, stackofs, tupleidx, reference: AddField(index));
		}

		public int Emit_Copy(int numval)
		{
			return Emit(OpCode.Copy, numval);
		}

		public int Emit_Swap(int p1, int p2)
		{
			return Emit(OpCode.Swap, p1, p2);
		}

	}
}
