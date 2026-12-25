#define EMIT_DEBUG_OPS

using MoonSharp.Interpreter.DataStructs;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using MoonSharp.Interpreter.Debugging;

namespace MoonSharp.Interpreter.Execution.VM
{
	/// <summary>
	/// The code of one chunk, with everything its instructions refer to. The closures made from it hold it, and so do
	/// the frames that run them: when none is left, the collector frees it. Its addresses count from 0.
	/// </summary>
	internal class ByteCode : RefIdObject
	{
		public Script Script { get; private set; }

		/// <summary>
		/// The text and the positions of the chunk; null while it is loaded, when the source holds them.
		/// </summary>
		internal SourceText Text;

		/// <summary>The text, when it can be exchanged while the script lives (ScriptOptions.HotReload); else null.</summary>
		internal Reload.HotSource Hot;

		// What the arrays below come from, until Seal.
		LoadBuffers m_Buffers = LoadBuffers.Take();
		internal CodeInstruction[] Code;
		internal LuaValue[] Constants;
		internal FieldSite[] Fields;
		internal SymbolRef[] Symbols;
		internal SymbolRef[][] SymbolLists;
		string[] m_Names;
		SourceRef[] m_Sources;
		int[] m_SourceOf;
		int m_ConstantCount, m_FieldCount, m_SymbolCount, m_SymbolListCount, m_NameCount, m_SourceCount;

		/// <summary>
		/// The number of instructions in <see cref="Code"/>, which can be longer.
		/// </summary>
		internal int Count;

		/// <summary>
		/// The identifiers of the source, each once: the Script keeps them for later chunks while a chunk uses them.
		/// </summary>
		internal readonly List<string> Names = new List<string>();
		// The long strings among the constants, the keys and the names. The script can hold them too, so a measurement
		// visits them. The bytes of the short ones are the chunk's: when the script holds one too, it counts twice.
		internal readonly List<string> LongStrings = new List<string>(0);
		long m_StringBytes;
		// Instructions between two counts for the limits of the Script.
		const int CountInterval = 1024;
		int m_UntilCount = CountInterval;
		private GrowingArray<SourceRef> m_SourceRefStack = new GrowingArray<SourceRef>();
		private SourceRef m_CurrentSourceRef = null;

		internal LoopTracker LoopTracker = new LoopTracker();

		// The register code of the chunk's functions, or none when they have stack code.
		internal RegisterProto[] Registers = new RegisterProto[0];
		// What the traps of breakpoints replaced, by address; null without one (BreakpointTraps).
		internal Dictionary<int, TrapSite> Traps;
		int m_RegisterCount;
		long m_RegisterBytes;
		/// <summary>What the register compiler holds of the function that it compiles.</summary>
		internal long UnfinishedBytes;

		// Every chunk starts with the places where the stack code goes on in register code, also a chunk that has none:
		// so these addresses mean nothing else in any chunk. The Nop before each is what "the instruction before the return
		// address" finds (Processor.RegisterSource).
		internal const int RegisterReturns = 6;
		// A call that register code makes returns here (RegResume), a tail call here (Ret), and a coroutine that yielded by
		// itself goes on here (RegCont).
		internal const int RegisterResume = 1, RegisterTailReturn = 3, RegisterContinue = 5;
		// The call instruction of a call that register code makes: the Nop before.
		internal const int RegisterCall = RegisterResume - 1;

		void EmitRegisterReturns()
		{
			Reserve(RegisterReturns);
			Emit(OpCode.Nop);
			Emit(OpCode.RegResume);
			Emit(OpCode.Nop);
			Emit_Ret(1);
			Emit(OpCode.Nop);
			Emit(OpCode.RegCont);
		}

