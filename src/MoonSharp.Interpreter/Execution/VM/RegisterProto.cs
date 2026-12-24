namespace MoonSharp.Interpreter.Execution.VM
{
	// SPIKE (branch spike/register-vm-2, not for merging): register code of a function, next to its stack code.
	// Tree/RegisterCompiler.cs makes it, Processor_Registers.cs runs it, docs/research/2026-12-24-register-vm-2.md
	// says what it is for.
	//
	// R(x) is the slot base + x of the value stack. A local has the slot that the stack code gives it, and the
	// state of a loop stands where the stack code keeps it, so between two statements a register frame is a
	// stack frame, and a debugger that is attached goes on in the stack code (RegisterProto.Statements).
	// RK(x) is R(x), or the constant K[~x] when x < 0. A jump has its target in C. A list that ends in a call
	// or '...' has the count -1 - n, n being the values before it: the last call left the number of the others.
	internal enum ROp : byte
	{
		Move,       // R(A) = R(B)
		LoadK,      // R(A) = K[B]
		LoadN,      // R(A) = K[B], a number
		LoadNil,    // R(A) = nil
		GetUpval,   // R(A) = upvalue B
		SetUpval,   // upvalue B = RK(A)
		GetTabUp,   // R(A) = upvalue B [name C]
		SetTabUp,   // upvalue A [name B] = RK(C)
		GetField,   // R(A) = R(B) [name C]
		SetField,   // R(A) [name B] = RK(C)
		GetTable,   // R(A) = R(B) [RK(C)]
		SetTable,   // R(A) [RK(B)] = RK(C)
		Self,       // R(A + 1) = R(B), R(A) = R(B) [name C]

		AddRR, SubRR, MulRR, DivRR, ModRR, PowRR,   // R(A) = R(B) op R(C)
		AddRK, SubRK, MulRK, DivRK, ModRK, PowRK,   // R(A) = R(B) op K[C]
		AddKR, SubKR, MulKR, DivKR, ModKR, PowKR,   // R(A) = K[B] op R(C)
		Unm,        // R(A) = -R(B)
		Not,        // R(A) = not R(B)
		Len,        // R(A) = #R(B)
		Concat,     // R(A) = RK(B) .. RK(C)

		Jmp,        // to C
		JmpIf,      // if R(A) to C
		JmpIfNot,   // if not R(A) to C
		TestSet,    // if (R(B) is true) == (N != 0) then R(A) = R(B), to C
		LtJf, LtJt, // if (RK(A) < RK(B)) is false (Jf) or true (Jt) to C
		LeJf, LeJt,
		EqJf, EqJt,

		ForNum,     // R(A) = tonumber(R(A)), or the error of value B of a numeric for
		ForPrep,    // R(A), R(A+1), R(A+2) are limit, step, counter: R(B) = counter, or to C when the loop is over
		ForLoop,    // counter += step; while in range R(B) = counter, to C
		ForEachPrep,// the state of a generic for, from its three values R(A) .. R(A+2), into R(A)
		ForEach,    // a step over next or the iterator of ipairs into R(B) .. R(B+N-1), past the next two
		            // instructions, or to C at the end; the next instruction for any other iterator
		IterCall,   // Call of the iterator of state R(A - 1) with R(A), R(A+1), R(A+2)
		IterTest,   // R(B) is the new control value of state R(A): to C when it is nil

		Call,       // C results of R(A)(N values from R(A+1)) into R(B) ..; C = -1: all, from R(A)
		CallT,      // return R(A)(N values from R(A+1))
		Ret0,       // return
		Ret1,       // return RK(A)
		RetN,       // return C values from R(A)

		Closure,    // R(A) = the function of the Closure instruction of the stack code
		Close,      // the locals from R(A) on go out of scope
		NewTable,   // R(A) = {} for B named and C positional values; N = 1: prime
		InitField,  // R(A) [RK(B)] = RK(C), without metamethods
		InitArray,  // the next C positional values of table R(A) from R(B); N = 1: the last ones
		VarArg,     // C values of the '...' in R(B) into R(A) ..; C = -1: all
	}

	internal struct RInstr
	{
		public ROp Op;
		public sbyte N;
		public short A, B, C;
	}

	/// <summary>
	/// The start of a statement: the register code address, the stack code address and the registers above the
	/// locals that are in use.
	/// </summary>
	internal struct RStatement
	{
		public int Pc, Address, Temporaries;
	}

	/// <summary>
	/// The instructions between which a local is in scope. From the first, SavedPc is greater.
	/// </summary>
	internal struct RScope
	{
		public int Local, From, To;
	}

	internal sealed class RegisterProto
	{
		public RInstr[] Code;
		// For each instruction, the address of the stack instruction that does the same.
		public int[] Stack;
		public LuaValue[] K;
		// The caches of the names, null until an instruction runs, then shared with the stack instruction.
		public FieldCache[] Caches;
		public RStatement[] Statements;
		public RScope[] Scopes;
		public SymbolRef[] Symbols;
		// Parameters and locals come first, temporaries after them.
		public int Parameters, Locals, FrameSize;
		// The local that holds '...', or -1.
		public int VarArgs;
		// R(0) is _ENV, the upvalue 0.
		public bool IsChunk;
	}
}
