using System;
using System.Collections.Generic;
using Acornima;
using Acornima.Ast;

namespace JsOnRegisters
{
	// The second walk: register code. What the nine games do not use raises NotSupportedException here.
	sealed class Compiler
	{
		sealed class Loop
		{
			public List<int> Breaks = new List<int>(), Continues = new List<int>();
		}

		readonly Analysis m_Scopes;
		readonly Compiler m_Parent;
		readonly FunctionScope m_Function;
		Scope m_Scope;
		readonly List<Instr> m_Code = new List<Instr>();
		readonly List<Value> m_K = new List<Value>();
		readonly Dictionary<double, int> m_Numbers = new Dictionary<double, int>();
		readonly Dictionary<string, int> m_Strings = new Dictionary<string, int>();
		readonly List<string> m_Names = new List<string>();
		readonly List<FunctionCode> m_Functions = new List<FunctionCode>();
		readonly List<Capture> m_Captures = new List<Capture>();
		readonly List<Variable> m_Captured = new List<Variable>();
		readonly List<ObjectLiteral> m_Objects = new List<ObjectLiteral>();
		readonly List<ClassCode> m_Classes = new List<ClassCode>();
		readonly Stack<Loop> m_Loops = new Stack<Loop>();
		int m_Next = 1, m_Max = 1;
		int m_Completion = -1; // of a program: the register with the value of the last statement

		Compiler(Analysis scopes, Compiler parent, FunctionScope function)
		{
			m_Scopes = scopes;
			m_Parent = parent;
			m_Scope = m_Function = function;
		}

		public static FunctionCode Compile(string source)
		{
			Script script = new Parser().ParseScript(source);
			var scopes = new Analysis(script);
			var c = new Compiler(scopes, null, (FunctionScope)scopes.Scopes[script]);
			c.m_Completion = c.Temporary();
			c.Emit(Op.LoadK, c.m_Completion, c.Constant(Value.Undefined), 0);
			c.EnterScope(c.m_Function);
			c.Statements(script.Body);
			c.Emit(Op.Ret, c.m_Completion, 0, 0);
			return c.Finish("program", 0, false);
		}

		static FunctionCode Function(Analysis scopes, Compiler parent, Node node, string name, NodeList<Node> parameters, FunctionBody body)
		{
			var c = new Compiler(scopes, parent, (FunctionScope)scopes.Scopes[node]);
			bool rest = false;

			foreach (Node p in parameters)
			{
				rest = p is RestElement;
				string id = ((Identifier)(rest ? ((RestElement)p).Argument : p)).Name;
				c.m_Function.Variables[id].Register = c.Temporary();
			}

			c.EnterScope(c.m_Function);
			c.Statements(body.Body);
			c.Emit(Op.Ret, ~c.Constant(Value.Undefined), 0, 0);
			return c.Finish(name, rest ? parameters.Count - 1 : parameters.Count, rest);
		}

		FunctionCode Finish(string name, int parameters, bool rest)
		{
			if (m_Code.Count > short.MaxValue || m_K.Count > short.MaxValue || m_Max > short.MaxValue)
				throw new NotSupportedException("a function as long as this");

			return new FunctionCode
			{
				Name = name, Code = m_Code.ToArray(), K = m_K.ToArray(), Names = m_Names.ToArray(), Caches = new PropertyCache[m_Names.Count], Functions = m_Functions.ToArray(),
				Captures = m_Captures.ToArray(), Objects = m_Objects.ToArray(), Classes = m_Classes.ToArray(), Parameters = parameters, HasRest = rest, FrameSize = m_Max + 1,
			};
		}

		// ---- instructions, constants, registers ----

		int Emit(Op op, int a, int b, int c, int n = 0)
		{
			m_Code.Add(new Instr { Op = op, A = (short)a, B = (short)b, C = (short)c, N = (sbyte)n });
			return m_Code.Count - 1;
		}

		int Here { get { return m_Code.Count; } }

		void Patch(int jump, int target)
		{
			Instr i = m_Code[jump];
			i.C = (short)target;
			m_Code[jump] = i;
		}

		void Patch(List<int> jumps, int target)
		{
			foreach (int j in jumps)
				Patch(j, target);

			jumps.Clear();
		}

