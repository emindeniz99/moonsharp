using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.Tree.Expressions
{
	class IndexExpression : Expression, IVariable
	{
		internal Expression m_BaseExp;
		internal Expression m_IndexExp;
		internal string m_Name;
		internal int m_Line; // of the key's last token, the line of the access in Lua


		public IndexExpression(Expression baseExp, Expression indexExp, ScriptLoadingContext lcontext)
			: base(lcontext)
		{
			m_BaseExp = baseExp;
			m_IndexExp = indexExp;
			m_Line = lcontext.Lexer.Current.PrevLine;
		}

		public IndexExpression(Expression baseExp, string name, ScriptLoadingContext lcontext)
			: base(lcontext)
		{
			m_BaseExp = baseExp;
			m_Name = name;
			m_Line = lcontext.Lexer.Current.PrevLine;
		}

		bool HasConstantKey
		{
			get { return m_Name != null || m_IndexExp is LiteralExpression; }
		}

		// Lua reads a local in the instruction that stores, and an upvalue too: in Lua 5.5 only for a name as the key.
		internal bool IsTableLate(bool lua55)
		{
			Expression table = RegisterCompiler.Unwrap(m_BaseExp);
			return RegisterCompiler.LocalOf(table) != null || (RegisterCompiler.IsQuiet(table) && table is SymbolRefExpression && (!lua55 || RegisterCompiler.IsFieldName(this)));
		}

		internal bool IsKeyLate
		{
			get { return HasConstantKey || RegisterCompiler.LocalOf(m_IndexExp) != null; }
		}

		/// <summary>
		/// Whether an assignment with this one target has to evaluate it before <paramref name="values"/>, as Lua always does:
		/// in log[#log + 1] = f() the function can add to log. The other order takes fewer instructions, and nobody sees it when
		/// the values are read without running code, or when Lua reads the table and the key last.
		/// </summary>
		internal bool ComesBefore(Expression[] values, bool lua55)
		{
			if ((IsTableLate(lua55) && IsKeyLate) || m_IndexExp is ExprListExpression)
				return false;

			if (values.Length > 1)
				return true;

			SymbolRef local = RegisterCompiler.LocalOf(values[0]);

			if (values[0] is LiteralExpression || values[0] is FunctionDefinitionExpression || (local != null && !local.i_Captured))
				return false;

			return !(IsVariable(values[0]) && IsVariable(m_BaseExp) && (HasConstantKey || IsVariable(m_IndexExp)));
		}

		// A global too: only an __index of the globals could tell x.y = z from Lua's order.
		static bool IsVariable(Expression e)
		{
			SymbolRefExpression symbol = RegisterCompiler.Unwrap(e) as SymbolRefExpression;
			return symbol != null && !symbol.IsVarArgs;
		}

		public override DynValue Eval(ScriptExecutionContext context)
		{
			// Like CompileSuffixBase: innermost first, then each index in a loop.
			var chain = new System.Collections.Generic.Stack<IndexExpression>();
			Expression e = this;

			for (var ie = e as IndexExpression; ie != null; ie = e as IndexExpression)
			{
				chain.Push(ie);
				e = ie.m_BaseExp;
			}

			DynValue b = e.Eval(context).ToScalar();

			while (chain.Count > 0)
				b = chain.Pop().EvalIndex(context, b);

			return b;
		}

		private DynValue EvalIndex(ScriptExecutionContext context, DynValue b)
		{
			DynValue i = m_IndexExp != null ? m_IndexExp.Eval(context).ToScalar() : DynValue.NewString(m_Name);

			if (b.Type != DataType.Table) throw new DynamicExpressionException("Attempt to index non-table.");
			else if (i.IsNilOrNan()) throw new DynamicExpressionException("Attempt to index with nil or nan key.");
			return b.Table.Get(i) ?? DynValue.Nil;
		}
	}
}
