using System.Runtime.CompilerServices;
using System.Collections.Generic;
namespace JsEngine
{
	// R(x) is slot base + x. R(0) is this, then come the parameters, the other variables and the temporaries. RK(x) is R(x), or the constant
	// K[~x] when x < 0. A jump has its target in C.
	enum Op : byte
	{
		Move,       // R(A) = R(B)
		LoadK,      // R(A) = K[B]
		GetGlobal,  // R(A) = the global with the name of cache C
		SetGlobal,  // the global with the name of cache B = RK(C)
		ToKey,      // R(A) as a key, so that a key that is an object is asked once; N = 1: of R(B), which must not be undefined or null
		GetValue,   // R(A) = the value B that the closure took with it: Values
		GetUp,      // R(A) = the variable B of the closure, whose name is K[C]
		SetUp,      // the variable A of the closure, whose name is K[B], = RK(C); N = 1: that declares it
		GetCell,    // R(A) = the variable in the cell R(B), whose name is K[C]
		SetCell,    // the variable in the cell R(A), whose name is K[B], = RK(C); N = 1: it must have been declared
		NewCell,    // R(A) = a cell; N = 1: that must not be read yet
		CellFrom,   // R(A) = a cell with the value of R(A), a parameter
		NextCell,   // R(A) = a cell with the value of the cell R(A): the next iteration has its own
		GetField,   // R(A) = R(B).name, with cache C
		GetLength,  // the same for length
		Through,    // the N reads behind it are list[i].pos.x: done at once if each finds what is usual, and nothing is stored that only the next one reads
		SetField,   // R(A).name = RK(C), with cache B; N = 1: it is the field of a class, which asks no prototype
		GetElem,    // R(A) = R(B)[RK(C)]
		SetElem,    // R(A)[RK(B)] = RK(C)
		Delete,     // R(A) = delete R(B)[RK(C)]
		TypeOf,     // R(A) = typeof R(B)
		InstanceOf, // R(A) = R(B) instanceof R(C)
		In,         // R(A) = RK(B) in R(C)
		Self,       // R(A + 1) = R(B), R(A) = R(B).name with cache C

		AddRR, SubRR, MulRR, DivRR, ModRR,  // R(A) = R(B) op R(C)
		AddRK, SubRK, MulRK, DivRK, ModRK,  // R(A) = R(B) op K[C], a number
		Bits,       // R(A) = RK(B) op RK(C), N: & | ^ << >> >>>
		BitsK,      // R(A) = R(B) op the whole number C, of 16 bits: for & without a sign
		MathStart,  // on to C, with a number in R(A), if the function N of Math is that of the library; else the next ones read it into R(A) and Math into R(A + 1)
		MathEnd,    // if R(A) is that number: R(B) = the function for the numbers from R(A + 2) on, and on to C; else Op.Call follows
		// N = 2: R(A) = f.call, R(A + 1) = f: on to the Call of f after the next two, which has x of f.call(x, ..) as its this. 4: the same for f.apply(x, list). 3: for f.apply(x, arguments),
		// where the next three are for a changed one. 5: R(A) = arguments.length. 6: R(A) = arguments[R(B)], and over the next two if it has that; 7: arguments[B]. 8: over a SloppyThis if this is an object.
		KnownCall,  // before Op.Call with the same A and B and one argument, if the method has the name of N, 0 push, 1 charCodeAt: does the usual case and goes on after the call
		Concat,     // R(A) = the text of the C values from R(B) on; N = 1: as in a template, else one of the first two is a text
		Neg, Not, ToNumber, // R(A) = op R(B); ToNumber with N = 1: a big integer stays one
		Inc,        // R(A) = the number R(A) + N, 1 or -1
		CmpLt, CmpLe, CmpEq, // R(A) = RK(B) op RK(C); N = 1: not