		int Constant(Value v)
		{
			int k;

			if (v.Type == Tag.Number && v.Number != 0 && !double.IsNaN(v.Number))
			{
				if (!m_Numbers.TryGetValue(v.Number, out k))
				{
					m_Numbers[v.Number] = k = m_K.Count;
					m_K.Add(v);
				}

				return k;
			}

			if (v.Type == Tag.String)
			{
				string s = string.Intern((string)v.Object);

				if (!m_Strings.TryGetValue(s, out k))
				{
					m_Strings[s] = k = m_K.Count;
					m_K.Add(Value.Of(s));
				}

				return k;
			}

			// Few: 0, -0, NaN, undefined, null, true, false, regular expressions.
			for (k = 0; k < m_K.Count; k++)
				if (m_K[k].Type == v.Type && ReferenceEquals(m_K[k].Object, v.Object) && BitConverter.DoubleToInt64Bits(m_K[k].Number) == BitConverter.DoubleToInt64Bits(v.Number))
					return k;

			m_K.Add(v);
			return k;
		}

		int Cache(string name)
		{
			m_Names.Add(string.Intern(name));
			return m_Names.Count - 1;
		}

		int Temporary(int count = 1)
		{
			int r = m_Next;
			m_Next += count;
			m_Max = Math.Max(m_Max, m_Next);
			return r;
		}

		static bool IsConstant(Node e, out Value v)
		{
			v = default(Value);

			switch (e)
			{
				case NumericLiteral n: v = Value.Of(n.Value); return true;
				case StringLiteral s: v = Value.Of(s.Value); return true;
				case BooleanLiteral b: v = Value.Of(b.Value); return true;
				case NullLiteral _: v = Value.Null; return true;
				case UnaryExpression u:
					if (u.Operator == Operator.UnaryNegation && u.Argument is NumericLiteral)
					{
						v = Value.Of(-((NumericLiteral)u.Argument).Value);
						return true;
					}

					return false;
			}

			return false;
		}

		bool IsUndefined(Node e)
		{
			return e is Identifier && ((Identifier)e).Name == "undefined" && m_Scope.Find("undefined") == null;
		}

		// ---- scopes ----

		void EnterScope(Scope scope)
		{
			m_Scope = scope;

			foreach (Variable v in scope.Variables.Values)
			{
				if (v.Kind == VariableKind.Parameter)
				{
					if (v.InCell)
						Emit(Op.CellFrom, v.Register, 0, 0);

					continue;
				}

				v.Register = Temporary();

				if (v.InCell)
					Emit(Op.NewCell, v.Register, 0, 0, v.Kind == VariableKind.Let || v.Kind == VariableKind.Const ? 1 : 0);
				else if (v.Kind == VariableKind.Var)
					Emit(Op.LoadK, v.Register, Constant(Value.Undefined), 0);
			}

			foreach (FunctionDeclaration f in scope.Functions)
			{
				int save = m_Next;
				m_Functions.Add(Function(m_Scopes, this, f, f.Id.Name, f.Params, f.Body));
				Variable v = scope.Variables[f.Id.Name];
				int r = v.InCell ? Temporary() : v.Register;
				Emit(Op.Closure, r, m_Functions.Count - 1, 0);

				if (v.InCell)
					Emit(Op.SetCell, v.Register, 0, r);

				m_Next = save;
			}
		}

		int CaptureOf(Variable v)
		{
			int k = m_Captured.IndexOf(v);

			if (k >= 0)
				return k;

			m_Captured.Add(v);
			bool own = v.Function == m_Parent.m_Function;
			m_Captures.Add(new Capture { FromParent = own, Index = own ? v.Register : m_Parent.CaptureOf(v) });
			return m_Captured.Count - 1;
		}

		int Read(Identifier id, int to)
		{
			Variable v = m_Scope.Find(id.Name);

			if (v != null && v.Function == m_Function && !v.InCell)
			{
				if (to < 0 || to == v.Register)
					return v.Register;

				Emit(Op.Move, to, v.Register, 0);
				return to;
			}

			if (to < 0)
				to = Temporary();

			if (v == null)
			{
				if (IsUndefined(id))
					Emit(Op.LoadK, to, Constant(Value.Undefined), 0);
				else
					Emit(Op.GetGlobal, to, 0, Cache(id.Name));
			}
			else if (v.Function == m_Function)
				Emit(Op.GetCell, to, v.Register, 0);
			else
				Emit(Op.GetUp, to, CaptureOf(v), 0);

			return to;
		}

		// rk: a register or a constant.
		void Write(Variable v, int rk, bool declares)
		{
			if (v.Kind == VariableKind.Const && !declares)
				throw new NotSupportedException("an assignment to a constant");

			if (v.Function != m_Function)
				Emit(Op.SetUp, CaptureOf(v), 0, rk);
			else if (v.InCell)
				Emit(Op.SetCell, v.Register, 0, rk);
			else if (rk < 0)
				Emit(Op.LoadK, v.Register, ~rk, 0);
			else if (rk != v.Register)
				Emit(Op.Move, v.Register, rk, 0);
		}

