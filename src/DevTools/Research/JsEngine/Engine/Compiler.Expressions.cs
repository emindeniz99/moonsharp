using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using JsEngine.Parsing;

namespace JsEngine
{
	sealed partial class Compiler
	{
		JsError m_Refused; // the first wrong pattern, in the compiler of the whole text

		// ---- conditions ----

		// Jumps when the truth of e is `when`.
		void Condition(Expression e, bool when, Rows<int> jumps)
		{
			int save = m_Next, position = m_Position;
			m_Position = e.Start;
			var b = e as BinaryExpression;

			if (e.Kind == NodeKind.UnaryExpression && ((UnaryExpression)e).Operator == Operator.Not)
			{
				Condition(((UnaryExpression)e).Argument, !when, jumps);
			}
			else if (b != null && (b.Operator == Operator.And || b.Operator == Operator.Or) && !IsLong(b))
			{
				if (b.Operator == Operator.Or == when)
				{
					Condition(b.Left, when, jumps);
					Condition(b.Right, when, jumps);
				}
				else
				{
					var over = new Rows<int>();
					Condition(b.Left, !when, over);
					Condition(b.Right, when, jumps);
					Patch(over, Here);
				}
			}
			else if (b != null && b.Operator >= Operator.Equal && b.Operator <= Operator.GreaterEqual)
			{
				int left = OperandBefore(b.Left, b.Right), right = Operand(b.Right);

				switch (b.Operator)
				{
					case Operator.Less: jumps.Add(Emit(when ? Op.LtJt : Op.LtJf, left, right, 0)); break;
					case Operator.LessEqual: jumps.Add(Emit(when ? Op.LeJt : Op.LeJf, left, right, 0)); break;
					case Operator.Greater: jumps.Add(Emit(when ? Op.LtJt : Op.LtJf, right, left, 0, 2)); break;
					case Operator.GreaterEqual: jumps.Add(Emit(when ? Op.LeJt : Op.LeJf, right, left, 0, 2)); break;
					case Operator.StrictEqual: jumps.Add(Emit(when ? Op.EqJt : Op.EqJf, left, right, 0)); break;
					case Operator.StrictNotEqual: jumps.Add(Emit(when ? Op.EqJf : Op.EqJt, left, right, 0)); break;
					case Operator.Equal: jumps.Add(Emit(when ? Op.LooseJt : Op.LooseJf, left, right, 0)); break;
					default: jumps.Add(Emit(when ? Op.LooseJf : Op.LooseJt, left, right, 0)); break;
				}
			}
			else
			{
				jumps.Add(Emit(when ? Op.JmpT : Op.JmpF, Expr(e, -1), 0, 0));
			}

			m_Position = position;
			m_Next = save;
		}

		// A text can be written to end the stack of C#, which ends the program. So these looks into an expression stop at a depth, what grows to the left is compiled in a
		// loop, and everything else has a limit. The parser has one of its own for what stands in brackets.
		const int DeepLook = 100, MaxDepth = 400;
		int m_Depth;

		void Enter()
		{
			if (++m_Depth > MaxDepth || (m_Depth & 15) == 0 && !RuntimeHelpers.TryEnsureSufficientExecutionStack())
				throw Refused("The code is nested too deep");

			if ((++m_Runtime.Compiled & 1023) == 0 && !m_Runtime.CompilesOn())
				throw Refused("The script is too long for the limits");
		}

		// ---- what an expression does with a variable that no other function sees ----

		// Whether e reads or assigns it, or only with assigns: whether it assigns it. Says yes when it does not know.
		static bool Uses(Node e, Variable v, bool assigns, int depth = 0)
		{
			if (e == null)
				return false;

			if (depth > DeepLook)
				return true;

			switch (e.Kind)
			{
				case NodeKind.Identifier:
					return !assigns && ((Identifier)e).Variable == v;
				case NodeKind.NumericLiteral:
				case NodeKind.BigIntLiteral:
				case NodeKind.StringLiteral:
				case NodeKind.BooleanLiteral:
				case NodeKind.NullLiteral:
				case NodeKind.RegExpLiteral:
				case NodeKind.ThisExpression:
				case NodeKind.Super:
				case NodeKind.PrivateIdentifier:
				case NodeKind.FunctionExpression: // the variable would be in a cell
				case NodeKind.ArrowFunctionExpression:
				case NodeKind.MetaProperty:
					return false;
				case NodeKind.UnaryExpression:
					return Uses(((UnaryExpression)e).Argument, v, assigns, depth + 1);
				case NodeKind.UpdateExpression:
					{
						Expression target = ((UnaryExpression)e).Argument;
						return target.Kind == NodeKind.Identifier ? ((Identifier)target).Variable == v : Uses(target, v, assigns, depth + 1);
					}
				case NodeKind.BinaryExpression:
				case NodeKind.LogicalExpression:
					return Uses(((BinaryExpression)e).Left, v, assigns, depth + 1) || Uses(((BinaryExpression)e).Right, v, assigns, depth + 1);
				case NodeKind.AssignmentExpression:
					{
						var a = (AssignmentExpression)e;
						return a.Left.Kind == NodeKind.Identifier && ((Identifier)a.Left).Variable == v || Uses(a.Left, v, assigns, depth + 1) || Uses(a.Right, v, assigns, depth + 1);
					}
				case NodeKind.ConditionalExpression:
					{
						var c = (ConditionalExpression)e;
						return Uses(c.Test, v, assigns, depth + 1) || Uses(c.Consequent, v, assigns, depth + 1) || Uses(c.Alternate, v, assigns, depth + 1);
					}
				case NodeKind.MemberExpression:
					return Uses(((MemberExpression)e).Object, v, assigns, depth + 1) || Uses(((MemberExpression)e).Property, v, assigns, depth + 1);
				case NodeKind.ChainExpression:
					return Uses(((ChainExpression)e).Expression, v, assigns, depth + 1);
				case NodeKind.SpreadElement:
					return Uses(((SpreadElement)e).Argument, v, assigns, depth + 1);
				case NodeKind.CallExpression:
				case NodeKind.NewExpression:
					return Uses(((CallExpression)e).Callee, v, assigns, depth + 1) || Uses(((CallExpression)e).Arguments, v, assigns, depth + 1);
				case NodeKind.ArrayExpression:
					return Uses(((ArrayExpression)e).Elements, v, assigns, depth + 1);
				case NodeKind.SequenceExpression:
					return Uses(((SequenceExpression)e).Expressions, v, assigns, depth + 1);
				case NodeKind.TemplateLiteral:
					return Uses(((TemplateLiteral)e).Expressions, v, assigns, depth + 1);
				case NodeKind.ObjectExpression:
					return Uses(((ObjectExpression)e).Properties, v, assigns, depth + 1);
				case NodeKind.Property:
					return ((Property)e).Computed && Uses(((Property)e).Key, v, assigns, depth + 1) || Uses(((Property)e).Value, v, assigns, depth + 1);
				default:
					return true;
			}
		}

		static bool Uses(Node[] nodes, Variable v, bool assigns, int depth)
		{
			foreach (Node n in nodes)
				if (Uses(n, v, assigns, depth + 1))
					return true;

			return false;
		}

		// The variable whose register it is. The value of c = (n = 1) can be in the register of n.
		Variable VariableIn(int register)
		{
			if (register == 0)
				return null;

			if (m_Held.Count > 0 && register >= m_FirstHeld && register < m_FirstHeld + m_Held.Count)
				return m_Held[register - m_FirstHeld];

			for (int k = m_InRegisters.Count - 1; k >= 0; k--)
				if (m_InRegisters[k].Slot == register)
					return m_InRegisters[k];

			return null;
		}

		// ---- operands ----

		// A register or a constant.
		int Operand(Expression e)
		{
			Value v;
			return IsConstant(e, out v) ? ~Constant(v) : Expr(e, -1);
		}

		// An operand that is read after `then` has run: i + (i = 5) wants the old i.
		int OperandBefore(Expression e, Node then)
		{
			int r = Operand(e);
			Variable v = r >= 0 ? VariableIn(r) : null;

			// With m_Next beyond the scope of a variable its register can have become a temporary: a copy too many then, and no harm.
			return v != null && v.Assigned && Uses(then, v, true) ? Move(Temporary(), r) : r;
		}

		// Whether a call of something can change a variable that this function only reads.
		bool MayChange(Identifier id)
		{
			Variable v = Of(id);
			return v == null || id.Dynamic || InCell(v) || !IsOwn(v) && !ByValue(v);
		}

		int RegisterBefore(Expression e, Node then)
		{
			int r = OperandBefore(e, then);
			return r < 0 ? Load(Temporary(), r) : r;
		}

		int Register(Expression e) { return Expr(e, -1); }

		// For what it does, not for its value.
		void Effect(Expression e)
		{
			if (e.Kind == NodeKind.UpdateExpression)
			{
				int position = m_Position;
				m_Position = e.Start;
				Update((UnaryExpression)e, -1, true);
				m_Position = position;
			}
			else if (e.Kind == NodeKind.AssignmentExpression)
			{
				int next = m_Next, position = m_Position;
				Enter();
				Assignment((AssignmentExpression)e, Unused);
				m_Depth--;
				m_Next = next;
				m_Position = position;
			}
			else
				Expr(e, -1);
		}

