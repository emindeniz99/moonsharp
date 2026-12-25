using MoonSharp.Interpreter.Execution;

namespace MoonSharp.Interpreter.Tree.Expressions
{
	sealed class TableConstructor : Expression
	{
		internal bool m_Shared = false;
		internal Expression[] m_PositionalValues;

		internal struct Field
		{
			public string Name; // of name = value, else null
			public Expression Key, Value;
			public int PositionalBefore; // the positional values written before it
			public int Line; // where its last token is: the line of its error in Lua
		}

		// The fields with a key, or null.
		internal Field[] m_Fields;
		internal int m_FieldCount;
		int m_PositionalCount; // while the fields are parsed

		// Lua evaluates the fields as they are written. The code below evaluates and stores the named ones first
		// (pairs gives that order), unless a call could tell the difference, as in { f(), x = g() }.
		internal bool m_EvaluateAsWritten;
		bool m_PositionalCall, m_PositionalVariable;

		public TableConstructor(ScriptLoadingContext lcontext, bool shared)
		{
			m_Shared = shared;

			// here lexer is at the '{', go on
			CheckTokenType(lcontext, TokenType.Brk_Open_Curly, TokenType.Brk_Open_Curly_Shared);
			int first = lcontext.Expressions.Count;

			while (lcontext.Lexer.Current.Type != TokenType.Brk_Close_Curly)
			{
				int callsBefore = lcontext.CallCount;

				switch (lcontext.Lexer.Current.Type)
				{
					case TokenType.Name:
						{
							Token assign = lcontext.Lexer.PeekNext();

							if (assign.Type == TokenType.Op_Assignment)
								StructField(lcontext, callsBefore);
							else
								ArrayField(lcontext, callsBefore);
						}
						break;
					case TokenType.Brk_Open_Square:
						MapField(lcontext, callsBefore);
						break;
					default:
						ArrayField(lcontext, callsBefore);
						break;
				}

				Token curr = lcontext.Lexer.Current;

				if (curr.Type == TokenType.Comma || curr.Type == TokenType.SemiColon)
				{
					lcontext.Lexer.Next();
				}
				else
				{
					break;
				}
			}

			m_PositionalValues = lcontext.Expressions.Take(first);
			int last = m_PositionalCount - 1;

			// { f(), x = 1 }: Lua takes one value of a call or '...' that is not the last field. A Lua 5.2 script gets all of them, as with
			// MoonSharp 2.0.0: old games write { ..., n = select("#", ...) }.
			if (last >= 0 && m_FieldCount > 0 && m_Fields[m_FieldCount - 1].PositionalBefore > last && lcontext.Script.Lua55
				&& Compiler.IsMulti(m_PositionalValues[last]))
				m_PositionalValues[last] = new AdjustmentExpression(m_PositionalValues[last]);

			CheckTokenType(lcontext, TokenType.Brk_Close_Curly);
		}

		private void MapField(ScriptLoadingContext lcontext, int callsBefore)
		{
			lcontext.Lexer.Next(); // skip '['

			Expression key = Expr(lcontext);

			CheckTokenType(lcontext, TokenType.Brk_Close_Square);

			CheckTokenType(lcontext, TokenType.Op_Assignment);

			Expression value = Expr(lcontext);

			AddNamedField(null, key, value, lcontext.CallCount != callsBefore, lcontext.Lexer.Current.PrevLine);
		}

		private void StructField(ScriptLoadingContext lcontext, int callsBefore)
		{
			string name = lcontext.Lexer.Current.Text;
			lcontext.Lexer.Next();

			CheckTokenType(lcontext, TokenType.Op_Assignment);

			Expression value = Expr(lcontext);

			AddNamedField(name, null, value, lcontext.CallCount != callsBefore, lcontext.Lexer.Current.PrevLine);
		}

		private void AddNamedField(string name, Expression key, Expression value, bool hasCall, int line)
		{
			if (m_Fields == null)
				m_Fields = new Field[4];
			else if (m_FieldCount == m_Fields.Length)
				System.Array.Resize(ref m_Fields, m_FieldCount * 2);

			m_Fields[m_FieldCount++] = new Field { Name = name, Key = key, Value = value, PositionalBefore = m_PositionalCount, Line = line };

			if ((hasCall && m_PositionalVariable) || (m_PositionalCall && !((name != null || key.IsConstant) && value.IsConstant)))
				m_EvaluateAsWritten = true;
		}

		private void ArrayField(ScriptLoadingContext lcontext, int callsBefore)
		{
			Expression e = Expr(lcontext);
			lcontext.Expressions.Add(e);
			m_PositionalCount++;

			m_PositionalCall |= lcontext.CallCount != callsBefore;
			m_PositionalVariable |= !e.IsConstant;
		}

		public override DynValue Eval(ScriptExecutionContext context)
		{
			if (!this.m_Shared)
			{
				throw new DynamicExpressionException("Dynamic Expressions cannot define new non-prime tables.");
			}

			DynValue tval = DynValue.NewPrimeTable();
			Table t = tval.Table;

			int idx = 0;
			foreach (Expression e in m_PositionalValues)
			{
				t.Set(++idx, e.Eval(context));
			}

			for (int i = 0; i < m_FieldCount; i++)
				t.Set(m_Fields[i].Name != null ? DynValue.NewString(m_Fields[i].Name) : m_Fields[i].Key.Eval(context), m_Fields[i].Value.Eval(context));

			return tval;
		}
	}
}
