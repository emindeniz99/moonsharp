// The nodes of a tree again for the next one.
//
// Nearly every function of a text is only checked when it is loaded (Parser.Late.cs), and then its tree has done its work. The nodes that a text has most of go
// into the next function, so a load makes about as many as its longest function has, and the collector has little to do. From the compiler of a late function the
// whole tree comes back.
using System;

namespace JsEngine.Parsing
{
	enum Pool : byte
	{
		Identifier, Member, Call, Number, String, Binary, Assignment, Statement, Return, If, Block, Declaration, Declarator, Unary, Property, Conditional, This,
		Expressions1, Expressions2, Expressions3, Statements1, Statements2, Statements3, // arrays of so many
		Scope, Variable, // the compiler, late functions and evals keep these, so only those of a checked function come back
	}

	/// <summary>What a parser works in, for the next one. An engine holds it weakly between two of them.</summary>
	internal sealed class ParserRoom
	{
		public const int Pools = (int)Pool.Variable + 1, Few = 3;
		public readonly NodePool[] Nodes = new NodePool[(int)Pool.Statements3 + 1];
		public Scope[] Scopes = new Scope[16];
		public Variable[] Variables = new Variable[16];
		public readonly int[] Count = new int[Pools], Used = new int[Pools];
		public char[] Chars;

		// What a parser counts itself.
		public Identifier[] Uses = new Identifier[256];
		public Scope[] UsedIn = new Scope[256], Opened = new Scope[16];
		public Held[] Stack = new Held[32];

		public ParserRoom()
		{
			for (int k = 0; k < Nodes.Length; k++)
				Nodes[k] = new NodePool();
		}

		/// <summary>No tree that was made here is looked at any more.</summary>
		public void Reset()
		{
			Array.Clear(Used, 0, Pools);
			Count[(int)Pool.Scope] = Count[(int)Pool.Variable] = 0;
		}

		public char[] CharsFor(string source)
		{
			if (Chars == null || Chars.Length <= source.Length)
				Chars = new char[source.Length + 1];

			return Chars;
		}
	}

	/// <summary>A node in an array: to put it there does not ask whether the array is one of nodes.</summary>
	internal struct Held { public Node Node; }

	internal struct HeldList { public Expression[] Expressions; public Statement[] Statements; }

	/// <summary>A class and no array of arrays: the first use of such a type costs IL2CPP a million instructions.</summary>
	internal sealed class NodePool
	{
		public Held[] Nodes = new Held[16];
		public HeldList[] Lists; // of a pool of lists
	}

	internal sealed partial class Parser
	{
		static readonly Expression[] s_NoExpressions = new Expression[0];
		static readonly Statement[] s_NoStatements = new Statement[0];

		readonly ParserRoom m_Room; // null: the tree stays
		int[] m_Marks = new int[4 * ParserRoom.Pools];
		int m_MarkCount;

		// They may have grown.
		void KeepLists()
		{
			if (m_Room == null)
				return;

			m_Room.Uses = m_Refs;
			m_Room.UsedIn = m_RefScopes;
			m_Room.Opened = m_Scopes;
			m_Room.Stack = m_Stack;
		}

		Node Again(Pool kind)
		{
			if (m_Room == null)
				return null;

			int[] used = m_Room.Used;
			int at = used[(int)kind];

			if (at >= m_Room.Count[(int)kind])
				return null;

			used[(int)kind] = at + 1;
			return m_Room.Nodes[(int)kind].Nodes[at].Node;
		}

		void Keep(Pool kind, Node n)
		{
			if (m_Room == null)
				return;

			ref Held[] nodes = ref m_Room.Nodes[(int)kind].Nodes;
			int at = m_Room.Count[(int)kind]++;

			if (at == nodes.Length)
				Array.Resize(ref nodes, 2 * at);

			nodes[at].Node = n;
			m_Room.Used[(int)kind] = at + 1;
		}

		// At the start of a function: how many nodes are in use. The end gives the place of these marks back, and then those of the function can be used again.
		int Mark()
		{
			int at = m_MarkCount;

			if (m_Room == null)
				return at;

			if (at + ParserRoom.Pools > m_Marks.Length)
				Array.Resize(ref m_Marks, 2 * m_Marks.Length);

			Array.Copy(m_Room.Used, 0, m_Marks, at, ParserRoom.Pools);
			m_MarkCount = at + ParserRoom.Pools;
			return at;
		}

		void BackTo(int mark)
		{
			if (m_Room == null)
				return;

			Array.Copy(m_Marks, mark, m_Room.Used, 0, ParserRoom.Pools);
			m_Room.Used[(int)Pool.Scope]++; // the function's own is the first one, and stays
		}