		// ---- statements ----

		void Statements(NodeList<Statement> body)
		{
			foreach (Statement s in body)
				Statement(s);
		}

		void Statement(Node n)
		{
			int save = m_Next;

			switch (n)
			{
				case FunctionDeclaration _:
				case EmptyStatement _:
				case Directive _:
					return;
				case ExpressionStatement e:
					if (m_Completion >= 0)
						Expr(e.Expression, m_Completion);
					else
						Effect(e.Expression);

					break;
				case VariableDeclaration d:
					foreach (VariableDeclarator v in d.Declarations)
					{
						Declarator(d.Kind, v);
						m_Next = save;
					}

					break;
				case ReturnStatement r:
					Emit(Op.Ret, r.Argument == null ? ~Constant(Value.Undefined) : Operand(r.Argument), 0, 0);
					break;
				case IfStatement i:
					{
						var no = new List<int>();
						Condition(i.Test, false, no);
						m_Next = save;
						Statement(i.Consequent);

						if (i.Alternate != null)
						{
							bool ends = i.Consequent is ReturnStatement || i.Consequent is BreakStatement || i.Consequent is ContinueStatement;
							int over = ends ? -1 : Emit(Op.Jmp, 0, 0, 0);
							Patch(no, Here);
							Statement(i.Alternate);

							if (!ends)
								Patch(over, Here);
						}
						else
							Patch(no, Here);
					}
					break;
				case BlockStatement b:
					{
						Scope outer = m_Scope;
						EnterScope(m_Scopes.Scopes[n]);
						Statements(b.Body);
						m_Scope = outer;
						m_Next = save;
					}
					return;
				case ForStatement f:
					For(f);
					break;
				case ForOfStatement f:
					ForOf(f);
					break;
				case WhileStatement w:
					{
						var loop = new Loop();
						var yes = new List<int>();
						m_Loops.Push(loop);
						Condition(w.Test, false, loop.Breaks);
						m_Next = save;
						int body = Here;
						Statement(w.Body);
						Patch(loop.Continues, Here);
						Condition(w.Test, true, yes);
						Patch(yes, body);
						Patch(loop.Breaks, Here);
						m_Loops.Pop();
					}
					break;
				case BreakStatement b:
				case ContinueStatement _:
					if (n is BreakStatement ? ((BreakStatement)n).Label != null : ((ContinueStatement)n).Label != null)
						throw new NotSupportedException("a label");

					(n is BreakStatement ? m_Loops.Peek().Breaks : m_Loops.Peek().Continues).Add(Emit(Op.Jmp, 0, 0, 0));
					break;
				case ClassDeclaration c:
					Class(c);
					break;
				default:
					throw new NotSupportedException("a statement of the kind " + n.Type);
			}

			m_Next = save;
		}

		void Declarator(VariableDeclarationKind kind, VariableDeclarator d)
		{
			if (d.Id is ObjectPattern)
			{
				int from = Expr(d.Init, -1);

				foreach (Node p in ((ObjectPattern)d.Id).Properties)
				{
					var property = (Property)p;
					Variable v = m_Scope.Find(((Identifier)property.Value).Name);
					int save = m_Next, to = v.InCell ? Temporary() : v.Register;
					Emit(Op.GetField, to, from, Cache(((Identifier)property.Key).Name));

					if (v.InCell)
						Write(v, to, true);

					m_Next = save;
				}

				return;
			}

			Variable variable = m_Scope.Find(((Identifier)d.Id).Name);

			if (d.Init == null)
			{
				if (kind != VariableDeclarationKind.Var)
					Write(variable, ~Constant(Value.Undefined), true);
			}
			else if (!variable.InCell && kind != VariableDeclarationKind.Var)
				Expr(d.Init, variable.Register); // nothing in the value can read it
			else
				Write(variable, Operand(d.Init), true);
		}

