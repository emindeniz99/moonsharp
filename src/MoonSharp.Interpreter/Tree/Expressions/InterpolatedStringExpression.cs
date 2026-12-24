using System.Collections.Generic;
using System.Text;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.Tree.Expressions
{
	/// <summary>
	/// Luau's `text {expression} text`: each expression as tostring gives it.
	/// </summary>
	class InterpolatedStringExpression : Expression
	{
		// Texts, which are never empty, and expressions.
		internal List<Expression> m_Parts;
		List<int> m_Lines = new List<int>(); // of each part, for the error of its __tostring
		int m_Line;

		// A call in an expression after the first one: every expression is evaluated before the first __tostring
		// runs, as in Luau.
		internal bool m_ConvertLast;

		internal int[] PartAddresses; // of the ToStr of each part

		private InterpolatedStringExpression(ScriptLoadingContext lcontext)
			: base(lcontext)
		{ }

		internal static Expression Create(ScriptLoadingContext lcontext)
		{
			Token text = lcontext.Lexer.Current;
			var parts = new List<Expression>();
			var result = new InterpolatedStringExpression(lcontext) { m_Parts = parts, m_Line = text.FromLine };
			int expressions = 0;

			while (true)
			{
				if (text.Text.Length > 0)
				{
					result.m_Lines.Add(text.FromLine);
					parts.Add(new LiteralExpression(lcontext, DynValue.NewString(text.Text)));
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

			return parts.Count > 0 ? parts[0] : new LiteralExpression(lcontext, DynValue.NewString(""));
		}

		internal static bool IsText(Expression part)
		{
			LiteralExpression literal = part as LiteralExpression;
			return literal != null && (literal.Value.Type == DataType.String || literal.Value.Type == DataType.Number);
		}

		public override void Compile(ByteCode bc)
		{
			PartAddresses = new int[m_Parts.Count];

			for (int i = 0; i < m_Parts.Count; i++)
			{
				m_Parts[i].CompileScalar(bc);

				if (!m_ConvertLast && !IsText(m_Parts[i]))
					PartAddresses[i] = EmitToStr(bc, 0, m_Lines[i]);
			}

			for (int below = m_Parts.Count - 1; m_ConvertLast && below >= 0; below--)
			{
				int i = m_Parts.Count - 1 - below;

				if (IsText(m_Parts[i]))
					continue;

				bc.Emit_Swap(0, below);
				PartAddresses[i] = EmitToStr(bc, 0, m_Lines[i]);
				bc.Emit_Swap(0, below);
			}

			Address = EmitToStr(bc, m_Parts.Count, m_Line);
		}

		int EmitToStr(ByteCode bc, int parts, int line)
		{
			int address = bc.Emit_ToStr(parts);
			bc.SetLuaLine(address, line);
			return address;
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
