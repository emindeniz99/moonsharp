using System.Collections.Generic;
using MoonSharp.Interpreter.Execution;

namespace MoonSharp.Interpreter.Tree.Expressions
{
	class ExprListExpression : Expression
	{
		Expression[] expressions;

		internal Expression[] Expressions { get { return expressions; } }

		public ExprListExpression(Expression[] exps, ScriptLoadingContext lcontext)
			: base(lcontext)
		{
			expressions = exps;
		}


		public Expression[] GetExpressions()
		{
			return expressions;
		}

		public override DynValue Eval(ScriptExecutionContext context)
		{
			if (expressions.Length >= 1)
				return expressions[0].Eval(context);

			return DynValue.Void;
		}
	}
}