		void For(ForStatement f)
		{
			Scope outer = m_Scope;
			EnterScope(m_Scopes.Scopes[f]);
			int save = m_Next;

			if (f.Init is Expression)
				Effect((Expression)f.Init);
			else if (f.Init != null)
				Statement(f.Init);

			m_Next = save;
			var loop = new Loop();
			m_Loops.Push(loop);

			if (f.Test != null)
				Condition(f.Test, false, loop.Breaks);

			m_Next = save;
			int body = Here;
			Statement(f.Body);
			Patch(loop.Continues, Here);

			// The next iteration has its own variables, for the closures.
			foreach (Variable v in m_Scope.Variables.Values)
				if (v.InCell)
					Emit(Op.NextCell, v.Register, 0, 0);

			// i++ and i < n are one instruction.
			var up = f.Update as UpdateExpression;
			var test = f.Test as BinaryExpression;
			Variable counter = up != null && up.Operator == Operator.Increment && up.Argument is Identifier ? m_Scope.Find(((Identifier)up.Argument).Name) : null;

			if (counter != null && !counter.InCell && counter.Function == m_Function && test != null && test.Operator == Operator.LessThan && test.Left is Identifier
				&& m_Scope.Find(((Identifier)test.Left).Name) == counter && !Mentions(test.Right, counter.Name))
			{
				int limit = Operand(test.Right);
				Emit(Op.LoopLt, counter.Register, limit, body);
			}
			else
			{
				if (f.Update != null)
					Effect(f.Update);

				m_Next = save;

				if (f.Test == null)
					Emit(Op.Jmp, 0, 0, body);
				else
				{
					var yes = new List<int>();
					Condition(f.Test, true, yes);
					Patch(yes, body);
				}
			}

			Patch(loop.Breaks, Here);
			m_Loops.Pop();
			m_Scope = outer;
		}

		void ForOf(ForOfStatement f)
		{
			Scope outer = m_Scope;
			int state = Temporary(2);
			Expr(f.Right, state);
			Emit(Op.ForOfPrep, state, 0, 0);
			var loop = new Loop();
			m_Loops.Push(loop);
			int begin = Here;
			EnterScope(m_Scopes.Scopes[f]); // each iteration has its own variables
			Variable v = m_Scope.Find(((Identifier)((VariableDeclaration)f.Left).Declarations[0].Id).Name);
			int save = m_Next, to = v.InCell ? Temporary() : v.Register;
			loop.Breaks.Add(Emit(Op.ForOf, state, to, 0));

			if (v.InCell)
				Write(v, to, true);

			m_Next = save;
			Statement(f.Body);
			Patch(loop.Continues, Here);
			Emit(Op.Jmp, 0, 0, begin);
			Patch(loop.Breaks, Here);
			m_Loops.Pop();
			m_Scope = outer;
		}

		void Class(ClassDeclaration c)
		{
			var code = new ClassCode { Name = c.Id.Name };
			var names = new List<string>();
			var functions = new List<int>();
			var statics = new List<bool>();

			foreach (Node n in c.Body.Body)
			{
				var m = (MethodDefinition)n;

				if (m.Computed || m.Kind != PropertyKind.Method && m.Kind != PropertyKind.Constructor)
					throw new NotSupportedException("a member of a class of the kind " + m.Kind);

				string name = ((Identifier)m.Key).Name;
				var f = (FunctionExpression)m.Value;
				m_Functions.Add(Function(m_Scopes, this, f, name, f.Params, f.Body));

				if (m.Kind == PropertyKind.Constructor)
					code.Constructor = m_Functions.Count - 1;
				else
				{
					names.Add(name);
					functions.Add(m_Functions.Count - 1);
					statics.Add(m.Static);
				}
			}

			if (code.Constructor < 0)
			{
				m_Functions.Add(new FunctionCode { Name = code.Name, Code = new[] { new Instr { Op = Op.Ret, A = -1 } }, K = new Value[1], Captures = new Capture[0], FrameSize = 2 });
				code.Constructor = m_Functions.Count - 1;
			}

			code.Names = names.ConvertAll(string.Intern).ToArray();
			code.Functions = functions.ToArray();
			code.Statics = statics.ToArray();
			m_Classes.Add(code);
			Variable v = m_Scope.Find(c.Id.Name);
			int to = v.InCell ? Temporary() : v.Register;
			Emit(Op.Class, to, m_Classes.Count - 1, 0);

			if (v.InCell)
				Write(v, to, true);
		}

		// ---- conditions ----

