using System;
using System.Collections.Generic;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution;

using MoonSharp.Interpreter.Tree.Expressions;

namespace MoonSharp.Interpreter.Tree.Statements
{
	class AssignmentStatement : Statement
	{
		internal IVariable[] m_LValues;
		internal Expression[] m_RValues;
		internal SourceRef m_Ref;
		internal Token m_CompoundOperator; // of a compound assignment, which has one target and one value
		internal bool m_IsLocal;

		// Of a compound assignment: where it reads its target and where its operator is.
		internal int ReadAddress = -1, OperatorAddress = -1;
		internal int ToCloseAddress = -1; // of the mark of its <close> variable

		// 'local x <const>', 'local x <close>' and Lua 5.5's 'local <const> x, y': the attribute, or null.
		internal static string Attribute(ScriptLoadingContext lcontext)
		{
			if (!lcontext.Script.Lua55 || lcontext.Lexer.Current.Type != TokenType.Op_LessThan)
				return null;

			lcontext.Lexer.Next();
			Token attribute = CheckTokenType(lcontext, TokenType.Name);

			if (attribute.Text != "const" && attribute.Text != "close")
				throw new SyntaxErrorException(attribute, "unknown attribute '{0}'", attribute.Text);

			CheckTokenType(lcontext, TokenType.Op_GreaterThan);
			return attribute.Text;
		}

		public AssignmentStatement(ScriptLoadingContext lcontext, Token startToken)
			: base(lcontext)
		{
			// Each name waits with its attribute for the values, which are parsed before the names are defined.
			int firstName = lcontext.Names.Count, count = 0;
			m_IsLocal = true;
			int toClose = -1;

			Token first = startToken;
			string forAll = Attribute(lcontext);

			while (true)
			{
				Token name = CheckTokenType(lcontext, TokenType.Name);
				lcontext.Names.Add(name.Text);
				TypeAnnotation.SkipAnnotation(lcontext);
				string attribute = Attribute(lcontext) ?? forAll;
				lcontext.Names.Add(attribute);

				if (attribute == "close")
				{
					if (toClose >= 0)
						throw new SyntaxErrorException(name, "multiple to-be-closed variables in local list");

					toClose = count;
				}

				count++;

				if (lcontext.Lexer.Current.Type != TokenType.Comma)
					break;

				lcontext.Lexer.Next();
			}

			if (lcontext.Lexer.Current.Type == TokenType.Op_Assignment)
			{
				CheckTokenType(lcontext, TokenType.Op_Assignment);
				m_RValues = Expression.ExprList(lcontext);
			}
			else
			{
				// "local x" is "local x = nil". With no value at all, the stores read whatever happened to
				// be on top of the value stack (a for-in loop's iterator state, for example).
				m_RValues = new Expression[] { new LiteralExpression(lcontext, DynValue.Nil) };
			}

			m_LValues = new IVariable[count];

			for (int i = 0; i < count; i++)
			{
				var localVar = lcontext.Scope.TryDefineLocal(lcontext.Names[firstName + 2 * i]);
				if (lcontext.Names[firstName + 2 * i + 1] != null)
					lcontext.Scope.MarkConst(localVar);
				var symbol = new SymbolRefExpression(lcontext, localVar);
				m_LValues[i] = symbol;

				if (i == toClose)
				{
					symbol.ToClose = true;
					lcontext.Scope.CurrentBlock.MarkToBeClosed();
				}
			}

			lcontext.Names.Release(firstName);
			Token last = lcontext.Lexer.Current;
			m_Ref = first.GetSourceRefUpTo(last);
			lcontext.Source.Refs.Add(m_Ref);

		}