		/// <summary>
		/// Adds a function with register code: a Meta, where every call from outside of register code enters it.
		/// </summary>
		internal void AddRegisterCode(RegisterProto code)
		{
			Script.LargestFrame = Math.Max(Script.LargestFrame, code.FrameSize);
			Append(ref Registers, ref m_RegisterCount, code);
			UnfinishedBytes = 0;
			m_RegisterBytes += code.Bytes;
			Reserve(ref Code, Count + 1);
			Reserve(ref m_SourceOf, Count + 1);
			ref CodeInstruction entry = ref Code[Count];
			entry.OpCode = OpCode.Meta;
			entry.FusedOpCode = OpCode.RegEnter;
			entry.NumVal2 = (int)(code.IsChunk ? OpCodeMetadataType.ChunkEntrypoint : OpCodeMetadataType.FunctionEntrypoint);
			entry.NumVal3 = m_RegisterCount - 1;
			entry.Slot = entry.Ref = -1;
			m_SourceOf[Count++] = code.IsChunk ? 0 : code.FirstSource; // the first position is null, that of the return addresses
		}

		/// <summary>
		/// Takes the functions away again: one of the chunk cannot have register code, so all get stack code.
		/// </summary>
		internal void DropRegisterCode()
		{
			Count = CountedInstructions = RegisterReturns;
			Registers = new RegisterProto[0];
			m_RegisterCount = 0;
			m_RegisterBytes = UnfinishedBytes = 0;
			m_Buffers.Keys.Clear();
		}

		/// <summary>
		/// Ends what <see cref="Tree.RegisterCompiler.CompileAll"/> or the load of a dump did.
		/// </summary>
		internal void SealRegisters()
		{
			Script.AllowRegisters();
			Array.Resize(ref Registers, m_RegisterCount);

			for (int k = 0; k < m_RegisterCount; k++)
			{
				RFunction[] functions = Registers[k].Functions;

				for (int f = 0; functions != null && f < functions.Length; f++)
					functions[f].Code = RegisterCodeAt(functions[f].Address);
			}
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
			Code = m_Buffers.Code;
			Constants = m_Buffers.Constants;
			Fields = m_Buffers.Fields;
			Symbols = m_Buffers.Symbols;
			SymbolLists = m_Buffers.SymbolLists;
			m_Names = m_Buffers.Names;
			m_Sources = m_Buffers.Sources;
			m_SourceOf = m_Buffers.SourceOf;
			EmitRegisterReturns();
		}


		/// <summary>
		/// The instructions emitted until the result is disposed of are those of <paramref name="sref"/>.
		/// </summary>
		public SourceGuard EnterSource(SourceRef sref)
		{
			PushSourceRef(sref);
			return new SourceGuard(this);
		}

