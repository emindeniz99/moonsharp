// TypeScript: a type is read and dropped in the same pass, and nothing of it reaches the tree. What has code gets a
// node: enum, namespace, a parameter that is a field, import = and export =.
//
// Three places cannot know from one token whether a type follows, and try: the result type of an arrow function
// `(a): T => a`, the type arguments of a call `f<T>(a)`, and a generic arrow function `<T>(a) => a`. A try that
// fails goes back to the token where it began (Rewind).
using System.Collections.Generic;

namespace JsEngine.Parsing
{
	internal sealed partial class Parser
	{
		string n_type, n_interface, n_declare, n_abstract, n_namespace, n_module, n_global, n_implements, n_satisfies, n_is,
			n_asserts, n_keyof, n_unique, n_readonly, n_infer, n_public, n_private, n_protected, n_override, n_require, n_out;

		void InternTypeScriptNames()
		{
			n_type = m_Names.Intern("type"); n_interface = m_Names.Intern("interface"); n_declare = m_Names.Intern("declare");
			n_abstract = m_Names.Intern("abstract"); n_namespace = m_Names.Intern("namespace"); n_module = m_Names.Intern("module");
			n_global = m_Names.Intern("global"); n_implements = m_Names.Intern("implements"); n_satisfies = m_Names.Intern("satisfies");
			n_is = m_Names.Intern("is"); n_asserts = m_Names.Intern("asserts"); n_keyof = m_Names.Intern("keyof");
			n_unique = m_Names.Intern("unique"); n_readonly = m_Names.Intern("readonly"); n_infer = m_Names.Intern("infer");
			n_public = m_Names.Intern("public"); n_private = m_Names.Intern("private"); n_protected = m_Names.Intern("protected");
			n_override = m_Names.Intern("override"); n_require = m_Names.Intern("require"); n_out = m_Names.Intern("out");
		}

		// Back to a token that was saved while there was no error.
		void Rewind(in LexerState state, int depth)
		{
			L.Restore(state);
			L.Error = null;
			m_Depth = depth;
		}

		// ---- types -------------------------------------------------------------------------------------------------

		/// <summary>The token is the colon before a type.</summary>
		void SkipTypeAnnotation()
		{
			Expect(T.Colon);
			SkipType();
		}

		void SkipReturnType() { SkipTypeAnnotation(); }

		void SkipType()
		{
			if (!Enter())
				return;

			if (L.Kind == T.Bar || L.Kind == T.Amp)
				L.Next();

			SkipTypeOperand();

			while (L.Kind == T.Bar || L.Kind == T.Amp)
			{
				L.Next();
				SkipTypeOperand();
			}

			// A extends B ? C : D
			if (L.Kind == T.Extends && !L.NewlineBefore)
			{
				L.Next();
				SkipType();
				Expect(T.Question);
				SkipType();
				Expect(T.Colon);
				SkipType();
			}

			m_Depth--;
		}

		// From an opening bracket to the one that closes it. What stands between is not looked at.
		void SkipBalanced()
		{
			int depth = 0;

			for (; ; )
			{
				switch (L.Kind)
				{
					case T.LParen: case T.LBracket: case T.LBrace:
						depth++;
						break;
					case T.RParen: case T.RBracket: case T.RBrace:
						depth--;
						break;
					case T.Template:
						SkipTemplateType();
						continue;
					case T.EOF:
						Unexpected();
						return;
				}

				L.Next();

				if (depth == 0)
					return;
			}
		}

		// `a${T}b`
		void SkipTemplateType()
		{
			while (L.Kind == T.Template && !L.Tail)
			{
				L.Next();
				SkipType();
				L.RescanTemplate();
			}

			if (L.Kind == T.Template)
				L.Next();
		}