		// As the register for the value of an assignment: nobody wants it.
		const int Unused = -2;

		// With the name that a function or class without one gets from what it is assigned to. As Operand when to is -1.
		int Named(Expression e, string name, int to)
		{
			if (IsNameless(e))
				m_NameHint = name;

			return to < 0 ? Operand(e) : Expr(e, to);
		}

		static bool IsNameless(Node e)
		{
			return e != null && (e.Kind == NodeKind.ArrowFunctionExpression || e.Kind == NodeKind.FunctionExpression && ((FunctionNode)e).Id == null || e.Kind == NodeKind.ClassExpression && ((ClassNode)e).Id == null);
		}

		string TakeName(Identifier id)
		{
			string name = id != null ? id.Name : m_NameHint ?? "";
			m_NameHint = null;
			return name;
		}

		// ---- expressions ----

		// The value of e in the register `to`, or with -1 in any: that of a variable, or a new one.
		int Expr(Expression e, int to)
		{
			int position = m_Position;
			m_Position = e.Start;
			Enter();
			to = ExprAt(e, to);
			m_Depth--;
			m_Position = position;
			return to;
		}

		int ExprAt(Expression e, int to)
		{
			Value k;

			if (IsConstant(e, out k))
				return Load(to < 0 ? Temporary() : to, ~Constant(k));

			if (e.Kind == NodeKind.Identifier)
				return Read((Identifier)e, to);

			if (e.Kind == NodeKind.ThisExpression)
				return This(to);

			if (e.Kind == NodeKind.AssignmentExpression)
			{
				int next = m_Next, r = Assignment((AssignmentExpression)e, to);
				m_Next = r < next ? next : r + 1;
				return r;
			}

			bool isNew = to < 0;

			if (isNew)
				to = Temporary();

			int save = m_Next;

			switch (e.Kind)
			{
				case NodeKind.UpdateExpression:
					Update((UnaryExpression)e, to, false);
					break;
				case NodeKind.LogicalExpression:
					{
						var chain = new List<BinaryExpression>();
						Expression first = e;

						for (; first.Kind == NodeKind.LogicalExpression; first = ((BinaryExpression)first).Left)
							chain.Add((BinaryExpression)first);

						int left = Expr(first, first.Kind == NodeKind.Identifier ? -1 : to);

						for (int x = chain.Count - 1; x >= 0; x--)
						{
							int over = Emit(Op.OrJmp, to, left, 0, ShortCut(chain[x].Operator));
							m_Next = save;
							Expr(chain[x].Right, to);
							Patch(over, Here);
							left = to;
						}
					}
					break;
				case NodeKind.BinaryExpression:
					Binary((BinaryExpression)e, to, isNew && IsWithoutCalls(e, 0));
					break;
				case NodeKind.UnaryExpression:
					Unary((UnaryExpression)e, to);
					break;
				case NodeKind.ConditionalExpression:
					{
						var c = (ConditionalExpression)e;
						var no = new Rows<int>();
						Condition(c.Test, false, no);
						Expr(c.Consequent, to);
						int over = Emit(Op.Jmp, 0, 0, 0);
						Patch(no, Here);
						m_Next = save;
						Expr(c.Alternate, to);
						Patch(over, Here);
					}
					break;
				case NodeKind.SequenceExpression:
					{
						Expression[] all = ((SequenceExpression)e).Expressions;

						for (int x = 0; x < all.Length - 1; x++)
						{
							Effect(all[x]);
							m_Next = save;
						}

						Expr(all[all.Length - 1], to);
					}
					break;
				case NodeKind.ChainExpression:
					{
						Rows<int> outer = m_Chain;
						m_Chain = new Rows<int>();
						Expr(((ChainExpression)e).Expression, to);
						int over = Emit(Op.Jmp, 0, 0, 0);
						Patch(m_Chain, Here);
						Emit(Op.LoadK, to, Constant(Value.Undefined), 0);
						Patch(over, Here);
						m_Chain = outer;
					}
					break;
				case NodeKind.MemberExpression:
					{
						if (m_ArgumentsStay && ReadArgument((MemberExpression)e, to))
							break;

						Reference r = MakeReference((MemberExpression)e, null);
						int from = Here - 1;
						GetMember(r, to);

						if (((MemberExpression)e).Object.Kind == NodeKind.MemberExpression)
						{
							MarkPassing(from, r.Object, 1);
							Fuse(r.Object);
						}
					}
					break;
				case NodeKind.CallExpression:
					Call(((CallExpression)e).Callee, ((CallExpression)e).Arguments, ((CallExpression)e).Optional, to, null, ((CallExpression)e).Eval);
					break;
				case NodeKind.NewExpression:
					{
						LeaveRoom();
						int f = Temporary(2);

						if (m_Reload != null && m_Parent == null)
							m_Reload.News.Add(e.Start);

						Expr(((CallExpression)e).Callee, f);
						Emit(Op.New, f, to, 0, Arguments(((CallExpression)e).Arguments));
					}
					break;
				case NodeKind.FunctionExpression:
				case NodeKind.ArrowFunctionExpression:
					Emit(Op.Closure, to, Function((FunctionNode)e, TakeName(((FunctionNode)e).Id)), 0);
					break;
				case NodeKind.ClassExpression:
					Class((ClassNode)e, TakeName(((ClassNode)e).Id), to);
					break;
				case NodeKind.ArrayExpression:
					if (!Data(e, to))
						Array(((ArrayExpression)e).Elements, to);

					break;
				case NodeKind.ObjectExpression:
					if (!Data(e, to))
						Object((ObjectExpression)e, to);

					break;
				case NodeKind.TemplateLiteral:
					{
						var t = (TemplateLiteral)e;
						var parts = new List<Expression>();

						for (int x = 0; x < t.Cooked.Length; x++)
						{
							// The first part stays although it is empty: `${1}${2}` is a text.
							if (x == 0 || t.Cooked[x].Length > 0)
								parts.Add(new StringLiteral { Value = t.Cooked[x], Start = e.Start });

							if (x < t.Expressions.Length)
								parts.Add(t.Expressions[x]);
						}

						Join(parts, to, true);
					}
					break;
				case NodeKind.RegExpLiteral:
					Emit(Op.RegExp, to, Constant(Value.Of(Tag.Literal, PatternOf((RegExpLiteral)e))), 0);
					break;
				case NodeKind.YieldExpression:
					Yield((YieldExpression)e, to);
					break;
				case NodeKind.AwaitExpression:
					if (!m_IsAsync)
						throw NotYet("await outside of a function");

					Emit(Op.Await, to, Register(((YieldExpression)e).Argument), 0);
					break;
				case NodeKind.TaggedTemplateExpression:
					{
						var t = (TaggedTemplateExpression)e;
						Call(t.Tag, t.Quasi.Expressions, false, to, t.Quasi);
					}
					break;
				case NodeKind.ImportExpression:
					{
						var i = (ImportExpression)e;
						int specifier = Temporary(2);
						Expr(i.Source, specifier);

						if (i.Options != null)
							Expr(i.Options, specifier + 1);
						else
							Emit(Op.LoadK, specifier + 1, Constant(Value.Undefined), 0);

						Emit(Op.Import, to, specifier, ~Constant(Value.Of(m_File ?? "")));
					}
					break;
				case NodeKind.MetaProperty:
					if (((MetaProperty)e).Property != "target")
					{
						ReadVariable(s_Meta, to);
						break;
					}

					if (m_InField)
					{
						Emit(Op.LoadK, to, Constant(Value.Undefined), 0);
						break;
					}

					if (m_Kind == FunctionKind.Arrow)
					{
						Emit(Op.GetUp, to, CaptureOf(s_NewTarget), 0);
						break;
					}

					Emit(Op.GetNewTarget, to, 0, 0);
					break;
				default:
					throw NotYet("an expression of the kind " + e.Kind);
			}

			m_Next = save;
			return to;
		}

		// For OrJmp: when the left side is the value.
		static int ShortCut(Operator o) { return o == Operator.Or ? 1 : o == Operator.And ? 0 : 2; }

		void Delete(Expression target, int to)
		{
			if (target.Kind == NodeKind.Identifier && ((Identifier)target).Dynamic)
			{
				DeleteDynamic((Identifier)target, to);
				return;
			}

			if (target.Kind == NodeKind.Identifier && Of((Identifier)target) == null && (((Identifier)target).Name != "arguments" || !HasArguments()))
			{
				// A property of the global object.
				int global = Temporary();
				Emit(Op.LoadK, global, Constant(Value.Of(m_Runtime.Global)), 0);
				Emit(Op.Delete, to, global, ~Constant(Value.Of(((Identifier)target).Name)));
				return;
			}

			if (target.Kind == NodeKind.Identifier)
			{
				Emit(Op.LoadK, to, Constant(Value.Of(false)), 0);
				return;
			}

			if (target.Kind != NodeKind.MemberExpression)
			{
				Effect(target);
				Emit(Op.LoadK, to, Constant(Value.Of(true)), 0);
				return;
			}

			Reference r = MakeReference((MemberExpression)target, null);

			if (r.IsSuper)
			{
				Emit(Op.Fail, Constant(Value.Of("Unsupported reference to 'super'")), 0, 0, 1);
				return;
			}

			Emit(Op.Delete, to, r.Object, r.Name != null ? ~Constant(Value.Of(r.Name.Text)) : r.Key);
		}

