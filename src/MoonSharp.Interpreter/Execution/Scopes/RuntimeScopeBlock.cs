namespace MoonSharp.Interpreter.Execution
{
	/// <summary>
	/// What the compiler asks about a block: the slots of its locals and of those in the blocks inside it, known when its function ends.
	/// </summary>
	internal sealed class RuntimeScopeBlock
	{
		internal int From, To;

		// A <close> variable is declared in this block or in one nested in it: leaving the block closes them.
		internal bool HasToBeClosed;
	}
}
