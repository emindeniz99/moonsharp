using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.Tree.Expressions
{
	class UnaryOperatorExpression : Expression
	{
		internal Expression m_Exp;
		internal string m_OpText;
		internal int m_Line;

		/// <summary>
		/// The operator applied to <paramref name="subExpression"/>, or its value when it negates a number literal.
		/// </summary>
		internal static Expression Create(ScriptLoadingContext lcontext, Expression subExpression, Token unaryOpToken)
		{
			double number;

			if (unaryOpToken.Type == TokenType.Op_MinusOrSub && LiteralExpression.IsNumber(subExpression, out number))
				return new LiteralExpression(lcontext, DynValue.NewNumber(-number).AsReadOnly());

			LiteralExpression literal = subExpression as LiteralExpression;

			if (unaryOpToken.Type == TokenType.Op_MinusOrSub && literal != null && literal.Value.IsInteger)
				return new LiteralExpression(lcontext, DynValue.FromInteger(unchecked(-literal.Value.Integer)));

			return new UnaryOperatorExpression(lcontext, subExpression, unaryOpToken);
		}

		private UnaryOperatorExpression(ScriptLoadingContext lcontext, Expression subExpression, Token unaryOpToken)
			: base(lcontext)
		{
			m_OpText = unaryOpToken.Text;
			m_Line = unaryOpToken.FromLine;
			m_Exp = subExpression;
		}



		public override void Compile(ByteCode bc)
		{
			m_Exp.Compile(bc);

			switch (m_OpText)
			{
				case "not":
					bc.Emit_Operator(OpCode.Not);
					break;
				case "#":
					bc.Emit_Operator(OpCode.Len);
					break;
				case "-":
					bc.Emit_Operator(OpCode.Neg);
					break;
				case "~":
					bc.Emit_Operator(OpCode.BNot);
					break;
				default:
					throw new InternalErrorException("Unexpected unary operator '{0}'", m_OpText);
			}

			bc.SetLuaLine(bc.GetJumpPointForLastInstruction(), m_Line);
			Address = bc.GetJumpPointForLastInstruction();
		}

		public override DynValue Eval(ScriptExecutionContext context)
		{
			DynValue v = m_Exp.Eval(context).ToScalar();
			Execution.VM.LuaValue n;

			switch (m_OpText)
			{
				case "not":
					return DynValue.NewBoolean(!v.CastToBool());
				case "#":
					return DynValue.Whole((long)v.GetLength().Number, context != null ? context.GetScript() : null);
				case "-":
					{
						if (context.GetScript().Lua55 && BinaryOperatorExpression.TryGetNumber55(v, true, out n) && n.Type == Execution.VM.LuaValue.IntegerType)
							return DynValue.NewInteger(unchecked(-n.Integer));

						double? d = v.CastToNumber();

						if (d.HasValue)
							return DynValue.NewNumber(-d.Value);

						throw new DynamicExpressionException("Attempt to perform arithmetic on non-numbers.");
					}
				case "~":
					{
						long i;

						if (!BinaryOperatorExpression.TryGetNumber55(v, false, out n))
							throw new DynamicExpressionException("Attempt to perform arithmetic on non-numbers.");
						if (!Execution.VM.Processor.ToInteger(ref n, out i))
							throw new DynamicExpressionException("number has no integer representation");

						return DynValue.NewInteger(~i);
					}
				default:
					throw new DynamicExpressionException("Unexpected unary operator '{0}'", m_OpText);
			}
		}
	}
}
