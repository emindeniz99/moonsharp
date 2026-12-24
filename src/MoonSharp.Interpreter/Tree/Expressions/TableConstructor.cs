using System.Collections.Generic;
using MoonSharp.Interpreter.Execution;

namespace MoonSharp.Interpreter.Tree.Expressions
{
	class TableConstructor : Expression
	{
		internal bool m_Shared = false;
		internal Expression[] m_PositionalValues;

		internal struct Field
		{
			public Expression Key, Value;
			public int PositionalBefore; // the positional values written before it
			public int Line; // where its last token is: the line of its error in Lua
			public int Address; // of its TblInitN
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
			: base(lcontext)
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
			CheckTokenType(lcontext, TokenType.Brk_Close_Curly);
		}

		private void MapField(ScriptLoadingContext lcontext, int callsBefore)
		{
			lcontext.Lexer.Next(); // skip '['

			Expression key = Expr(lcontext);

			CheckTokenType(lcontext, TokenType.Brk_Close_Square);

			CheckTokenType(lcontext, TokenType.Op_Assignment);

			Expression value = Expr(lcontext);

			AddNamedField(lcontext, key, value, lcontext.CallCount != callsBefore, lcontext.Lexer.Current.PrevLine);
		}

		private void StructField(ScriptLoadingContext lcontext, int callsBefore)
		{
			Expression key = new LiteralExpression(lcontext, DynValue.NewString(lcontext.Lexer.Current.Text));
			lcontext.Lexer.Next();

			CheckTokenType(lcontext, TokenType.Op_Assignment);

			Expression value = Expr(lcontext);

			AddNamedField(lcontext, key, value, lcontext.CallCount != callsBefore, lcontext.Lexer.Current.PrevLine);
		}


		private void AddNamedField(ScriptLoadingContext lcontext, Expression key, Expression value, bool hasCall, int line)
		{
			// { f(), x = 1 }: Lua takes one value of a call or '...' that is not the last field. A Lua 5.2 script gets all of them, as it
			// always did here.
			int last = lcontext.Expressions.Count - 1;

			if (m_PositionalCount > 0 && lcontext.Script.Lua55 && RegisterCompiler.IsMulti(lcontext.Expressions[last]))
				lcontext.Expressions[last] = new AdjustmentExpression(lcontext, lcontext.Expressions[last]);

			if (m_Fields == null)
				m_Fields = new Field[4];
			else if (m_FieldCount == m_Fields.Length)
				System.Array.Resize(ref m_Fields, m_FieldCount * 2);

			m_Fields[m_FieldCount++] = new Field { Key = key, Value = value, PositionalBefore = m_PositionalCount, Line = line };

			if ((hasCall && m_PositionalVariable) || (m_PositionalCall && !(key.IsConstant && value.IsConstant)))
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


		public override void Compile(Execution.VM.ByteCode bc)
		{
			bc.Emit_NewTable(m_Shared, m_FieldCount, m_PositionalValues.Length);
			Address = bc.GetJumpPointForLastInstruction();

			if (m_EvaluateAsWritten)
			{
				CompileAsWritten(bc);
				return;
			}

			for (int i = 0; i < m_FieldCount; i++)
			{
				m_Fields[i].Key.Compile(bc);
				m_Fields[i].Value.Compile(bc);
				bc.SetLuaLine(m_Fields[i].Address = bc.Emit_TblInitN(), m_Fields[i].Line);
			}

			for (int i = 0; i < m_PositionalValues.Length; i++ )
			{
				m_PositionalValues[i].Compile(bc);
				bc.Emit_TblInitI(i == m_PositionalValues.Length - 1);
			}
		}


		/// <summary>
		/// Evaluates every field as it is written and keeps the values on the stack, then stores them in the order
		/// of Compile.
		/// </summary>
		private void CompileAsWritten(Execution.VM.ByteCode bc)
		{
			int positional = 0;

			for (int i = 0; i <= m_FieldCount; i++)
			{
				int before = i < m_FieldCount ? m_Fields[i].PositionalBefore : m_PositionalValues.Length;

				while (positional < before)
					m_PositionalValues[positional++].Compile(bc);

				if (i < m_FieldCount)
				{
					m_Fields[i].Key.Compile(bc);
					m_Fields[i].Value.Compile(bc);
				}
			}

			int values = m_PositionalValues.Length + 2 * m_FieldCount;
			bc.Emit_Copy(values); // the table, above its values

			for (int i = 0; i < m_FieldCount; i++)
			{
				// The key is at values - (m_Fields[i].PositionalBefore + 2 * i); each copy puts one more value above it.
				bc.Emit_Copy(values - m_Fields[i].PositionalBefore - 2 * i);
				bc.Emit_Copy(values - m_Fields[i].PositionalBefore - 2 * i);
				bc.SetLuaLine(m_Fields[i].Address = bc.Emit_TblInitN(), m_Fields[i].Line);
			}

			for (int i = 0, named = 0; i < m_PositionalValues.Length; i++)
			{
				while (named < m_FieldCount && m_Fields[named].PositionalBefore <= i)
					named++;

				bc.Emit_Copy(values - i - 2 * named);
				bc.Emit_TblInitI(i == m_PositionalValues.Length - 1);
			}

			bc.Emit_Pop(values + 1);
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
				t.Set(m_Fields[i].Key.Eval(context), m_Fields[i].Value.Eval(context));

			return tval;
		}
	}
}
