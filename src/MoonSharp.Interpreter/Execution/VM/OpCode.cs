namespace MoonSharp.Interpreter.Execution.VM
{
	// The operators of arithmetic, for the functions that several instructions of register code share.
	internal enum OpCode : byte
	{
		Add, Sub, Mul, Div, Mod, Neg, Power, FloorDiv, Mod55, IDiv, BAnd, BOr, BXor, Shl, Shr, BNot,
	}
}
