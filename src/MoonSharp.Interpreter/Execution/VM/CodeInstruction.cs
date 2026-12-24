namespace MoonSharp.Interpreter.Execution.VM
{
	/// <summary>
	/// An instruction as the VM runs it. It holds no reference, so a garbage collector has nothing to look at in
	/// the code of a chunk; what an instruction refers to is in the arrays of its <see cref="ByteCode"/>, and its
	/// source location in <see cref="ByteCode.SourceOf"/>.
	/// </summary>
	internal struct CodeInstruction
	{
		internal OpCode OpCode;
		// What the instruction loop runs (InstructionFusion): the opcode itself, unless the instruction starts a
		// fused sequence.
		internal OpCode FusedOpCode;
		internal int NumVal;
		internal int NumVal2;
		internal int NumVal3;
		// Of a fused opcode: the address after the sequence, and a second address or a local slot.
		internal int Next;
		internal int Target;
		// The slot of the local or upvalue that the instruction names. Of IndexSet, IndexSetN and IndexSetL, its
		// symbol, and of Meta, its constant; -1 for none.
		internal int Slot;
		// What the instruction refers to, -1 for nothing: a constant (Literal), a field site (Index.., IndexSet.., TblInitN),
		// a list of symbols (BeginFn, Args, Closure), a symbol (Local, Upvalue, StoreLcl, StoreUpv, ForLoop) or a name.
		internal int Ref;
	}

	/// <summary>
	/// An access with a constant key: the key, and the inline cache when it is a string. The cache is never saved.
	/// Of a TblInitN, only the cache.
	/// </summary>
	internal struct FieldSite
	{
		internal DynValue Key;
		internal FieldCache Cache;
	}
}