		Jmp,
		JmpT, JmpF, // if R(A) is truthy, or not
		JmpNullish, // if R(A) is undefined or null
		OrJmp,      // if R(B) is falsy (N = 0), truthy (1) or neither undefined nor null (2) then R(A) = R(B), to C
		LtJf, LtJt, LeJf, LeJt, // if RK(A) op RK(B) is false (Jf) or true (Jt)
		EqJf, EqJt, // ===
		LooseJf, LooseJt, // ==
		LoopLt,     // R(A)++, to C if R(A) < RK(B)

		Call,       // R(B) = R(A) with this R(A + 1) and N arguments after it; N < 0: ~N of them, then those of Spread, which left the end of the list in the frame. C = 1: this is undefined
		// Call of a function that a variable holds to which nobody assigns, with undefined as this: it is read when the arguments are there, and no register gets it.
		CallRegister, // R(C)
		CallCell,   // the cell in R(C)
		CallUp,     // the variable C of the closure
		CallValue,  // the value C that the closure took with it
		New,        // R(B) = new R(A) ..; C = -1: super(..), for the new.target of this function, C > 0: for the new.target R(C)
		Spread,     // the elements of R(A) into R(A) ..; N = 1: those of the rest parameter R(B), which can be under the frame (RestOnStack)
		Ret,        // return RK(A)
		Throw,      // throw RK(A)
		Fail,       // the TypeError K[A]; N = 1: a ReferenceError
		Closure,    // R(A) = function B
		Class,      // R(A) = class B, which extends R(C) if C >= 0
		NewObject,  // R(A) = the literal C with its values from R(B) on; N = 1: a Ret of it follows
		MathCall,   // R(A) = the function N of Math with RK(B) and RK(C), if the script has not changed it and they are numbers; else the next ones call it
		Unpack,     // after a call whose result is only taken apart: R(A) = {the names of Patterns[B]}. The callee has done it if it returned a literal; else the next ones do. C = 1: of any array, no call before it; 2: and somebody else needs that array too
		NewArray,   // R(A) = [the C values from R(B) on]
		AddItems,   // the C values from R(B) on go to the end of the array R(A)
		RegExp,     // R(A) = the literal K[B]
		ForOfPrep,  // R(A), R(A + 1) = an iterator of R(A), see Library/Iterator.cs; N = 1: R(A) is an array of KeysIn
		ForOf,      // R(B) = the next value of the iterator R(A), or to C

		// These leave the function; Generators.cs.
		// Of a function that goes on later only the C first registers are kept: nothing is in the others at that place.
		StartGenerator, // the call ends with a generator that goes on after this
		Yield,      // yield R(B); then R(A) = what next() got and R(A + 1) the ResumeMode
		Await,      // R(A) = await R(B)
		GeneratorReturn, // the generator ends with RK(A)
		AsyncReturn, // the promise of this async function gets RK(A)
		Trap,       // a debugger wants to see this statement; the instruction that belongs here is in an island: DebugInfo
		AsyncFail,  // and the error R(A)