		void SkipTypeOperand()
		{
			if (!Enter())
				return;

			switch (L.Kind)
			{
				case T.Name:
					if ((IsName(n_keyof) || IsName(n_unique) || IsName(n_readonly)) && StartsType(Peek()))
					{
						L.Next();
						SkipTypeOperand();
						m_Depth--;
						return;
					}

					if (IsName(n_infer) && Peek() == T.Name)
					{
						L.Next();
						L.Next();
						break;
					}

					if (IsName(n_asserts) && !L.NewlineBefore && (PeekSameLine() == T.Name || PeekSameLine() == T.This))
						L.Next();

					if (IsName(n_abstract) && Peek() == T.New)
					{
						L.Next();
						goto case T.New;
					}

					L.Next();
					SkipTypeNameRest();
					break;
				case T.This:
					L.Next();
					SkipTypeNameRest();
					break;
				case T.TypeOf:
					L.Next();

					if (L.Kind == T.Import)
						goto case T.Import;

					L.Next();
					SkipTypeNameRest();
					break;
				case T.Import:
					L.Next();

					if (L.Kind == T.LParen)
						SkipBalanced();
					else
						Unexpected();

					SkipTypeNameRest();
					break;
				case T.String: case T.Number: case T.BigInt: case T.True: case T.False: case T.Null: case T.Void: case T.Const:
					L.Next();
					break;
				case T.Minus:
					L.Next();

					if (L.Kind == T.Number || L.Kind == T.BigInt)
						L.Next();
					else
						Unexpected();

					break;
				case T.Template:
					SkipTemplateType();
					break;
				case T.LBrace: case T.LBracket:
					SkipBalanced();
					break;
				case T.LParen:
					SkipBalanced();

					if (Eat(T.Arrow))
						SkipType();

					break;
				case T.Less:
					SkipTypeParameters();

					if (L.Kind == T.LParen)
						SkipBalanced();
					else
						Unexpected();

					Expect(T.Arrow);
					SkipType();
					break;
				case T.New:
					L.Next();

					if (L.Kind == T.Less)
						SkipTypeParameters();

					if (L.Kind == T.LParen)
						SkipBalanced();
					else
						Unexpected();

					Expect(T.Arrow);
					SkipType();
					break;
				default:
					Unexpected();
					break;
			}

			// T[] and T[K]
			while (L.Kind == T.LBracket && !L.NewlineBefore)
				SkipBalanced();

			m_Depth--;
		}

		static bool StartsType(T kind)
		{
			switch (kind)
			{
				case T.Name: case T.This: case T.TypeOf: case T.Import: case T.String: case T.Number: case T.BigInt: case T.True: case T.False:
				case T.Null: case T.Void: case T.Minus: case T.Template: case T.LBrace: case T.LBracket: case T.LParen: case T.Less: case T.New:
					return true;
			}

			return false;
		}

		// After the first name of a type: .B.C, <arguments>, and `x is T`.
		void SkipTypeNameRest()
		{
			while (L.Kind == T.Dot)
			{
				L.Next();
				L.Next();
			}

			if (L.Kind == T.Less && !L.NewlineBefore)
				SkipTypeArguments();

			if (IsName(n_is) && !L.NewlineBefore)
			{
				L.Next();
				SkipType();
			}
		}

		/// <summary>&lt;T, U extends V = W&gt; of a declaration.</summary>
		void SkipTypeParameters()
		{
			Expect(T.Less);

			while (L.Kind != T.Greater && L.Kind != T.EOF)
			{
				// const, in and out before the name
				while (L.Kind == T.Const || L.Kind == T.In || (IsName(n_out) && Peek() == T.Name))
					L.Next();

				if (L.Kind != T.Name)
				{
					Unexpected();
					return;
				}

				L.Next();

				if (Eat(T.Extends))
					SkipType();

				if (Eat(T.Assign))
					SkipType();

				if (L.Kind != T.Greater)
					Expect(T.Comma);
			}

			Expect(T.Greater);
		}

		/// <summary>&lt;A, B&gt; of a use.</summary>
		void SkipTypeArguments()
		{
			Expect(T.Less);

			while (L.Kind != T.Greater && L.Kind != T.EOF)
			{
				SkipType();

				if (L.Kind != T.Greater)
					Expect(T.Comma);
			}

			Expect(T.Greater);
		}

