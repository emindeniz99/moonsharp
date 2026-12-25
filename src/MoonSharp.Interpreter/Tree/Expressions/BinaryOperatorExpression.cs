using System;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.Tree.Expressions
{
	sealed class BinaryOperatorExpression : Expression
	{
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

		// Sets of operators, a bit for each.
		const int POWER = 1 << (int)Operator.Power;
		const int MUL_DIV_MOD = 1 << (int)Operator.Mul | 1 << (int)Operator.Div | 1 << (int)Operator.FloorDiv | 1 << (int)Operator.Mod;
		const int SHIFTS = 1 << (int)Operator.Shl | 1 << (int)Operator.Shr;
		const int ADD_SUB = 1 << (int)Operator.Add | 1 << (int)Operator.Sub;
		const int STRCAT = 1 << (int)Operator.Concat;
		const int BAND = 1 << (int)Operator.BAnd;
		const int BXOR = 1 << (int)Operator.BXor;
		const int BOR = 1 << (int)Operator.BOr;
		const int COMPARES = 1 << (int)Operator.Less | 1 << (int)Operator.Greater | 1 << (int)Operator.GreaterOrEqual | 1 << (int)Operator.LessOrEqual
			| 1 << (int)Operator.Equal | 1 << (int)Operator.NotEqual;
		const int LOGIC_AND = 1 << (int)Operator.And;
		const int LOGIC_OR = 1 << (int)Operator.Or;
		const int FOLDED = 1 << (int)Operator.Add | 1 << (int)Operator.Sub | 1 << (int)Operator.Mul | 1 << (int)Operator.Div | 1 << (int)Operator.FloorDiv;

		static bool IsIn(Operator op, int operators)
		{
			return (1 << (int)op & operators) != 0;
		}

		internal static bool IsComparison(Operator op)
		{
			return IsIn(op, COMPARES);
		}

		public static void AddExpressionToChain(ScriptLoadingContext lcontext, Expression exp)
		{
			AddItem(lcontext).Expr = exp;
		}

		/// <summary>Adds the operator and returns its bit, for the set of the chain's operators.</summary>
		public static int AddOperatorToChain(ScriptLoadingContext lcontext, Token op)
		{
			ref ChainItem item = ref AddItem(lcontext);
			item.Line = op.FromLine;
			item.Op = ParseBinaryOperator(op);
			return 1 << (int)item.Op;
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

		public static Expression CreatePowerExpression(Expression op1, Expression op2, int line)
		{
			return new BinaryOperatorExpression(op1, op2, Operator.Power, line);
		}

		/// <summary>
		/// Makes the tree of the chain that begins at item <paramref name="first"/> and has the operators of
		/// <paramref name="opfound"/>, and takes its items from the buffer.
		/// </summary>
		public static Expression CommitOperatorChain(ScriptLoadingContext lcontext, int first, int opfound)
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

			if ((opfound & BAND) != 0)
				PrioritizeLeftAssociative(lcontext, first, BAND);

			if ((opfound & BXOR) != 0)
				PrioritizeLeftAssociative(lcontext, first, BXOR);

			if ((opfound & BOR) != 0)
				PrioritizeLeftAssociative(lcontext, first, BOR);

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
		private static void PrioritizeLeftAssociative(ScriptLoadingContext lcontext, int first, int operatorsToFind)
		{
			ChainItem[] chain = lcontext.Chain;
			int count = lcontext.ChainCount, kept = first;

			for (int i = first + 1; i < count; i += 2)
			{
				Operator o = chain[i].Op;

				if (IsIn(o, operatorsToFind))
				{
					chain[kept].Expr = Create(chain[kept].Expr, chain[i + 1].Expr, o, chain[i].Line);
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
		private static void PrioritizeRightAssociative(ScriptLoadingContext lcontext, int first, int operatorsToFind)
		{
			ChainItem[] chain = lcontext.Chain;
			int count = lcontext.ChainCount, kept = count - 1;

			for (int i = count - 2; i > first; i -= 2)
			{
				Operator o = chain[i].Op;

				if (IsIn(o, operatorsToFind))
				{
					chain[kept].Expr = Create(chain[i - 1].Expr, chain[kept].Expr, o, chain[i].Line);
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
					return Operator.Concat;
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

		private BinaryOperatorExpression(Expression exp1, Expression exp2, Operator op, int line)
		{
			m_Exp1 = exp1;
			m_Exp2 = exp2;
			m_Operator = op;
			m_Line = line;

			// Lua joins a chain of '..' in one instruction, which has the line of the last operator.
			var right = exp2 as BinaryOperatorExpression;

			if (op == Operator.Concat && right != null && right.m_Operator == Operator.Concat)
				m_Line = right.m_Line;
		}

		// The result of + - * / // on two number literals is a literal. These round the same on every runtime
		// (IEEE 754), so a dump gives the results of the source wherever it runs. Not folded: '^', which the
		// runtime's math library computes, '%', whose steps a C++ compiler (IL2CPP) may contract, and a nan,
		// whose sign depends on the processor and shows in string.format.
		private static Expression Create(Expression exp1, Expression exp2, Operator op, int line)
		{
			LuaValue l, r, result = default(LuaValue);

			// Two integers of a Lua 5.5 chunk give an integer that wraps, except with '/'. A division by zero is an error for the script to
			// meet when it runs. An integer beside a float is the float nearest to it.
			if (IsIn(op, FOLDED) && LiteralExpression.IsNumeral(exp1, out l) && LiteralExpression.IsNumeral(exp2, out r)
				&& Processor.NumberArithmetic(op, ref l, ref r, ref result) && !(result.Type == DataType.Number && double.IsNaN(result.Number)))
				return new LiteralExpression(result);

			return new BinaryOperatorExpression(exp1, exp2, op, line);
		}

		// An operator chain such as 1+1+...+1 or a..b..c parses in a loop into a tree as deep as the chain.
		// Eval walks such trees with this explicit stack instead of recursing, so a chain of
		// any length needs no native stack.
		struct Pending
		{
			public BinaryOperatorExpression Node;
			public bool LeftDone;
			public DynValue Left;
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
			else if (IsComparison(m_Operator))
			{
				return DynValue.NewBoolean(EvalComparison(v1, v2, m_Operator));
			}
			else if (m_Operator == Operator.Concat)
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

				string error = Processor.NumberOperator55(m_Operator == Operator.Mod ? Operator.Mod55 : m_Operator, ref l, ref r, ref result);

				if (error != null)
					throw new DynamicExpressionException(error);

				return result.ToDynValue();
			}
			else
			{
				return EvalArithmetic(v1, v2);
			}
		}

		// A number, or for arithmetic a string that reads as one: the bitwise operators of Lua 5.5 take no strings.
		internal static bool TryGetNumber55(DynValue v, bool orString, out LuaValue number)
		{
			number = v.ToLuaValue();
			return v.Type == DataType.Number || (orString && v.Type == DataType.String && LuaInteger.TryParseNumber(v.String, out number));
		}

		private DynValue EvalArithmetic(DynValue v1, DynValue v2)
		{
			double? nd1 = v1.CastToNumber();
			double? nd2 = v2.CastToNumber();

			if (nd1 == null || nd2 == null)
				throw new DynamicExpressionException("Attempt to perform arithmetic on non-numbers.");

			LuaValue l = LuaValue.FromNumber(nd1.Value), r = LuaValue.FromNumber(nd2.Value);
			Processor.NumberArithmetic(m_Operator, ref l, ref r, ref l);
			return DynValue.NewNumber(l.Number);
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
