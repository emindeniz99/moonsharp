namespace MoonSharp.Interpreter.Tree.Expressions
{
	sealed class AdjustmentExpression : Expression
	{
		internal Expression expression;

		public AdjustmentExpression(Expression exp)
		{
			expression = exp;
		}

		public override DynValue Eval(ScriptExecutionContext context)
		{
			return expression.Eval(context).ToScalar();
		}
	}
}
