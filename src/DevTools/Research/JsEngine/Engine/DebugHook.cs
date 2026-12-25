namespace JsEngine
{
	// What the core knows of a debugger: these three. The rest, in Debugger.cs, is not in a program that makes none, and the compiler then writes nothing down.
	abstract class DebugHook
	{
		public abstract DebugNotes NewNotes();
		public abstract void Loaded(FunctionCode root);

		// The three on the thread of the script. Look: the host begins a call, or the loop looks after its limits.
		public abstract void Look(bool isCall);
		// The loop is at a trap, the instruction before pc.
		public abstract void Reached(FunctionCode code, int pc);
		// Error is new, and the frame that made it is still there.
		public abstract void Thrown();
	}

	// While a function is compiled: where its statements start and where its variables are.
	abstract class DebugNotes
	{
		public abstract int Variables { get; }
		public abstract void Statement(int pc, int position, bool isDebugger);
		public abstract void Variable(Parsing.Variable v, int slot, bool inCell, int pc);
		public abstract void EndOfVariables(int from, int pc);
		public abstract void Catch(int target);
		public abstract DebugInfo Finish(Instr[] code, System.Collections.Generic.List<Parsing.Variable> cells, System.Collections.Generic.List<Parsing.Variable> values);
	}

	abstract class DebugInfo
	{
		// The instruction whose place a trap has.
		public abstract Op Original(int pc);
	}
}