		public AssignmentStatement(ScriptLoadingContext lcontext, Expression firstExpression, Token first)
			: base(lcontext)
		{
			// One target is the rule: its array needs no list.
			m_LValues = lcontext.Lexer.Current.Type == TokenType.Comma
				? Targets(lcontext, firstExpression)
				: new IVariable[] { CheckVar(lcontext, firstExpression) };

			// A compound assignment has one target: after several, its operator is the error that "=" was expected.
			if (m_LValues.Length == 1 && lcontext.Lexer.Current.Type == TokenType.Op_CompoundAssignment)
			{
				m_CompoundOperator = lcontext.Lexer.Current;
				lcontext.Lexer.Next();
				m_RValues = new Expression[] { Expression.Expr(lcontext) };
				m_Ref = first.GetSourceRefUpTo(lcontext.Lexer.Current);
				lcontext.Source.Refs.Add(m_Ref);
				return;
			}

			// An expression that is neither a call nor the start of an assignment: Lua's "syntax error".
			if (m_LValues.Length == 1 && lcontext.Lexer.Current.Type != TokenType.Op_Assignment)
			{
				throw new SyntaxErrorException(lcontext.Lexer.Current, "syntax error near {0}", Near(lcontext.Lexer.Current))
				{
					IsPrematureStreamTermination = (lcontext.Lexer.Current.Type == TokenType.Eof)
				};
			}

			CheckTokenType(lcontext, TokenType.Op_Assignment);

			m_RValues = Expression.ExprList(lcontext);

			Token last = lcontext.Lexer.Current;
			m_Ref = first.GetSourceRefUpTo(last);
			lcontext.Source.Refs.Add(m_Ref);

		}

		// The <close> variable of a local statement (Lua 5.4) is marked after its value is stored.
		private void EmitToClose(Execution.VM.ByteCode bc)
		{
			if (!bc.Script.Lua55)
				return;

			foreach (IVariable target in m_LValues)
			{
				SymbolRefExpression symbol = target as SymbolRefExpression;

				if (symbol != null && symbol.ToClose)
				{
					symbol.EmitToClose(bc);
					ToCloseAddress = bc.GetJumpPointForLastInstruction();
				}
			}
		}

		private static Execution.VM.OpCode CompoundOpCode(string op, bool lua55)
		{
			// A Lua 5.5 script divides and takes the modulo as its // and % do.
			if (lua55 && op == "//=")
				return Execution.VM.OpCode.IDiv;

			if (lua55 && op == "%=")
				return Execution.VM.OpCode.Mod55;

			switch (op)
			{
				case "+=": return Execution.VM.OpCode.Add;
				case "-=": return Execution.VM.OpCode.Sub;
				case "*=": return Execution.VM.OpCode.Mul;
				case "/=": return Execution.VM.OpCode.Div;
				case "//=": return Execution.VM.OpCode.FloorDiv;
				case "%=": return Execution.VM.OpCode.Mod;
				case "^=": return Execution.VM.OpCode.Power;
				default: return Execution.VM.OpCode.Concat;
			}
		}

		// The targets of "a, b.c, d[1] = ...", of which the first is parsed.
		private IVariable[] Targets(ScriptLoadingContext lcontext, Expression firstExpression)
		{
			int first = lcontext.Expressions.Count;
			CheckVar(lcontext, firstExpression);
			lcontext.Expressions.Add(firstExpression);

			while (lcontext.Lexer.Current.Type == TokenType.Comma)
			{
				lcontext.Lexer.Next();
				Expression e = Expression.PrimaryExp(lcontext);
				CheckVar(lcontext, e);
				lcontext.Expressions.Add(e);
			}

			IVariable[] targets = new IVariable[lcontext.Expressions.Count - first];

			for (int i = 0; i < targets.Length; i++)
				targets[i] = (IVariable)lcontext.Expressions[first + i];

			lcontext.Expressions.Release(first);
			return targets;
		}

		private IVariable CheckVar(ScriptLoadingContext lcontext, Expression firstExpression)
		{
			IVariable v = firstExpression as IVariable;

			if (v == null)
				throw new SyntaxErrorException(lcontext.Lexer.Current, "unexpected symbol near '{0}' - not a l-value", lcontext.Lexer.Current.Text);

			SymbolRefExpression.CheckAssignable(lcontext, firstExpression as SymbolRefExpression);

			return v;
		}