		// f<T>(a) or a < b > (c): type arguments if they can be read as such and what follows says so, as tsc decides it.
		bool TrySkipTypeArgumentsInExpression()
		{
			if (Failed)
				return false;

			LexerState state = L.Save();
			int depth = m_Depth;
			SkipTypeArguments();

			if (!Failed)
			{
				switch (L.Kind)
				{
					case T.LParen:
					case T.Template:
						return true;
					case T.Less: case T.Greater: case T.Plus: case T.Minus:
						break;
					default:
						if (L.NewlineBefore || (L.Kind >= T.EqEq && L.Kind <= T.QuestionQuestionAssign) || !StartsExpression(L.Kind))
							return true;

						break;
				}
			}

			Rewind(state, depth);
			return false;
		}

		static bool StartsExpression(T kind)
		{
			switch (kind)
			{
				case T.Name: case T.PrivateName: case T.Number: case T.BigInt: case T.String: case T.Template: case T.RegExp: case T.Class:
				case T.Delete: case T.False: case T.Function: case T.Import: case T.New: case T.Null: case T.Super: case T.This: case T.True:
				case T.TypeOf: case T.Void: case T.LBrace: case T.LParen: case T.LBracket: case T.Bang: case T.Tilde: case T.PlusPlus:
				case T.MinusMinus: case T.Plus: case T.Minus: case T.Slash: case T.SlashAssign: case T.Less: case T.At:
					return true;
			}

			return false;
		}

		// (a, b): T => …  The token is the colon. It is a result type only if => follows it.
		void TrySkipArrowReturnType()
		{
			if (Failed)
				return;

			LexerState state = L.Save();
			int depth = m_Depth;
			L.Next();
			SkipType();

			if (Failed || L.Kind != T.Arrow)
				Rewind(state, depth);
		}

		// <T>(a: T) => a. The token is <. Null when it is none.
		Expression TryGenericArrow(int start)
		{
			if (Failed)
				return null;

			LexerState state = L.Save();
			int depth = m_Depth, refs = m_RefCount, scopes = m_ScopeCount, covers = m_CoverCount, sp = m_Sp;
			Scope scope = m_Scope;
			SkipTypeParameters();

			if (!Failed && L.Kind == T.LParen)
			{
				int arrowAt = m_ArrowAt;
				m_ArrowAt = L.Start;
				Expression e = ParseParenthesized();
				m_ArrowAt = arrowAt;

				if (!Failed && IsArrow(e))
				{
					e.Start = start;
					return e;
				}
			}

			Rewind(state, depth);
			m_RefCount = refs;
			m_ScopeCount = scopes;
			m_CoverCount = covers;
			m_Sp = sp;
			m_Scope = scope;
			return null;
		}

		// ---- classes and parameters --------------------------------------------------------------------------------

		bool IsModifier()
		{
			return IsName(n_public) || IsName(n_private) || IsName(n_protected) || IsName(n_readonly) || IsName(n_override) || IsName(n_abstract) || IsName(n_declare);
		}

		// public, private, protected, readonly, override, abstract, declare before a member. True for a member without code.
		bool SkipTypeScriptModifiers()
		{
			bool ambient = false;

			while (L.Kind == T.Name && IsModifier() && !EndsMemberName(Peek()))
			{
				if (IsName(n_abstract) || IsName(n_declare))
					ambient = true;

				L.Next();
			}

			return ambient;
		}

		// [key: string]: T in a class
		bool IsIndexSignature()
		{
			LexerState state = L.Save();
			L.Next();
			bool result = L.Kind == T.Name;

			if (result)
			{
				L.Next();
				result = L.Kind == T.Colon;
			}

			L.Restore(state);
			return result;
		}

		// A parameter, which with public, private, protected, readonly or override before it is a field too.
		Node ParseTypeScriptParameter()
		{
			int start = L.Start;
			bool property = false;

			while (L.Kind == T.Name && (IsName(n_public) || IsName(n_private) || IsName(n_protected) || IsName(n_readonly) || IsName(n_override)))
			{
				T next = Peek();

				if (next != T.Name && next != T.LBracket && next != T.LBrace)
					break;

				L.Next();
				property = true;
			}

			Node parameter = ParseBindingElement(VariableKind.Parameter);
			return property ? Finish(new TSParameterProperty { Parameter = parameter }, start) : parameter;
		}

