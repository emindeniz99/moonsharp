using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.Tree.Expressions
{
	sealed class UnaryOperatorExpression : Expression
	{
		internal Expression m_Exp;
		internal Operator m_Operator;
		internal int m_Line;

		/// <summary>
		/// The operator applied to <paramref name="subExpression"/>, or its value when it negates a number literal.
		/// </summary>
		internal static Expression Create(Expression subExpression, Token unaryOpToken)
		{
			LuaValue number;

			if (unaryOpToken.Type == TokenType.Op_MinusOrSub && LiteralExpression.IsNumeral(subExpression, out number))
				return new LiteralExpression(number.Type == LuaValue.IntegerType ? LuaValue.FromInteger(unchecked(-number.Integer)) : LuaValue.FromNumber(-number.Number));

			return new UnaryOperatorExpression(subExpression, unaryOpToken);
		}

		private UnaryOperatorExpression(Expression subExpression, Token unaryOpToken)
		{
			m_Operator = unaryOpToken.Type == TokenType.Not ? Operator.Not : unaryOpToken.Type == TokenType.Op_Len ? Operator.Len
				: unaryOpToken.Type == TokenType.Op_MinusOrSub ? Operator.Neg : Operator.BNot;
			m_Line = unaryOpToken.FromLine;
			m_Exp = subExpression;
		}

		public override DynValue Eval(ScriptExecutionContext context)
		{
			DynValue v = m_Exp.Eval(context).ToScalar();
			LuaValue n;

			switch (m_Operator)
			{
				case Operator.Not:
					return DynValue.NewBoolean(!v.CastToBool());
				case Operator.Len:
					return DynValue.Whole((long)v.GetLength().Number, context != null ? context.GetScript() : null);
				case Operator.Neg:
					{
						if (context.GetScript().Lua55 && BinaryOperatorExpression.TryGetNumber55(v, true, out n) && n.Type == LuaValue.IntegerType)
							return DynValue.NewInteger(unchecked(-n.Integer));

						double? d = v.CastToNumber();

						if (d.HasValue)
							return DynValue.NewNumber(-d.Value);

						throw new DynamicExpressionException("Attempt to perform arithmetic on non-numbers.");
					}
				default:
					{
						long i;

						if (!BinaryOperatorExpression.TryGetNumber55(v, false, out n))
							throw new DynamicExpressionException("Attempt to perform arithmetic on non-numbers.");
						if (!Processor.ToInteger(ref n, out i))
							throw new DynamicExpressionException("number has no integer representation");

						return DynValue.NewInteger(~i);
					}
			}
		}
	}
}
