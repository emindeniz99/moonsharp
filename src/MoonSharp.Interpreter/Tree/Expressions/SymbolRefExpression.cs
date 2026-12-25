using MoonSharp.Interpreter.Execution;

namespace MoonSharp.Interpreter.Tree.Expressions
{
	class SymbolRefExpression : Expression, IVariable
	{
		// The flags first: they fit behind the number of the base class, and the object into 40 bytes on IL2CPP.
		/// <summary>True for '...', which gives every vararg, but for that of f(..., a), a parameter with one value.</summary>
		internal bool IsVarArgs { get; private set; }

		// For '...' in a function of Lua 5.5 with a named vararg parameter ('...t'): m_Ref is that table.
		internal bool m_FromVarArgTable;

		/// <summary>The variable of 'local x &lt;close&gt;' (Lua 5.4); its statement emits the mark.</summary>
		internal bool ToClose;

		internal SymbolRef m_Ref;
		internal string m_VarName;

		public SymbolRefExpression(Token T, ScriptLoadingContext lcontext)
			: base(lcontext)
		{
			m_VarName = T.Text;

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
				if (!lcontext.IsDynamicExpression)
					m_Ref = lcontext.Scope.Find(T);
			}

			lcontext.Lexer.Next();
		}

		/// <summary>
		/// A statement is about to assign to <paramref name="target"/>, which may be null (not a plain name):
		/// a compile error if it is a const, a to-be-closed variable or, in Lua 5.5, a loop variable.
		/// </summary>
		internal static void CheckAssignable(ScriptLoadingContext lcontext, SymbolRefExpression target)
		{
			if (target != null && target.m_Ref != null && lcontext.Scope.IsConst(target.m_Ref))
				throw new SyntaxErrorException(lcontext.Lexer.Current, "attempt to assign to const variable '{0}'", target.m_VarName);
		}

		public SymbolRefExpression(ScriptLoadingContext lcontext, SymbolRef refr)
			: base(lcontext)
		{
			m_Ref = refr;

			if (lcontext.IsDynamicExpression)
			{
				throw new DynamicExpressionException("Unsupported symbol reference expression detected.");
			}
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
			return context.EvaluateSymbolByName(m_VarName);
		}

		public override SymbolRef FindDynamic(ScriptExecutionContext context)
		{
			return context.FindSymbolByName(m_VarName);
		}
	}
}