		void Unary(UnaryExpression u, int to)
		{
			switch (u.Operator)
			{
				case Operator.TypeOf:
					Emit(Op.TypeOf, to, u.Argument.Kind == NodeKind.Identifier ? Read((Identifier)u.Argument, -1, true) : Register(u.Argument), 0);
					break;
				case Operator.Void:
					Effect(u.Argument);
					Emit(Op.LoadK, to, Constant(Value.Undefined), 0);
					break;
				case Operator.Delete:
					{
						var chain = u.Argument as ChainExpression;

						if (chain == null)
						{
							Delete(u.Argument, to);
							break;
						}

						// delete a?.b is true when there is no a.
						Rows<int> outer = m_Chain;
						m_Chain = new Rows<int>();
						Delete(chain.Expression, to);
						int over = Emit(Op.Jmp, 0, 0, 0);
						Patch(m_Chain, Here);
						Emit(Op.LoadK, to, Constant(Value.Of(true)), 0);
						Patch(over, Here);
						m_Chain = outer;
					}
					break;
				case Operator.BitNot:
					{
						// x ^ -1, but for a big integer that would mix two kinds: the text beside this -1 says that it is none of the script.
						Value ones = Value.Of(-1);
						ones.Object = "~";
						Emit(Op.Bits, to, Register(u.Argument), ~Constant(ones), 2);
					}
					break;
				default:
					Emit(u.Operator == Operator.Not ? Op.Not : u.Operator == Operator.Minus ? Op.Neg : Op.ToNumber, to, Register(u.Argument), 0);
					break;
			}
		}

		// ---- operators ----

		// Whether an expression has more operators on its left side than the stack should pay for.
		static bool IsLong(Expression e)
		{
			for (int k = 0; k < DeepLook; k++)
			{
				var b = e as BinaryExpression;

				if (b == null)
					return false;

				e = b.Left;
			}

			return true;
		}

		static bool IsText(Expression e, int depth = 0)
		{
			if (e.Kind == NodeKind.StringLiteral || e.Kind == NodeKind.TemplateLiteral)
				return true;

			var b = e as BinaryExpression;
			return b != null && b.Operator == Operator.Add && depth <= DeepLook && (IsText(b.Right, depth + 1) || IsText(b.Left, depth + 1));
		}

		// Whether an expression neither calls nor changes anything, nor sees a change.
		bool IsQuiet(Expression e, int depth = 0)
		{
			switch (e.Kind)
			{
				case NodeKind.StringLiteral:
				case NodeKind.NumericLiteral:
				case NodeKind.BigIntLiteral:
				case NodeKind.BooleanLiteral:
				case NodeKind.NullLiteral:
				case NodeKind.ThisExpression:
					return true;
				case NodeKind.Identifier:
					{
						Variable v = Of((Identifier)e);
						return v != null && !((Identifier)e).Dynamic && !InCell(v) && IsOwn(v);
					}
				case NodeKind.BinaryExpression:
					{
						var b = (BinaryExpression)e;
						return depth < 6 && IsSimple(b.Left) && IsSimple(b.Right) && IsQuiet(b.Left, depth + 1) && IsQuiet(b.Right, depth + 1);
					}
				default:
					return false;
			}
		}

		// Texts and other values as one text. asText: as in a template, where an object is asked for its text and not for its value.
		void Join(List<Expression> parts, int to, bool asText)
		{
			int first = m_Next, count = 0, active = parts.Count - 1;

			while (active > 0 && IsQuiet(parts[active]))
				active--;

			for (int k = 0; k < parts.Count; k++)
			{
				Expr(parts[k], Temporary());

				// `${list} ${list.sort()}`: an object is asked for its text before the next part runs, and the first two of a sum after both are there.
				if (k < active && (asText || k > 0))
				{
					if (!asText && k == 1 && !IsSimple(parts[0]))
						Emit(Op.ToOperand, m_Next - 2, 0, 0);

					if (!IsSimple(parts[k]))
						Emit(Op.ToOperand, m_Next - 1, asText ? 1 : 0, 0);
				}

				if (++count == 60)
				{
					Emit(Op.Concat, first, first, count, asText ? 1 : 0);
					m_Next = first + 1;
					count = 1;
				}
			}

			if (count == 1)
				Emit(Op.Concat, to, first, Load(Temporary(), ~Constant(Value.Of(""))) - first + 1, asText ? 1 : 0);
			else
				Emit(Op.Concat, to, first, count, asText ? 1 : 0);
		}

		// No object, whatever happens.
		static bool IsSimple(Expression e)
		{
			switch (e.Kind)
			{
				case NodeKind.NumericLiteral: case NodeKind.StringLiteral: case NodeKind.BooleanLiteral: case NodeKind.NullLiteral: case NodeKind.BigIntLiteral: case NodeKind.TemplateLiteral: case NodeKind.UpdateExpression:
				case NodeKind.UnaryExpression: case NodeKind.BinaryExpression:
					return true;
				default:
					return false;
			}
		}

		static int Bits(Operator o)
		{
			switch (o)
			{
				case Operator.BitAnd: return 0;
				case Operator.BitOr: return 1;
				case Operator.BitXor: return 2;
				case Operator.ShiftLeft: return 3;
				case Operator.ShiftRight: return 4;
				case Operator.ShiftRightUnsigned: return 5;
				default: return -1;
			}
		}

		// Names, numbers, what objects have, and sums of these. A call has registers of its own, with references where others have numbers.
		static bool IsWithoutCalls(Node e, int depth)
		{
			switch (e.Kind)
			{
				case NodeKind.Identifier:
				case NodeKind.NumericLiteral:
				case NodeKind.StringLiteral:
				case NodeKind.ThisExpression:
					return true;
				case NodeKind.MemberExpression:
					return depth < 6 && IsWithoutCalls(((MemberExpression)e).Object, depth + 1) && (!((MemberExpression)e).Computed || IsWithoutCalls(((MemberExpression)e).Property, depth + 1));
				case NodeKind.BinaryExpression:
					return depth < 6 && IsWithoutCalls(((BinaryExpression)e).Left, depth + 1) && IsWithoutCalls(((BinaryExpression)e).Right, depth + 1);
				default:
					return false;
			}
		}

		// isNew: to is a register for this value only. Then the left operand can be in it too: what comes after a number there is a number, and a store of a number
		// over an object, which costs a write barrier, is a rare thing.
		void Binary(BinaryExpression b, int to, bool isNew)
		{
			m_Position = After(b.Left);
			Operator o = b.Operator;

			if (o == Operator.Add && IsText(b))
			{
				// ((a + "x") + b) + c is one text from the first text on: the left spine, as long as one of its first two is a text.
				var parts = new List<Expression>();
				Expression n = b;

				while (true)
				{
					var x = n as BinaryExpression;

					if (x == null || x.Operator != Operator.Add || !IsText(x.Right) && !IsText(x.Left))
						break;

					parts.Add(x.Right);
					n = x.Left;
				}

				parts.Add(n);
				parts.Reverse();
				Join(parts, to, false);
				return;
			}

			if (o == Operator.In)
			{
				int key = b.Left.Kind == NodeKind.PrivateIdentifier ? ~Constant(Value.Of(Tag.Symbol, Private(b.Left))) : OperandBefore(b.Left, b.Right);
				Emit(Op.In, to, key, Register(b.Right));
				return;
			}

			if (o == Operator.InstanceOf)
			{
				int l = RegisterBefore(b.Left, b.Right);
				Emit(Op.InstanceOf, to, l, Register(b.Right));
				return;
			}

			if (o >= Operator.Equal && o <= Operator.GreaterEqual)
			{
				if (isNew)
					m_Next = to;

				int l = OperandBefore(b.Left, b.Right), r = Operand(b.Right);

				switch (o)
				{
					case Operator.Less: Emit(Op.CmpLt, to, l, r); return;
					case Operator.LessEqual: Emit(Op.CmpLe, to, l, r); return;
					case Operator.Greater: Emit(Op.CmpLt, to, r, l, 2); return;
					case Operator.GreaterEqual: Emit(Op.CmpLe, to, r, l, 2); return;
					case Operator.StrictEqual: Emit(Op.CmpEq, to, l, r); return;
					case Operator.StrictNotEqual: Emit(Op.CmpEq, to, l, r, 1); return;
				}

				int jump = Emit(Op.LooseJt, l, r, 0);
				Emit(Op.LoadK, to, Constant(Value.Of(o == Operator.NotEqual)), 0);
				int over = Emit(Op.Jmp, 0, 0, 0);
				Patch(jump, Here);
				Emit(Op.LoadK, to, Constant(Value.Of(o == Operator.Equal)), 0);
				Patch(over, Here);
				return;
			}

			if (IsLong(b))
			{
				LongChain(b, to);
				return;
			}

			if (isNew)
				m_Next = to;

			Compute(o, to, Bits(o) >= 0 ? OperandBefore(b.Left, b.Right) : RegisterBefore(b.Left, b.Right), b.Right);
		}