		// What Runtime.Rare does, outside the loop.
		HandOver,   // return [the C values from R(B) on]: ends the function if the caller only takes the array apart, else the next ones make it
		SloppyThis, // R(0) = the global object if it is undefined or null
		Callee,     // R(A) = this function
		CheckThis,  // an error if super() has not made R(0) yet
		SetThis,    // R(0) = R(B), what super() made; N = 1: and the cell R(C); N = 2: only the variable C of the closure
		ThisBack,   // R(0) = what is in the cell R(B)
		DeclareGlobal, // the global B = undefined if it is not there; N = 1: = the function R(C); N = 2: an error if there cannot be such a function
		SetHome,    // super in the function R(A) starts at the prototype of R(B)
		GetSuper,   // R(A) = super[RK(C)] for the object R(B)
		SetSuper,   // super[RK(B)] = RK(C) for the object R(A)
		CheckResult, // an error if a derived constructor gives back RK(B) and that is neither an object nor undefined
		SuperConstructor, // R(A) = what this class extends, or N = 1: the class R(B)
		GetNewTarget, // R(A) = new.target
		GetGlobalOr, // as GetGlobal, but undefined when there is none
		DefineElem, // R(A)[RK(B)] = RK(C), as in a literal: whatever there is, setter or not
		Method,     // the function R(C) becomes R(A)[RK(B)]; N: MemberKind, 4: static, 8: R(A) is a literal and not a class
		SetProto,   // the prototype of the literal R(A) = R(B)
		CopyProperties, // ...R(B) in the literal R(A)
		RestProperties, // R(A) = what R(B) has but for the N keys from R(C) on; N < 0: their number is in R(C), before them
		CheckObject, // an error if R(A) is undefined or null
		IteratorNext, // R(B) = the next value of the iterator R(A), or undefined
		IteratorRest, // R(B) = an array of those that are left
		IteratorClose, // the iterator R(A) is not needed any more; N = 1: because of the error R(B), which goes on
		MakeArguments, // R(A) = `arguments`, of a function that has it on the stack: ArgumentsStay
		MapArguments, // the elements of the arguments object R(A) are the cells in the C registers from R(B) on
		Brand,      // the object R(A) gets the private methods of its class; B is the name of the brand
		MemberClosure, // as Closure, for a class with private names: R(C) is what Class left in R(made + 1)
		StartAsync, // makes the promise of this async function
		AsyncDelegate, // the same in an async generator: R(B) = what to await, for an iterator of AsyncOpen
		AsyncDelegated, // R(B), awaited, = the value; R(A + 3) = whether it has ended
		Delegate,   // a step of yield* over the iterator R(A) with R(B), R(B + 1) as Yield left them; R(B + 2) = whether it has ended, or undefined: R(B) is the object of the iterator, for a Yield with N = 1
		AsyncOpen,  // R(A) to R(A + 3) = an iterator for `for await`
		AsyncNext,  // R(B) = what to await for the next value of R(A)
		AsyncValue, // R(B), awaited, = the value; R(A + 3) = whether that was the end
		AsyncClose, // R(B) = what to await when the loop is left
		KeysIn,     // R(A) = the array of the names that for (x in R(A)) visits
		AddList,    // ...R(B) at the end of the array R(A); N = 1: R(B) is an array of the engine, whose iterator nobody asks for
		Import,     // R(A) = import(R(B), R(B + 1)) in the module with the name K[C]
		Data,       // R(A) = a copy of the DataLiteral K[B]
		Power,      // R(A) = R(B) ** R(C)
		Using,      // R(A) = what collects the values of `using` in a block; N = 1, 2: R(B) goes into it, 2: with await; 3: the error R(B) does
		FindName,   // R(A) = the object R(B) if it has the name C, for with and eval, else undefined
		GetHeld,    // R(A) = the name C of the object R(B) that FindName found; N = 1: no error when it is gone
		ToOperand,  // R(A) as an operand of +: an object is asked for its value; B = 1: as a text, for a template
		SetHeld,    // the name B of the object R(A) = RK(C)
		HeldThis,   // R(A) = the object R(B) if it is that of a with, else undefined: the this of a call
		ToObject,   // R(A) as an object
		EvalVariables, // R(A) = a new object for the variables that eval declares
		DeclareIn,  // the variable B in that object R(A); N = 1: = R(C), a function
		IsEval,     // R(A) = whether R(B) is the eval of the language
		DirectEval, // R(A) = eval(R(B)) with this, arguments and new.target in R(C) ..; N = 1: R(B) is a list. The next instruction, Site, says which EvalSite
		Site,
		UsingEnd,   // a step of disposing of what is in R(A): R(A + 1) = whether R(C) has to be awaited; R(B) is that of the finally
		Made,       // R(A) was made at the place B + (C << 15), if it is not older. Only with a HeapRecorder
		Steps,      // here begins a round of a long loop or a long function, which counts as A calls for the limits
	}

	struct Instr
	{
		public Op Op;
		public sbyte N;
		public short A, B, C;
		public int Target { get { return (ushort)C; } } // of a jump
	}

