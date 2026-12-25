
namespace MoonSharp.Interpreter.Execution.VM
{
	internal enum OpCode : byte
	{
		// Meta-opcodes
		Nop,		// Does not perform any operation.
		Debug,		// Does not perform any operation. Used to help debugging.

		// Stack ops and assignment
		Pop,		// Discards the topmost n elements from the v-stack. 
		Copy,		// Copies the n-th value of the stack on the top
		Swap,		// Swaps two entries relative to the v-stack
		Literal,	// Pushes a literal (constant value) on the stack. 
		Closure,	// Creates a closure on the top of the v-stack, using the symbols for upvalues and num-val for entry point of the function.
		NewTable,	// Creates a new empty table on the stack
		TblInitN,	// Initializes a table named entry
		TblInitI,	// Initializes a table positional entry

		StoreLcl, Local,
		StoreUpv, Upvalue,
		IndexSet, Index,
		IndexSetN, IndexN,
		IndexSetL, IndexL, 

		// Stack-frame ops and calls
		Clean,		// Cleansup locals setting them as null

		Meta,	// Injects function metadata used for reflection things (dumping, debugging)
		BeginFn,	// Adjusts for start of function, taking in parameters and allocating locals
		Args,		// Takes the arguments passed to a function and sets the appropriate symbols in the local scope
		Call,		// Calls the function specified on the specified element from the top of the v-stack. If the function is a MoonSharp function, it pushes its numeric value on the v-stack, then pushes the current PC onto the x-stack, enters the function closure and jumps to the function first instruction. If the function is a CLR function, it pops the function value from the v-stack, then invokes the function synchronously and finally pushes the result on the v-stack.
		ThisCall,	// Same as call, but the call is a ':' method invocation
		Ret,		// Pops the top n values of the v-stack. Then pops an X value from the v-stack. Then pops X values from the v-stack. Afterwards, it pushes the top n values popped in the first step, pops the top of the x-stack and jumps to that location.

		// Jumps
		Jump,		// Jumps to the specified PC
		Jf,			// Pops the top of the v-stack and jumps to the specified location if it's false
		JNil,		// Jumps if the top of the stack is nil
		JFor,		// Peeks at the top, top-1 and top-2 values of the v-stack which it assumes to be numbers. Then if top-1 is less than zero, checks if top is <= top-2, otherwise it checks that top is >= top-2. Then if the condition is false, it jumps.
		JtOrPop,	// Peeks at the topmost value of the v-stack as a boolean. If true, it performs a jump, otherwise it removes the topmost value from the v-stack.
		JfOrPop,	// Peeks at the topmost value of the v-stack as a boolean. If false, it performs a jump, otherwise it removes the topmost value from the v-stack.

		// Operators
		Concat,		// Concatenation of the two topmost operands on the v-stack
		LessEq,		// Compare <= of the two topmost operands on the v-stack
		Less,		// Compare < of the two topmost operands on the v-stack
		Eq,			// Compare == of the two topmost operands on the v-stack
		Add,		// Addition of the two topmost operands on the v-stack
		Sub,		// Subtraction of the two topmost operands on the v-stack
		Mul,		// Multiplication of the two topmost operands on the v-stack
		Div,		// Division of the two topmost operands on the v-stack
		Mod,		// Modulus of the two topmost operands on the v-stack
		Not,		// Logical inversion of the topmost operand on the v-stack
		Len,		// Size operator of the topmost operand on the v-stack
		Neg,		// Negation (unary minus) operator of the topmost operand on the v-stack
		Power,		// Power of the two topmost operands on the v-stack
		CNot,		// Conditional NOT - takes second operand from the v-stack (must be bool), if true execs a NOT otherwise execs a TOBOOL


		// Type conversions and manipulations
		MkTuple,	// Creates a tuple from the topmost n values
		Scalar,		// Converts the topmost tuple to a scalar
		Incr,		// Performs an add operation, without extracting the operands from the v-stack and assuming the operands are numbers.
		ToNum,		// Converts the top of the stack to a number
		ToBool,		// Converts the top of the stack to a boolean
		ExpTuple,	// Not compiled any more: it expanded the state of a generic for, which is three values now


		// Iterators
		IterPrep,   // Prepares an iterator for execution 
		IterUpd,	// Updates the var part of an iterator

		// Opcodes added after the 0x152 dump format; new ones go here, before Invalid, so the values of
		// older opcodes in dumps keep their meaning.
		ForLoop,	// Ends an iteration of a numeric for: clears the block's locals (NumVal2..NumVal3) as Clean does, adds the step to the counter and, while it is in range, copies it into the loop variable (Symbol) and jumps to NumVal.

