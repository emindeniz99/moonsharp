namespace MoonSharp.Interpreter.Execution.VM
{
	// The operators of arithmetic, for the functions that several instructions share: in the order of ROp.AddRR .. FloorDivRR and of
	// Processor.MetaAdd .. MetaIDiv, then in that of the N of ROp.Bits.
	internal enum OpCode : byte
	{
		Add, Sub, Mul, Div, Mod, Power, FloorDiv, BAnd, BOr, BXor, Shl, Shr, Mod55, Neg, BNot,
	}
}