		// Jumps when the truth of e is `when`.
		void Condition(Node e, bool when, List<int> jumps)
		{
			int save = m_Next;
			var u = e as UnaryExpression;
			var l = e as LogicalExpression;
			var b = e as BinaryExpression;

			if (u != null && u.Operator == Operator.LogicalNot)
			{
				Condition(u.Argument, !when, jumps);
			}
			else if (l != null && l.Operator != Operator.NullishCoalescing)
			{
				if (l.Operator == Operator.LogicalOr == when)
				{
					Condition(l.Left, when, jumps);
					Condition(l.Right, when, jumps);
				}
				else
				{
					var over = new List<int>();
					Condition(l.Left, !when, over);
					Condition(l.Right, when, jumps);
					Patch(over, Here);
				}
			}
			else if (b != null && !(b is LogicalExpression) && Comparison(b.Operator) >= 0)
			{
				int left = OperandBefore(b.Left, b.Right), right = Operand(b.Right);

				switch (b.Operator)
				{
					case Operator.LessThan: jumps.Add(Emit(when ? Op.LtJt : Op.LtJf, left, right, 0)); break;
					case Operator.LessThanOrEqual: jumps.Add(Emit(when ? Op.LeJt : Op.LeJf, left, right, 0)); break;
					case Operator.GreaterThan: jumps.Add(Emit(when ? Op.LtJt : Op.LtJf, right, left, 0)); break;
					case Operator.GreaterThanOrEqual: jumps.Add(Emit(when ? Op.LeJt : Op.LeJf, right, left, 0)); break;
					case Operator.StrictEquality: jumps.Add(Emit(when ? Op.EqJt : Op.EqJf, left, right, 0)); break;
					case Operator.StrictInequality: jumps.Add(Emit(when ? Op.EqJf : Op.EqJt, left, right, 0)); break;
					case Operator.Equality: jumps.Add(Emit(when ? Op.LooseJt : Op.LooseJf, left, right, 0)); break;
					default: jumps.Add(Emit(when ? Op.LooseJf : Op.LooseJt, left, right, 0)); break;
				}
			}
			else
			{
				jumps.Add(Emit(when ? Op.JmpT : Op.JmpF, Expr(e, -1), 0, 0));
			}

			m_Next = save;
		}

		static int Comparison(Operator o)
		{
			switch (o)
			{
				case Operator.LessThan:
				case Operator.LessThanOrEqual:
				case Operator.GreaterThan:
				case Operator.GreaterThanOrEqual:
				case Operator.StrictEquality:
				case Operator.StrictInequality:
				case Operator.Equality:
				case Operator.Inequality:
					return 0;
			}

			return -1;
		}

		// ---- expressions ----

		static bool Mentions(Node n, string name)
		{
			if (n == null)
				return false;

			if (n is Identifier)
				return ((Identifier)n).Name == name;

			foreach (Node child in n.ChildNodes)
				if (Mentions(child, name))
					return true;

			return false;
		}

		static bool Assigns(Node n, string name)
		{
			if (n == null)
				return false;

			if (n is AssignmentExpression && Mentions(((AssignmentExpression)n).Left, name) || n is UpdateExpression && Mentions(n, name))
				return true;

			foreach (Node child in n.ChildNodes)
				if (Assigns(child, name))
					return true;

			return false;
		}

		int Operand(Node e)
		{
			Value v;

			if (IsConstant(e, out v))
				return ~Constant(v);

			return IsUndefined(e) ? ~Constant(Value.Undefined) : Expr(e, -1);
		}

		// An operand that is read after `then` has run: i + (i = 5) wants the old i.
		int OperandBefore(Node e, Node then)
		{
			int r = Operand(e);

			string name = r >= 0 ? VariableIn(r) : null;

			if (name != null && Assigns(then, name))
			{
				int copy = Temporary();
				Emit(Op.Move, copy, r, 0);
				return copy;
			}

			return r;
		}

		// The variable whose register it is. The value of c = (n = 1) can be in the register of n.
		string VariableIn(int register)
		{
			for (Scope s = m_Scope; s != null && s.Function == m_Function; s = s.Parent)
				foreach (Variable v in s.Variables.Values)
					if (v.Register == register && !v.InCell)
						return v.Name;

			return null;
		}

		int RegisterBefore(Node e, Node then)
		{
			int r = OperandBefore(e, then);

			if (r < 0)
			{
				int to = Temporary();
				Emit(Op.LoadK, to, ~r, 0);
				return to;
			}

			return r;
		}

		// For what it does, not for its value.
		void Effect(Node e)
		{
			var u = e as UpdateExpression;

			if (u != null && u.Argument is Identifier)
				Update(u, -1, true);
			else
				Expr(e, -1);
		}

		static int Bits(Operator o)
		{
			switch (o)
			{
				case Operator.BitwiseAnd: return 0;
				case Operator.BitwiseOr: return 1;
				case Operator.BitwiseXor: return 2;
				case Operator.LeftShift: return 3;
				case Operator.RightShift: return 4;
				case Operator.UnsignedRightShift: return 5;
			}

			return -1;
		}