		// A struct: a load enters a source for every statement.
		internal readonly struct SourceGuard : IDisposable
		{
			readonly ByteCode m_Bc;

			public SourceGuard(ByteCode bc)
			{
				m_Bc = bc;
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
			m_SourceRefStack.RemoveLast();
			m_CurrentSourceRef = (m_SourceRefStack.Count > 0) ? m_SourceRefStack[m_SourceRefStack.Count - 1] : null;
		}

		/// <summary>
		/// The instructions as text, for a debugger (<see cref="IDebugger.SetByteCode"/>). Those of register code: one function after the
		/// other, each with its operands A, B, C and N.
		/// </summary>
		internal string[] ToText()
		{
			var text = new List<string>();

			foreach (RegisterProto p in Registers)
				foreach (RInstr i in p.Code)
					text.Add(string.Format("{0} {1} {2} {3} {4}", i.Op.ToString().ToUpperInvariant(), i.A, i.B, i.C, i.N));

			for (int i = 0; Registers.Length == 0 && i < Count; i++)
				text.Add(GetInstruction(i).ToString());

			return text.ToArray();
		}

		/// <summary>
		/// Where <see cref="ToText"/> has an instruction of register code.
		/// </summary>
		internal int LineOfText(RegisterProto function, int pc)
		{
			for (int k = 0; Registers[k] != function; k++)
				pc += Registers[k].Code.Length;

			return pc;
		}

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

		/// <summary>
		/// Ends a chunk: its instructions become code. Stack code is fused from <paramref name="fuseFrom"/> on.
		/// </summary>
		internal void Seal(int fuseFrom = int.MaxValue)
		{
			Script.CountCode(this);

			Names.TrimExcess();

			// Only a load needs these.
			m_SourceRefStack = null;
			LoopTracker = null;

			Reserve(ref Code, Count + 1);
			LoadBuffers buffers = m_Buffers;
			m_Buffers = null;
			LoadBuffers.CopyOut(ref Code, Count + 1, Count + 1, ref buffers.Code);
			LoadBuffers.CopyOut(ref m_SourceOf, Count, Count, ref buffers.SourceOf);
			LoadBuffers.CopyOut(ref Constants, m_ConstantCount, m_ConstantCount, ref buffers.Constants);
			LoadBuffers.CopyOut(ref Fields, m_FieldCount, m_FieldCount, ref buffers.Fields);
			LoadBuffers.CopyOut(ref Symbols, m_SymbolCount, m_SymbolCount, ref buffers.Symbols);
			LoadBuffers.CopyOut(ref SymbolLists, m_SymbolListCount, m_SymbolListCount, ref buffers.SymbolLists);
			LoadBuffers.CopyOut(ref m_Names, m_NameCount, m_NameCount, ref buffers.Names);
			LoadBuffers.CopyOut(ref m_Sources, m_SourceCount, m_SourceCount, ref buffers.Sources);
			buffers.Release();
			Code[Count].OpCode = OpCode.Invalid; // where fusion stops looking

			if (fuseFrom < Count)
				InstructionFusion.Fuse(this, fuseFrom, Count);
		}

		int Emit(OpCode opcode, int numVal = 0, int numVal2 = 0, int numVal3 = 0, int slot = -1, int reference = -1)
		{
			// One place with the calls: a load emits 150 instructions per KB.
			if (Count >= Code.Length || Count >= m_SourceOf.Length)
			{
				Reserve(ref Code, Count + 1);
				Reserve(ref m_SourceOf, Count + 1);
			}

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
				Script.CountCode(this);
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
		/// Makes room for the <paramref name="count"/> instructions of a dump, exactly, so that <see cref="Seal"/> copies nothing.
		/// </summary>
		internal void ReserveAll(int count)
		{
			if ((long)MemoryMeter.InstructionBytes * count <= Script.MemoryLeft)
			{
				LoadBuffers.CopyOut(ref Code, Count + count + 1, Count, ref m_Buffers.Code);
				LoadBuffers.CopyOut(ref m_SourceOf, Count + count, Count, ref m_Buffers.SourceOf);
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

		/// <summary>
		/// The number of a new position (<see cref="SourceAt"/>): <paramref name="place"/>, or the line of it that an error names, as
		/// Lua does; 0 for all of it.
		/// </summary>
		internal int AddPosition(SourceRef place, int line = 0)
		{
			return AddSource(line != 0 && Script.Options.UseLuaErrorLocations && place != null && place.FromLine != line
				? new SourceRef(place.SourceIdx, 0, 0, line, line, false).SetNoBreakPoint() : place);
		}

		/// <summary>
		/// Adds the position of a dump that has the number <see cref="NextSource"/>.
		/// </summary>
		internal void AppendSource(SourceRef source)
		{
			Append(ref m_Sources, ref m_SourceCount, source);
		}

		internal int NextSource
		{
			get { return m_SourceCount; }
		}

		/// <summary>
		/// Adds the places of register code that can have a breakpoint.
		/// </summary>
		internal void AddPlacesTo(GrowingArray<SourceRef> places)
		{
			for (int k = 0; k < m_SourceCount; k++)
				if (m_Sources[k] != null)
					places.Add(m_Sources[k]);
		}

		int AddSource(SourceRef source)
		{
			if (m_SourceCount == 0 || m_Sources[m_SourceCount - 1] != source)
				Append(ref m_Sources, ref m_SourceCount, source);

			return m_SourceCount - 1;
		}

		/// <summary>Until <see cref="Seal"/>.</summary>
		internal LoadBuffers Buffers { get { return m_Buffers; } }

		int AddName(string name)
		{
			if (name == null)
				return -1;

			Append(ref m_Names, ref m_NameCount, name);
			return m_NameCount - 1;
		}

		internal int AddSymbolList(SymbolRef[] symbols)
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

			// The same few constants follow each other: nil, 0, 1.
			for (int k = m_ConstantCount - 1; k >= 0 && k >= m_ConstantCount - 8; k--)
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

			return key.Type == DataType.String ? AddField(key.String, key) : AddSite(key);
		}

		// Of a name that the chunk has as a key already, the value is that one.
		int AddField(string name, DynValue key = null)
		{
			DynValue same;

			if (!m_Buffers.Keys.TryGetValue(name, out same))
			{
				AddString(name);
				m_Buffers.Keys.Add(name, same = key ?? DynValue.NewString(name));
			}

			return AddSite(same);
		}

		/// <summary>
		/// Counts the name of a field that register code has, once.
		/// </summary>
		internal void AddKey(string name)
		{
			if (!m_Buffers.Keys.ContainsKey(name))
			{
				AddString(name);
				m_Buffers.Keys.Add(name, null);
			}
		}

		int AddSite(DynValue key)
		{
			Append(ref Fields, ref m_FieldCount, new FieldSite() { Key = key });
			return m_FieldCount - 1;
		}

		internal void AddString(string s)
		{
			if (s == "__mode")
				Script.HasWeakTables = true;

			if (s == null)
				return;

			long bytes = MemoryMeter.StringBytes(s.Length);

			if (s.Length < 64)
			{
				m_StringBytes += bytes;
			}
			else
			{
				Script.Charge(bytes);
				LongStrings.Add(s);
			}
		}

		// { [k] = v } has a cache for the case that k is the same string every time, as in { x = v }.
		int AddInitSite()
		{
			return AddSite(null);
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
				Array.Resize(ref items, Math.Max(count, items.Length < 64 ? items.Length * 2 : items.Length + (items.Length >> 1)));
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
			if (i.FusedOpCode == OpCode.RegEnter)
				return NameOf(Registers[i.NumVal3]);

			if (i.Ref >= -1)
				return i.Ref >= 0 ? m_Names[i.Ref] : null;

			// A function without a name of its own (Emit_FunctionEntry).
			return "<" + m_Sources[-2 - i.Ref].FormatLocation(Script, true) + ">";
		}

		/// <summary>
		/// The name of a function with register code.
		/// </summary>
		internal string NameOf(RegisterProto function)
		{
			// Made once: each caught error asks for the names on the stack, and the text was a quarter of its time.
			if (function.Name == null && function.NameSource >= 0)
				function.Name = "<" + m_Sources[function.NameSource].FormatLocation(Script, true) + ">";

			return function.Name;
		}

		/// <summary>
		/// Moves <paramref name="address"/> past the Nops there to the Meta of a function; false when it is not one's.
		/// </summary>
		internal bool FindMeta(ref int address)
		{
			while (Code[address].OpCode == OpCode.Nop)
				address++;

			return Code[address].OpCode == OpCode.Meta;
		}

		// Where an error can ask for a position with the address of an instruction, register code gives the number of the position
		// itself (SourceAt), as an address from here down.
		const int FirstPosition = -1000;

		internal static int AddressOfPosition(int source)
		{
			return FirstPosition - source;
		}

		internal static bool IsPosition(int address)
		{
			return address <= FirstPosition;
		}

		internal bool IsAddress(int address)
		{
			return IsPosition(address) || (uint)address < (uint)Count;
		}

		internal SourceRef SourceOf(int address)
		{
			return m_Sources[IsPosition(address) ? FirstPosition - address : m_SourceOf[address]];
		}

		internal bool HasBreakpoint()
		{
			for (int k = 0; k < m_SourceCount; k++)
			{
				if (m_Sources[k] != null && m_Sources[k].Breakpoint)
					return true;
			}

			return false;
		}

		// A position by its number, which register code keeps for each of its instructions (RegisterProto.Sources).
		internal SourceRef SourceAt(int index)
		{
			return m_Sources[index];
		}

		/// <summary>
		/// What the code holds, for <see cref="MemoryMeter"/>. An access with a
		/// constant key counts the cache that it gets when it runs.
		/// </summary>
		internal long Bytes
		{
			get
			{
				return (long)MemoryMeter.InstructionBytes * Count + (long)MemoryMeter.ValueBytes * m_ConstantCount
					+ (long)MemoryMeter.FieldSiteBytes * m_FieldCount + (long)MemoryMeter.SymbolBytes * (m_SymbolCount + m_SymbolListCount)
					+ (long)MemoryMeter.SourceRefBytes * m_SourceCount + 8L * m_NameCount + m_RegisterBytes + UnfinishedBytes + m_StringBytes + MemoryMeter.ChunkBytes + 8L * Names.Count;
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
		/// What <see cref="Script.CountCode"/> has counted of the chunk while it is loaded.
		/// </summary>
		internal long CountedBytes;
		internal int CountedInstructions;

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
				Emit_Close(2 * runtimeScopeBlock.From + 1);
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


		/// <summary>
		/// The entry of a function. One without a <paramref name="name"/> is called by where it starts,
		/// "&lt;chunk:line&gt;": that text is made when an error, a debugger or a dump asks for it, not at each load.
		/// </summary>
		public int Emit_FunctionEntry(string name)
		{
			int meta = Emit_Meta(name, OpCodeMetadataType.FunctionEntrypoint);

			if (name == null)
				Code[meta].Ref = -2 - m_SourceOf[meta];

			return meta;
		}

		public int Emit_BeginFn(RuntimeScopeFrame stackFrame)
		{
			return Emit(OpCode.BeginFn, stackFrame.Count, stackFrame.ToFirstBlock, reference: AddSymbolList(stackFrame.DebugSymbols));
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
					Emit(OpCode.Index, reference: AddField(sym.i_Name));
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
					Emit(OpCode.IndexSet, stackofs, tupleidx, slot: AddSymbol(sym), reference: AddField(sym.i_Name));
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

		public int Emit_Index(DynValue index = null, bool isExpList = false)
		{
			return Emit(isExpList ? OpCode.IndexL : OpCode.Index, reference: AddField(index));
		}

		public int Emit_Index(string name)
		{
			return Emit(OpCode.IndexN, reference: AddField(name));
		}

		public int Emit_IndexSet(int stackofs, int tupleidx, DynValue index = null, bool isExpList = false)
		{
			return Emit(isExpList ? OpCode.IndexSetL : OpCode.IndexSet, stackofs, tupleidx, reference: AddField(index));
		}

		public int Emit_IndexSet(int stackofs, int tupleidx, string name)
		{
			return Emit(OpCode.IndexSetN, stackofs, tupleidx, reference: AddField(name));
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

	/// <summary>
	/// An address with the chunk it is in. Every chunk counts from 0, so for anything that outlives an instruction the
	/// address alone says nothing.
	/// </summary>
	internal struct CodeAddress
	{
		public readonly ByteCode Chunk;
		public readonly int Address;

		public CodeAddress(ByteCode chunk, int address)
		{
			Chunk = chunk;
			Address = address;
		}

		public bool Exists
		{
			get { return Chunk != null && Address >= 0 && Address < Chunk.Count; }
		}

		public SourceRef Source
		{
			get { return Exists ? Chunk.SourceOf(Address) : null; }
		}

		public bool Is(ByteCode chunk, int address)
		{
			return Chunk == chunk && Address == address;
		}
	}
}
