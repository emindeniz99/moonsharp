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

		public override void Compile(Execution.VM.ByteCode bc)
		{
			foreach (var exp in expressions)
				exp.Compile(bc);

			if (expressions.Length > 1)
				bc.Emit_MkTuple(expressions.Length);
		}

		public override DynValue Eval(ScriptExecutionContext context)
		{
			if (expressions.Length >= 1)
				return expressions[0].Eval(context);

			return DynValue.Void;
		}
	}
}