		public override void Compile(Execution.VM.ByteCode bc)
		{
			using (bc.EnterSource(m_Ref))
			{
				if (m_LValues.Length > 1)
				{
					CompileMultiple(bc);

					EmitToClose(bc);

					return;
				}

				if (m_CompoundOperator.HasValue)
				{
					int values = m_LValues[0].CompileCompoundAssignment(bc, CompoundOpCode(m_CompoundOperator.Text, bc.Script.Lua55), m_RValues[0], this, m_CompoundOperator.FromLine);
					bc.SetLuaLine(bc.GetJumpPointForLastInstruction(), m_Ref.ToLine);
					bc.Emit_Pop(values);
					return;
				}

				IndexExpression target = m_LValues[0] as IndexExpression;

				if (target != null && target.ComesBefore(m_RValues, bc.Script.Lua55))
				{
					int slots = target.CompileBefore(bc, m_RValues);
					bc.SetLuaLine(bc.GetJumpPointForLastInstruction(), m_Ref.ToLine);
					bc.Emit_Pop(slots);
					return;
				}

				foreach (var exp in m_RValues)
				{
					exp.Compile(bc);
				}

				// An IndexSet going through a __newindex metamethod has to make room for the
				// value the metamethod call leaves on the stack, and it does that by popping
				// the top of it. Give it a scratch slot to eat, so it can't consume an r-value
				// a later assignment still needs. The call's return value lands back in that
				// same slot, so one scratch is enough however many targets are indexed.
				bool needsScratch = false;

				foreach (var lvalue in m_LValues)
				{
					if (lvalue is IndexExpression)
					{
						needsScratch = true;
						break;
					}
				}

				if (needsScratch)
					bc.Emit_Literal(DynValue.Nil);

				int scratchOfs = needsScratch ? 1 : 0;

				for (int i = 0; i < m_LValues.Length; i++)
					m_LValues[i].CompileAssignment(bc,
							Math.Max(m_RValues.Length - 1 - i, 0) + scratchOfs, // index of r-value
							i - Math.Min(i, m_RValues.Length - 1)); // index in last tuple

				bc.SetLuaLine(bc.GetJumpPointForLastInstruction(), m_Ref.ToLine);

				bc.Emit_Pop(m_RValues.Length + scratchOfs);

				EmitToClose(bc);
			}
		}

		/// <summary>
		/// Several targets. Lua 5.2 (3.3.3): "The assignment statement first evaluates all its expressions and only
		/// then are the assignments performed", so in i, t[i] = i + 1, v the key is the old i. As in reference Lua,
		/// the tables and keys of the targets are evaluated first, left to right, then the values, and the stores
		/// run from the last target to the first (a, a = 1, 2 leaves 1).
		/// </summary>
		private void CompileMultiple(Execution.VM.ByteCode bc)
		{
			// Values each indexed target keeps on the stack: its table, and its key when that is computed.
			int[] slots = new int[m_LValues.Length];
			int saved = 0;

			for (int i = 0; i < m_LValues.Length; i++)
			{
				IndexExpression ie = m_LValues[i] as IndexExpression;
				if (ie != null)
					saved += slots[i] = ie.CompileTarget(bc);
			}

			foreach (var exp in m_RValues)
				exp.Compile(bc);

			// The scratch slot an IndexSet through __newindex eats (see Compile).
			int scratchOfs = saved > 0 ? 1 : 0;
			if (scratchOfs > 0)
				bc.Emit_Literal(DynValue.Nil);

			int block = m_RValues.Length + scratchOfs;
			int below = 0; // saved values of the targets after the current one

			for (int i = m_LValues.Length - 1; i >= 0; i--)
			{
				int stackofs = Math.Max(m_RValues.Length - 1 - i, 0) + scratchOfs;
				int tupleidx = i - Math.Min(i, m_RValues.Length - 1);
				IndexExpression ie = m_LValues[i] as IndexExpression;

				if (ie != null)
					ie.CompileAssignmentFromTarget(bc, block + below, stackofs, tupleidx);
				else
					m_LValues[i].CompileAssignment(bc, stackofs, tupleidx);

				bc.SetLuaLine(bc.GetJumpPointForLastInstruction(), m_Ref.ToLine);
				below += slots[i];
			}

			bc.Emit_Pop(block + saved);
		}

	}
}
