using MoonSharp.Interpreter.Execution;

namespace MoonSharp.Interpreter.Tree.Expressions
{
	sealed class SymbolRefExpression : Expression
	{
		// The flags first: they fit behind the number of the base class, and the object into 40 bytes on IL2CPP.
		/// <summary>True for '...', which gives every vararg, but for that of f(..., a), a parameter with one value.</summary>
		internal bool IsVarArgs { get; private set; }

		// For '...' in a function of Lua 5.5 with a named vararg parameter ('...t'): m_Ref is that table.
		internal bool m_FromVarArgTable;

		// In a dynamic expression only the name is known, until it runs.
		internal readonly SymbolRef m_Ref;

		public SymbolRefExpression(Token T, ScriptLoadingContext lcontext)
		{
			if (T.Type == TokenType.VarArgs)
			{
				if (lcontext.IsDynamicExpression)
					throw new DynamicExpressionException("cannot use '...' in a dynamic expression.");

				m_Ref = lcontext.Scope.Find(WellKnownSymbols.VARARGS);

				if (lcontext.Scope.CurrentVarArgTable != null)
				{
					m_Ref = lcontext.Scope.CurrentVarArgTable;
					m_FromVarArgTable = true;
				}

				if (!lcontext.Scope.CurrentFunctionHasVarArgs())
					throw new SyntaxErrorException(T, "cannot use '...' outside a vararg function near '...'");

				IsVarArgs = m_FromVarArgTable || m_Ref.i_VarArgs;
			}
			else
			{
				m_Ref = lcontext.IsDynamicExpression ? SymbolRef.Global(T.Text, null) : lcontext.Scope.Find(T);
			}

			lcontext.Lexer.Next();
		}

		/// <summary>
		/// A statement is about to assign to <paramref name="target"/>, which may be null (not a plain name):
		/// a compile error if it is a const, a to-be-closed variable or, in Lua 5.5, a loop variable.
		/// </summary>
		internal static void CheckAssignable(ScriptLoadingContext lcontext, SymbolRefExpression target)
		{
			if (target != null && lcontext.Scope.IsConst(target.m_Ref))
				throw new SyntaxErrorException(lcontext.Lexer.Current, "attempt to assign to const variable '{0}'", target.m_Ref.i_Name);
		}

		/// <summary>A variable that is not in the text.</summary>
		internal SymbolRefExpression(SymbolRef symbol)
		{
			m_Ref = symbol;
		}

		/// <summary>
		/// Whether <paramref name="e"/> is a local variable of the function being compiled.
		/// </summary>
		internal static bool IsLocal(Expression e)
		{
			SymbolRefExpression symbol = e as SymbolRefExpression;
			return symbol != null && symbol.m_Ref.Type == SymbolRefType.Local && !symbol.IsVarArgs;
		}

		public override DynValue Eval(ScriptExecutionContext context)
		{
			return context.EvaluateSymbolByName(m_Ref.i_Name);
		}

		public override SymbolRef FindDynamic(ScriptExecutionContext context)
		{
			return context.FindSymbolByName(m_Ref.i_Name);
		}
	}
}
