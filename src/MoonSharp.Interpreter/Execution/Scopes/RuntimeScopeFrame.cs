namespace MoonSharp.Interpreter.Execution
{
	internal class RuntimeScopeFrame 
	{
		// The locals, in the order of their slots.
		public SymbolRef[] DebugSymbols { get; internal set; }
		public int Count { get { return DebugSymbols.Length; } }
		public int ToFirstBlock { get; internal set; }

		// The function declares a <close> variable: its end closes them, as its blocks do.
		public bool HasToBeClosed { get; internal set; }

		public override string ToString()
		{
			return string.Format("ScopeFrame : #{0}", Count);
		}
	}
}
