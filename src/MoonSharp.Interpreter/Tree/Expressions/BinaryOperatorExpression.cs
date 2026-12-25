using System;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.Tree.Expressions
{
	/// <summary>
	///
	/// </summary>
	class BinaryOperatorExpression : Expression
	{
		[Flags]
		internal enum Operator
		{
			NotAnOperator = 0,

			Or = 0x1,
			And = 0x2,
			Less = 0x4,
			Greater = 0x8,
			LessOrEqual = 0x10,

			GreaterOrEqual = 0x20,
			NotEqual = 0x40,
			Equal = 0x80,
			StrConcat = 0x100,
			Add = 0x200,
			Sub = 0x400,
			FloorDiv = 0x800,
			Mul = 0x1000,
			Div = 0x2000,
			Mod = 0x4000,
			Power = 0x8000,

			// Lua 5.5 scripts only
			IDiv = 0x10000,
			BAnd = 0x20000,
			BOr = 0x40000,
			BXor = 0x80000,
			Shl = 0x100000,
			Shr = 0x200000,
		}


		/// <summary>
		/// An operand or an operator of the chain that is being parsed: a + b * c is five of them. They stand in one
		/// buffer of the load (<see cref="ScriptLoadingContext.Chain"/>), those of a chain inside an operand above
		/// those of the chain around it.
		/// </summary>
		internal struct ChainItem
		{
			public Expression Expr;
			public Operator Op;
			public int Line;
		}

		const Operator POWER = Operator.Power;
		const Operator MUL_DIV_MOD = Operator.Mul | Operator.Div | Operator.FloorDiv | Operator.Mod | Operator.IDiv;
		const Operator SHIFTS = Operator.Shl | Operator.Shr;
		const Operator ADD_SUB = Operator.Add | Operator.Sub;
		const Operator STRCAT = Operator.StrConcat;
		const Operator COMPARES = Operator.Less | Operator.Greater | Operator.GreaterOrEqual | Operator.LessOrEqual | Operator.Equal | Operator.NotEqual;
		const Operator LOGIC_AND = Operator.And;
		const Operator LOGIC_OR = Operator.Or;
		const Operator FOLDED = Operator.Add | Operator.Sub | Operator.Mul | Operator.Div | Operator.FloorDiv;


		public static void AddExpressionToChain(ScriptLoadingContext lcontext, Expression exp)
		{
			AddItem(lcontext).Expr = exp;
		}

		/// <summary>Adds the operator and returns it, for the mask of the chain's operators.</summary>
		public static Operator AddOperatorToChain(ScriptLoadingContext lcontext, Token op)
		{
			ref ChainItem item = ref AddItem(lcontext);
			item.Line = op.FromLine;
			return item.Op = ParseBinaryOperator(op);
		}

		static ref ChainItem AddItem(ScriptLoadingContext lcontext)
		{
			if (lcontext.Chain == null)
				lcontext.Chain = new ChainItem[16];
			else if (lcontext.ChainCount == lcontext.Chain.Length)
				Array.Resize(ref lcontext.Chain, lcontext.ChainCount * 2);

			ref ChainItem item = ref lcontext.Chain[lcontext.ChainCount++];
			item = default(ChainItem);
			return ref item;
		}

		public static Expression CreatePowerExpression(Expression op1, Expression op2, int line, ScriptLoadingContext lcontext)
		{
			return new BinaryOperatorExpression(op1, op2, Operator.Power, line, lcontext);
		}


		/// <summary>
		/// Makes the tree of the chain that begins at item <paramref name="first"/> and has the operators of
		/// <paramref name="opfound"/>, and takes its items from the buffer.
		/// </summary>
		public static Expression CommitOperatorChain(ScriptLoadingContext lcontext, int first, Operator opfound)
		{
			if ((opfound & POWER) != 0)
				PrioritizeRightAssociative(lcontext, first, POWER);

			if ((opfound & MUL_DIV_MOD) != 0)
				PrioritizeLeftAssociative(lcontext, first, MUL_DIV_MOD);

			if ((opfound & ADD_SUB) != 0)
				PrioritizeLeftAssociative(lcontext, first, ADD_SUB);

			if ((opfound & STRCAT) != 0)
				PrioritizeRightAssociative(lcontext, first, STRCAT);

			if ((opfound & SHIFTS) != 0)
				PrioritizeLeftAssociative(lcontext, first, SHIFTS);

			if ((opfound & Operator.BAnd) != 0)
				PrioritizeLeftAssociative(lcontext, first, Operator.BAnd);

			if ((opfound & Operator.BXor) != 0)
				PrioritizeLeftAssociative(lcontext, first, Operator.BXor);

			if ((opfound & Operator.BOr) != 0)
				PrioritizeLeftAssociative(lcontext, first, Operator.BOr);

			if ((opfound & COMPARES) != 0)
				PrioritizeLeftAssociative(lcontext, first, COMPARES);

			if ((opfound & LOGIC_AND) != 0)
				PrioritizeLeftAssociative(lcontext, first, LOGIC_AND);

			if ((opfound & LOGIC_OR) != 0)
				PrioritizeLeftAssociative(lcontext, first, LOGIC_OR);

			if (lcontext.ChainCount != first + 1)
				throw new InternalErrorException("Expression reduction didn't work! - 1");

			Expression e = lcontext.Chain[first].Expr;
			lcontext.Chain[first].Expr = null; // the buffer outlives the tree
			lcontext.ChainCount = first;
			return e;
		}

		// Replaces each "a op b" of the chain, from the left, by its expression.
		private static void PrioritizeLeftAssociative(ScriptLoadingContext lcontext, int first, Operator operatorsToFind)
		{
			ChainItem[] chain = lcontext.Chain;
			int count = lcontext.ChainCount, kept = first;

			for (int i = first + 1; i < count; i += 2)
			{
				Operator o = chain[i].Op;

				if ((o & operatorsToFind) != 0)
				{
					chain[kept].Expr = Create(chain[kept].Expr, chain[i + 1].Expr, o, chain[i].Line, lcontext);
				}
				else
				{
					chain[++kept] = chain[i];
					chain[++kept] = chain[i + 1];
				}
			}

			Truncate(lcontext, kept + 1, count);
		}

		// The same from the right: a .. b .. c is a .. (b .. c).
		private static void PrioritizeRightAssociative(ScriptLoadingContext lcontext, int first, Operator operatorsToFind)
		{
			ChainItem[] chain = lcontext.Chain;
			int count = lcontext.ChainCount, kept = count - 1;

			for (int i = count - 2; i > first; i -= 2)
			{
				Operator o = chain[i].Op;

				if ((o & operatorsToFind) != 0)
				{
					chain[kept].Expr = Create(chain[i - 1].Expr, chain[kept].Expr, o, chain[i].Line, lcontext);
				}
				else
				{
					chain[--kept] = chain[i];
					chain[--kept] = chain[i - 1];
				}
			}

			if (kept != first)
				Array.Copy(chain, kept, chain, first, count - kept);

			Truncate(lcontext, first + count - kept, count);
		}

		static void Truncate(ScriptLoadingContext lcontext, int count, int oldCount)
		{
			Array.Clear(lcontext.Chain, count, oldCount - count);
			lcontext.ChainCount = count;
		}


		private static Operator ParseBinaryOperator(Token token)
		{
			switch (token.Type)
			{
				case TokenType.Or:
					return Operator.Or;
				case TokenType.And:
					return Operator.And;
				case TokenType.Op_LessThan:
					return Operator.Less;
				case TokenType.Op_GreaterThan:
					return Operator.Greater;
				case TokenType.Op_LessThanEqual:
					return Operator.LessOrEqual;
				case TokenType.Op_GreaterThanEqual:
					return Operator.GreaterOrEqual;
				case TokenType.Op_NotEqual:
					return Operator.NotEqual;
				case TokenType.Op_Equal:
					return Operator.Equal;
				case TokenType.Op_Concat:
					return Operator.StrConcat;
				case TokenType.Op_Add:
					return Operator.Add;
				case TokenType.Op_MinusOrSub:
					return Operator.Sub;
				case TokenType.Op_Mul:
					return Operator.Mul;
				case TokenType.Op_Div:
					return Operator.Div;
				case TokenType.Op_FloorDiv:
					return Operator.FloorDiv;
				case TokenType.Op_Mod:
					return Operator.Mod;
				case TokenType.Op_Pwr:
					return Operator.Power;
				case TokenType.Op_IDiv:
					return Operator.IDiv;
				case TokenType.Op_BAnd:
					return Operator.BAnd;
				case TokenType.Op_BOr:
					return Operator.BOr;
				case TokenType.Op_BXorOrNot:
					return Operator.BXor;
				case TokenType.Op_Shl:
					return Operator.Shl;
				case TokenType.Op_Shr:
					return Operator.Shr;
				default:
					throw new InternalErrorException("Unexpected binary operator '{0}'", token.Text);
			}
		}




		internal Expression m_Exp1, m_Exp2;
		internal Operator m_Operator;
		internal int m_Line;



		private BinaryOperatorExpression(Expression exp1, Expression exp2, Operator op, int line, ScriptLoadingContext lcontext)
			: base (lcontext)
		{
			m_Exp1 = exp1;
			m_Exp2 = exp2;
			m_Operator = op;
			m_Line = line;

			// Lua joins a chain of '..' in one instruction, which has the line of the last operator.
			var right = exp2 as BinaryOperatorExpression;

			if (op == Operator.StrConcat && right != null && right.m_Operator == Operator.StrConcat)
				m_Line = right.m_Line;
		}

		// The result of + - * / // on two number literals is a literal. These round the same on every runtime
		// (IEEE 754), so a dump gives the results of the source wherever it runs. Not folded: '^', which the
		// runtime's math library computes, '%', whose steps a C++ compiler (IL2CPP) may contract, and a nan,
		// whose sign depends on the processor and shows in string.format.
		private static Expression Create(Expression exp1, Expression exp2, Operator op, int line, ScriptLoadingContext lcontext)
		{
			double a, b;
			long ia, ib;
			bool integer1 = LiteralExpression.IsInteger(exp1, out ia), integer2 = LiteralExpression.IsInteger(exp2, out ib);

			// Two integers of a Lua 5.5 chunk give an integer that wraps, except with '/'. A division by zero is
			// an error for the script to meet when it runs.
			if (integer1 && integer2 && (op & (FOLDED & ~Operator.Div)) != 0)
			{
				if (op != Operator.FloorDiv)
					return new LiteralExpression(lcontext, DynValue.FromInteger(unchecked(op == Operator.Add ? ia + ib : op == Operator.Sub ? ia - ib : ia * ib)));

				if (ib != 0)
					return new LiteralExpression(lcontext, DynValue.FromInteger(Execution.VM.LuaInteger.FloorDivide(ia, ib)));
			}
			else if ((op & FOLDED) != 0 && (integer1 | LiteralExpression.IsNumber(exp1, out a)) && (integer2 | LiteralExpression.IsNumber(exp2, out b)))
			{
				// An integer beside a float is the float nearest to it, as when the script runs.
				double result = Arithmetic(op, integer1 ? ia : a, integer2 ? ib : b);

				if (!double.IsNaN(result))
					return new LiteralExpression(lcontext, DynValue.NewNumber(result).AsReadOnly());
			}

			return new BinaryOperatorExpression(exp1, exp2, op, line, lcontext);
		}

		private static bool ShouldInvertBoolean(Operator op)
		{
			return (op == Operator.NotEqual);
		}

		private static OpCode OperatorToOpCode(Operator op)
		{
			switch (op)
			{
				case Operator.Less:
					return OpCode.Less;
				case Operator.LessOrEqual:
					return OpCode.LessEq;
				case Operator.Equal:
				case Operator.NotEqual:
					return OpCode.Eq;
				case Operator.StrConcat:
					return OpCode.Concat;
				case Operator.Add:
					return OpCode.Add;
				case Operator.Sub:
					return OpCode.Sub;
				case Operator.Mul:
					return OpCode.Mul;
				case Operator.Div:
					return OpCode.Div;
				case Operator.FloorDiv:
					return OpCode.FloorDiv;
				case Operator.Mod:
					return OpCode.Mod;
				case Operator.Power:
					return OpCode.Power;
				case Operator.IDiv:
					return OpCode.IDiv;
				case Operator.BAnd:
					return OpCode.BAnd;
				case Operator.BOr:
					return OpCode.BOr;
				case Operator.BXor:
					return OpCode.BXor;
				case Operator.Shl:
					return OpCode.Shl;
				case Operator.Shr:
					return OpCode.Shr;
				default:
					throw new InternalErrorException("Unsupported operator {0}", op);
			}
		}


		// An operator chain such as 1+1+...+1 or a..b..c parses in a loop into a tree as deep as the chain.
		// Compile and Eval walk such trees with this explicit stack instead of recursing, so a chain of
		// any length needs no native stack.
		internal struct Pending
		{
			public BinaryOperatorExpression Node;
			public bool LeftDone;
			public int Jump;
			public DynValue Left;
		}

		// A stack with more entries than this is not kept for the next expression.
		const int PendingKept = 256;

		public override void Compile(Execution.VM.ByteCode bc)
		{
			LoopTracker stack = bc.LoopTracker;
			int first = stack.PendingCount;
			Expression e = this;

			while (true)
			{
				for (var b = e as BinaryOperatorExpression; b != null; b = e as BinaryOperatorExpression)
				{
					if (stack.Pending == null)
						stack.Pending = new Pending[16];
					else if (stack.PendingCount == stack.Pending.Length)
						Array.Resize(ref stack.Pending, stack.PendingCount * 2);

					stack.Pending[stack.PendingCount++] = new Pending { Node = b };
					e = b.m_Exp1;
				}

				e.Compile(bc);

				while (true)
				{
					if (stack.PendingCount == first)
					{
						if (first == 0 && stack.Pending.Length > PendingKept)
							stack.Pending = null;

						return;
					}

					ref Pending p = ref stack.Pending[stack.PendingCount - 1];
					BinaryOperatorExpression node = p.Node;

					if (!p.LeftDone)
					{
						if (node.m_Operator == Operator.Or || node.m_Operator == Operator.And)
						{
							// and/or give one value: (f() or x) is the first result of f, as in (f()).
							if (node.m_Exp1.IsMultiValue)
								bc.Emit_Scalar();

							p.Jump = bc.Emit_Jump(node.m_Operator == Operator.Or ? OpCode.JtOrPop : OpCode.JfOrPop, -1);
						}

						p.LeftDone = true;
						e = node.m_Exp2;
						break;
					}

					int jump = p.Jump;
					p.Node = null; // the stack outlives the tree
					stack.PendingCount--;
					node.EmitOperator(bc, jump);
				}
			}
		}

		private void EmitOperator(Execution.VM.ByteCode bc, int jump)
		{
			if (m_Operator == Operator.Or || m_Operator == Operator.And)
			{
				// x or f() keeps one result of f too, and nil when f returns none.
				if (m_Exp2.IsMultiValue)
					bc.Emit_Scalar();

				bc.SetNumVal(jump, bc.GetJumpPointForNextInstruction());
				return;
			}

			// Lua 5.2 3.4.3: a > b is b < a and a >= b is b <= a. "not (a <= b)" would differ for NaN and
			// for metamethods (it calls __le(a, b) where Lua calls __lt(b, a)). Errors then name the
			// operands as Lua does: 1 > 'x' is "attempt to compare string with number".
			if (m_Operator == Operator.Greater || m_Operator == Operator.GreaterOrEqual)
			{
				bc.Emit_Swap(0, 1);
				Address = bc.GetJumpPointForNextInstruction();
				bc.SetLuaLine(bc.Emit_Operator(m_Operator == Operator.Greater ? OpCode.Less : OpCode.LessEq), m_Line);
				return;
			}

			OpCode opcode = OperatorToOpCode(m_Operator);

			// The modulo of Lua 5.4 and later differs from that of Lua 5.2 for floats.
			if (opcode == OpCode.Mod && bc.Script.Lua55)
				opcode = OpCode.Mod55;

			Address = bc.GetJumpPointForNextInstruction();
			bc.SetLuaLine(bc.Emit_Operator(opcode), m_Line);

			if (ShouldInvertBoolean(m_Operator))
				bc.Emit_Operator(OpCode.Not);
		}

		public override DynValue Eval(ScriptExecutionContext context)
		{
			var pending = new DataStructs.GrowingArray<Pending>();
			Expression e = this;

			while (true)
			{
				for (var b = e as BinaryOperatorExpression; b != null; b = e as BinaryOperatorExpression)
				{
					pending.Add(new Pending { Node = b });
					e = b.m_Exp1;
				}

				DynValue v = e.Eval(context).ToScalar();

				while (true)
				{
					if (pending.Count == 0)
						return v;

					Pending p = pending.RemoveLast();

					if (!p.LeftDone)
					{
						// or and and return their left operand without evaluating the right one.
						if ((p.Node.m_Operator == Operator.Or && v.CastToBool()) || (p.Node.m_Operator == Operator.And && !v.CastToBool()))
							continue;

						p.LeftDone = true;
						p.Left = v;
						pending.Add(p);
						e = p.Node.m_Exp2;
						break;
					}

					v = p.Node.Apply(p.Left, v, context.GetScript());

					// A chain of '..' copies its text again for every operand.
					context.GetScript().MainProcessor.WorkInCall(1 + (v.Type == DataType.String ? v.String.Length >> 4 : 0));
				}
			}
		}

		private DynValue Apply(DynValue v1, DynValue v2, Script script)
		{
			if (m_Operator == Operator.Or || m_Operator == Operator.And)
			{
				return v2;
			}
			else if ((m_Operator & COMPARES) != 0)
			{
				return DynValue.NewBoolean(EvalComparison(v1, v2, m_Operator));
			}
			else if (m_Operator == Operator.StrConcat)
			{
				string s1 = v1.CastToString(script);
				string s2 = v2.CastToString(script);

				if (s1 == null || s2 == null)
					throw new DynamicExpressionException("Attempt to perform concatenation on non-strings.");

				return DynValue.NewString(s1 + s2);
			}
			else if (script.Lua55)
			{
				LuaValue l, r, result = default(LuaValue);
				bool bitwise = m_Operator >= Operator.BAnd && m_Operator <= Operator.Shr;

				if (!TryGetNumber55(v1, !bitwise, out l) || !TryGetNumber55(v2, !bitwise, out r))
					throw new DynamicExpressionException("Attempt to perform arithmetic on non-numbers.");

				string error = Processor.NumberOperator55(m_Operator == Operator.Mod ? OpCode.Mod55 : OperatorToOpCode(m_Operator), ref l, ref r, ref result);

				if (error != null)
					throw new DynamicExpressionException(error);

				return result.ToDynValue();
			}
			else
			{
				return DynValue.NewNumber(EvalArithmetic(v1, v2));
			}
		}

		// A number, or for arithmetic a string that reads as one: the bitwise operators of Lua 5.5 take no strings.
		internal static bool TryGetNumber55(DynValue v, bool orString, out LuaValue number)
		{
			number = v.ToLuaValue();
			return v.Type == DataType.Number || (orString && v.Type == DataType.String && LuaInteger.TryParseNumber(v.String, out number));
		}

		private double EvalArithmetic(DynValue v1, DynValue v2)
		{
			double? nd1 = v1.CastToNumber();
			double? nd2 = v2.CastToNumber();

			if (nd1 == null || nd2 == null)
				throw new DynamicExpressionException("Attempt to perform arithmetic on non-numbers.");

			return Arithmetic(m_Operator, nd1.Value, nd2.Value);
		}

		private static double Arithmetic(Operator op, double d1, double d2)
		{
			switch (op)
			{
				case Operator.Add:
					return d1 + d2;
				case Operator.Sub:
					return d1 - d2;
				case Operator.Mul:
					return d1 * d2;
				case Operator.Div:
					return d1 / d2;
				case Operator.FloorDiv:
					return Math.Floor(d1 / d2);
				case Operator.Mod:
					return Execution.VM.Processor.Modulo(d1, d2);
				case Operator.Power:
					return Execution.VM.Processor.Power(d1, d2);
				default:
					throw new DynamicExpressionException("Unsupported operator {0}", op);
			}
		}

		private static bool Less(DynValue l, DynValue r, bool orEqual)
		{
			LuaValue a = l.ToLuaValue(), b = r.ToLuaValue();
			return orEqual ? Processor.NumberLessEq(ref a, ref b) : Processor.NumberLess(ref a, ref b);
		}

		private bool EvalComparison(DynValue l, DynValue r, Operator op)
		{
			switch (op)
			{
				case Operator.Less:
					if (l.Type == DataType.Number && r.Type == DataType.Number)
					{
						return Less(l, r, false);
					}
					else if (l.Type == DataType.String && r.Type == DataType.String)
					{
						return (string.CompareOrdinal(l.String, r.String) < 0);
					}
					else
					{
						throw new DynamicExpressionException("Attempt to compare non-numbers, non-strings.");
					}
				case Operator.LessOrEqual:
					if (l.Type == DataType.Number && r.Type == DataType.Number)
					{
						return Less(l, r, true);
					}
					else if (l.Type == DataType.String && r.Type == DataType.String)
					{
						return (string.CompareOrdinal(l.String, r.String) <= 0);
					}
					else
					{
						throw new DynamicExpressionException("Attempt to compare non-numbers, non-strings.");
					}
				case Operator.Equal:
					if (object.ReferenceEquals(r, l))
					{
						return true;
					}
					else if (r.Type != l.Type)
					{
						if ((l.Type == DataType.Nil && r.Type == DataType.Void)
							|| (l.Type == DataType.Void && r.Type == DataType.Nil))
							return true;
						else
							return false;
					}
					else
					{
						return r.Equals(l);
					}
				case Operator.Greater:
					return EvalComparison(r, l, Operator.Less);
				case Operator.GreaterOrEqual:
					return EvalComparison(r, l, Operator.LessOrEqual);
				case Operator.NotEqual:
					return !EvalComparison(l, r, Operator.Equal);
				default:
					throw new DynamicExpressionException("Unsupported operator {0}", op);
			}
		}
	}
}