		// ---- statements --------------------------------------------------------------------------------------------

		// The token is a name: does a statement of TypeScript start here?
		bool IsTypeScriptStatement()
		{
			if (L.Escaped)
				return false;

			string name = L.Value;

			if ((object)name == n_type || (object)name == n_interface || (object)name == n_namespace)
				return PeekSameLine() == T.Name;

			if ((object)name == n_module)
			{
				T next = PeekSameLine();
				return next == T.Name || next == T.String;
			}

			if ((object)name == n_abstract)
				return PeekSameLine() == T.Class;

			if ((object)name == n_declare)
			{
				T next = PeekSameLine();
				return next == T.Name || next == T.Var || next == T.Const || next == T.Function || next == T.Class || next == T.Enum;
			}

			return false;
		}

		Statement ParseTypeScriptStatement()
		{
			int start = L.Start;

			if (L.Kind == T.Enum)
				return ParseEnum(start, false);

			if (L.Kind == T.Const)
			{
				L.Next();
				return ParseEnum(start, true);
			}

			if (IsName(n_type))
			{
				L.Next();
				L.Next();

				if (L.Kind == T.Less)
					SkipTypeParameters();

				Expect(T.Assign);
				SkipType();
				Semicolon();
				return Finish(new EmptyStatement(), start);
			}

			if (IsName(n_interface))
			{
				L.Next();
				L.Next();

				if (L.Kind == T.Less)
					SkipTypeParameters();

				if (Eat(T.Extends))
				{
					do SkipType();
					while (Eat(T.Comma));
				}

				if (L.Kind == T.LBrace)
					SkipBalanced();
				else
					Unexpected();

				return Finish(new EmptyStatement(), start);
			}

			if (IsName(n_abstract))
			{
				L.Next();
				return new DeclarationStatement(ParseClass(NodeKind.ClassDeclaration, true));
			}

			if (IsName(n_declare))
			{
				// what is declared exists somewhere else: read it in a scope of its own and drop it
				L.Next();
				Scope scope = m_Scope;
				int refs = m_RefCount, scopes = m_ScopeCount;
				Scope items = m_ItemScope;
				List<Statement> holders = m_Holders;
				m_Holders = null;
				m_Scope = new Scope { Kind = ScopeKind.Function, Strict = m_Strict };
				m_Scope.Function = m_Scope;
				m_ItemScope = m_Scope.Parent == null && items == scope ? m_Scope : null;

				if (IsName(n_global) && Peek() == T.LBrace)
				{
					L.Next();
					SkipBalanced();
				}
				else if (IsName(n_module) && Peek() == T.String)
				{
					L.Next();
					L.Next();

					if (L.Kind == T.LBrace)
						SkipBalanced();
					else
						Semicolon();
				}
				else
				{
					m_Ambient++;
					ParseStatementListItem();
					m_Ambient--;
				}

				m_Scope = scope;
				m_ItemScope = items;
				m_Holders = holders;
				m_RefCount = refs;
				m_ScopeCount = scopes;
				return Finish(new EmptyStatement(), start);
			}

			return ParseNamespace(start);
		}

		int m_Ambient;

		// A namespace or an enum may be declared again, and adds to a class or a function of its name.
		void DeclareMerging(Identifier id)
		{
			Variable v = m_Scope.FindHere(id.Name);

			if (v == null)
				v = m_Scope.Add(id.Name, VariableKind.Let, id.Start);

			id.Variable = v;
		}