		static bool IsArithmetic(Operator o) { return o != Operator.In && o != Operator.InstanceOf && !(o >= Operator.Equal && o <= Operator.GreaterEqual); }

		// a + b * c - d ..: the same as Binary does, without a call for each link. The value so far stays in one register.
		void LongChain(BinaryExpression b, int to)
		{
			var chain = new List<BinaryExpression>();
			Expression first = b;

			for (BinaryExpression x; (x = first as BinaryExpression) != null && x.Kind == NodeKind.BinaryExpression && IsArithmetic(x.Operator); first = x.Left)
				chain.Add(x);

			int sum = Expr(first, Temporary()), save = m_Next;

			for (int k = chain.Count - 1; k >= 0; k--)
			{
				m_Position = After(chain[k].Left);
				Compute(chain[k].Operator, k == 0 ? to : sum, sum, chain[k].Right);
				m_Next = save;
			}
		}

		// R(to) = left op value; left is a register, or for a bit operator a constant too.
		void Compute(Operator o, int to, int left, Expression value)
		{
			int right = Operand(value), bits = Bits(o);

			if (bits >= 0)
			{
				Value by = right < 0 ? m_K.Items[~right] : default(Value);

				// (No cast to 16 bits: what a larger double becomes is each processor's own, and on ARM64 0xFFFFF was 0xFFFF then.)
				if (left >= 0 && right < 0 && by.IsNumber && by.Number >= (bits == 0 ? 0 : short.MinValue) && by.Number <= (bits == 0 ? ushort.MaxValue : short.MaxValue) && (int)by.Number == by.Number)
				{
					Emit(Op.BitsK, to, left, (short)(int)by.Number, bits);
					return;
				}

				Emit(Op.Bits, to, left, right, bits);
				return;
			}

			if (o != Operator.Exponent && right < 0 && m_K.Items[~right].IsNumber)
			{
				Emit((Op)((int)Op.AddRK + (o - Operator.Add)), to, left, ~right);
				return;
			}

			if (right < 0)
				right = Load(Temporary(), right);

			Emit(o == Operator.Exponent ? Op.Power : (Op)((int)Op.AddRR + (o - Operator.Add)), to, left, right);
		}

		// ---- members ----

		struct Reference
		{
			public int Object; // the register
			public Name Name;  // or else
			public int Key;    // a register or a constant
			public bool IsSuper, IsMade;
		}

		string KeyText(Expression key)
		{
			switch (key.Kind)
			{
				case NodeKind.Identifier: return ((Identifier)key).Name;
				case NodeKind.StringLiteral: return ((StringLiteral)key).Value;
				case NodeKind.NumericLiteral: return Numerals.ToText(((NumericLiteral)key).Value);
				case NodeKind.BigIntLiteral: return m_Runtime.TextOf(BigIntOf((BigIntLiteral)key));
				case NodeKind.PrivateIdentifier: return "#" + ((PrivateIdentifier)key).Name;
				default: throw NotYet("a key of the kind " + key.Kind);
			}
		}

		// Where the token after a node begins, parentheses around the node passed over: an operator, or the "(" of a call. Errors stand there, as in V8.
		int After(Node n)
		{
			int k = n.End;

			for (; k < m_Source.Length; k++)
			{
				char c = m_Source[k];

				if (c == '/' && k + 1 < m_Source.Length && (m_Source[k + 1] == '/' || m_Source[k + 1] == '*'))
				{
					int end = m_Source[k + 1] == '/' ? m_Source.IndexOf('\n', k) : m_Source.IndexOf("*/", k + 2, StringComparison.Ordinal) + 1;

					if (end <= k)
						break;

					k = end;
				}
				else if (c != ')' && c != ' ' && c != '\t' && c != '\n' && c != '\r')
					break;
			}

			return k;
		}

		// Evaluates the object and the key. then: what runs before they are used.
		Reference MakeReference(MemberExpression m, Node then, int objectTo = -1, bool twice = false)
		{
			var r = new Reference { IsSuper = m.Object.Kind == NodeKind.Super, IsMade = true };
			// The key can change the variable of the object, and `then` that of both.
			bool isLiteral = m.Computed && (m.Property.Kind == NodeKind.StringLiteral || m.Property.Kind == NodeKind.NumericLiteral);
			Node after = !m.Computed || isLiteral && then != null ? then : then != null ? new SequenceExpression { Expressions = new[] { m.Property, then as Expression } } : (Node)m.Property;

			if (r.IsSuper)
				r.Object = This(objectTo);
			else if (objectTo >= 0)
				r.Object = Expr(m.Object, objectTo);
			else
				r.Object = after != null ? RegisterBefore(m.Object, after) : Register(m.Object);

			if (m.Optional)
				m_Chain.Add(Emit(Op.JmpNullish, r.Object, 0, 0));

			if (!m.Computed)
				r.Name = m.Property != null ? Private(m.Property) : m_Runtime.NameOf(m.Name, true);
			else if (m.Property.Kind == NodeKind.StringLiteral && Runtime.IndexOf(((StringLiteral)m.Property).Value) < 0 && !m_Runtime.IsNumeral(((StringLiteral)m.Property).Value))
				r.Name = m_Runtime.NameOf(((StringLiteral)m.Property).Value, true);
			else
			{
				r.Key = then != null ? OperandBefore(m.Property, then) : Operand(m.Property);

				// For x[k] += 1, which uses the key two times.
				if (twice && r.Key >= 0)
				{
					if (VariableIn(r.Key) != null)
						r.Key = Move(Temporary(), r.Key);

					Emit(Op.ToKey, r.Key, r.Object, 0, r.IsSuper ? 0 : 1);
				}
			}

			// An error in what follows is one of this name.
			m_Position = m.Computed ? After(m.Object) : m.Property != null ? m.Property.Start : m.NameStart;

			return r;
		}

		// `a.b.c` and `const { x, y } = a.b`: if the instruction at `at` reads a property into this register, and all that comes after it are count more that read one out of it,
		// nobody else ever sees the value. For Runtime.StructFor.
		void MarkPassing(int at, int register, int count)
		{
			if (at < 0 || at + count != Here - 1 || m_Code.Items[at].Op != Op.GetField || m_Code.Items[at].A != register || m_Code.Items[at].N != 0 || VariableIn(register) != null)
				return;

			for (int k = at + 1; k <= at + count; k++)
				if (m_Code.Items[k].Op != Op.GetField || m_Code.Items[k].B != register || m_Code.Items[k].A == register && k < at + count)
					return;

			m_Code.Items[at].N = 2;
		}

		static bool IsRead(Op op) { return op == Op.GetField || op == Op.GetElem || op == Op.GetLength; }

		// `list[i].pos.x`: the read before the last one put a value into this register that nobody else reads. See Op.Through.
		void Fuse(int register)
		{
			int at = Here - 2;

			if (at < 0 || !IsRead(m_Code.Items[at].Op) || !IsRead(m_Code.Items[at + 1].Op) || m_Code.Items[at].A != register || m_Code.Items[at + 1].B != register
				|| m_Code.Items[at + 1].Op == Op.GetElem && m_Code.Items[at + 1].C == register)
				return;

			// Of arguments[i].x the usual read jumps behind the first.
			if (at > 0 && m_Code.Items[at - 1].Op == Op.MakeArguments)
				return;

			// One Through for all reads of a.b.c.d.
			for (int k = at - 1; k >= 0 && k > at - 100; k--)
				if (m_Code.Items[k].Op == Op.Through)
				{
					if (m_Code.Items[k].N != at - k)
						break;

					m_Code.Items[k].N++;
					return;
				}
				else if (!IsRead(m_Code.Items[k].Op))
					break;

			// Nothing jumps behind the first of the two.
			Instr first = m_Code.Items[at], second = m_Code.Items[at + 1];
			int position = m_Positions.Items[at], next = m_Positions.Items[at + 1];
			m_Code.Items[at] = new Instr { Op = Op.Through, N = 2 };
			m_Code.Items[at + 1] = first;
			m_Positions.Items[at + 1] = position;
			m_Code.Add(second);
			m_Positions.Add(next);
		}

		void GetMember(Reference r, int to)
		{
			if (r.IsSuper)
				Emit(Op.GetSuper, to, r.Object, r.Name != null ? ~Constant(Value.Of(r.Name.Text)) : r.Key);
			else if (r.Name != null)
				Emit(r.Name.Text == "length" ? Op.GetLength : Op.GetField, to, r.Object, Cache(r.Name));
			else
				Emit(Op.GetElem, to, r.Object, r.Key);
		}

		void SetMember(Reference r, int value)
		{
			if (r.IsSuper)
				Emit(Op.SetSuper, r.Object, r.Name != null ? ~Constant(Value.Of(r.Name.Text)) : r.Key, value);
			else if (r.Name != null)
				Emit(Op.SetField, r.Object, Cache(r.Name), value);
			else
				Emit(Op.SetElem, r.Object, r.Key, value);
		}

		// ---- assignments ----

