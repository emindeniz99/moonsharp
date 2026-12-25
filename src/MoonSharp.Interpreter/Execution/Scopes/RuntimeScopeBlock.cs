using System;

namespace MoonSharp.Interpreter.Execution
{
	internal class RuntimeScopeBlock
	{
		public int From { get; internal set; }
		public int To { get; internal set; }
		public int ToInclusive { get; internal set; }

		// A <close> variable is declared in this block or in one nested in it: leaving the block closes them.
		public bool HasToBeClosed { get; internal set; }

		// The instruction that closes them at the end of the block, for the compiler of register code.
		public int CloseAddress { get; internal set; }

		public override string ToString()
		{
			return String.Format("ScopeBlock : {0} -> {1} --> {2}", From, To, ToInclusive);
		}
	}
}