		static int Arithmetic(Operator o)
		{
			switch (o)
			{
				case Operator.Addition: case Operator.AdditionAssignment: return 0;
				case Operator.Subtraction: case Operator.SubtractionAssignment: return 1;
				case Operator.Multiplication: case Operator.MultiplicationAssignment: return 2;
				case Operator.Division: case Operator.DivisionAssignment: return 3;
				case Operator.Remainder: case Operator.RemainderAssignment: return 4;
			}

			throw new NotSupportedException("the operator " + o);
		}

		// The value of e in the register `to`, or with -1 in any: that of a variable, or a new one.
		int Expr(Node e, int to)
		{
			Value k;

			if (IsConstant(e, out k))
			{
				if (to < 0)
					to = Temporary();

				Emit(Op.LoadK, to, Constant(k), 0);
				return to;
			}

			if (e is Identifier)
				return Read((Identifier)e, to);

			if (e is ThisExpression)
			{
				if (to < 0)
					return 0;

				Emit(Op.Move, to, 0, 0);
				return to;
			}

			if (e is AssignmentExpression)
			{
				int next = m_Next, r = Assignment((AssignmentExpression)e, to);
				m_Next = r < next ? next : r + 1;
				return r;
			}

			if (to < 0)
				to = Temporary();

			int save = m_Next;

			switch (e)
			{
				case UpdateExpression u:
					Update(u, to, false);
					break;
				case LogicalExpression l:
					{
						if (l.Operator == Operator.NullishCoalescing)
							throw new NotSupportedException("??");

						int left = Expr(l.Left, l.Left is Identifier ? -1 : to);
						int over = Emit(Op.OrJmp, to, left, 0, l.Operator == Operator.LogicalOr ? 1 : 0);
						m_Next = save;
						Expr(l.Right, to);
						Patch(over, Here);
					}
					break;
				case BinaryExpression b:
					Binary(b, to);
					break;
				case UnaryExpression u:
					Emit(u.Operator == Operator.LogicalNot ? Op.Not : u.Operator == Operator.UnaryNegation ? Op.Neg : u.Operator == Operator.UnaryPlus ? Op.ToNumber
						: throw new NotSupportedException("the operator " + u.Operator), to, Expr(u.Argument, -1), 0);
					break;
				case ConditionalExpression c:
					{
						var no = new List<int>();
						Condition(c.Test, false, no);
						Expr(c.Consequent, to);
						int over = Emit(Op.Jmp, 0, 0, 0);
						Patch(no, Here);
						m_Next = save;
						Expr(c.Alternate, to);
						Patch(over, Here);
					}
					break;
				case MemberExpression m:
					{
						if (m.Optional)
							throw new NotSupportedException("?.");

						int o = m.Computed ? RegisterBefore(m.Object, m.Property) : Expr(m.Object, -1);
						Member(m, o, to);
					}
					break;
				case CallExpression c:
					Call(c, to);
					break;
				case NewExpression n:
					{
						int f = Temporary(2);
						Expr(n.Callee, f);
						Emit(Op.New, f, to, 0, Arguments(n.Arguments));
					}
					break;
				case FunctionExpression f:
					m_Functions.Add(Function(m_Scopes, this, f, "", f.Params, f.Body));
					Emit(Op.Closure, to, m_Functions.Count - 1, 0);
					break;
				case ArrayExpression a:
					{
						for (int done = 0; done == 0 || done < a.Elements.Count;)
						{
							int first = m_Next, count = Math.Min(50, a.Elements.Count - done);

							for (int x = 0; x < count; x++)
							{
								Node element = a.Elements[done + x];

								if (element == null || element is SpreadElement)
									throw new NotSupportedException("a hole or ... in an array literal");

								Expr(element, Temporary());
							}

							Emit(done == 0 ? Op.NewArray : Op.AddItems, to, first, count);
							done += Math.Max(count, 1);
							m_Next = save;
						}
					}
					break;
				case ObjectExpression o:
					{
						int first = m_Next;
						var keys = new List<string>();

						foreach (Node n in o.Properties)
						{
							var p = n as Property;
							string key = p == null || p.Computed || p.Kind != PropertyKind.Init ? null : p.Key is Identifier ? ((Identifier)p.Key).Name : p.Key is StringLiteral ? ((StringLiteral)p.Key).Value : null;

							if (key == null || keys.Contains(key) || key == "__proto__" || key.Length > 0 && key[0] >= '0' && key[0] <= '9')
								throw new NotSupportedException("a key like this in an object literal");

							keys.Add(string.Intern(key));
							Expr(p.Value, Temporary());
						}

						m_Objects.Add(new ObjectLiteral { Keys = keys.ToArray() });
						Emit(Op.NewObject, to, first, m_Objects.Count - 1);
					}
					break;
				case RegExpLiteral r:
					{
						Value v = default(Value);
						v.Object = new RegExpProgram(r.RegExp.Pattern, r.RegExp.Flags);
						v.Type = Tag.Hole;
						Emit(Op.RegExp, to, Constant(v), 0);
					}
					break;
				default:
					throw new NotSupportedException("an expression of the kind " + e.Type);
			}

			m_Next = save;
			return to;
		}

