using System.Collections.Generic;
using MoonSharp.Interpreter.DataStructs;
using System.Text;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.Tree.Expressions
{
	/// <summary>
	/// Luau's `text {expression} text`: each expression as tostring gives it.
	/// </summary>
	sealed class InterpolatedStringExpression : Expression
	{
		// Texts, which are never empty, and expressions.
		internal List<Expression> m_Parts;
		internal GrowingArray<int> m_Lines = new GrowingArray<int>(); // of each part, for the error of its __tostring
		internal int m_Line;

		// A call in an expression after the first one: every expression is evaluated before the first __tostring
		// runs, as in Luau.
		internal bool m_ConvertLast;

		internal static Expression Create(ScriptLoadingContext lcontext)
		{
			Token text = lcontext.Lexer.Current;
			var parts = new List<Expression>();
			var result = new InterpolatedStringExpression { m_Parts = parts, m_Line = text.FromLine };
			int expressions = 0;

			while (true)
			{
				if (text.Text.Length > 0)
				{
					result.m_Lines.Add(text.FromLine);
					parts.Add(new LiteralExpression(text.Text));
				}

				if (text.Type == TokenType.String_Interpolated)
					break;

				lcontext.Lexer.Next();

				if (lcontext.Lexer.Current.Type == TokenType.Brk_Close_Curly)
					throw new SyntaxErrorException(lcontext.Lexer.Current, "expression expected inside '{}' of a string");

				result.m_Lines.Add(lcontext.Lexer.Current.FromLine);
				int callsBefore = lcontext.CallCount;
				parts.Add(Expr(lcontext));
				result.m_ConvertLast |= ++expressions > 1 && lcontext.CallCount != callsBefore;

				Token close = lcontext.Lexer.Current;

				if (close.Type != TokenType.Brk_Close_Curly)
					throw new SyntaxErrorException(close, "'}}' expected near '{0}'", close.Text) { IsPrematureStreamTermination = (close.Type == TokenType.Eof) };

				text = lcontext.Lexer.NextInterpolatedText();
			}

			lcontext.Lexer.Next();

			if (expressions > 0)
				return result;

			return parts.Count > 0 ? parts[0] : new LiteralExpression("");
		}

		internal static bool IsText(Expression part)
		{
			LiteralExpression literal = part as LiteralExpression;
			LuaValue number;
			return LiteralExpression.IsNumeral(part, out number) || (literal != null && literal.Value.Type == DataType.String);
		}

		public override DynValue Eval(ScriptExecutionContext context)
		{
			var text = new StringBuilder();

			foreach (Expression part in m_Parts)
			{
				DynValue value = part.Eval(context).ToScalar();

				DynValue toString = value.Type != DataType.String && value.Type != DataType.Number ? context.GetMetamethod(value, "__tostring") : null;

				if (toString != null && !toString.IsNil())
					throw new DynamicExpressionException("Dynamic Expressions cannot call __tostring.");

				text.Append(value.ToPrintString(context.GetScript()));
			}

			return DynValue.NewString(text.ToString());
		}
	}
}