		Identifier NewIdentifier(string name)
		{
			var n = (Identifier)Again(Pool.Identifier);

			if (n == null)
				Keep(Pool.Identifier, n = new Identifier());
			else
			{
				n.Variable = null;
				n.Parenthesized = n.Written = n.Dynamic = n.PassesCatch = n.IsKept = false;
			}

			n.Name = name;

			return n;
		}

		MemberExpression NewMember(Expression of, bool computed)
		{
			var n = (MemberExpression)Again(Pool.Member);

			if (n == null)
				Keep(Pool.Member, n = new MemberExpression());
			else
			{
				n.Name = null;
				n.Property = null;
				n.NameStart = 0;
				n.Parenthesized = false; // Optional: only new ones have that
			}

			n.Object = of;
			n.Computed = computed;

			return n;
		}

		CallExpression NewCall(NodeKind kind)
		{
			var n = (CallExpression)Again(Pool.Call);

			if (n == null)
				Keep(Pool.Call, n = new CallExpression(kind));
			else
			{
				n.Kind = kind;
				n.Callee = null;
				n.Arguments = null;
				n.Eval = null;
				n.Parenthesized = false; // Optional: only new ones have that
			}

			return n;
		}

		NumericLiteral NewNumber(double value)
		{
			var n = (NumericLiteral)Again(Pool.Number);

			if (n == null)
				Keep(Pool.Number, n = new NumericLiteral());
			else
				n.Parenthesized = false;

			n.Value = value;

			return n;
		}

		StringLiteral NewString(string value, bool octal)
		{
			var n = (StringLiteral)Again(Pool.String);

			if (n == null)
				Keep(Pool.String, n = new StringLiteral());
			else
				n.Parenthesized = false;

			n.Value = value;
			n.LegacyOctal = octal;

			return n;
		}

		BinaryExpression NewBinary(NodeKind kind, Operator op, Expression left, Expression right)
		{
			var n = (BinaryExpression)Again(Pool.Binary);

			if (n == null)
				Keep(Pool.Binary, n = new BinaryExpression(kind));
			else
			{
				n.Kind = kind;
				n.Parenthesized = false;
			}

			n.Operator = op;
			n.Left = left;
			n.Right = right;

			return n;
		}

		AssignmentExpression NewAssignment(Operator op)
		{
			var n = (AssignmentExpression)Again(Pool.Assignment);

			if (n == null)
				Keep(Pool.Assignment, n = new AssignmentExpression());
			else
			{
				n.Left = n.Right = null;
				n.Parenthesized = false;
			}

			n.Operator = op;

			return n;
		}

		ExpressionStatement NewStatement(Expression of)
		{
			var n = (ExpressionStatement)Again(Pool.Statement);

			if (n == null)
				Keep(Pool.Statement, n = new ExpressionStatement());
			else
				n.Directive = null;

			n.Expression = of;

			return n;
		}

		ReturnStatement NewReturn()
		{
			var n = (ReturnStatement)Again(Pool.Return);

			if (n == null)
				Keep(Pool.Return, n = new ReturnStatement());
			else
				n.Argument = null;

			return n;
		}

		IfStatement NewIf()
		{
			var n = (IfStatement)Again(Pool.If);

			if (n == null)
				Keep(Pool.If, n = new IfStatement());
			else
			{
				n.Test = null;
				n.Consequent = n.Alternate = null;
			}

			return n;
		}

		BlockStatement NewBlock()
		{
			var n = (BlockStatement)Again(Pool.Block);

			if (n == null)
				Keep(Pool.Block, n = new BlockStatement());
			else
			{
				n.Body = null;
				n.Scope = null;
			}

			return n;
		}

		VariableDeclaration NewDeclaration(DeclarationKind kind)
		{
			var n = (VariableDeclaration)Again(Pool.Declaration);

			if (n == null)
				Keep(Pool.Declaration, n = new VariableDeclaration());
			else
				n.Declarations = null;

			n.DeclarationKind = kind;

			return n;
		}

		VariableDeclarator NewDeclarator()
		{
			var n = (VariableDeclarator)Again(Pool.Declarator);

			if (n == null)
				Keep(Pool.Declarator, n = new VariableDeclarator());
			else
			{
				n.Id = null;
				n.Init = null;
			}

			return n;
		}