		// The token is `namespace` or `module`, or the name after a dot.
		Statement ParseNamespace(int start)
		{
			var n = new TSModuleDeclaration();

			if (IsName(n_namespace) || IsName(n_module))
				L.Next();

			if (L.Kind != T.Name)
			{
				Unexpected();
				return Finish(n, start);
			}

			n.Id = new Identifier { Name = L.Value, Start = L.Start, End = L.End };
			L.Next();
			DeclareMerging(n.Id);
			Scope scope = OpenScope(ScopeKind.Function);
			Scope items = m_ItemScope;
			m_ItemScope = scope;

			if (Eat(T.Dot))
			{
				int at = L.Start;
				var inner = new ExportNamedDeclaration { Declaration = ParseNamespace(at) };
				n.Body = new Statement[] { Finish(inner, at) };
			}
			else
			{
				Expect(T.LBrace);
				int mark = m_Sp;

				while (L.Kind != T.RBrace && L.Kind != T.EOF)
					Push(ParseStatementListItem());

				n.Body = Take<Statement>(mark);
				Expect(T.RBrace);
			}

			m_Scope = scope.Parent;
			m_ItemScope = items;
			n.Scope = scope;
			AddHolder(n, start);
			return n;
		}

		// ---- what is a property of the object of a namespace or an enum --------------------------------------------

		List<Statement> m_Holders; // the namespaces and enums, the inner ones first

		void AddHolder(Statement n, int start)
		{
			Finish(n, start);

			if (m_Holders == null)
				m_Holders = new List<Statement>();

			m_Holders.Add(n);
		}

		static Variable NewHolder(Scope scope, string name)
		{
			Variable v = scope.Add(name, VariableKind.Const, 0);
			v.Captured = true;
			return v;
		}

		static void Hold(Variable v, Variable holder)
		{
			v.Holder = holder;
			v.Captured = true;
		}

		// `export let x` of a namespace is no variable but a property of its object, inside too: both sides see each change. The same for the
		// members of an enum. What another block of the same namespace or enum has can be used without its name.
		void ResolveHolders()
		{
			var blocks = new Dictionary<string, List<KeyValuePair<Statement, List<string>>>>();
			var numbers = new Dictionary<Variable, int>();

			foreach (Statement s in m_Holders)
				if (s is TSModuleDeclaration)
					foreach (Statement one in ((TSModuleDeclaration)s).Body)
						if (one is ExportNamedDeclaration && ((ExportNamedDeclaration)one).Declaration is TSModuleDeclaration)
							((TSModuleDeclaration)((ExportNamedDeclaration)one).Declaration).Outer = (TSModuleDeclaration)s;

			foreach (Statement s in m_Holders)
			{
				var names = new List<string>();
				var n = s as TSModuleDeclaration;

				if (n == null)
				{
					var e = (TSEnumDeclaration)s;

					for (int k = 0; k < e.Scope.Count; k++)
						names.Add(e.Scope.Variables[k].Name);

					e.Object = NewHolder(e.Scope, "the object of an enum");

					for (int k = 0; k < names.Count; k++)
						Hold(e.Scope.Variables[k], e.Object);
				}
				else
				{
					n.Object = NewHolder(n.Scope, "the object of a namespace");

					foreach (Statement one in n.Body)
					{
						var export = one as ExportNamedDeclaration;
						Statement d = export != null ? export.Declaration : one;

						if (d is TSImportEqualsDeclaration && ((TSImportEqualsDeclaration)d).Export)
							HoldPattern(((TSImportEqualsDeclaration)d).Id, n.Object, names);
						else if (export == null || d == null)
							continue;
						else if (d is VariableDeclaration)
							foreach (VariableDeclarator v in ((VariableDeclaration)d).Declarations)
								HoldPattern(v.Id, n.Object, names);
						else if (d is DeclarationStatement)
							names.Add((((DeclarationStatement)d).Declaration is ClassNode ? ((ClassNode)((DeclarationStatement)d).Declaration).Id : ((FunctionNode)((DeclarationStatement)d).Declaration).Id).Name);
						else if (d is TSEnumDeclaration || d is TSModuleDeclaration)
							names.Add((d is TSEnumDeclaration ? ((TSEnumDeclaration)d).Id : ((TSModuleDeclaration)d).Id).Name);
					}
				}

				string key = KeyOfHolder(s, numbers);
				List<KeyValuePair<Statement, List<string>>> same;

				if (!blocks.TryGetValue(key, out same))
					blocks.Add(key, same = new List<KeyValuePair<Statement, List<string>>>());

				same.Add(new KeyValuePair<Statement, List<string>>(s, names));
			}

			foreach (List<KeyValuePair<Statement, List<string>>> same in blocks.Values)
				foreach (KeyValuePair<Statement, List<string>> to in same)
				{
					var n = to.Key as TSModuleDeclaration;
					Scope scope = n != null ? n.Scope : ((TSEnumDeclaration)to.Key).Scope;

					foreach (KeyValuePair<Statement, List<string>> from in same)
						foreach (string name in from.Value)
							if (from.Key != to.Key && scope.FindHere(name) == null)
								Hold(scope.Add(name, VariableKind.Let, 0), n != null ? n.Object : ((TSEnumDeclaration)to.Key).Object);
				}
		}

