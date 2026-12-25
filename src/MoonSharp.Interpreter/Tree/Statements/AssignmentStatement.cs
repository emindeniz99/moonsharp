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

		internal override SourceRef Place { get { return m_Ref; } }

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
				var localVar = lcontext.DefineVariable(lcontext.Names[firstName + 2 * i]);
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
			lcontext.Refs.Add(m_Ref);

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
				lcontext.Refs.Add(m_Ref);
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
			lcontext.Refs.Add(m_Ref);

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

			if (lcontext.Hot != null)
				lcontext.Hot.Assigned(firstExpression);

			return v;
		}

	}
}
