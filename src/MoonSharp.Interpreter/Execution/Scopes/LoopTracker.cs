using MoonSharp.Interpreter.DataStructs;
using MoonSharp.Interpreter.DataStructs;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.Execution
{
	interface ILoop
	{
		void CompileBreak(ByteCode bc);
		void CompileContinue(ByteCode bc);
		bool IsBoundary();
	}


	internal class LoopTracker
	{
		public readonly GrowingArray<ILoop> Loops = new GrowingArray<ILoop>();

		// The binary expressions that are being compiled, those of an operand above those of the expression
		// around it (BinaryOperatorExpression.Compile).
		public Tree.Expressions.BinaryOperatorExpression.Pending[] Pending;
		public int PendingCount;
	}
}
