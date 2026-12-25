namespace MoonSharp.Interpreter.Execution.VM
{
	// The operators of Lua. Those of arithmetic first, in the order of ROp.AddRR .. FloorDivRR and of Processor.MetaAdd .. MetaIDiv, then in
	// that of the N of ROp.Bits.
	internal enum Operator : byte
	{
		Add, Sub, Mul, Div, Mod, Power, FloorDiv, BAnd, BOr, BXor, Shl, Shr,
		Mod55, // Mod in a Lua 5.5 script, for the engine
		Neg, BNot, Not, Len,
		Less, Greater, LessOrEqual, GreaterOrEqual, NotEqual, Equal, And, Or, Concat,
	}
}
