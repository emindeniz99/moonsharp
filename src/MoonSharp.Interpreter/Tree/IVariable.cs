
namespace MoonSharp.Interpreter.Tree
{
	interface IVariable
	{
		void CompileAssignment(Execution.VM.ByteCode bc, int stackofs, int tupleidx);

		/// <summary>
		/// Compiles 'variable op= value' up to the store, with the table and the key of the variable evaluated once.
		/// Returns how many values the statement has to pop. <paramref name="line"/> is the operator's.
		/// </summary>
		int CompileCompoundAssignment(Execution.VM.ByteCode bc, Execution.VM.OpCode op, Expression value, Statements.AssignmentStatement statement, int line);
	}
}