	// What an access with a name found the last time: Slot in the object itself (Holder null) or in the prototype Holder, -1 for nowhere. For an
	// assignment that added the name, Next is the shape after it. Everything about prototypes holds while Runtime.Epoch is Epoch.
	struct PropertyCache
	{
		public Shape Shape;
		public Shape Next;
		public PlainObject Holder;
		public int Slot;
		public int Epoch;
	}

	enum CacheKind : byte { Read, Write, Define, Instance }

	// What a place in a script that meets objects of several shapes finds without a search: see Runtime.SecondOf.
	struct SecondCache
	{
		public PropertyCache First;
		public Name Name;
		public CacheKind Kind;
	}

	// An error between From and To (instructions, To not included) goes on at Target, with the error in Register. The innermost comes first.
	struct Handler
	{
		public int From, To, Target, Register;
	}

	// The cells of the function around it, a cell in one of its registers, or the value of one of its registers.
	enum CaptureFrom : byte { Cells, Cell, Value }

	struct Capture
	{
		public CaptureFrom From;
		public int Index;
	}

	sealed class ObjectLiteral
	{
		public Name[] Keys;
		public Shape Shape;
	}

	// const [a, b] = list, and const {a, b} = f(): when f returns a literal, its values go straight to the registers of a and b, and nobody makes the object.
	sealed class PatternCode
	{
		public Name[] Keys; // null for const [a, b] = f()
		public int[] Registers; // -1 for const [, b]
		public int After; // the instruction after those that take an object apart
		// The literals that came last, since f can return one here and one there, and where each has the keys: null if it lacks one.
		public readonly ObjectLiteral[] Literals = new ObjectLiteral[4];
		public readonly int[][] Places = new int[4][];
		public int Next;
	}

	enum MemberKind : byte { Method, Getter, Setter }

	sealed class ClassCode
	{
		public int Constructor = -1;
		public string Name;
		public Name[] Names;
		public int[] Functions;
		public MemberKind[] Kinds;
		public bool[] Statics;
		public int Init = -1; // the function with its static fields and blocks
		public Name[] Privates; // its private names and their brand, or null
		public bool WasMade; // the next time these names are other ones

		public ClassCode Again()
		{
			var copy = (ClassCode)MemberwiseClone();
			copy.WasMade = true;
			return copy;
		}
	}

	sealed partial class FunctionCode
	{
		public int CopiedBytes; // of a copy with other private names

		// Of a file with compiled code, else null. Until its first call only what a closure needs is there.
		public CodeFile From;
		public int Index, BodyAt, PlacesAt;
		public bool IsUnread;
		public object Record; // of a script: its ScriptRecord

		// The same code for a class that is made again: its private names are new ones.
		public FunctionCode With(Dictionary<Name, Name> names)
		{
			if (IsUnread)
				From.Read(this, false);

			if (Late != null)
			{
				LateCode late = Late.With(names);
				return late == Late ? this : new FunctionCode(late, this) { CopiedBytes = 300 };
			}

			FunctionCode[] functions = System.Array.ConvertAll(Functions, f => f.With(names));
			bool changes = false;

			for (int k = 0; k < functions.Length; k++)
				changes |= functions[k] != Functions[k];

			foreach (Name name in Names)
				changes |= name.IsPrivate && names.ContainsKey(name);

			foreach (EvalSite site in Sites)
				changes |= site.Private != null;

			foreach (Value v in K)
				changes |= v.Is(Tag.Symbol) && names.ContainsKey((Name)v.Object);

			if (!changes)
				return this;

			var copy = (FunctionCode)MemberwiseClone();
			copy.Functions = functions;
			copy.Caches = null;
			copy.Names = System.Array.ConvertAll(Names, name => names.ContainsKey(name) ? names[name] : name);
			copy.K = System.Array.ConvertAll(K, v => v.Is(Tag.Symbol) && names.ContainsKey((Name)v.Object) ? Value.Of(Tag.Symbol, names[(Name)v.Object]) : v);
			copy.Sites = System.Array.ConvertAll(Sites, s => s.With(names));
			copy.Classes = System.Array.ConvertAll(Classes, c => c.Again());
			copy.CopiedBytes = 300 + 48 * Names.Length + 16 * K.Length;

			foreach (FunctionCode f in functions)
				copy.CopiedBytes += f.CopiedBytes;

			return copy;
		}