		void Member(MemberExpression m, int o, int to)
		{
			if (m.Computed)
			{
				Emit(Op.GetElem, to, o, Operand(m.Property));
				return;
			}

			string name = ((Identifier)m.Property).Name;
			Emit(name == "length" ? Op.GetLength : Op.GetField, to, o, Cache(name));
		}

		static bool IsText(Node e)
		{
			var b = e as BinaryExpression;
			return e is StringLiteral || b != null && !(b is LogicalExpression) && b.Operator == Operator.Addition && (IsText(b.Left) || IsText(b.Right));
		}

		void Binary(BinaryExpression b, int to)
		{
			if (Comparison(b.Operator) >= 0)
			{
				int l = OperandBefore(b.Left, b.Right), r = Operand(b.Right);

				switch (b.Operator)
				{
					case Operator.LessThan: Emit(Op.CmpLt, to, l, r); return;
					case Operator.LessThanOrEqual: Emit(Op.CmpLe, to, l, r); return;
					case Operator.GreaterThan: Emit(Op.CmpLt, to, r, l); return;
					case Operator.GreaterThanOrEqual: Emit(Op.CmpLe, to, r, l); return;
					case Operator.StrictEquality: Emit(Op.CmpEq, to, l, r); return;
					case Operator.StrictInequality: Emit(Op.CmpEq, to, l, r, 1); return;
					default: throw new NotSupportedException("== as a value");
				}
			}

			int bits = Bits(b.Operator);

			if (bits >= 0)
			{
				int l = OperandBefore(b.Left, b.Right);
				Emit(Op.Bits, to, l, Operand(b.Right), bits);
				return;
			}

			int op = Arithmetic(b.Operator);

			if (op == 0 && IsText(b))
			{
				// ((a + "x") + b) + c is one text from the first text on: the left spine, as long as one of its first two is a text.
				var parts = new List<Node>();
				Node n = b;

				while (true)
				{
					var x = n as BinaryExpression;

					if (x == null || x is LogicalExpression || x.Operator != Operator.Addition || !IsText(x.Left) && !IsText(x.Right))
						break;

					parts.Insert(0, x.Right);
					n = x.Left;
				}

				parts.Insert(0, n);

				if (parts.Count < 100)
				{
					int first = m_Next;

					foreach (Node p in parts)
						Expr(p, Temporary());

					Emit(Op.Concat, to, first, parts.Count);
					return;
				}
			}

			int left = RegisterBefore(b.Left, b.Right), right = Operand(b.Right);

			if (right < 0 && m_K[~right].Type == Tag.Number)
				Emit((Op)((int)Op.AddRK + op), to, left, ~right);
			else
			{
				if (right < 0)
				{
					int copy = Temporary();
					Emit(Op.LoadK, copy, ~right, 0);
					right = copy;
				}

				Emit((Op)((int)Op.AddRR + op), to, left, right);
			}
		}

		// op with a register on the left.
		void Compute(int op, int to, int left, Node value)
		{
			int right = Operand(value);

			if (right < 0 && m_K[~right].Type == Tag.Number)
				Emit((Op)((int)Op.AddRK + op), to, left, ~right);
			else
				Emit((Op)((int)Op.AddRR + op), to, left, right < 0 ? Expr(value, -1) : right);
		}

