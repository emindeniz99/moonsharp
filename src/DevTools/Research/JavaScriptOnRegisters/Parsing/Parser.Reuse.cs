// The nodes of a tree again for the next one.
//
// Nearly every function of a text is only checked when it is loaded (Parser.Late.cs), and then its tree has done its work. The nodes that a text has most of go
// into the next function, so a load makes about as many as its longest function has, and the collector has little to do. From the compiler of a late function the
// whole tree comes back.
using System;

namespace JsEngine.Parsing
{
	enum Pool : byte { Identifier, Member, Call, Number, String, Binary, Assignment, Statement, Return, If, Block, Declaration, Declarator, Unary, Property, Conditional, This }

	/// <summary>What a parser works in, for the next one. An engine holds it weakly between two of them.</summary>
	internal sealed class ParserRoom
	{
		public const int Pools = (int)Pool.This + 1;
		public readonly Node[][] Nodes = new Node[Pools][];
		public readonly int[] Count = new int[Pools], Used = new int[Pools];
		public char[] Chars;

		public ParserRoom()
		{
			for (int k = 0; k < Pools; k++)
				Nodes[k] = new Node[16];
		}

		/// <summary>No tree that was made here is looked at any more.</summary>
		public void Reset() { Array.Clear(Used, 0, Pools); }

		public char[] CharsFor(string source)
		{
			if (Chars == null || Chars.Length <= source.Length)
				Chars = new char[source.Length + 1];

			return Chars;
		}
	}

	internal sealed partial class Parser
	{
		readonly ParserRoom m_Room; // null: the tree stays
		int[] m_Marks = new int[4 * ParserRoom.Pools];
		int m_MarkCount;

		Node Again(Pool kind)
		{
			if (m_Room == null)
				return null;

			int[] used = m_Room.Used;
			int at = used[(int)kind];

			if (at >= m_Room.Count[(int)kind])
				return null;

			used[(int)kind] = at + 1;
			return m_Room.Nodes[(int)kind][at];
		}

		void Keep(Pool kind, Node n)
		{
			if (m_Room == null)
				return;

			ref Node[] nodes = ref m_Room.Nodes[(int)kind];
			int at = m_Room.Count[(int)kind]++;

			if (at == nodes.Length)
				Array.Resize(ref nodes, 2 * at);

			nodes[at] = n;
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
			if (m_Room != null)
				Array.Copy(m_Marks, mark, m_Room.Used, 0, ParserRoom.Pools);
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
	}
}