		// For Reload.cs, else null: the functions with this code, and the variables behind their Cells and Values.
#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD
		public Living Living;
#endif
		public Parsing.Variable[] Captured, Taken;
		public string Name;
		public Instr[] Code;
		public Value[] K;
		public Name[] Names; // of the caches
		public PropertyCache[] Caches; // null until it runs, since most functions of a large program never do

		// Not in the loop.
		[MethodImpl(MethodImplOptions.NoInlining)]
		public PropertyCache[] MakeCaches() { return Caches = new PropertyCache[Names.Length]; }

		byte[] m_Places;
		public byte[] Places { get { return m_Places ?? (m_Places = From.PlacesOf(this)); } set { m_Places = value; } } // of the instructions in the source, packed: Places.Find
		public string File;
		public bool IsTop; // the code of a file
		public Handler[] Handlers;
		string m_Source;
		public string Source { get { return m_Source ?? (From != null ? From.Source : null); } set { m_Source = value; } } // null for a file without it
		public int Start, End; // in the source
		public FunctionCode[] Functions;
		public EvalSite[] Sites; // of its calls of eval
		public Capture[] Captures;
		public Capture[] Values; // Cells: a value of the function around it; Value: one of its registers
		public ObjectLiteral[] Objects;
		public PatternCode[] Patterns;
		public ClassCode[] Classes;
		public int Parameters;
		public bool HasRest; // the register after the parameters gets the array
		public bool RestOnStack; // the rest parameter is only spread into calls: no array, the arguments stay under the frame
		public bool ArgumentsStay; // `arguments` is only read and passed on: no object, all arguments stay on the stack, under the frame if there are more than parameters
		public bool IsPlain; // none of the three, and no `arguments`: a call has nothing to prepare
		public int PlainCount; // then the number of parameters, else -1
		public bool IsConstructor;
		public int FrameSize;
		public Parsing.FunctionKind Kind;
		public bool Strict;
		public int[] StrictPlaces; // of a function that is not: the instructions of the classes in it, from and to; null without one

		// Whether the instruction before pc is strict code. Only asked when something went wrong.
		public bool IsStrictAt(int pc)
		{
			bool isStrict = Strict;

			for (int k = 0; StrictPlaces != null && k < StrictPlaces.Length; k += 2)
				isStrict |= pc > StrictPlaces[k] && pc <= StrictPlaces[k + 1];

			return isStrict;
		}
		public bool Eval; // from eval(..)
		public bool IsAsync, IsGenerator;
		public int Generator; // the register with the state of a generator or an async function, or -1
		public int Arguments; // the register for `arguments`, or -1
		public bool HasPlainArguments; // `arguments` is not tied to the parameters, and arguments.callee is an error
		public int Length; // as a script sees it: the parameters before the first with a default

		// A script can make functions out of texts, as many and as long as it likes.
		public void Visit(MemoryMeter meter)
		{
			if (Late != null)
				Late.Visit(meter);

			meter.Count(400 + 8L * Code.Length + 40L * (Caches?.Length ?? 0) + (m_Places != null ? m_Places.Length : 0) + 8L * (Captures.Length + Values.Length) + 16L * Handlers.Length
				+ 280L * (Patterns.Length + Classes.Length) + 160L * Objects.Length);
			meter.Add(m_Source);
			meter.Add(From);
			meter.Add(K, K.Length);

			foreach (FunctionCode inner in Functions)
				meter.Add(inner);
		}
		public DebugInfo Debug; // null if there was no debugger when it was compiled
	}
}
