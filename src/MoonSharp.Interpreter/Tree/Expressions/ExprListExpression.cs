namespace MoonSharp.Interpreter.Tree.Expressions
{
	sealed class ExprListExpression : Expression
	{
		internal readonly Expression[] Expressions;

		public ExprListExpression(Expression[] expressions)
		{
			Expressions = expressions;
		}

		public override DynValue Eval(ScriptExecutionContext context)
		{
			if (Expressions.Length >= 1)
				return Expressions[0].Eval(context);

			return DynValue.Void;
		}
	}
}
