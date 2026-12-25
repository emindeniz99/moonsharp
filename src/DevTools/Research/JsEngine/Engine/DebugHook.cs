using System.Collections.Generic;

namespace JsEngine
{
	// What the core knows of a debugger: these three. The rest, in Debugger.cs, is not in a program that makes none, and the compiler then writes nothing down.
	abstract class DebugHook
	{
		public abstract DebugNotes NewNotes();
		public abstract void Loaded(FunctionCode root);

		// The three on the thread of the script. Look: the host begins a call, or the loop looks after its limits.
		public abstract void Look(bool isCall);
		// The loop is at a trap, the instruction before pc. Gives the instruction to go on with.
		public abstract int Reached(FunctionCode code, int pc);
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
		public abstract DebugInfo Finish(Rows<Instr> code, Rows<int> positions, Rows<Handler> handlers, Many<Parsing.Variable> cells, Many<Parsing.Variable> values);
	}

	// What only the debugger reads. A trap replaces the opcode of the first instruction of a statement. Behind the code of the function is an island for each of them:
	// that instruction again and a jump to the one after it. So the loop knows nothing of all this, and an instruction that runs is never a trap.
	abstract class DebugInfo
	{
	}
}
