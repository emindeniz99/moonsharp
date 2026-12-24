using MoonSharp.Interpreter.Execution;

namespace MoonSharp.Interpreter.Tree.Expressions
{
	class SymbolRefExpression : Expression, IVariable
	{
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

				IsVarArgs = true;
				m_Ref = lcontext.Scope.Find(WellKnownSymbols.VARARGS);

				if (!lcontext.Scope.CurrentFunctionHasVarArgs())
					throw new SyntaxErrorException(T, "cannot use '...' outside a vararg function near '...'");
			}
			else
			{
				if (!lcontext.IsDynamicExpression)
					m_Ref = lcontext.Scope.Find(m_VarName);
			}

			lcontext.Lexer.Next();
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

		/// <summary>True for '...', which gives every vararg.</summary>
		internal bool IsVarArgs { get; private set; }

		/// <summary>
		/// Whether <paramref name="e"/> is a local variable of the function being compiled.
		/// </summary>
		internal static bool IsLocal(Expression e)
		{
			SymbolRefExpression symbol = e as SymbolRefExpression;
			return symbol != null && symbol.m_Ref.Type == SymbolRefType.Local && !symbol.IsVarArgs;
		}

		public override void Compile(Execution.VM.ByteCode bc)
		{
			bc.Emit_Load(m_Ref);
			Address = bc.GetJumpPointForLastInstruction();
		}


		public void CompileAssignment(Execution.VM.ByteCode bc, int stackofs, int tupleidx)
		{
			bc.Emit_Store(m_Ref, stackofs, tupleidx);
			Address = bc.GetJumpPointForLastInstruction();
		}

		public int CompileCompoundAssignment(Execution.VM.ByteCode bc, Execution.VM.OpCode op, Expression value, Statements.AssignmentStatement statement, int line)
		{
			// Luau reads a local after the value, so x += f() adds to what f stores in x. It reads the local of '..=',
			// an upvalue and a global before.
			bool readLast = IsLocal(this) && op != Execution.VM.OpCode.Concat && !value.IsConstant;

			if (!readLast)
			{
				bc.Emit_Load(m_Ref);
				statement.ReadAddress = bc.GetJumpPointForLastInstruction();
			}

			value.Compile(bc);

			if (readLast)
			{
				bc.Emit_Load(m_Ref);
				bc.Emit_Swap(0, 1);
			}

			statement.OperatorAddress = bc.Emit_Operator(op);
			bc.SetLuaLine(statement.OperatorAddress, line);
			bc.Emit_Store(m_Ref, 0, 0);
			Address = bc.GetJumpPointForLastInstruction();
			return 1;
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
