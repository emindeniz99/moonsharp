namespace JsEngine
{
	// R(x) is slot base + x. R(0) is this, then come the parameters, the other variables and the temporaries. RK(x) is R(x), or the constant
	// K[~x] when x < 0. A jump has its target in C.
	enum Op : byte
	{
		Move,       // R(A) = R(B)
		LoadK,      // R(A) = K[B]
		GetGlobal,  // R(A) = the global with the name of cache C
		GetUp,      // R(A) = the variable B of the closure
		SetUp,      // the variable A of the closure = RK(C)
		GetCell,    // R(A) = the variable in the cell R(B)
		SetCell,    // the variable in the cell R(A) = RK(C)
		NewCell,    // R(A) = a cell; N = 1: that must not be read yet
		CellFrom,   // R(A) = a cell with the value of R(A), a parameter
		NextCell,   // R(A) = a cell with the value of the cell R(A): the next iteration has its own
		GetField,   // R(A) = R(B).name, with cache C
		GetLength,  // the same for length
		SetField,   // R(A).name = RK(C), with cache B
		GetElem,    // R(A) = R(B)[RK(C)]
		SetElem,    // R(A)[RK(B)] = RK(C)
		Accessors,  // R(A).name gets the functions R(C) and R(C + 1), or undefined for one that is not there, with cache B; N = the flags
		Delete,     // R(A) = delete R(B)[RK(C)]
		TypeOf,     // R(A) = typeof R(B)
		InstanceOf, // R(A) = R(B) instanceof R(C)
		In,         // R(A) = RK(B) in R(C)
		Self,       // R(A + 1) = R(B), R(A) = R(B).name with cache C

		AddRR, SubRR, MulRR, DivRR, ModRR,  // R(A) = R(B) op R(C)
		AddRK, SubRK, MulRK, DivRK, ModRK,  // R(A) = R(B) op K[C], a number
		Bits,       // R(A) = RK(B) op RK(C), N: & | ^ << >> >>>
		Concat,     // R(A) = the text of the C values from R(B) on; one of the first two is a text
		Neg, Not, ToNumber, // R(A) = op R(B)
		Inc,        // R(A) = the number R(A) + N
		CmpLt, CmpLe, CmpEq, // R(A) = RK(B) op RK(C); N = 1: not

		Jmp,
		JmpT, JmpF, // if R(A) is truthy, or not
		OrJmp,      // if (R(B) is truthy) == (N != 0) then R(A) = R(B), to C
		LtJf, LtJt, LeJf, LeJt, // if RK(A) op RK(B) is false (Jf) or true (Jt)
		EqJf, EqJt, // ===
		LooseJf, LooseJt, // ==
		LoopLt,     // R(A)++, to C if R(A) < RK(B)

		Call,       // R(B) = R(A) with this R(A + 1) and N arguments after it; N < 0: ~N of them, then those of Spread, which left the end of the list in the frame. C = 1: this is undefined
		New,        // R(B) = new R(A) ..
		Spread,     // the elements of R(A) into R(A) ..
		Ret,        // return RK(A)
		Throw,      // throw RK(A)
		Fail,       // the TypeError K[A]
		Closure,    // R(A) = function B
		Class,      // R(A) = class B
		NewObject,  // R(A) = the literal C with its values from R(B) on
		NewArray,   // R(A) = [the C values from R(B) on]
		AddItems,   // the C values from R(B) on go to the end of the array R(A)
		RegExp,     // R(A) = the literal K[B]
		ForOfPrep,  // R(A) is an array, R(A + 1) = 0
		ForOf,      // R(B) = the next element, or to C
	}

	struct Instr
	{
		public Op Op;
		public sbyte N;
		public short A, B, C;
	}

	// What an access with a name found the last time: Slot in the object itself (Holder null) or in the prototype Holder, -1 for nowhere. For an
	// assignment that added the name, Next is the shape after it. Everything about prototypes holds while Runtime.Epoch is Epoch.
	struct PropertyCache
	{
		public Shape Shape;
		public Shape Next;
		public JsObject Holder;
		public int Slot;
		public int Epoch;
	}

	// An error between From and To (instructions, To not included) goes on at Target, with the error in Register. The innermost comes first.
	struct Handler
	{
		public int From, To, Target, Register;
	}

	struct Capture
	{
		public bool FromParent; // a register of the function around it, else one of that function's own captures
		public int Index;
	}

	sealed class ObjectLiteral
	{
		public object[] Keys;
		public Shape Shape;
	}

	enum MemberKind : byte { Method, Getter, Setter }

	sealed class ClassCode
	{
		public int Constructor = -1;
		public string Name;
		public object[] Names;
		public int[] Functions;
		public MemberKind[] Kinds;
		public bool[] Statics;
	}

	sealed class FunctionCode
	{
		public string Name;
		public Instr[] Code;
		public Value[] K;
		public object[] Names; // of the caches
		public PropertyCache[] Caches;
		public int[] Positions; // of each instruction, in the source
		public Handler[] Handlers;
		public string Source;
		public FunctionCode[] Functions;
		public Capture[] Captures;
		public ObjectLiteral[] Objects;
		public ClassCode[] Classes;
		public int Parameters;
		public bool HasRest; // the register after the parameters gets the array
		public int FrameSize;
	}
}