		int Assignment(AssignmentExpression a, int to)
		{
			int op = a.Operator == Operator.Assignment ? -1 : Arithmetic(a.Operator);

			if (a.Left is Identifier)
			{
				var id = (Identifier)a.Left;
				Variable v = m_Scope.Find(id.Name);

				if (v == null)
					throw new NotSupportedException("an assignment to a global");

				bool direct = v.Function == m_Function && !v.InCell && v.Kind != VariableKind.Const;
				int r;

				if (op >= 0)
				{
					int old = Read(id, -1);

					if (direct && Assigns(a.Right, id.Name))
					{
						int copy = Temporary();
						Emit(Op.Move, copy, old, 0);
						old = copy;
					}

					r = direct ? v.Register : Temporary();
					Compute(op, r, old, a.Right);
				}
				else if (direct && (!Mentions(a.Right, id.Name) || a.Right is BinaryExpression && !(a.Right is LogicalExpression) || a.Right is CallExpression || a.Right is MemberExpression || a.Right is NewExpression
					|| a.Right is LogicalExpression && ((LogicalExpression)a.Right).Left is Identifier && !Mentions(((LogicalExpression)a.Right).Right, id.Name)))
				{
					// These write their register last, after they have read the old value.
					return Expr(a.Right, v.Register) == v.Register && to >= 0 && to != v.Register ? Move(to, v.Register) : v.Register;
				}
				else
					r = Operand(a.Right);

				Write(v, r, false);

				if (r < 0)
				{
					if (to < 0)
						to = Temporary();

					Emit(Op.LoadK, to, ~r, 0);
					return to;
				}

				return to >= 0 && to != r ? Move(to, r) : r;
			}

			var m = a.Left as MemberExpression;

			if (m == null)
				throw new NotSupportedException("an assignment to a pattern");

			int o = RegisterBefore(m.Object, m.Computed ? (Node)new SequenceExpression(NodeList.From(new[] { m.Property as Expression, a.Right })) : a.Right);
			int key = m.Computed ? OperandBefore(m.Property, a.Right) : Cache(((Identifier)m.Property).Name);
			int value;

			if (op >= 0)
			{
				value = Temporary();
				Member(m, o, value);
				Compute(op, value, value, a.Right);
			}
			else
				value = Operand(a.Right);

			if (m.Computed)
				Emit(Op.SetElem, o, key, value);
			else
				Emit(Op.SetField, o, key, value);

			if (value < 0)
			{
				if (to < 0)
					return 0; // nobody asks: a statement

				Emit(Op.LoadK, to, ~value, 0);
				return to;
			}

			return to >= 0 && to != value ? Move(to, value) : value;
		}

		int Move(int to, int from)
		{
			Emit(Op.Move, to, from, 0);
			return to;
		}

		void Update(UpdateExpression u, int to, bool effect)
		{
			int by = u.Operator == Operator.Increment ? 1 : -1;
			var id = u.Argument as Identifier;
			Variable v = id != null ? m_Scope.Find(id.Name) : null;

			if (v == null)
				throw new NotSupportedException("++ of something else than a variable");

			int save = m_Next;
			bool direct = v.Function == m_Function && !v.InCell && v.Kind != VariableKind.Const;
			int r = direct ? v.Register : Read(id, Temporary());

			if (!effect && !u.Prefix)
				Emit(Op.ToNumber, to, r, 0);

			Emit(Op.Inc, r, 0, 0, by);

			if (!direct)
				Write(v, r, false);

			if (!effect && u.Prefix)
				Emit(Op.Move, to, r, 0);

			m_Next = save;
		}

		// The arguments follow the function and its this. The number of them, or ~n when the last is a list.
		int Arguments(NodeList<Expression> arguments)
		{
			for (int k = 0; k < arguments.Count; k++)
			{
				Node e = arguments[k];
				int r = Temporary();

				if (e is SpreadElement)
				{
					if (k < arguments.Count - 1)
						throw new NotSupportedException("... before another argument");

					Expr(((SpreadElement)e).Argument, r);
					Emit(Op.Spread, r, 0, 0);
					return ~k;
				}

				Expr(e, r);
			}

			if (arguments.Count > 120)
				throw new NotSupportedException("a call with so many arguments");

			return arguments.Count;
		}

		void Call(CallExpression c, int to)
		{
			if (c.Optional)
				throw new NotSupportedException("?.");

			int f = Temporary(2);
			Node callee = c.Callee;

			while (callee is ParenthesizedExpression)
				callee = ((ParenthesizedExpression)callee).Expression;

			var m = callee as MemberExpression;

			if (m != null)
			{
				int save = m_Next;

				if (m.Computed)
				{
					Expr(m.Object, f + 1);
					Emit(Op.GetElem, f, f + 1, Operand(m.Property));
				}
				else
					Emit(Op.Self, f, Expr(m.Object, -1), Cache(((Identifier)m.Property).Name));

				m_Next = save;
			}
			else
				Expr(callee, f);

			Emit(Op.Call, f, to, m == null ? 1 : 0, Arguments(c.Arguments));
		}
	}
}