		// Whether it writes its register once and last, so that an error in it leaves the register alone, and reads variables before.
		static bool WritesLast(Expression e)
		{
			switch (e.Kind)
			{
				case NodeKind.BinaryExpression:
				case NodeKind.UnaryExpression:
				case NodeKind.CallExpression:
				case NodeKind.NewExpression:
				case NodeKind.MemberExpression:
				case NodeKind.TemplateLiteral:
				case NodeKind.FunctionExpression:
				case NodeKind.ArrowFunctionExpression:
				case NodeKind.ObjectExpression:
				case NodeKind.ArrayExpression:
				case NodeKind.RegExpLiteral:
					return true;
				default:
					return false;
			}
		}

		int Assignment(AssignmentExpression a, int to)
		{
			int at = m_Position = After(a.Left);
			var o = (Operator)(a.Operator - Operator.Assign);
			var id = a.Left as Identifier;

			if (id != null && id.Dynamic)
				return DynamicAssignment(a, id, o, to);

			if (o == Operator.And || o == Operator.Or || o == Operator.Nullish)
			{
				if (to < 0)
					to = Temporary();
				else if (VariableIn(to) != null)
					return Move(to, Assignment(a, -1));

				Reference r = default(Reference);

				if (id != null)
					Read(id, to);
				else
				{
					r = MakeReference((MemberExpression)a.Left, a.Right, -1, true);
					GetMember(r, to);
				}

				int over = Emit(Op.OrJmp, to, to, 0, ShortCut(o));
				Named(a.Right, id != null && !id.Parenthesized ? id.Name : null, to);

				if (id != null)
					Write(id, to, false);
				else
					{
						m_Position = at;
						SetMember(r, to);
					}

				Patch(over, Here);
				return to;
			}

			if (id != null)
			{
				Variable v = InRegister(id);
				int r;

				if (o != Operator.None)
				{
					int old = Read(id, -1);

					if (v != null && Uses(a.Right, v, true))
						old = Move(Temporary(), old);

					r = v != null ? v.Slot : Temporary();
					Compute(o, r, old, a.Right);
				}
				else if (v != null && (WritesLast(a.Right) || m_Try == 0 && !Uses(a.Right, v, false)
					|| m_Try == 0 && a.Right.Kind == NodeKind.LogicalExpression && ((BinaryExpression)a.Right).Left.Kind == NodeKind.Identifier && !Uses(((BinaryExpression)a.Right).Right, v, false)))
				{
					Named(a.Right, id.Parenthesized ? null : id.Name, v.Slot);
					return to >= 0 ? Move(to, v.Slot) : v.Slot;
				}
				else
					r = Named(a.Right, id.Parenthesized ? null : id.Name, -1);

				if (v == null || r != v.Slot)
					Write(id, r, false);

				return to == Unused ? r : r < 0 ? Load(to < 0 ? Temporary() : to, r) : to >= 0 ? Move(to, r) : r;
			}

			int value;

			if (a.Left.Kind == NodeKind.MemberExpression)
			{
				Reference r = MakeReference((MemberExpression)a.Left, a.Right, -1, o != Operator.None);

				if (o != Operator.None)
				{
					value = Temporary();
					GetMember(r, value);
					Compute(o, value, value, a.Right);
				}
				else
					value = Operand(a.Right);

				m_Position = at;
				SetMember(r, value);
			}
			else if (a.Left.Kind == NodeKind.CallExpression)
				return NoTarget((Expression)a.Left, to);
			else
			{
				value = Operand(a.Right);
				Variable v = value >= 0 ? VariableIn(value) : null;

				if (v != null && v.Assigned)
					value = Move(Temporary(), value); // [a, b] = a

				Assign(a.Left, value, false);
			}

			return to == Unused ? value : value < 0 ? Load(to < 0 ? Temporary() : to, value) : to >= 0 ? Move(to, value) : value;
		}

		// f() = 1, which is an error only when it runs.
		int NoTarget(Expression call, int to, string where = "assignment")
		{
			Effect(call);
			Emit(Op.Fail, Constant(Value.Of("Invalid left-hand side in " + where)), 0, 0, 1);
			return to < 0 ? Temporary() : to;
		}

		void Update(UnaryExpression u, int to, bool effect)
		{
			if (u.Argument.Kind == NodeKind.CallExpression)
			{
				NoTarget(u.Argument, 0);
				return;
			}

			int by = u.Operator == Operator.Increment ? 1 : -1, save = m_Next, r;
			var id = u.Argument as Identifier;
			Variable v = id != null ? InRegister(id) : null;
			Reference member = default(Reference);
			int holder = -1;

			if (id == null)
			{
				member = MakeReference((MemberExpression)u.Argument, null, -1, true);
				r = Temporary();
				GetMember(member, r);
			}
			else if (id.Dynamic)
			{
				r = Temporary();
				holder = Holder(id);
				ReadFrom(holder, id, r);
			}
			else
				r = v != null ? v.Slot : Read(id, Temporary());

			// The register of the result can be that of the variable: x = x++.
			bool same = !effect && !u.Prefix && to == r;
			int old = same ? Temporary() : to;

			if (!effect && !u.Prefix)
				Emit(Op.ToNumber, old, r, 0, 1);

			Emit(Op.Inc, r, 0, 0, by);

			if (id == null)
				SetMember(member, r);
			else if (v == null)
				WriteTo(holder, id, r, false);

			if (!effect && u.Prefix)
				Move(to, r);
			else if (same)
				Move(to, old);

			m_Next = save;
		}

		// ---- calls ----

		// The arguments follow the function and its this. The number of them, or ~n when the last is a list.
		int Arguments(Expression[] arguments)
		{
			int spread = System.Array.FindIndex(arguments, a => a.Kind == NodeKind.SpreadElement);

			if (spread < 0 && arguments.Length <= 100)
			{
				foreach (Expression e in arguments)
					Expr(e, Temporary());

				return arguments.Length;
			}

			// Up to the first ... they stand in registers; from there on they are one list, unless ... is the last one.
			int plain = spread < 0 ? 0 : Math.Min(spread, 100);

			for (int k = 0; k < plain; k++)
				Expr(arguments[k], Temporary());

			int list = Temporary();
			var id = spread == arguments.Length - 1 && plain == spread ? ((SpreadElement)arguments[spread]).Argument as Identifier : null;

			if (id != null && Of(id) != null && Of(id) == m_Rest)
			{
				Emit(Op.Spread, list, m_Rest.Slot, 0, 1);
				return ~plain;
			}

			int isMade = 0;

			if (spread == arguments.Length - 1 && plain == spread)
				Expr((Expression)((SpreadElement)arguments[spread]).Argument, list);
			else
			{
				var rest = new Expression[arguments.Length - plain];
				System.Array.Copy(arguments, plain, rest, 0, rest.Length);
				Array(rest, list);
				isMade = 2;
			}

			int position = m_Position;

			if (spread >= 0)
				m_Position = ((SpreadElement)arguments[spread]).Argument.Start;

			Emit(Op.Spread, list, 0, isMade);
			m_Position = position;
			return ~plain;
		}

		// The instruction that calls what this variable holds, if nothing changes it: then it can be read after the arguments. Else Call.
		Op Known(Expression callee, out int place)
		{
			var id = callee.Parenthesized ? null : callee as Identifier;
			Variable v = id != null && !id.Dynamic ? Of(id) : null;
			place = 0;

			if (v == null || v.Assigned || v.NeedsCheck || v == m_Rest || m_Waiting != null && m_Waiting.Contains(v))
				return Op.Call;

			if (IsOwn(v))
			{
				place = v.Slot;
				return !InCell(v) ? Op.CallRegister : v.Kind == VariableKind.Function ? Op.CallCell : Op.Call;
			}

			if (ByValue(v))
			{
				place = ValueOf(v);
				return Op.CallValue;
			}

			if (v.Kind != VariableKind.Function)
				return Op.Call;

			place = CaptureOf(v);
			return Op.CallUp;
		}

		// Which function of Math this is a call of, or -1. Its arguments call nothing else, so nobody sees that Math is asked for after them.
		int MathOf(Expression callee, Expression[] arguments)
		{
			var m = callee as MemberExpression;
			var o = m != null && !m.Computed && !m.Optional && m.Property == null ? m.Object as Identifier : null;

			if (o == null || o.Name != "Math" || o.Dynamic || Of(o) != null)
				return -1;

			int math = System.Array.IndexOf(Runtime.MathNames, m.Name);

			if (math < 0 || arguments.Length != Runtime.MathArguments(math))
				return -1;

			foreach (Expression e in arguments)
				if (!IsTame(e, 0))
					return -1;

			return math;
		}

		// Nothing in it can change Math before the call.
		bool IsTame(Node e, int depth)
		{
			if (depth > 6)
				return false;

			switch (e.Kind)
			{
				case NodeKind.UnaryExpression:
					return ((UnaryExpression)e).Operator == Operator.Minus && IsTame(((UnaryExpression)e).Argument, depth + 1);
				case NodeKind.BinaryExpression:
					return IsTame(((BinaryExpression)e).Left, depth + 1) && IsTame(((BinaryExpression)e).Right, depth + 1);
				case NodeKind.CallExpression:
					return !((CallExpression)e).Optional && MathOf(((CallExpression)e).Callee, ((CallExpression)e).Arguments) >= 0;
				default:
					return IsWithoutCalls(e, depth);
			}
		}

