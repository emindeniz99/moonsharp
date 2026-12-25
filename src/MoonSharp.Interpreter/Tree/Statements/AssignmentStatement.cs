using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.VM;
using MoonSharp.Interpreter.Tree.Expressions;

namespace MoonSharp.Interpreter.Tree.Statements
{
	sealed class AssignmentStatement : Statement
	{
		// The variables of a local statement, else the targets.
		internal readonly SymbolRef[] m_Locals;
		internal readonly Expression[] m_Targets;
		internal readonly Expression[] m_RValues;
		internal readonly SourceRef m_Ref;
		// Which of the locals has <close>, or -1: at most one.
		internal readonly int m_ToClose = -1;
		// Of a compound assignment, which has one target and one value: its operator and the line of that. The line is 0 for the others.
		internal readonly Operator m_CompoundOperator;
		internal readonly int m_CompoundLine;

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
		{
			// Each name waits with its attribute for the values, which are parsed before the names are defined.
			int firstName = lcontext.Names.Count, count = 0;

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
					if (m_ToClose >= 0)
						throw new SyntaxErrorException(name, "multiple to-be-closed variables in local list");

					m_ToClose = count;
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
				m_RValues = DataStructs.NoItems<Expression>.Array;
			}

			m_Locals = new SymbolRef[count];

			for (int i = 0; i < count; i++)
			{
				m_Locals[i] = lcontext.DefineVariable(lcontext.Names[firstName + 2 * i]);

				if (lcontext.Names[firstName + 2 * i + 1] != null)
					lcontext.Scope.MarkConst(m_Locals[i]);
			}

			if (m_ToClose >= 0)
				lcontext.Scope.CurrentBlock.MarkToBeClosed();

			lcontext.Names.Release(firstName);
			m_Ref = startToken.GetSourceRefUpTo(lcontext.Lexer.Current);
			lcontext.Refs.Add(m_Ref);
		}

		public AssignmentStatement(ScriptLoadingContext lcontext, Expression firstExpression, Token first)
		{
			// One target is the rule: its array needs no list.
			CheckVar(lcontext, firstExpression);
			m_Targets = lcontext.Lexer.Current.Type == TokenType.Comma ? Targets(lcontext, firstExpression) : new Expression[] { firstExpression };

			// A compound assignment has one target: after several, its operator is the error that "=" was expected.
			if (m_Targets.Length == 1 && lcontext.Lexer.Current.Type == TokenType.Op_CompoundAssignment)
			{
				m_CompoundOperator = CompoundOperator(lcontext.Lexer.Current.Text);
				m_CompoundLine = lcontext.Lexer.Current.FromLine;
				lcontext.Lexer.Next();
				m_RValues = new Expression[] { Expression.Expr(lcontext) };
				m_Ref = first.GetSourceRefUpTo(lcontext.Lexer.Current);
				lcontext.Refs.Add(m_Ref);
				return;
			}

			// An expression that is neither a call nor the start of an assignment: Lua's "syntax error".
			if (m_Targets.Length == 1 && lcontext.Lexer.Current.Type != TokenType.Op_Assignment)
			{
				throw new SyntaxErrorException(lcontext.Lexer.Current, "syntax error near {0}", Near(lcontext.Lexer.Current))
				{
					IsPrematureStreamTermination = (lcontext.Lexer.Current.Type == TokenType.Eof)
				};
			}

			CheckTokenType(lcontext, TokenType.Op_Assignment);

			m_RValues = Expression.ExprList(lcontext);

			m_Ref = first.GetSourceRefUpTo(lcontext.Lexer.Current);
			lcontext.Refs.Add(m_Ref);
		}

		// Of '+=' and the like.
		private static Operator CompoundOperator(string text)
		{
			switch (text)
			{
				case "+=": return Operator.Add;
				case "-=": return Operator.Sub;
				case "*=": return Operator.Mul;
				case "/=": return Operator.Div;
				case "%=": return Operator.Mod;
				case "^=": return Operator.Power;
				case "//=": return Operator.FloorDiv;
				default: return Operator.Concat;
			}
		}

		// The targets of "a, b.c, d[1] = ...", of which the first is parsed.
		private static Expression[] Targets(ScriptLoadingContext lcontext, Expression firstExpression)
		{
			int first = lcontext.Expressions.Count;
			lcontext.Expressions.Add(firstExpression);

			while (lcontext.Lexer.Current.Type == TokenType.Comma)
			{
				lcontext.Lexer.Next();
				Expression e = Expression.PrimaryExp(lcontext);
				CheckVar(lcontext, e);
				lcontext.Expressions.Add(e);
			}

			return lcontext.Expressions.Take(first);
		}

		private static void CheckVar(ScriptLoadingContext lcontext, Expression target)
		{
			if (!(target is IndexExpression || target is SymbolRefExpression))
				throw new SyntaxErrorException(lcontext.Lexer.Current, "unexpected symbol near '{0}' - not a l-value", lcontext.Lexer.Current.Text);

			SymbolRefExpression.CheckAssignable(lcontext, target as SymbolRefExpression);

			if (lcontext.Hot != null)
				lcontext.Hot.Assigned(target);
		}
	}
}
