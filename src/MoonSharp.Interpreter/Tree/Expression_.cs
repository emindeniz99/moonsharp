using MoonSharp.Interpreter.DataStructs;
using System.Collections.Generic;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Tree.Expressions;

namespace MoonSharp.Interpreter.Tree
{
	abstract class Expression : NodeBase
	{
		// Register code: the address of the stack instruction that does the work of this node. Register
		// code finds its source position, its names in error messages and its inline cache there.
		internal int Address = -1;

		public Expression(ScriptLoadingContext lcontext)
			: base(lcontext)
		{ }

		public virtual string GetFriendlyDebugName()
		{
			return null;
		}

		public abstract DynValue Eval(ScriptExecutionContext context);

		/// <summary>
		/// Whether the value is the same before and after any call: a literal or a function body.
		/// </summary>
		internal bool IsConstant
		{
			get { return this is LiteralExpression || this is FunctionDefinitionExpression; }
		}

		/// <summary>
		/// Whether it is a call or '...', which give all their values unless something cuts them to one.
		/// </summary>
		internal bool IsMultiValue
		{
			get { return this is FunctionCallExpression || (this is SymbolRefExpression && ((SymbolRefExpression)this).IsVarArgs); }
		}

		/// <summary>
		/// Compiles the expression to one value.
		/// </summary>
		internal void CompileScalar(Execution.VM.ByteCode bc)
		{
			Compile(bc);

			if (IsMultiValue)
				bc.Emit_Scalar();
		}

		/// <summary>
		/// The expression a suffix (a.b, a[i], f(), o:m()) applies to; null for other expressions.
		/// </summary>
		internal virtual Expression SuffixBase
		{
			get { return null; }
		}

		/// <summary>
		/// Emits what a suffix does once the value of its base is on the stack.
		/// </summary>
		internal virtual void CompileSuffix(Execution.VM.ByteCode bc)
		{
		}

		/// <summary>
		/// Compiles the base of a suffix. A suffix chain (a.b.c..., f()()...) parses in a loop into a tree
		/// as deep as the chain; compiling the innermost expression and then each suffix in a loop keeps a
		/// chain of any length off the native stack, as in Lua.
		/// </summary>
		protected static void CompileSuffixBase(Execution.VM.ByteCode bc, Expression e)
		{
			if (e.SuffixBase == null)
			{
				e.Compile(bc);
				return;
			}

			var suffixes = new GrowingArray<Expression>();

			for (; e.SuffixBase != null; e = e.SuffixBase)
				suffixes.Add(e);

			e.Compile(bc);

			while (suffixes.Count > 0)
				suffixes.RemoveLast().CompileSuffix(bc);
		}

		public virtual SymbolRef FindDynamic(ScriptExecutionContext context)
		{
			return null;
		}

		internal static Expression[] ExprListAfterFirstExpr(ScriptLoadingContext lcontext, Expression expr1)
		{
			int first = lcontext.Expressions.Count;

			lcontext.Expressions.Add(expr1);

			while ((lcontext.Lexer.Current.Type == TokenType.Comma))
			{
				lcontext.Lexer.Next();
				lcontext.Expressions.Add(Expr(lcontext));
			}

			return lcontext.Expressions.Take(first);
		}


		internal static Expression[] ExprList(ScriptLoadingContext lcontext)
		{
			int first = lcontext.Expressions.Count;

			while (true)
			{
				lcontext.Expressions.Add(Expr(lcontext));

				if (lcontext.Lexer.Current.Type != TokenType.Comma)
					break;

				lcontext.Lexer.Next();
			}

			return lcontext.Expressions.Take(first);
		}

		internal static Expression Expr(ScriptLoadingContext lcontext)
		{
			return SubExpr(lcontext, true);
		}

		internal static Expression SubExpr(ScriptLoadingContext lcontext, bool isPrimary)
		{
			// Every nested expression passes here.
			lcontext.EnterSyntaxLevel();

			Expression e = null;

			Token T = lcontext.Lexer.Current;

			if (T.IsUnaryOperator())
			{
				lcontext.Lexer.Next();
				e = SubExpr(lcontext, false);

				// '^' binds tighter than a unary operator wherever the operator stands: -x^2 is -(x^2), and so are
				// the operands in 1 + -x^2 and 2^-x^2 (Lua 5.2's UNARY_PRIORITY is below '^' on both sides).
				Token unaryOp = T;
				T = lcontext.Lexer.Current;

				if (T.Type == TokenType.Op_Pwr)
				{
					int line = T.FromLine;
					var powerChain = new GrowingArray<Expression>();
					powerChain.Add(e);

					while (T.Type == TokenType.Op_Pwr)
					{
						lcontext.Lexer.Next();
						powerChain.Add(SubExpr(lcontext, false));
						T = lcontext.Lexer.Current;
					}

					e = powerChain[powerChain.Count - 1];

					for (int i = powerChain.Count - 2; i >= 0; i--)
					{
						e = BinaryOperatorExpression.CreatePowerExpression(powerChain[i], e, line, lcontext);
					}
				}

				e = UnaryOperatorExpression.Create(lcontext, e, unaryOp);
			}
			else
			{
				e = SimpleExp(lcontext);

				if (lcontext.Lexer.Current.Type == TokenType.DoubleColon && TypeAnnotation.SkipAssertion(lcontext) && e.IsMultiValue)
					e = new AdjustmentExpression(lcontext, e); // f() :: number is one value
			}

			T = lcontext.Lexer.Current;

			if (isPrimary && T.IsBinaryOperator())
			{
				int chain = lcontext.ChainCount;
				BinaryOperatorExpression.Operator operators = 0;

				BinaryOperatorExpression.AddExpressionToChain(lcontext, e);

				while (T.IsBinaryOperator())
				{
					operators |= BinaryOperatorExpression.AddOperatorToChain(lcontext, T);
					lcontext.Lexer.Next();
					Expression right = SubExpr(lcontext, false);
					BinaryOperatorExpression.AddExpressionToChain(lcontext, right);
					T = lcontext.Lexer.Current;
				}

				e = BinaryOperatorExpression.CommitOperatorChain(lcontext, chain, operators);
			}

			lcontext.LeaveSyntaxLevel();
			return e;
		}

