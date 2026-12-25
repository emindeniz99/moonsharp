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


		internal override Expression SuffixBase
		{
			get { return m_BaseExp; }
		}

		public override void Compile(ByteCode bc)
		{
			CompileSuffixBase(bc, m_BaseExp);
			CompileSuffix(bc);
		}

		internal override void CompileSuffix(ByteCode bc)
		{
			if (!HasConstantKey)
				m_IndexExp.Compile(bc);

			EmitIndex(bc);
		}

		bool HasConstantKey
		{
			get { return m_Name != null || m_IndexExp is LiteralExpression; }
		}

		void EmitIndex(ByteCode bc)
		{
			if (m_Name != null)
			{
				bc.Emit_Index(DynValue.NewString(m_Name), true);
			}
			else if (m_IndexExp is LiteralExpression)
			{
				LiteralExpression lit = (LiteralExpression)m_IndexExp;
				bc.Emit_Index(lit.Value);
			}
			else
			{
				bc.Emit_Index(isExpList: (m_IndexExp is ExprListExpression));
			}

			bc.SetLuaLine(bc.GetJumpPointForLastInstruction(), m_Line);
			Address = bc.GetJumpPointForLastInstruction();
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

		/// <summary>
		/// The assignment with one target that <see cref="ComesBefore"/> its values. Returns how many values it leaves on the stack.
		/// </summary>
		internal int CompileBefore(ByteCode bc, Expression[] values)
		{
			bool tableLate = IsTableLate(bc.Script.Lua55), keyLate = IsKeyLate;

			if (!tableLate)
				CompileSuffixBase(bc, m_BaseExp);

			if (!keyLate)
			{
				m_IndexExp.Compile(bc);

				if (RegisterCompiler.IsMulti(m_IndexExp))
					bc.Emit_Scalar();
			}

			foreach (Expression value in values)
				value.Compile(bc);

			bc.Emit_Literal(DynValue.Nil); // the scratch slot of AssignmentStatement
			int above = values.Length + 1, saved = (tableLate ? 0 : 1) + (keyLate ? 0 : 1);

			if (tableLate)
				CompileSuffixBase(bc, m_BaseExp);
			else
				bc.Emit_Copy(above + saved - 1);

			if (!keyLate)
				bc.Emit_Copy(above + 1);
			else if (!HasConstantKey)
				m_IndexExp.Compile(bc);

			EmitIndexSet(bc, values.Length, 0);
			return above + saved;
		}

		public void CompileAssignment(ByteCode bc, int stackofs, int tupleidx)
		{
			CompileTarget(bc);
			EmitIndexSet(bc, stackofs, tupleidx);
		}

		public int CompileCompoundAssignment(ByteCode bc, OpCode op, Expression value, Statements.AssignmentStatement statement, int line)
		{
			// Locals are read again for the store, as in Luau: t.x += v is t.x = t.x + v.
			bool again = SymbolRefExpression.IsLocal(m_BaseExp) && (HasConstantKey || SymbolRefExpression.IsLocal(m_IndexExp));
			int slots = 0;

			if (again)
			{
				Compile(bc);
			}
			else
			{
				slots = CompileTarget(bc);

				for (int i = 0; i < slots; i++)
					bc.Emit_Copy(slots - 1);

				EmitIndex(bc);
			}

			statement.ReadAddress = Address;
			value.Compile(bc);
			statement.OperatorAddress = bc.Emit_Operator(op);
			bc.SetLuaLine(statement.OperatorAddress, line);

			if (again)
			{
				bc.Emit_Literal(DynValue.Nil); // the scratch slot of AssignmentStatement
				CompileAssignment(bc, 1, 0);
				return 2;
			}

			// The result goes below the table and the key. It is its own scratch slot: nothing reads it after the store.
			bc.Emit_Swap(0, slots);

			if (slots == 2)
				bc.Emit_Swap(0, 1);

			EmitIndexSet(bc, 0, 0);
			return 1;
		}

		/// <summary>
		/// Pushes the table, and the key unless it is a name or a literal; returns how many values that is. A
		/// multiple assignment evaluates every target this way before its values (Lua 5.2, 3.3.3).
		/// </summary>
		internal int CompileTarget(ByteCode bc)
		{
			CompileSuffixBase(bc, m_BaseExp);

			if (HasConstantKey)
				return 1;

			m_IndexExp.Compile(bc);
			return 2;
		}

		/// <summary>
		/// Stores into the target <see cref="CompileTarget"/> pushed, now <paramref name="depth"/> values below the
		/// top of the stack: copies its table (and key) to the top, then sets as an ordinary assignment does.
		/// </summary>
		internal void CompileAssignmentFromTarget(ByteCode bc, int depth, int stackofs, int tupleidx)
		{
			int slots = HasConstantKey ? 1 : 2;

			// Each copy pushes one value, so the second slot is the same distance down as the first.
			for (int i = 0; i < slots; i++)
				bc.Emit_Copy(depth + slots - 1);

			EmitIndexSet(bc, stackofs, tupleidx);
		}

		void EmitIndexSet(ByteCode bc, int stackofs, int tupleidx)
		{
			if (m_Name != null)
			{
				bc.Emit_IndexSet(stackofs, tupleidx, DynValue.NewString(m_Name), isNameIndex: true);
			}
			else if (m_IndexExp is LiteralExpression)
			{
				LiteralExpression lit = (LiteralExpression)m_IndexExp;
				bc.Emit_IndexSet(stackofs, tupleidx, lit.Value);
			}
			else
			{
				bc.Emit_IndexSet(stackofs, tupleidx, isExpList: (m_IndexExp is ExprListExpression));
			}

			Address = bc.GetJumpPointForLastInstruction();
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