		// The same for all blocks of one namespace or enum, also for those of N.M { } in blocks of N.
		static string KeyOfHolder(Statement s, Dictionary<Variable, int> numbers)
		{
			var n = s as TSModuleDeclaration;

			if (n != null && n.Outer != null)
				return KeyOfHolder(n.Outer, numbers) + "." + n.Id.Name;

			Variable v = n != null ? n.Id.Variable : ((TSEnumDeclaration)s).Id.Variable;
			int number;

			if (!numbers.TryGetValue(v, out number))
				numbers.Add(v, number = numbers.Count);

			return (n != null ? "n" : "e") + number;
		}

		static void HoldPattern(Node pattern, Variable holder, List<string> names)
		{
			switch (pattern == null ? NodeKind.Error : pattern.Kind)
			{
				case NodeKind.Identifier:
					Hold(((Identifier)pattern).Variable, holder);
					names.Add(((Identifier)pattern).Name);
					break;
				case NodeKind.AssignmentPattern:
					HoldPattern(((AssignmentPattern)pattern).Left, holder, names);
					break;
				case NodeKind.RestElement:
					HoldPattern(((SpreadElement)pattern).Argument, holder, names);
					break;
				case NodeKind.Property:
					HoldPattern(((Property)pattern).Value, holder, names);
					break;
				case NodeKind.ArrayPattern:
					foreach (Node n in ((ArrayPattern)pattern).Elements)
						HoldPattern(n, holder, names);

					break;
				case NodeKind.ObjectPattern:
					foreach (Node n in ((ObjectPattern)pattern).Properties)
						HoldPattern(n, holder, names);

					break;
			}
		}

		// The token is `enum`.
		Statement ParseEnum(int start, bool isConst)
		{
			var n = new TSEnumDeclaration { Const = isConst };
			Expect(T.Enum);

			if (L.Kind != T.Name)
			{
				Unexpected();
				return Finish(n, start);
			}

			n.Id = new Identifier { Name = L.Value, Start = L.Start, End = L.End };
			L.Next();
			DeclareMerging(n.Id);
			Expect(T.LBrace);
			Scope scope = OpenScope(ScopeKind.Block);
			int mark = m_Sp;

			while (L.Kind != T.RBrace && L.Kind != T.EOF)
			{
				var m = new TSEnumMember();
				int at = L.Start;

				if (L.Kind == T.String)
				{
					m.Key = ParseStringLiteral();
					string text = m_Names.Intern(((StringLiteral)m.Key).Value);

					if (scope.FindHere(text) == null)
						scope.Add(text, VariableKind.Const, at);
				}
				else
				{
					Identifier key = ParseIdentifierName();
					m.Key = key;

					if (scope.FindHere(key.Name) == null)
						key.Variable = scope.Add(key.Name, VariableKind.Const, key.Start);
				}

				if (Eat(T.Assign))
				{
					int valueAt = L.Start;
					m.Initializer = ParseMaybeAssign(false);
					CheckCover(valueAt);
				}

				Push(Finish(m, at));

				if (L.Kind != T.RBrace)
					Expect(T.Comma);
			}

			n.Members = Take<TSEnumMember>(mark);
			m_Scope = scope.Parent;
			n.Scope = scope;
			Expect(T.RBrace);
			AddHolder(n, start);
			return n;
		}

		// ---- import and export -------------------------------------------------------------------------------------