		// Of code that uses Luau's syntax: a dump with one of these has a format of its own.
		ToStr,		// An interpolated string. With NumVal 0, replaces the topmost value by what tostring gives for it, a string or a number as it is; else makes one string of the NumVal topmost ones.
		FloorDiv,	// Floor division of the two topmost operands on the v-stack
		IterPrepLuau,	// IterPrep for a table and __iter as Luau goes over them
		// Lua 5.5 scripts only (ScriptOptions.LanguageVersion). Their code is in Processor_Integers.cs.
		Mod55,		// Modulo as Lua 5.4 defines it for floats
		IDiv,		// Floor division of the two topmost operands on the v-stack
		BAnd, BOr, BXor, Shl, Shr,	// Bitwise operators on the two topmost operands on the v-stack
		BNot,		// Bitwise not of the topmost operand on the v-stack
		ForPrep,	// Starts a numeric for: turns the initial value, the limit and the step on the v-stack into what ForLoop55 works on, and jumps to NumVal when the loop does not run
		ForLoop55,	// ForLoop for a loop that ForPrep started
		ToClose,	// Lua 5.4: local NumVal2 (-1: the fourth value of the generic for on the v-stack) waits to be closed, under key NumVal
		Close,		// Calls __close of the waiting values of this function from key NumVal up, last first
		VarArgTbl,	// Lua 5.5 '...t'. NumVal 1: replaces the '...' on the v-stack with its table (fields 1 to n, and n). NumVal 0: replaces that table with its values
		GlobalDef,	// Lua 5.5 'global x = v': pops the present value of the global Name, an error unless it is nil

		// Fused opcodes (see InstructionFusion), never in a dump: what an instruction runs in place of its own
		// opcode and of the instructions after it, up to Next. NumVal and NumVal2 are the left and the right
		// operand, NumVal3 says where they are.

		// Fused compare-and-branch: goes to Next when the condition holds, else to Target.
		JLt, JLe, JEq,

		// Fused arithmetic. Target is the local an assignment stores the result in, or -1.
		AddF, SubF, MulF, DivF, ModF, PowF,

		// The same in a Lua 5.5 chunk, where '%' is Mod55: they look for two integers before they look for
		// two floats. They follow the others directly, so that one jump table covers both.
		JLtI, JLeI, JEqI, AddI, SubI, MulI, DivI, ModI, PowI,

		// Add, Sub, Mul or Less (the OpCode says which) in a Lua 5.5 chunk, with both operands on the stack:
		// two integers first, then what the opcode does.
		StackI,

		// Values that a local, a constant or a table gives, with what consumes them. NumVal3 says where the
		// operands are and whether a condition takes the result (Next when it is true, Target when not); else
		// Target is the local it is stored in, or -1 for the stack.
		MoveF,		// local = local (NumVal), or the value on top of the stack
		ConstF,		// local = a constant (Ref)
		TestF,		// the condition on local NumVal, or on the top of the stack
		AndOrF,		// local NumVal in 'and' or 'or': goes to Target with it on the stack when it decides the result
		GetFieldF,	// table NumVal, field site NumVal2
		GetIndexF,	// table NumVal, key NumVal2
		SelfF,		// the method of field site NumVal2, of object NumVal and the object itself, for a ThisCall
		SetFieldF,	// table NumVal, field site NumVal2, value Target; and the pop of the statement
		SetIndexF,	// table NumVal, key NumVal2, value Target; and the pop of the statement
		SetPopF,	// IndexSet, IndexSetN or IndexSetL and the pop of the statement
		InitFieldF,	// Name = value in a constructor: the key, a local (NumVal) or a constant, and TblInitN
		StoreManyF,	// NumVal3 StoreLcl of the results of one call, and Pop
		ReturnF,	// return local NumVal, or a constant (Ref)
		ReturnManyF,	// MkTuple and Ret: return of several values
		ForEachF,	// a step of a generic for over next or the iterator of ipairs: the key into local NumVal2, the
					// value into local NumVal3 (-1: none), and to Target at the end

		// Instructions that do nothing (Nop, Debug, a Clean of no local) and jumps, up to Next.
		JumpF,
		CleanF,		// Clean, then a jump to Next

		// Fused Meta, BeginFn and Args: the start of a function that takes no '...'. NumVal3 parameters, Target
		// locals in all.
		FunctionF,
		// Register code: the resume trampoline of a register instruction's slow path (Processor_Registers.cs).
		RegResume,
		RegCont,
		// Register code: the fused opcode of the Meta of a function that has register code.
		RegEnter,
		// A breakpoint: the fused opcode of the instruction where its line begins (BreakpointTraps). Asks the debugger,
		// then runs the instruction's own opcode.
		Trap,

		// Meta
		Invalid,	// Crashes the executor with an unrecoverable NotImplementedException. This MUST always be the last opcode in enum
	}
}