		internal static Expression SimpleExp(ScriptLoadingContext lcontext)
		{
			Token t = lcontext.Lexer.Current;

			switch (t.Type)
			{
				case TokenType.Number:
				case TokenType.Number_Hex:
				case TokenType.Number_HexFloat:
				case TokenType.String:
				case TokenType.String_Long:
				case TokenType.Nil:
				case TokenType.True:
				case TokenType.False:
					return new LiteralExpression(lcontext, t);
				case TokenType.String_Interpolated:
				case TokenType.String_InterpolatedPart:
					return InterpolatedStringExpression.Create(lcontext);
				case TokenType.VarArgs:
					return new SymbolRefExpression(t, lcontext);
				case TokenType.Brk_Open_Curly:
				case TokenType.Brk_Open_Curly_Shared:
					return new TableConstructor(lcontext, t.Type == TokenType.Brk_Open_Curly_Shared);
				case TokenType.Function:
					lcontext.Lexer.Next();
					return new FunctionDefinitionExpression(lcontext, false, false);
				case TokenType.Lambda:
					return new FunctionDefinitionExpression(lcontext, false, true);
				case TokenType.If:
					if (lcontext.Lexer.Has(LuauFeatures.IfExpression))
						return new IfExpression(lcontext);
					goto default;
				default:
					return PrimaryExp(lcontext);
			}

		}

		/// <summary>
		/// Primaries the exp.
		/// </summary>
		/// <param name="lcontext">The lcontext.</param>
		/// <returns></returns>
		internal static Expression PrimaryExp(ScriptLoadingContext lcontext)
		{
			int line = lcontext.Lexer.Current.FromLine;
			Expression e = PrefixExp(lcontext);

			while (true)
			{
				Token T = lcontext.Lexer.Current;
				Token thisCallName = default(Token);

				switch (T.Type)
				{
					case TokenType.Dot:
						{
							lcontext.Lexer.Next();
							Token name = CheckTokenType(lcontext, TokenType.Name);
							e = new IndexExpression(e, name.Text, lcontext);
						}
						break;
					case TokenType.Brk_Open_Square:
						{
							lcontext.Lexer.Next(); // skip bracket
							Expression index = Expr(lcontext);

							// support moonsharp multiple indexers for userdata
							if (lcontext.Lexer.Current.Type == TokenType.Comma)
							{
								var explist = ExprListAfterFirstExpr(lcontext, index);
								index = new ExprListExpression(explist, lcontext);
							}

							CheckTokenType(lcontext, TokenType.Brk_Close_Square);
							e = new IndexExpression(e, index, lcontext);
						}
						break;
					case TokenType.Colon:
						lcontext.Lexer.Next();
						thisCallName = CheckTokenType(lcontext, TokenType.Name);
						goto case TokenType.Brk_Open_Round;
					case TokenType.Brk_Open_Round:
					case TokenType.String:
					case TokenType.String_Long:
					case TokenType.Brk_Open_Curly:
					case TokenType.Brk_Open_Curly_Shared:
						e = new FunctionCallExpression(lcontext, e, thisCallName, line);
						break;
					default:
						return e;
				}
			}
		}



		private static Expression PrefixExp(ScriptLoadingContext lcontext)
		{
			Token T = lcontext.Lexer.Current;
			switch (T.Type)
			{
				case TokenType.Brk_Open_Round:
					lcontext.Lexer.Next();
					Expression e = Expr(lcontext);

					// A literal is one value already.
					if (!(e is LiteralExpression))
						e = new AdjustmentExpression(lcontext, e);

					CheckMatch(lcontext, T, TokenType.Brk_Close_Round, ")");
					return e;
				case TokenType.Name:
					return new SymbolRefExpression(T, lcontext);
				default:
					throw new SyntaxErrorException(T, "unexpected symbol near {0}", Near(T))
					{
						IsPrematureStreamTermination = (T.Type == TokenType.Eof)
					};

			}
		}





	}
}