		void MathCall(MemberExpression callee, Expression[] arguments, int math, int f, int to)
		{
			// The operands stand above the places that the call wants.
			Temporary(arguments.Length);
			int a = arguments.Length > 0 ? Operand(arguments[0]) : 0, b = arguments.Length > 1 ? Operand(arguments[1]) : 0;
			Emit(Op.MathCall, to, a, b, math);
			int position = m_Position;
			m_Position = callee.Object.Start;
			Emit(Op.GetGlobal, f + 1, 0, Cache("Math"));
			m_Position = callee.NameStart;
			Emit(Op.Self, f, f + 1, Cache(callee.Name));

			for (int k = 0; k < arguments.Length; k++)
				Load(f + 2 + k, k == 0 ? a : b);

			Emit(Op.Call, f, to, 0, arguments.Length);
			m_Position = position;
		}

		// template: that of a tag, whose texts are the first argument.
		void Call(Expression callee, Expression[] arguments, bool optional, int to, TemplateLiteral template = null, EvalPlace eval = null)
		{
			if (callee.Kind == NodeKind.MemberExpression)
				LeaveRoom();

			// Before the arguments: behind them stand those that a ... has more of.
			int math = template == null && !optional && eval == null ? MathOf(callee, arguments) : -1, special = eval != null ? Temporary(5) : 0, f = Temporary(2), place;
			Op known;

			if (math >= 0)
			{
				MathCall((MemberExpression)callee, arguments, math, f, to);
				return;
			}

			if (callee.Kind == NodeKind.Super)
			{
				bool isArrow = m_Kind == FunctionKind.Arrow;
				int target = -1;

				if (isArrow)
				{
					Emit(Op.GetUp, f, CaptureOf(s_Callee), 0);
					Emit(Op.SuperConstructor, f, f, 0, 1);
				}
				else
					Emit(Op.SuperConstructor, f, 0, 0);

				int count = Arguments(arguments), made = Temporary();

				if (isArrow)
					Emit(Op.GetUp, target = Temporary(), CaptureOf(s_NewTarget), 0);

				Emit(Op.New, f, made, target, count);

				if (isArrow)
					Emit(Op.SetThis, 0, made, CaptureOf(s_This), 2);
				else
					Emit(Op.SetThis, 0, made, m_ThisCell >= 0 ? m_ThisCell : 0, m_ThisCell >= 0 ? 1 : 0);

				bool before = m_ThisIsThere;
				m_ThisIsThere = true;
				Fields();
				Move(to, isArrow ? made : 0);
				m_ThisIsThere = before;
				return;
			}

			bool isHeld = callee.Kind == NodeKind.Identifier && ((Identifier)callee).Dynamic;

			// (a?.b)() keeps its this, and the chain ends at the parenthesis.
			Rows<int> chain = m_Chain;
			var inner = callee as ChainExpression;
			var m = (inner != null ? inner.Expression : callee) as MemberExpression;

			// Math.floor(f()): the arguments can change Math, so it is looked at before them.
			int usual = m != null && inner == null && !m.Computed && !m.Optional && !optional && template == null && m.Object is Identifier standard && standard.Name == "Math" && !standard.Dynamic && Of(standard) == null
				? System.Array.IndexOf(Runtime.MathNames, m.Name) : -1;

			if (usual >= 0 && (arguments.Length != Runtime.MathArguments(usual) || System.Array.Exists(arguments, a => a.Kind == NodeKind.SpreadElement)))
				usual = -1;

			int start = usual >= 0 ? Emit(Op.MathStart, f, 0, 0, usual) : -1;

			if (m != null)
			{
				int save = m_Next;

				if (inner != null)
					m_Chain = new Rows<int>();

				if (m.Object.Kind != NodeKind.Super && !m.Optional && !m.Computed)
				{
					// What is in no register yet goes where the call wants it.
					m_Next = f + 1;
					int o = Register(m.Object);
					m_Position = m.Property != null ? m.Property.Start : m.NameStart;
					Emit(Op.Self, f, o, Cache(m.Property != null ? Private(m.Property) : m_Runtime.NameOf(m.Name, true)));
				}
				else
					GetMember(MakeReference(m, null, f + 1), f);

				if (inner != null)
				{
					int over = Emit(Op.Jmp, 0, 0, 0);
					Patch(m_Chain, Here);
					Emit(Op.LoadK, f, Constant(Value.Undefined), 0);
					Patch(over, Here);
					m_Chain = chain;
				}

				m_Next = save;
			}
			else if (isHeld)
				DynamicCallee((Identifier)callee, f);
			else if (template == null && !optional && eval == null && (known = Known(callee, out place)) != Op.Call)
			{
				int given = Arguments(arguments);
				m_Position = callee.Start;
				Emit(known, f, to, place, given);
				return;
			}
			else
				Expr(callee, f);

			if (optional)
				m_Chain.Add(Emit(Op.JmpNullish, f, 0, 0));

			if (template != null)
				Emit(Op.LoadK, Temporary(), Constant(m_Runtime.TemplateObject(template.Cooked, template.Raw)), 0);

			if (start >= 0)
				Patch(start, Here);

			if (m != null && inner == null && !m.Optional && !optional && template == null && eval == null && PassArguments(m, arguments, f, to))
				return;

			int n = Arguments(arguments);

			if (template != null)
				n += n < 0 ? -1 : 1;

			m_Position = callee.Kind == NodeKind.Identifier && !callee.Parenthesized ? callee.Start : m == null || m.Computed || callee.Parenthesized ? After(callee) : m.Property != null ? m.Property.Start : m.NameStart;
			int done = eval != null ? DirectEval(eval, f, special, to, n) : -1;

			if (usual >= 0)
				done = Emit(Op.MathEnd, f, to, 0, usual);
			else if (m != null && n == 1 && template == null && eval == null && (m.Name == "push" || m.Name == "charCodeAt"))
				Emit(Op.KnownCall, f, to, 0, m.Name == "push" ? 0 : 1);

			// f.call(x, ..) and f.apply(x, list) are calls of f itself, unless somebody changed that; the first Call is for then.
			bool isDirect = m != null && inner == null && !m.Optional && !optional && template == null && eval == null, isCall = isDirect && m.Name == "call" && n >= 0,
				isApply = isDirect && m.Name == "apply" && n == 2;

			if (isCall || isApply)
				Emit(Op.KnownCall, f, to, n, isCall ? 2 : 4);

			Emit(Op.Call, f, to, m == null && !isHeld ? 1 : 0, n);

			if (isCall || isApply)
			{
				done = Emit(Op.Jmp, 0, 0, 0);

				if (n == 0)
					Temporary(); // for its this

				Emit(Op.Call, f + 1, to, n == 0 ? 1 : 0, isApply ? ~0 : Math.Max(n - 1, 0));
			}

			if (done >= 0)
				Patch(done, Here);
		}

		bool IsArguments(Node n)
		{
			var id = n as Identifier;
			return id != null && id.Name == "arguments" && !id.Dynamic && !id.Parenthesized && Of(id) == null;
		}

		// arguments.length and arguments[i] in a function that keeps them on the stack.
		bool ReadArgument(MemberExpression m, int to)
		{
			if (!IsArguments(m.Object) || m.Optional || !(m.Computed || m.Name == "length"))
				return false;

			if (!m.Computed)
			{
				Emit(Op.KnownCall, to, 0, 0, 5);
				return true;
			}

			int save = m_Next;
			double at = m.Property.Kind == NodeKind.NumericLiteral ? ((NumericLiteral)m.Property).Value : -1;
			bool isPlace = at >= 0 && at < 1000 && at == (int)at;
			int key = isPlace ? ~Constant(at) : Register(m.Property), o = Temporary();
			Emit(Op.KnownCall, to, isPlace ? (int)at : key, 0, isPlace ? 7 : 6);
			Emit(Op.MakeArguments, o, 0, 0);
			Emit(Op.GetElem, to, o, key);
			m_Next = save;
			return true;
		}

		// f.apply(x, arguments): f(..) with what this function got. f, x: in registers, one after the other.
		bool PassArguments(MemberExpression m, Expression[] arguments, int f, int to)
		{
			if (!m_ArgumentsStay || m.Name != "apply" || arguments.Length != 2 || arguments[0].Kind == NodeKind.SpreadElement || !IsArguments(arguments[1]))
				return false;

			Expr(arguments[0], Temporary());
			int list = Temporary();
			m_Position = m.NameStart;
			Emit(Op.KnownCall, f, to, 0, 3);
			Emit(Op.MakeArguments, list, 0, 0);
			Emit(Op.Call, f, to, 0, 2);
			int done = Emit(Op.Jmp, 0, 0, 0);
			Emit(Op.Call, f + 1, to, 0, ~0);
			Patch(done, Here);
			return true;
		}

