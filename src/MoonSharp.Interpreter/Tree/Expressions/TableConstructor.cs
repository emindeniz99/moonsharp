using System.Collections.Generic;
using MoonSharp.Interpreter.Execution;

namespace MoonSharp.Interpreter.Tree.Expressions
{
	class TableConstructor : Expression
	{
		internal bool m_Shared = false;
		internal List<Expression> m_PositionalValues = new List<Expression>();
		internal List<KeyValuePair<Expression, Expression>> m_CtorArgs = new List<KeyValuePair<Expression, Expression>>();
		internal List<int> m_PositionalBefore = new List<int>(); // for each of m_CtorArgs, the positional values written before it
		internal int[] FieldAddresses; // of the TblInitN of each of m_CtorArgs
		List<int> m_Lines = new List<int>(); // where the last token of each of m_CtorArgs is: the line of its error in Lua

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
			int last = m_PositionalValues.Count - 1;

			// { f(), x = 1 }: Lua takes one value of a call or '...' that is not the last field. A Lua 5.2 script gets all of them, as it
			// always did here.
			if (last >= 0 && lcontext.Script.Lua55 && RegisterCompiler.IsMulti(m_PositionalValues[last]))
				m_PositionalValues[last] = new AdjustmentExpression(lcontext, m_PositionalValues[last]);

			m_CtorArgs.Add(new KeyValuePair<Expression, Expression>(key, value));
			m_PositionalBefore.Add(m_PositionalValues.Count);
			m_Lines.Add(line);

			if ((hasCall && m_PositionalVariable) || (m_PositionalCall && !(key.IsConstant && value.IsConstant)))
				m_EvaluateAsWritten = true;
		}

		private void ArrayField(ScriptLoadingContext lcontext, int callsBefore)
		{
			Expression e = Expr(lcontext);
			m_PositionalValues.Add(e);

			m_PositionalCall |= lcontext.CallCount != callsBefore;
			m_PositionalVariable |= !e.IsConstant;
		}


		public override void Compile(Execution.VM.ByteCode bc)
		{
			bc.Emit_NewTable(m_Shared, m_CtorArgs.Count, m_PositionalValues.Count);
			Address = bc.GetJumpPointForLastInstruction();
			FieldAddresses = new int[m_CtorArgs.Count];

			if (m_EvaluateAsWritten)
			{
				CompileAsWritten(bc);
				return;
			}

			for (int i = 0; i < m_CtorArgs.Count; i++)
			{
				m_CtorArgs[i].Key.Compile(bc);
				m_CtorArgs[i].Value.Compile(bc);
				bc.SetLuaLine(FieldAddresses[i] = bc.Emit_TblInitN(), m_Lines[i]);
			}

			for (int i = 0; i < m_PositionalValues.Count; i++ )
			{
				m_PositionalValues[i].Compile(bc);
				bc.Emit_TblInitI(i == m_PositionalValues.Count - 1);
			}
		}


		/// <summary>
		/// Evaluates every field as it is written and keeps the values on the stack, then stores them in the order
		/// of Compile.
		/// </summary>
		private void CompileAsWritten(Execution.VM.ByteCode bc)
		{
			int positional = 0;

			for (int i = 0; i <= m_CtorArgs.Count; i++)
			{
				int before = i < m_CtorArgs.Count ? m_PositionalBefore[i] : m_PositionalValues.Count;

				while (positional < before)
					m_PositionalValues[positional++].Compile(bc);

				if (i < m_CtorArgs.Count)
				{
					m_CtorArgs[i].Key.Compile(bc);
					m_CtorArgs[i].Value.Compile(bc);
				}
			}

			int values = m_PositionalValues.Count + 2 * m_CtorArgs.Count;
			bc.Emit_Copy(values); // the table, above its values

			for (int i = 0; i < m_CtorArgs.Count; i++)
			{
				// The key is at values - (m_PositionalBefore[i] + 2 * i); each copy puts one more value above it.
				bc.Emit_Copy(values - m_PositionalBefore[i] - 2 * i);
				bc.Emit_Copy(values - m_PositionalBefore[i] - 2 * i);
				bc.SetLuaLine(FieldAddresses[i] = bc.Emit_TblInitN(), m_Lines[i]);
			}

			for (int i = 0, named = 0; i < m_PositionalValues.Count; i++)
			{
				while (named < m_CtorArgs.Count && m_PositionalBefore[named] <= i)
					named++;

				bc.Emit_Copy(values - i - 2 * named);
				bc.Emit_TblInitI(i == m_PositionalValues.Count - 1);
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

			foreach (KeyValuePair<Expression, Expression> kvp in this.m_CtorArgs)
			{
				t.Set(kvp.Key.Eval(context), kvp.Value.Eval(context));
			}

			return tval;
		}
	}
}