		// After `import`: the forms that only TypeScript has. False: an import of JavaScript follows.
		bool TryTypeScriptImport(int start, out Statement statement)
		{
			statement = null;

			if (L.Kind != T.Name)
				return false;

			if (IsName(n_type))
			{
				// import type X from, import type { X } from, import type * as X from, import type X = …
				LexerState state = L.Save();
				L.Next();
				bool typeOnly = L.Kind == T.LBrace || L.Kind == T.Star || (L.Kind == T.Name && !(IsName(n_from) && Peek() == T.String));

				if (typeOnly)
				{
					bool equals = L.Kind == T.Name && Peek() == T.Assign;

					while (L.Kind != T.EOF && L.Kind != T.String && !(equals && (L.Kind == T.Semicolon || (L.NewlineBefore && L.Kind != T.Assign && L.Kind != T.Dot))))
						L.Next();

					if (L.Kind == T.String)
					{
						L.Next();

						if (equals)
							Expect(T.RParen);
						else
							ParseImportAttributes();
					}

					Semicolon();
					statement = Finish(new EmptyStatement(), start);
					return true;
				}

				L.Restore(state);
			}

			if (Peek() != T.Assign)
				return false;

			statement = ParseImportEquals(start, false);
			return true;
		}

		// The token is the name before the =.
		Statement ParseImportEquals(int start, bool export)
		{
			var n = new TSImportEqualsDeclaration { Export = export, Id = ParseBindingIdentifier(VariableKind.Const) };
			Expect(T.Assign);

			if (IsName(n_require) && Peek() == T.LParen)
			{
				L.Next();
				L.Next();
				n.Module = ParseStringLiteral();
				Expect(T.RParen);
			}
			else
			{
				int at = L.Start;
				Expression e = ParseIdentifierReference();

				while (Eat(T.Dot))
				{
					var m = new MemberExpression { Object = e };
					MemberName(m);
					e = Finish(m, at);
				}

				n.Reference = e;
			}

			Semicolon();
			return Finish(n, start);
		}

		// After `export`: the forms that only TypeScript has.
		bool TryTypeScriptExport(int start, out Statement statement)
		{
			statement = null;

			if (L.Kind == T.Assign)
			{
				L.Next();
				var n = new TSExportAssignment();
				int at = L.Start;
				n.Expression = ParseExpression();
				CheckCover(at);
				Semicolon();
				statement = Finish(n, start);
				return true;
			}

			if (L.Kind == T.Import)
			{
				L.Next();
				statement = ParseImportEquals(start, true);
				return true;
			}

			if (IsName(n_as) && Peek() == T.Name)
			{
				// export as namespace X
				L.Next();
				L.Next();
				L.Next();
				Semicolon();
				statement = Finish(new EmptyStatement(), start);
				return true;
			}

			if (IsName(n_type))
			{
				T next = Peek();

				if (next == T.LBrace || next == T.Star)
				{
					L.Next();

					if (L.Kind == T.LBrace)
					{
						SkipBalanced();
					}
					else
					{
						L.Next();

						if (EatName(n_as))
							L.Next();
					}

					if (EatName(n_from))
					{
						ParseStringLiteral();
						ParseImportAttributes();
					}

					Semicolon();
					statement = Finish(new EmptyStatement(), start);
					return true;
				}
			}

			return false;
		}

		// In the braces of an import or export: `type X` and `type X as Y` name types only and are dropped.
		bool SkipTypeOnlySpecifier()
		{
			if (!IsName(n_type))
				return false;

			LexerState state = L.Save();
			L.Next();

			if (L.Kind == T.Comma || L.Kind == T.RBrace)
			{
				L.Restore(state);
				return false; // a value named type
			}

			if (IsName(n_as))
			{
				L.Next();

				if (L.Kind == T.Comma || L.Kind == T.RBrace)
					return true; // type as

				if (IsName(n_as))
				{
					L.Next(); // type as as X
					L.Next();
					return true;
				}

				L.Restore(state);
				return false; // type as X: the value named type
			}

			L.Next();

			if (EatName(n_as))
				L.Next();

			return true;
		}
	}
}