		void Yield(YieldExpression y, int to)
		{
			int state = y.Delegate ? Temporary(m_IsAsync ? 4 : 2) : 0, t = Temporary(3);

			if (y.Delegate)
			{
				int waits = -1;
				Expr(y.Argument, state);
				Emit(m_IsAsync ? Op.AsyncOpen : Op.ForOfPrep, state, 0, 0);
				Emit(Op.LoadK, t, Constant(Value.Undefined), 0);
				Emit(Op.LoadK, t + 1, Constant((int)ResumeMode.Next), 0);
				int begin = Here;

				if (m_IsAsync)
				{
					Emit(Op.AsyncDelegate, state, t, 0);
					waits = Emit(Op.Await, t, t, 0);
					Emit(Op.AsyncDelegated, state, t, 0);
				}
				else
					Emit(Op.Delegate, state, t, 0);

				int ended = Emit(Op.JmpT, m_IsAsync ? state + 3 : t + 2, 0, 0);
				int from = Here;
				Emit(Op.Yield, t, t, 0, m_IsAsync ? 0 : 1);

				// return(p) waits for p before the inner iterator hears of it.
				if (m_IsAsync)
				{
					Emit(Op.EqJf, t + 1, ~Constant((int)ResumeMode.Return), begin);
					Emit(Op.Await, t, t, 0);
				}

				int over = Emit(Op.Jmp, 0, 0, begin);
				// throw() goes to the inner iterator first.
				m_Handlers.Add(new Handler { From = from, To = over, Target = Here, Register = t });
				Emit(Op.LoadK, t + 1, Constant((int)ResumeMode.Throw), 0);
				Emit(Op.Jmp, 0, 0, begin);

				if (waits >= 0)
					CloseAfterWait(state, waits, t, 2);

				Patch(ended, Here);
			}
			else
			{
				if (y.Argument == null)
					Emit(Op.LoadK, t, Constant(Value.Undefined), 0);
				else
					Expr(y.Argument, t);

				if (m_IsAsync)
					Emit(Op.Await, t, t, 0);

				Emit(Op.Yield, t, t, 0);
			}

			// return() on the generator: a return here, with every finally around it.
			int next = Emit(Op.EqJf, t + 1, ~Constant((int)ResumeMode.Return), 0);

			if (m_IsAsync && !y.Delegate)
				Emit(Op.Await, t, t, 0);

			Leave(new Exit { Kind = ExitKind.Return }, t);
			Patch(next, Here);
			Move(to, t);
		}

		// ---- literals ----

		void Array(Expression[] elements, int to)
		{
			// More than one instruction: to can be a variable that a later element reads.
			bool simple = elements.Length <= 50 && !System.Array.Exists(elements, e => e != null && e.Kind == NodeKind.SpreadElement);
			int made = simple ? to : Temporary(), first = m_Next, count = 0;
			bool isMade = false;
			int look = simple ? elements.Length : 0; // where a run of data can begin

			for (int k = 0; k <= elements.Length; k++)
			{
				int next;
				DataLiteral run = null;

				if (k == look && k < elements.Length)
				{
					run = Run(elements, k, out next);
					look = next + (run == null ? 1 : 0);
				}

				if (run != null)
				{
					if (count > 0 || !isMade)
						Emit(isMade ? Op.AddItems : Op.NewArray, made, first, count);

					isMade = true;
					m_Next = first;
					count = 0;
					EmitData(run, Temporary());
					Emit(Op.AddList, made, first, 0, 1);
					m_Next = first;
					k = look - 1;
					continue;
				}

				Expression e = k < elements.Length ? elements[k] : null;
				bool spread = e != null && e.Kind == NodeKind.SpreadElement;

				if (k == elements.Length || spread || count == 50)
				{
					if (count > 0 || !isMade)
						Emit(isMade ? Op.AddItems : Op.NewArray, made, first, count);

					isMade = true;
					m_Next = first;
					count = 0;
				}

				if (k == elements.Length)
					break;

				if (spread)
				{
					Expr((Expression)((SpreadElement)e).Argument, Temporary());
					int position = m_Position;
					m_Position = ((SpreadElement)e).Argument.Start;
					Emit(Op.AddList, made, first, 0);
					m_Position = position;
					m_Next = first;
				}
				else
				{
					if (e == null)
						Emit(Op.LoadK, Temporary(), Constant(Value.Of(Tag.Hole, null)), 0);
					else
						Expr(e, Temporary());

					count++;
				}
			}

			Move(to, made);
		}

		void Object(ObjectExpression o, int to)
		{
			int first = m_Next, count = 0;
			var keys = new Many<Name>();

			// The plain names at the start are one shape.
			for (; count < o.Properties.Length; count++)
			{
				var p = o.Properties[count] as Property;
				string key = p == null || p.Computed || p.PropertyKind != PropertyKind.Init || UsesSuper(p.Value) ? null : KeyText(p.Key);

				// What has more names goes on one by one: each takes a register here.
				if (key == null || count == 200 || Runtime.IndexOf(key) >= 0 || key == "__proto__" || keys.IndexOf(m_Runtime.NameOf(key, true)) >= 0)
					break;

				keys.Add(m_Runtime.NameOf(key, true));
				TextOf(p);
				Named((Expression)p.Value, key, Temporary());
			}

			bool simple = count == o.Properties.Length;
			int made = simple ? to : first;
			m_Objects.Add(new ObjectLiteral { Keys = keys.ToArray() });
			Emit(Op.NewObject, made, first, m_Objects.Count - 1);

			if (simple)
				return;

			m_Next = first;
			Temporary();
			int next = m_Next;

			for (; count < o.Properties.Length; count++)
			{
				var p = o.Properties[count] as Property;

				if (p == null)
				{
					Emit(Op.CopyProperties, made, Expr((Expression)((SpreadElement)o.Properties[count]).Argument, -1), 0);
				}
				else
				{
					string text = p.Computed ? null : KeyText(p.Key);
					TextOf(p);

					if (text == "__proto__" && p.PropertyKind == PropertyKind.Init && !p.Shorthand && !p.Method)
					{
						Emit(Op.SetProto, made, Register((Expression)p.Value), 0);
						m_Next = next;
						continue;
					}

					int key = text != null ? ~Constant(Value.Of(text)) : Expr(p.Key, Temporary());

					// An object as the key becomes a text before the value is looked at.
					if (text == null && (!IsPlain((Expression)p.Value) || p.Value.Kind == NodeKind.Identifier && MayChange((Identifier)p.Value)) && p.Key.Kind != NodeKind.StringLiteral && p.Key.Kind != NodeKind.NumericLiteral && !(p.Value is FunctionNode))
						Emit(Op.ToKey, key, 0, 0);

					int value = p.PropertyKind == PropertyKind.Init && !UsesSuper(p.Value) ? Named((Expression)p.Value, text, -1) : Register((Expression)p.Value);

					if (p.PropertyKind == PropertyKind.Init && !UsesSuper(p.Value))
						Emit(Op.DefineElem, made, key, value, text == null && IsNameless(p.Value) ? 1 : 0);
					else
						Emit(Op.Method, made, key, value, (int)Member(p.PropertyKind) | 8);
				}

				m_Next = next;
			}

			Move(to, made);
		}

		// The toString of a method begins at its name.
		static void TextOf(Property p)
		{
			if (p.Method || p.PropertyKind != PropertyKind.Init)
				p.Value.Start = p.Start;
		}

		static bool UsesSuper(Node n) { return n is FunctionNode && ((FunctionNode)n).FunctionKind != FunctionKind.Arrow && ((FunctionNode)n).Scope.UsesSuper; }

		// `accessor x = 1` is a field that only the class sees, with a getter and a setter for it: they take its place in the body.
		static void Accessors(ClassNode c)
		{
			List<Node> body = null;

			for (int k = 0; k < c.Body.Length; k++)
			{
				var p = c.Body[k] as PropertyDefinition;

				if (p == null || !p.Accessor)
				{
					if (body != null)
						body.Add(c.Body[k]);

					continue;
				}

				if (body == null)
				{
					body = new List<Node>();

					for (int i = 0; i < k; i++)
						body.Add(c.Body[i]);
				}

				Expression key = p.Key;
				var storage = new PrivateIdentifier { Name = "accessor " + p.Start, Start = p.Start, End = p.End };
				var field = new PropertyDefinition { Key = storage, Value = p.Value, Scope = p.Scope, Static = p.Static, Decorators = p.Decorators, AccessorKey = key, Start = p.Start, End = p.End };

				if (p.Computed)
				{
					field.AccessorName = new Variable { Name = "a name of an accessor", Kind = VariableKind.Const, Captured = true };
					key = new Identifier { Name = field.AccessorName.Name, Variable = field.AccessorName, Start = p.Start, End = p.End };
				}

				var value = new Variable { Name = "value", Kind = VariableKind.Parameter };
				var argument = new Identifier { Name = "value", Variable = value, Start = p.Start, End = p.End };
				var target = new MemberExpression { Object = new ThisExpression { Start = p.Start }, Property = storage, Start = p.Start, End = p.End };
				var assignment = new AssignmentExpression { Operator = Operator.Assign, Left = target, Right = argument, Start = p.Start, End = p.End };
				body.Add(field);
				body.Add(AccessorMethod(p, key, PropertyKind.Get, new Node[0], new ReturnStatement { Argument = target, Start = p.Start }, null));
				body.Add(AccessorMethod(p, key, PropertyKind.Set, new Node[] { argument }, new ExpressionStatement { Expression = assignment, Start = p.Start }, value));
			}

			if (body != null)
				c.Body = body.ToArray();
		}

