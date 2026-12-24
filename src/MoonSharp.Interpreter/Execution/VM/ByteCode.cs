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
		public List<Instruction> Code = new List<Instruction>();
		public Script Script { get; private set; }

		// The instructions as a plain array for the processor's fetch (see GetCodeArray).
		Instruction[] m_CodeArray = new Instruction[0];
		int m_CodeArrayCount = 0;
		private List<SourceRef> m_SourceRefStack = new List<SourceRef>();
		private SourceRef m_CurrentSourceRef = null;

		internal LoopTracker LoopTracker = new LoopTracker();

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

			for (int i = 0; i < Code.Count; i++)
			{
				if (Code[i].OpCode == OpCode.Debug)
					sb.AppendFormat("    {0}\n", Code[i]);
				else
					sb.AppendFormat("{0:X8}  {1}\n", i, Code[i]);
			}

			File.WriteAllText(file, sb.ToString());
		}
	#endif

		/// <summary>
		/// Returns the instructions as an array, so the processor fetches without going through List&lt;T&gt;.
		/// Code is only ever appended, so an array handed out earlier stays valid for every address it holds.
		/// The processor calls this again whenever it enters or returns to a function.
		/// </summary>
		internal Instruction[] GetCodeArray()
		{
			return m_CodeArrayCount == Code.Count ? m_CodeArray : ExtendCodeArray();
		}

		private Instruction[] ExtendCodeArray()
		{
			int count = Code.Count;

			if (count > m_CodeArray.Length)
				Array.Resize(ref m_CodeArray, Math.Max(count, m_CodeArray.Length * 2));

			for (int i = m_CodeArrayCount; i < count; i++)
				m_CodeArray[i] = Code[i];

			m_CodeArrayCount = count;
			return m_CodeArray;
		}

		/// <summary>
		/// Removes the instructions of a dump that turned out to be damaged.
		/// </summary>
		internal void RemoveFrom(int address)
		{
			Code.RemoveRange(address, Code.Count - address);

			if (m_CodeArrayCount > address)
			{
				Array.Clear(m_CodeArray, address, m_CodeArrayCount - address);
				m_CodeArrayCount = address;
			}
		}

		public int GetJumpPointForNextInstruction()
		{
			return Code.Count;
		}
		public int GetJumpPointForLastInstruction()
		{
			return Code.Count - 1;
		}

		public Instruction GetLastInstruction()
		{
			return Code[Code.Count - 1];
		}

		// Instructions between two counts for the limits of the Script.
		const int CountInterval = 1024;
		int m_UntilCount = CountInterval;
		bool m_IsLoading;

		internal Instruction AppendInstruction(Instruction c)
		{
			Code.Add(c);

			if (--m_UntilCount == 0)
			{
				m_UntilCount = CountInterval;
				Script.CountCode();
			}

			return c;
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
			return Code.Count;
		}

		/// <summary>
		/// Ends what <see cref="BeginLoad"/> started at <paramref name="first"/>. A load that failed leaves nothing.
		/// </summary>
		internal void EndLoad(int first, bool succeeded)
		{
			m_IsLoading = false;

			if (!succeeded)
			{
				LoopTracker = new LoopTracker();
				Script.DropCode(first);
			}
		}

		/// <summary>
		/// With ScriptOptions.UseLuaErrorLocations, gives an instruction the line that Lua gives it.
		/// Instructions have the location of their statement, whose first line is not the line of an error in a
		/// statement over several lines.
		/// </summary>
		internal void SetLuaLine(Instruction instruction, int line)
		{
			SourceRef statement = instruction.SourceCodeRef;

			if (Script.Options.UseLuaErrorLocations && statement != null && statement.FromLine != line)
				instruction.SourceCodeRef = new SourceRef(statement.SourceIdx, 0, 0, line, line, false).SetNoBreakPoint();
		}

		public Instruction Emit_Nop(string comment)
		{
			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.Nop, Name = comment });
		}

		public Instruction Emit_Invalid(string type)
		{
			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.Invalid, Name = type });
		}

		public Instruction Emit_Pop(int num = 1)
		{
			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.Pop, NumVal = num });
		}

		public void Emit_Call(int argCount, string debugName)
		{
			AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.Call, NumVal = argCount, Name = debugName });
		}

		public void Emit_ThisCall(int argCount, string debugName)
		{
			AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.ThisCall, NumVal = argCount, Name = debugName });
		}

		public Instruction Emit_Literal(DynValue value)
		{
			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.Literal, Value = value });
		}

		public Instruction Emit_Jump(OpCode jumpOpCode, int idx, int optPar = 0)
		{
			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = jumpOpCode, NumVal = idx, NumVal2 = optPar });
		}

		public Instruction Emit_MkTuple(int cnt)
		{
			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.MkTuple, NumVal = cnt });
		}

		public Instruction Emit_Operator(OpCode opcode)
		{
			var i = AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = opcode });

			if (opcode == OpCode.LessEq)
				AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.CNot });

			if (opcode == OpCode.Eq || opcode == OpCode.Less)
				AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.ToBool });

			return i;
		}


		[Conditional("EMIT_DEBUG_OPS")]
		public void Emit_Debug(string str)
		{
			AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.Debug, Name = str.Substring(0, Math.Min(32, str.Length)) });
		}

		public Instruction Emit_Enter(RuntimeScopeBlock runtimeScopeBlock)
		{
			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.Clean, NumVal = runtimeScopeBlock.From, NumVal2 = runtimeScopeBlock.ToInclusive });
		}

		public Instruction Emit_Leave(RuntimeScopeBlock runtimeScopeBlock)
		{
			Emit_CloseBlock(runtimeScopeBlock);
			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.Clean, NumVal = runtimeScopeBlock.From, NumVal2 = runtimeScopeBlock.To });
		}

		public Instruction Emit_Exit(RuntimeScopeBlock runtimeScopeBlock)
		{
			Emit_CloseBlock(runtimeScopeBlock);
			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.Clean, NumVal = runtimeScopeBlock.From, NumVal2 = runtimeScopeBlock.ToInclusive });
		}

		/// <summary>
		/// Clears the slots of a block from <paramref name="firstSlot"/> on, with those of its nested blocks.
		/// </summary>
		public Instruction Emit_Clean(RuntimeScopeBlock runtimeScopeBlock, int firstSlot)
		{
			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.Clean, NumVal = firstSlot, NumVal2 = runtimeScopeBlock.ToInclusive });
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

		public Instruction Emit_Close(int fromKey)
		{
			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.Close, NumVal = fromKey });
		}

		/// <summary>Makes the local wait to be closed, when it holds a value that can be.</summary>
		public Instruction Emit_ToClose(SymbolRef local)
		{
			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.ToClose, NumVal = 2 * local.i_Index + 1, NumVal2 = local.i_Index, Name = local.i_Name });
		}

		/// <summary>The same for the fourth value of the generic for whose values are on top of the stack.</summary>
		public Instruction Emit_ToCloseLoop(RuntimeScopeBlock loop)
		{
			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.ToClose, NumVal = 2 * loop.From, NumVal2 = -1, Name = "(for state)" });
		}

		/// <summary>The table of a named vararg parameter from the '...' on the stack, or the reverse.</summary>
		public Instruction Emit_VarArgTable(bool pack)
		{
			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.VarArgTbl, NumVal = pack ? 1 : 0 });
		}

		/// <summary>'global name = value': the global on top of the stack has to be nil.</summary>
		public Instruction Emit_GlobalDef(string name)
		{
			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.GlobalDef, Name = name });
		}

		public Instruction Emit_Closure(SymbolRef[] symbols, int jmpnum)
		{
			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.Closure, SymbolList = symbols, NumVal = jmpnum });
		}

		public Instruction Emit_Args(params SymbolRef[] symbols)
		{
			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.Args, SymbolList = symbols });
		}

		public Instruction Emit_Ret(int retvals)
		{
			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.Ret, NumVal = retvals });
		}

		public Instruction Emit_ToNum(int stage = 0)
		{
			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.ToNum, NumVal = stage });
		}

		public Instruction Emit_ToStr(int parts)
		{
			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.ToStr, NumVal = parts });
		}

		/// <summary>
		/// The end of a numeric for's iteration: leaves the loop's block (as Emit_Leave), steps the counter
		/// and, while it is in range, stores it in <paramref name="loopVar"/> and jumps to <paramref name="bodyStart"/>.
		/// </summary>
		public Instruction Emit_ForLoop(SymbolRef loopVar, RuntimeScopeBlock runtimeScopeBlock, int bodyStart)
		{
			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.ForLoop, Symbol = loopVar, NumVal = bodyStart, NumVal2 = runtimeScopeBlock.From, NumVal3 = runtimeScopeBlock.To });
		}

		/// <summary>
		/// A table, prime if <paramref name="shared"/>, for the number of fields that its constructor lists. They
		/// share NumVal with the flag and stop at 4095, which also limits what a damaged dump can ask for.
		/// </summary>
		public Instruction Emit_NewTable(bool shared, int named, int positional)
		{
			int fields = Math.Min(named, 4095) << 1 | Math.Min(positional, 4095) << 13;
			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.NewTable, NumVal = fields | (shared ? 1 : 0) });
		}

		public Instruction Emit_IterPrep(bool luau)
		{
			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = luau ? OpCode.IterPrepLuau : OpCode.IterPrep });
		}

		public Instruction Emit_ExpTuple(int stackOffset)
		{
			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.ExpTuple, NumVal = stackOffset });
		}

		public Instruction Emit_IterUpd()
		{
			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.IterUpd });
		}

		public Instruction Emit_Meta(string funcName, OpCodeMetadataType metaType, DynValue value = null)
		{
			return AppendInstruction(new Instruction(m_CurrentSourceRef)
			{
				OpCode = OpCode.Meta,
				Name = funcName,
				NumVal2 = (int)metaType,
				Value = value
			});
		}


		public Instruction Emit_BeginFn(RuntimeScopeFrame stackFrame)
		{
			return AppendInstruction(new Instruction(m_CurrentSourceRef)
			{
				OpCode = OpCode.BeginFn,
				SymbolList = stackFrame.DebugSymbols.ToArray(),
				NumVal = stackFrame.Count,
				NumVal2 = stackFrame.ToFirstBlock,
			});
		}

		public Instruction Emit_Scalar()
		{
			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.Scalar });
		}

		public int Emit_Load(SymbolRef sym)
		{
			switch (sym.Type)
			{
				case SymbolRefType.Global:
					Emit_Load(sym.i_Env);
					AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.Index, Value = DynValue.NewString(sym.i_Name) });
					return 2;
				case SymbolRefType.Local:
					AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.Local, Symbol = sym });
					return 1;
				case SymbolRefType.Upvalue:
					AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.Upvalue, Symbol = sym });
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
					AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.IndexSet, Symbol = sym, NumVal = stackofs, NumVal2 = tupleidx, Value = DynValue.NewString(sym.i_Name) });
					return 2;
				case SymbolRefType.Local:
					AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.StoreLcl, Symbol = sym, NumVal = stackofs, NumVal2 = tupleidx });
					return 1;
				case SymbolRefType.Upvalue:
					AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.StoreUpv, Symbol = sym, NumVal = stackofs, NumVal2 = tupleidx });
					return 1;
				default:
					throw new InternalErrorException("Unexpected symbol type : {0}", sym);
			}
		}

		public Instruction Emit_TblInitN()
		{
			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.TblInitN });
		}

		public Instruction Emit_TblInitI(bool lastpos)
		{
			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.TblInitI, NumVal = lastpos ? 1 : 0 });
		}

		public Instruction Emit_Index(DynValue index = null, bool isNameIndex = false, bool isExpList = false)
		{
			OpCode o;
			if (isNameIndex) o = OpCode.IndexN;
			else if (isExpList) o = OpCode.IndexL;
			else o = OpCode.Index;

			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = o, Value = index });
		}

		public Instruction Emit_IndexSet(int stackofs, int tupleidx, DynValue index = null, bool isNameIndex = false, bool isExpList = false)
		{
			OpCode o;
			if (isNameIndex) o = OpCode.IndexSetN;
			else if (isExpList) o = OpCode.IndexSetL;
			else o = OpCode.IndexSet;

			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = o, NumVal = stackofs, NumVal2 = tupleidx, Value = index });
		}

		public Instruction Emit_Copy(int numval)
		{
			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.Copy, NumVal = numval });
		}

		public Instruction Emit_Swap(int p1, int p2)
		{
			return AppendInstruction(new Instruction(m_CurrentSourceRef) { OpCode = OpCode.Swap, NumVal = p1, NumVal2 = p2 });
		}

	}
}
