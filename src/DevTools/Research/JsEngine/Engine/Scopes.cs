using System;
using System.Collections.Generic;
using Acornima.Ast;

namespace JsEngine
{
	enum VariableKind { Var, Let, Const, Function, Parameter }

	sealed class Variable
	{
		public string Name;
		public VariableKind Kind;
		public FunctionScope Function;
		public int Declared; // where the text is after which it can be read
		public bool InCell;  // a closure has it, or it is read before its declaration
		public int Register;
	}

	class Scope
	{
		public Scope Parent;
		public FunctionScope Function;
		public Dictionary<string, Variable> Variables = new Dictionary<string, Variable>();
		public List<FunctionDeclaration> Functions = new List<FunctionDeclaration>();

		public Variable Find(string name)
		{
			for (Scope s = this; s != null; s = s.Parent)
			{
				Variable v;

				if (s.Variables.TryGetValue(name, out v))
					return v;
			}

			return null;
		}
	}

	sealed class FunctionScope : Scope
	{
		public FunctionScope() { Function = this; }
	}

	// The first walk: the scopes with their variables, and which of them closures share.
	sealed class Analysis
	{
		struct Reference
		{
			public string Name;
			public Scope From;
			public int At;
		}

		public readonly Dictionary<Node, Scope> Scopes = new Dictionary<Node, Scope>();
		readonly List<Reference> m_References = new List<Reference>();

		public Analysis(Script script)
		{
			var top = new FunctionScope();
			Scopes[script] = top;

			foreach (Node n in script.Body)
				Visit(n, top);

			// After the walk, because a name can be declared after its use.
			foreach (Reference r in m_References)
			{
				Variable v = r.From.Find(r.Name);

				if (v == null)
					continue;

				if (v.Function != r.From.Function || ((v.Kind == VariableKind.Let || v.Kind == VariableKind.Const) && r.At < v.Declared))
					v.InCell = true;
			}
		}

		static Variable Declare(Scope scope, string name, VariableKind kind, int declared)
		{
			if (kind == VariableKind.Var)
				scope = scope.Function;

			Variable v;

			if (!scope.Variables.TryGetValue(name, out v))
				scope.Variables[name] = v = new Variable { Name = name, Kind = kind, Function = scope.Function, Declared = declared };

			return v;
		}

		Scope Inner(Node n, Scope parent)
		{
			return Scopes[n] = new Scope { Parent = parent, Function = parent.Function };
		}

		void VisitFunction(Node n, NodeList<Node> parameters, FunctionBody body, Scope parent)
		{
			var scope = new FunctionScope { Parent = parent };
			Scopes[n] = scope;

			foreach (Node p in parameters)
			{
				Node name = p is RestElement ? ((RestElement)p).Argument : p;

				if (!(name is Identifier))
					throw new NotSupportedException("a parameter of the kind " + p.Type);

				Declare(scope, ((Identifier)name).Name, VariableKind.Parameter, 0);
			}

			foreach (Node s in body.Body)
				Visit(s, scope);
		}

		void Pattern(Node pattern, Scope scope, VariableKind kind, int declared)
		{
			if (pattern is Identifier)
			{
				Declare(scope, ((Identifier)pattern).Name, kind, declared);
				return;
			}

			var o = pattern as ObjectPattern;

			if (o == null)
				throw new NotSupportedException("a pattern of the kind " + pattern.Type);

			foreach (Node p in o.Properties)
				Pattern(((Property)p).Value, scope, kind, declared);
		}

		void Visit(Node n, Scope scope)
		{
			if (n == null)
				return;

			switch (n)
			{
				case Identifier id:
					m_References.Add(new Reference { Name = id.Name, From = scope, At = n.Range.Start });
					return;
				case FunctionDeclaration f:
					Declare(scope, f.Id.Name, VariableKind.Function, 0);
					scope.Functions.Add(f);
					VisitFunction(n, f.Params, f.Body, scope);
					return;
				case FunctionExpression f:
					if (f.Id != null)
						throw new NotSupportedException("a function expression with a name");

					VisitFunction(n, f.Params, f.Body, scope);
					return;
				case ClassDeclaration c:
					if (c.SuperClass != null)
						throw new NotSupportedException("extends");

					Declare(scope, c.Id.Name, VariableKind.Let, n.Range.End);

					foreach (Node m in c.Body.Body)
						Visit(((MethodDefinition)m).Value, scope);

					return;
				case VariableDeclaration d:
					foreach (VariableDeclarator v in d.Declarations)
					{
						Pattern(v.Id, scope, d.Kind == VariableDeclarationKind.Var ? VariableKind.Var : d.Kind == VariableDeclarationKind.Const ? VariableKind.Const : VariableKind.Let, v.Range.End);
						Visit(v.Init, scope);
					}

					return;
				case TryStatement t:
					Visit(t.Block, scope);

					if (t.Handler != null)
					{
						Scope caught = Inner(t.Handler, scope);

						if (t.Handler.Param != null)
							Pattern(t.Handler.Param, caught, VariableKind.Let, 0);

						Visit(t.Handler.Body, caught);
					}

					Visit(t.Finalizer, scope);
					return;
				case BlockStatement b:
					{
						Scope inner = Inner(n, scope);

						foreach (Node s in b.Body)
							Visit(s, inner);
					}
					return;
				case ForStatement _:
				case ForOfStatement _:
					scope = Inner(n, scope);
					break;
				case MemberExpression m:
					Visit(m.Object, scope);

					if (m.Computed)
						Visit(m.Property, scope);

					return;
				case ObjectExpression o:
					foreach (Node p in o.Properties)
					{
						if (((Property)p).Computed)
							Visit(((Property)p).Key, scope);

						Visit(((Property)p).Value, scope);
					}

					return;
			}

			foreach (Node child in n.ChildNodes)
				Visit(child, scope);
		}
	}
}