		UnaryExpression NewUnary(NodeKind kind, Operator op, bool prefix)
		{
			var n = (UnaryExpression)Again(Pool.Unary);

			if (n == null)
				Keep(Pool.Unary, n = new UnaryExpression(kind));
			else
			{
				n.Kind = kind;
				n.Argument = null;
				n.Parenthesized = false;
			}

			n.Operator = op;
			n.Prefix = prefix;

			return n;
		}

		Property NewProperty()
		{
			var n = (Property)Again(Pool.Property);

			if (n == null)
				Keep(Pool.Property, n = new Property());
			else
			{
				n.Key = null;
				n.Value = null;
				n.PropertyKind = PropertyKind.Init;
				n.Computed = n.Shorthand = n.Method = false;
			}

			return n;
		}

		ConditionalExpression NewConditional(Expression test)
		{
			var n = (ConditionalExpression)Again(Pool.Conditional);

			if (n == null)
				Keep(Pool.Conditional, n = new ConditionalExpression());
			else
			{
				n.Consequent = n.Alternate = null;
				n.Parenthesized = false;
			}

			n.Test = test;

			return n;
		}

		ThisExpression NewThis()
		{
			var n = (ThisExpression)Again(Pool.This);

			if (n == null)
				Keep(Pool.This, n = new ThisExpression());
			else
				n.Parenthesized = false;

			return n;
		}

		// ---- lists of a few nodes ----

		Expression[] TakeExpressions(int mark)
		{
			int count = m_Sp - mark;
			Expression[] list = count == 0 ? s_NoExpressions : count > ParserRoom.Few || m_Room == null ? new Expression[count] : ExpressionsAgain(count);

			for (int k = 0; k < count; k++)
				list[k] = (Expression)m_Stack[mark + k].Node;

			m_Sp = mark;
			return list;
		}

		Statement[] TakeStatements(int mark)
		{
			int count = m_Sp - mark;
			Statement[] list = count == 0 ? s_NoStatements : count > ParserRoom.Few || m_Room == null ? new Statement[count] : StatementsAgain(count);

			for (int k = 0; k < count; k++)
				list[k] = (Statement)m_Stack[mark + k].Node;

			m_Sp = mark;
			return list;
		}

		Expression[] ExpressionsAgain(int count)
		{
			int pool = (int)Pool.Expressions1 + count - 1, at = m_Room.Used[pool]++;
			ref HeldList[] lists = ref m_Room.Nodes[pool].Lists;

			if (at < m_Room.Count[pool])
				return lists[at].Expressions;

			Grow(ref lists, at);
			m_Room.Count[pool]++;
			return lists[at].Expressions = new Expression[count];
		}

		Statement[] StatementsAgain(int count)
		{
			int pool = (int)Pool.Statements1 + count - 1, at = m_Room.Used[pool]++;
			ref HeldList[] lists = ref m_Room.Nodes[pool].Lists;

			if (at < m_Room.Count[pool])
				return lists[at].Statements;

			Grow(ref lists, at);
			m_Room.Count[pool]++;
			return lists[at].Statements = new Statement[count];
		}

		static void Grow(ref HeldList[] lists, int at)
		{
			if (lists == null)
				lists = new HeldList[16];
			else if (at == lists.Length)
				Array.Resize(ref lists, 2 * at);
		}

		// ---- scopes and variables ----

		Scope NewScope()
		{
			if (!m_MakesLate)
				return new Scope();

			int at = m_Room.Used[(int)Pool.Scope]++;

			if (at < m_Room.Count[(int)Pool.Scope])
			{
				m_Room.Scopes[at].Clear();
				return m_Room.Scopes[at];
			}

			if (at == m_Room.Scopes.Length)
				Array.Resize(ref m_Room.Scopes, 2 * at);

			m_Room.Count[(int)Pool.Scope]++;
			return m_Room.Scopes[at] = new Scope();
		}

		Variable Add(Scope scope, string name, VariableKind kind, int declared)
		{
			if (!m_MakesLate)
				return scope.Add(new Variable { Name = name, Kind = kind, Declared = declared });

			int at = m_Room.Used[(int)Pool.Variable]++;
			Variable v;

			if (at < m_Room.Count[(int)Pool.Variable])
			{
				v = m_Room.Variables[at];
				v.Clear();
			}
			else
			{
				if (at == m_Room.Variables.Length)
					Array.Resize(ref m_Room.Variables, 2 * at);

				m_Room.Count[(int)Pool.Variable]++;
				m_Room.Variables[at] = v = new Variable();
			}

			v.Name = name;
			v.Kind = kind;
			v.Declared = declared;
			return scope.Add(v);
		}
	}
}