		static MethodDefinition AccessorMethod(PropertyDefinition p, Expression key, PropertyKind kind, Node[] parameters, Statement body, Variable parameter)
		{
			var scope = new Scope { Kind = ScopeKind.Function, Strict = true, UsesThis = true };
			scope.Function = scope;

			if (parameter != null)
			{
				parameter.Scope = scope;
				scope.Variables = new[] { parameter };
				scope.Count = 1;
			}

			var f = new FunctionNode(NodeKind.FunctionExpression) { FunctionKind = kind == PropertyKind.Get ? FunctionKind.Getter : FunctionKind.Setter, Params = parameters, SimpleParameters = true, Scope = scope, Start = p.Start, End = p.End };
			f.Body = new BlockStatement { Body = new[] { body }, Start = p.Start, End = p.End };
			return new MethodDefinition { Key = key, Computed = p.Computed, Static = p.Static, MethodKind = kind, Value = f, Start = p.Start, End = p.End };
		}

		static string Prefix(PropertyKind k) { return k == PropertyKind.Get ? "get " : k == PropertyKind.Set ? "set " : ""; }

		static MemberKind Member(PropertyKind k) { return k == PropertyKind.Get ? MemberKind.Getter : k == PropertyKind.Set ? MemberKind.Setter : MemberKind.Method; }

		// Of a class at the top of a module that gets another text: the one that its objects have already.
		Name PrivateName(int classStart, string text, int hash)
		{
			Name known;
			return m_Reload != null && m_Parent == null && m_Reload.Privates.TryGetValue(classStart + text, out known) ? known : new Name(null, text, hash, true);
		}

		void Class(ClassNode c, string name, int to)
		{
			Accessors(c);
			Decorated decorated = HasDecorators(c) ? Decorate(c) : null;
			Scope outer = m_Scope;
			Dictionary<string, Name> privates = m_Private;
			int made = Temporary(2), heritage = -1, start = Here;
			Name brand = null;
			var own = new List<Name>();
			m_Private = privates != null ? new Dictionary<string, Name>(privates) : new Dictionary<string, Name>();
			FunctionNode constructor = null;
			var names = new Many<Name>();
			var functions = new Rows<int>();
			var kinds = new Rows<MemberKind>();
			var statics = new Rows<bool>();
			var later = new Many<MethodDefinition>();

			foreach (Node n in c.Body)
			{
				var m = n as MethodDefinition;
				var p = n as PropertyDefinition;
				Expression key = m != null ? m.Key : p != null ? p.Key : null;

				if (m != null && m.Value.Start > m.NameStart)
					m.Value.Start = m.NameStart; // for its toString

				if (key != null && key.Kind == NodeKind.PrivateIdentifier)
				{
					string text = ((PrivateIdentifier)key).Name;
					Name known;

					// A getter and a setter are one.
					if (!m_Private.TryGetValue(text, out known) || privates != null && privates.ContainsKey(text) && privates[text] == known)
						own.Add(m_Private[text] = PrivateName(c.Start, "#" + text, text.GetHashCode()));

					if (m != null && !m.Static)
					{
						if (brand == null)
							own.Add(brand = PrivateName(c.Start, "a private method", c.Start));

						m_Private[text].Brand = brand;
					}
				}

				if (m != null && m.MethodKind == PropertyKind.Constructor)
					constructor = m.Value;
			}

			EnterScope(c.Scope);

			if (c.SuperClass != null)
			{
				Dictionary<string, Name> own2 = m_Private;
				m_Private = privates;
				heritage = Expr(c.SuperClass, Temporary());
				m_Private = own2;
			}

			// The names are made in the order of the text, and those of fields before the class is there.
			bool hasComputed = System.Array.Exists(c.Body, n => n is PropertyDefinition && ((PropertyDefinition)n).Computed);

			foreach (Node n in c.Body)
			{
				var p = n as PropertyDefinition;
				var m = n as MethodDefinition;
				Expression computed = null;
				Variable key = null;

				if (p != null && p.AccessorName != null)
				{
					key = p.AccessorName;
					computed = p.AccessorKey;
				}
				else if (p != null && p.Computed || m != null && m.Computed && (decorated != null || hasComputed))
				{
					key = new Variable { Name = "a name of a member", Kind = VariableKind.Const, Captured = true };
					computed = p != null ? p.Key : m.Key;

					if (p != null)
						(m_FieldKeys = m_FieldKeys ?? new Dictionary<PropertyDefinition, Variable>())[p] = key;
					else
						m.Key = new Identifier { Name = key.Name, Variable = key, Start = computed.Start, End = computed.End };
				}

				if (key != null)
				{
					key.Scope = m_Scope;
					NewVariable(key);
				}

				if (decorated != null)
				{
					DecorateMember(decorated, n, computed, key);
				}
				else if (key != null)
				{
					int save = m_Next;
					KeyInto(computed, key, Temporary());
					m_Next = save;
				}
			}

			var code = new ClassCode { Name = name };

			if (constructor != null)
			{
				code.Constructor = Function(constructor, name, c);
			}
			else
			{
				var inner = new Compiler(m_Runtime, this, new Scope { Strict = true, Kind = ScopeKind.Function }, c.SuperClass != null ? FunctionKind.DerivedConstructor : FunctionKind.Constructor) { m_Class = c, m_Position = c.Start };
				inner.m_Scope.Function = inner.m_Scope;

				if (c.SuperClass != null)
				{
					// constructor(...a) { super(...a); }
					inner.m_Rest = new Variable { Slot = inner.Temporary() };
					int f = inner.Temporary(3);
					inner.Emit(Op.SuperConstructor, f, 0, 0);
					inner.Emit(Op.Spread, f + 2, inner.m_Rest.Slot, 1, 1);
					inner.Emit(Op.New, f, f, -1, ~0);
					inner.Emit(Op.SetThis, 0, f, 0);
				}

				inner.Fields();
				inner.Emit(Op.Ret, ~inner.Constant(Value.Undefined), 0, 0);
				m_Functions.Add(inner.Finish(name, 0, c.SuperClass != null));
				code.Constructor = m_Functions.Count - 1;
			}

			m_Functions[code.Constructor].Start = c.Start; // its toString is the whole class
			m_Functions[code.Constructor].End = c.End;

			foreach (Node n in c.Body)
			{
				var m = n as MethodDefinition;

				if (m == null || m.MethodKind == PropertyKind.Constructor)
					continue;

				string text = m.Computed ? null : KeyText(m.Key);

				// After one with a computed key all others: the last one of a name counts.
				if (text == null || Runtime.IndexOf(text) >= 0 || later.Count > 0 && m.Key.Kind != NodeKind.PrivateIdentifier)
				{
					later.Add(m);
					continue;
				}

				names.Add(m.Key.Kind == NodeKind.PrivateIdentifier ? Private(m.Key) : m_Runtime.NameOf(text, true));
				functions.Add(Function(m.Value, Prefix(m.MethodKind) + text));
				kinds.Add(Member(m.MethodKind));
				statics.Add(m.Static);
			}

			code.Names = names.ToArray();
			code.Functions = functions.ToArray();
			code.Kinds = kinds.ToArray();
			code.Statics = statics.ToArray();
			code.Privates = own.Count > 0 ? own.ToArray() : null;
			m_Classes.Add(code);
			Emit(Op.Class, made, m_Classes.Count - 1, heritage, own.Count > 0 ? 1 : 0);
			Op closure = own.Count > 0 ? Op.MemberClosure : Op.Closure;

			for (int k = 0; k < later.Count; k++)
			{
				MethodDefinition m = later[k];
				int save = m_Next, key = m.Computed ? Expr(m.Key, Temporary()) : ~Constant(Value.Of(KeyText(m.Key))), f = Temporary();
				Emit(closure, f, Function(m.Value, m.Computed ? "" : Prefix(m.MethodKind) + KeyText(m.Key)), made + 1);
				Emit(Op.Method, made, key, f, (int)Member(m.MethodKind) | (m.Static ? 4 : 0));
				m_Next = save;
			}

			if (decorated != null)
				DecorateObject(decorated, DecorateStep.Apply, made, own.Count > 0 ? made + 1 : -1);

			if (c.Scope != null && c.Scope.Count > 0)
				WriteVariable(c.Scope.Variables[0], made, true);

			if (decorated != null && decorated.HasStaticMethods)
				DecorateObject(decorated, DecorateStep.StaticMethods, made);

			int init = code.Init = StaticFields(c);

			if (init >= 0)
			{
				int f = Temporary(2);
				Emit(closure, f, init, made + 1);
				Emit(Op.SetHome, f, made, 0);
				Move(f + 1, made);
				Emit(Op.Call, f, f, 0, 0);
			}

			if (c.Decorators != null && c.Decorators.Length > 0)
				DecorateObject(decorated, DecorateStep.Class, made);

			if (!m_Strict)
			{
				m_StrictPlaces = m_StrictPlaces ?? new Rows<int>();
				m_StrictPlaces.Add(start);
				m_StrictPlaces.Add(Here);
			}

			Move(to, made);
			m_Scope = outer;
			m_Private = privates;
		}
	}
}
