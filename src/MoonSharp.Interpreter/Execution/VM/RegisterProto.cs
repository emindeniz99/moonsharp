namespace MoonSharp.Interpreter.Execution.VM
{
	// Register code of a function (ScriptOptions.RegisterVm). Tree/RegisterCompiler.cs makes it, Processor_Registers.cs runs it,
	// docs/register-code.md explains it.
	//
	// R(x) is the slot base + x of the value stack. A local has the slot of its number. RK(x) is R(x), or the constant
	// K[~x] when x < 0. A jump goes by C: that many instructions on from the one behind it, or back. A list that ends in a call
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
		GetTableM,  // R(A) = R(B) [the values that the last call or ... left from R(C) on]; N = 1: of the Pack in R(C)
		SetTableM,  // R(A) [the values that the last call or ... left from R(B) on] = RK(C); N = 1: of the Pack in R(B)
		Self,       // R(A + 1) = R(B), R(A) = R(B) [name C]

		AddRR, SubRR, MulRR, DivRR, ModRR, PowRR, FloorDivRR,   // R(A) = R(B) op R(C)
		AddRK, SubRK, MulRK, DivRK, ModRK, PowRK, FloorDivRK,   // R(A) = R(B) op K[C]
		AddKR, SubKR, MulKR, DivKR, ModKR, PowKR, FloorDivKR,   // R(A) = K[B] op R(C)

		// Of a Lua 5.5 chunk, which looks for two integers before two floats. A chunk of Lua 5.2 has none of these.
		AddI, SubI, MulI, DivI, ModI, FloorDivI,          // R(A) = R(B) op R(C)
		AddIK, SubIK, MulIK, DivIK, ModIK, FloorDivIK,    // R(A) = R(B) op K[C]
		PowI,       // R(A) = R(B) ^ R(C)
		LtIJf, LtIJt, // as LtJf ..
		LeIJf, LeIJt,
		EqIJf, EqIJt,
		LenI,       // as Len, GetTable and SetTable
		GetTableI,
		SetTableI,
		Bits,       // R(A) = R(B) op R(C), N: 0 &, 1 |, 2 ~, 3 <<, 4 >>
		BitNot,     // R(A) = ~R(B)
		ForPrepI,   // from start, limit and step in R(A) .. what ForLoopI works on there; R(B) = the first value, or by C when there is none
		ForLoopI,   // the next value into R(B), then by C
		ToClose,    // R(A) waits to be closed under the key B (Processor_ToBeClosed.cs)
		CloseFrom,  // closes what waits from key A on
		VarArgTbl,  // N = 1: R(A) = the table of the arguments of '...' in R(B), of function f(...t); N = 0: C values that the
		            // table in R(B) holds into R(A) ..; C = -1: all
		GlobalDef,  // 'global x = v': an error unless R(A), the value of the global with the name RK(B), is nil
		Unm,        // R(A) = -R(B)
		Not,        // R(A) = not R(B)
		Len,        // R(A) = #R(B)
		Concat,     // R(A) = RK(B) .. RK(C); the next N are Concats too, each with the result of the one before as its R(C)
		ToStr,      // R(A) = `{R(B)}`, a string or a number as it is
		JoinStr,    // R(A) = the string of the C values from R(B) on

		Jmp,        // by C
		JmpIf,      // if R(A) by C
		JmpIfNot,   // if not R(A) by C
		TestSet,    // if (R(B) is true) == (N != 0) then R(A) = R(B), by C
		LtJf, LtJt, // if (RK(A) < RK(B)) is false (Jf) or true (Jt) by C
		LeJf, LeJt,
		EqJf, EqJt,

		ForNum,     // R(A) = tonumber(R(A)), or the error of value B of a numeric for
		ForPrep,    // R(A), R(A+1), R(A+2) are limit, step, counter: R(B) = counter, or by C when the loop is over
		ForLoop,    // counter += step; while in range R(B) = counter, by C
		ForEachPrep,// what a generic for keeps, iterator, state and control variable, in R(A) .. R(A+2) from its values there; N = 1: as Luau,
		            // whose __iter can give a value to close under the key B
		ForEach,    // a step over next or the iterator of ipairs into R(B) .. R(B+N-1), past the next two
		            // instructions, or by C at the end; the next instruction for any other iterator. N = ManyVariables: as many as
		            // the IterCall that follows has results
		IterCall,   // Call of R(A) with R(A+1), R(A+2): the copies of R(A-3) .. R(A-1) that ForEach made
		IterTest,   // R(A+2) = R(B), the new control value; by C when it is nil

		Call,       // C results of R(A)(N values from R(A+1)) into R(B) ..; C = -1: all, from R(A)
		CallT,      // return R(A)(N values from R(A+1))
		Ret0,       // return
		Ret1,       // return RK(A)
		RetN,       // return C values from R(A)

		Closure,    // R(A) = a function, Functions[Wide]
		Close,      // the locals from R(A) on go out of scope
		NewTable,   // R(A) = {} for B named and C positional values; N = 1: prime
		InitField,  // R(A) [RK(B)] = RK(C), without metamethods
		NewObject,  // R(A) = {}, N = 1: shared; with the names Names[C] and their values from R(B) on
		InitName,   // R(A) [name B] = RK(C), without metamethods
		InitArray,  // the next C positional values of table R(A) from R(B); N = 1: the last ones
		VarArg,     // C values of the '...' in R(B) into R(A) ..; C = -1: all
		LastArgs,   // the last argument R(A) of the call that follows is the ... in R(B): C# functions read it in place
		Open,       // the B values from R(A) on are the open values of the instruction that follows; N = 1: with the open values behind them
		Pack,       // R(A) = one value for all that the last call or ... left from R(B) on: the last value of an InitArray, or a key
		LoadKX,     // R(A) = K[Wide]: more constants than B can name
		JmpX,       // to the instruction Wide: farther than C can say
		Trap,       // only in RegisterProto.Run: asks the debugger (Processor.RegisterTrap), then runs the instruction of Code
	}

	internal struct RInstr
	{
		public const sbyte ManyVariables = sbyte.MaxValue;

		public ROp Op;
		public sbyte N;
		public short A, B, C;

		// B and C as one number.
		public int Wide
		{
			get { return (ushort)B | C << 16; }
			set { B = (short)value; C = (short)(value >> 16); }
		}
	}

	/// <summary>
	/// The start of a statement: its first instruction, the number of its position, and the registers above the locals that are in use.
	/// </summary>
	internal struct RStatement
	{
		public int Pc, Source, Temporaries;
	}

	/// <summary>
	/// The instructions between which a local is in scope, and the one after which it has its first value. From the
	/// first, SavedPc is greater. A statement can have no instruction of its own, so that two start at one instruction:
	/// FromStatement and ToStatement are the numbers of the statement that declares the local, -1 for a parameter, and of the last one that
	/// can name it.
	/// </summary>
	internal struct RScope
	{
		public int Local, From, To, Written, FromStatement, ToStatement;
	}

	/// <summary>
	/// A function that is written inside another: the address of its Meta, the register code it has, and
	/// for each of its upvalues the local or the upvalue of the outer function that it takes.
	/// </summary>
	internal struct RFunction
	{
		public int Address;
		public RegisterProto Code;
		public SymbolRef[] Upvalues;
	}

	/// <summary>
	/// The names of the fields of a constructor, all different.
	/// </summary>
	internal struct RNames
	{
		public string[] Keys;
		public int[] Hashes;
		public int Positional; // how many other values follow
		public int Site; // ConstructorSites; 0 until the first table
	}

	internal sealed class RegisterProto
	{
		public RInstr[] Code;
		// What the loop runs: Code, or, while the function has a breakpoint, a copy with ROp.Trap at the start of each
		// statement (BreakpointTraps). Everything else reads Code. The copy is not counted by the memory limit: it is the
		// debugger's, and a script cannot make one.
		public RInstr[] Run;
		// For a debugger, made when one first asks (BreakpointTraps.Statements): for each instruction the index in
		// Statements of the first statement that starts there, or -1. Those without code start where the next one does.
		public int[] StatementAt;
		// The first statement, where a breakpoint on the function's own line is hit.
		public int FirstStatement;
		// For each instruction, its position in the source: a number for ByteCode.SourceAt. Its complement for one that is not the
		// usual of its kind (IsFlagged).
		public int[] Sources;
		public LuaValue[] K;
		// The caches of the names, null until an instruction runs.
		public FieldCache[] Caches;
		// The key of each cache: what an error calls the field, the global or the method.
		public string[] Keys;
		public RStatement[] Statements;
		public RScope[] Scopes;
		public RNames[] Names;
		// What its Closure instructions make, or null.
		public RFunction[] Functions;
		// The name of the function for a traceback, or null and the number of the position that names it (ByteCode.NameOf).
		public string Name;
		public int NameSource;
		// The numbers of the positions of 'function' and of its 'end', for debug.getinfo.
		public int FirstSource, LastSource;
		// The names of the locals, in ByteCode.SymbolLists.
		public int SymbolList;
		// Parameters and locals come first, temporaries after them.
		public int Parameters, Locals, FrameSize;
		// The local that holds '...', or -1.
		public int VarArgs;
		// R(0) is _ENV, the upvalue 0.
		public bool IsChunk;

		public int SourceNumber(int pc)
		{
			int source = Sources[pc];
			return source < 0 ? ~source : source;
		}

		/// <summary>
		/// What a C# function or object asks: a call with a colon, a field whose name is in brackets, t["x"], or a
		/// global, which is _ENV["x"], several indexes, t[a, b], and in a function that has no cache left for it a GetTable or SetTable
		/// whose key is a name, t.x.
		/// </summary>
		public bool IsFlagged(int pc)
		{
			return Sources[pc] < 0;
		}

		/// <summary>
		/// What it holds, for <see cref="MemoryMeter"/>, with the cache that each name gets when it runs.
		/// </summary>
		public int Bytes
		{
			get
			{
				int names = 0, upvalues = 0;

				foreach (RNames n in Names)
					names += 80 + 12 * n.Keys.Length;

				for (int k = 0; Functions != null && k < Functions.Length; k++)
					upvalues += 48 + 8 * Functions[k].Upvalues.Length;

				return 256 + names + upvalues + MemoryMeter.SymbolBytes * Locals + (8 + 4) * Code.Length + MemoryMeter.ValueBytes * K.Length + (8 + 8 + MemoryMeter.FieldCacheBytes) * Caches.Length + 12 * Statements.Length + 24 * Scopes.Length;
			}
		}
	}
}
