// The parser: text to the tree of Ast.cs, with its scopes, in one pass and without exceptions.
//
// An error stops the lexer, which then gives EOF for ever; every loop here ends at EOF, so the parser falls out of
// its recursion and Parse returns null with the first error. Nothing is thrown for a wrong script.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace JsEngine.Parsing
{
	internal sealed class ParseError
	{
		public string Message;
		/// <summary>The offset in the text, and the line and column that it is, both from 1.</summary>
		public int Offset, Line, Column;

		public override string ToString() { return "SyntaxError: " + Message + " (" + Line + ":" + Column + ")"; }
	}

	internal sealed partial class ParserOptions
	{
		/// <summary>The file is a module: strict, with import and export, and await at the top.</summary>
		public bool Module;
		/// <summary>The file is TypeScript: types are read and dropped.</summary>
		public bool TypeScript;
		/// <summary>How deep statements and expressions may nest. An error beyond it, not a stack overflow.</summary>
		public int MaxDepth = 200;
		/// <summary>Asked after each 1,024 words and signs. False: the time or the memory is over, and the parse ends with an error.</summary>
		public Func<bool> GoesOn;
		/// <summary>The engine's names. Without one the parse has its own.</summary>
		public NameTable Names = null;
		/// <summary>For the text of a direct eval: the scope with the call, the place there, and the private names that are known there.</summary>
		public Scope Outer;
		public EvalPlace Place;
		public System.Collections.Generic.ICollection<string> PrivateNames;

#if UNITY_5_3_OR_NEWER && !DEVELOPMENT_BUILD
		public const int ShortestLate = 100, ShortestLateText = 12000;
#else
		// Characters of a function: a shorter one is compiled in the time that it takes to note what it needs. And of all that an engine has loaded.
		public static int ShortestLate = 100, ShortestLateText = 12000; // Tests/check.sh has all late too
#endif
		/// <summary>Functions inside are only checked: each leaves a LateFunction in place of its body.</summary>
		public bool Late;
		/// <summary>For a tree that nobody looks at after the compiler, else null.</summary>
		public ParserRoom Room;

		// A Unity game can leave out eval and with. Then a call of eval is one like any other, whose function says so.
		internal static bool HasEval
		{
#if JSENGINE_NO_EVAL
			get { return false; }
#else
			get { return true; }
#endif
		}
		/// <summary>Whether a function of a block in the text cannot be a var around the call, because of a let of that name.</summary>
		public Func<string, bool> IsTaken;
	}

	internal sealed partial class Parser
	{
		internal readonly Lexer L; // internal: what a JsxReader uses
		internal readonly NameTable m_Names;
		internal readonly bool m_TS, m_Module;
		readonly Func<string, bool> m_IsTaken;
		readonly int m_MaxDepth;
		internal int m_Depth;

		// the function that is being read
		Scope m_Scope;
		bool m_Strict, m_InFunction, m_Async, m_Generator, m_InClassField, m_InStaticBlock, m_ContainsYield, m_ContainsAwait;
		bool m_AllowSuperCall, m_AllowSuperProperty, m_AllowNewTarget;
		int m_Loops, m_Breakables;
		string[] m_Labels = new string[4];
		bool[] m_LabelIsLoop = new bool[4];
		int m_LabelCount;

		// uses of names, resolved when the whole text is read, because a declaration may follow its use
		Identifier[] m_Refs;
		Scope[] m_RefScopes;
		int m_RefCount;
		// every scope in the order of its start, for the parameters of an arrow function, which are read as an expression first
		Scope[] m_Scopes;
		int m_ScopeCount;

		// lists under construction: the children of a node are pushed here and taken as an array of the exact size
		internal Held[] m_Stack;
		internal int m_Sp;

		// where the expression starts that may be the parameters of an arrow function
		int m_ArrowAt = -1;

		readonly string n_let, n_static, n_async, n_await, n_yield, n_of, n_get, n_set, n_as, n_from, n_arguments, n_eval,
			n_constructor, n_prototype, n_target, n_meta, n_accessor, n_using, n_new, n_import, n_default, n_useStrict;

		Parser(string source, ParserOptions options)
			: this(options, options.Names ?? new NameTable(), source.Length)
		{
			SetJsx(options);
			SetParameters(options);
			L = new Lexer(source, m_Names, options.Room != null ? options.Room.CharsFor(source) : null) { HtmlComments = !options.Module && !options.TypeScript && !HasJsx, GoesOn = options.GoesOn };
			m_Strict = options.Module;
			m_MakesLate = options.Late && options.Room != null;

			if (options.Outer != null)
			{
				m_Place = options.Place;
				m_IsTaken = options.IsTaken;
				m_PrivatesAround = options.PrivateNames;
				m_Scope = options.Outer;
				m_Strict = options.Outer.Strict;
				m_InClassField = m_Place.InClassField;
				m_AllowNewTarget = m_Place.NewTarget;
				m_AllowSuperProperty = m_Place.SuperProperty;
				m_AllowSuperCall = m_Place.SuperCall;
			}
		}

		// Of one function that was read before.
		Parser(string source, LateFunction late, ParserOptions options)
			: this(options, options.Names, late.End - late.At)
		{
			L = new Lexer(source, m_Names, options.Room.CharsFor(source), late.At, late.End) { HtmlComments = !options.Module && !options.TypeScript, GoesOn = options.GoesOn };
		}

		Parser(ParserOptions options, NameTable names, int length)
		{
			m_Names = names;
			m_Room = options.Room;

			if (m_Room != null)
			{
				m_Refs = m_Room.Uses;
				m_RefScopes = m_Room.UsedIn;
				m_Scopes = m_Room.Opened;
				m_Stack = m_Room.Stack;
			}
			else
			{
				m_Refs = new Identifier[length / 8 + 16]; // about as many as a script that is not minified has
				m_RefScopes = new Scope[m_Refs.Length];
				m_Scopes = new Scope[16];
				m_Stack = new Held[32];
			}

			m_TS = options.TypeScript;
			m_Module = options.Module;
			m_MaxDepth = options.MaxDepth;

			n_let = Word("let"); n_static = Word("static"); n_async = Word("async");
			n_await = Word("await"); n_yield = Word("yield"); n_of = Word("of");
			n_get = Word("get"); n_set = Word("set"); n_as = Word("as"); n_from = Word("from");
			n_arguments = Word("arguments"); n_eval = Word("eval"); n_constructor = Word("constructor");
			n_prototype = Word("prototype"); n_target = Word("target"); n_meta = Word("meta");
			n_accessor = Word("accessor"); n_using = Word("using"); n_new = Word("new");
			n_import = Word("import"); n_default = Word("default"); n_useStrict = "use strict";
			InternTypeScriptNames();
		}

		int m_Words;
		string Word(string name) { return m_Names.Word(m_Words++, name); }

		readonly EvalPlace m_Place; // of a text of eval, else null
		readonly System.Collections.Generic.ICollection<string> m_PrivatesAround;
		int m_LastEvalAt = -1;

		bool IsPrivateAround(string name) { return m_Inner != null || m_PrivatesAround != null && m_PrivatesAround.Contains(name); }

		/// <summary>The tree of a file, or null and the error.</summary>
		public static Program Parse(string source, ParserOptions options, out ParseError error)
		{
			options ??= new ParserOptions();
#if JSENGINE_NO_TYPESCRIPT
			if (options.TypeScript)
			{
				error = new ParseError { Message = LeftOut.Why("TypeScript (.ts)", LeftOut.TypeScript), Line = 1, Column = 1 };
				return null;
			}
#endif
			var p = new Parser(source, options);
			Program program = p.ParseProgram();
			p.KeepLists();

			// A name in a late function would mean something else for an eval or a `with` around it: too late to say.
			if (p.m_NeedsWhole)
			{
				options.Late = false;
				options.Room.Reset();
				p = new Parser(source, options);
				program = p.ParseProgram();
				p.KeepLists();
			}

			if (p.L.Error == null)
			{
				error = null;
				return program;
			}

			error = p.NoJsx(options) ?? new ParseError { Message = p.L.Error, Offset = p.L.ErrorAt };
			error.Line = SourceText.LineOf(source, error.Offset, out error.Column);
			return null;
		}

		// ---- the basics --------------------------------------------------------------------------------------------

		internal bool Failed { get { return L.Error != null; } }

		void Fail(string message)
		{
			if (m_TriedError != null && L.Start == m_TriedAt)
				L.Fail(m_TriedError, m_TriedErrorAt); // (a): { b: } => … is wrong at the }, not at the first colon
			else
				L.Fail(message, L.Start);
		}

		internal void FailAt(string message, int at) { L.Fail(message, at); }

		internal void Unexpected()
		{
			if (Failed)
				return; // the lexer said it already, and its token can have no end

			if (L.Kind == T.EOF)
				Fail("Unexpected end of input");
			else
				Fail("Unexpected token '" + L.Source.Substring(L.Start, Math.Min(L.End, L.Start + 20) - L.Start) + "'");
		}

		internal bool Eat(T kind)
		{
			if (L.Kind != kind)
				return false;

			L.Next();
			return true;
		}

		internal void Expect(T kind)
		{
			if (L.Kind == kind)
				L.Next();
			else
				Unexpected();
		}

		/// <summary>The token is this word, written without an escape.</summary>
		bool IsName(string name) { return L.Kind == T.Name && (object)L.Value == name && !L.Escaped; }

		bool EatName(string name)
		{
			if (!IsName(name))
				return false;

			L.Next();
			return true;
		}

		// A statement ends with ;, before } and the end, or at a line end.
		void Semicolon()
		{
			if (L.Kind == T.Semicolon)
				L.Next();
			else if (L.Kind != T.RBrace && L.Kind != T.EOF && !L.NewlineBefore)
				Unexpected();
		}

		internal bool Enter()
		{
			bool isTooDeep = ++m_Depth > m_MaxDepth;

			// eval deep in a recursion can have little of the stack left.
			if (!isTooDeep && ((m_Depth & 15) != 0 || RuntimeHelpers.TryEnsureSufficientExecutionStack()))
				return true;

			Fail(isTooDeep ? "The script nests too deep (more than " + m_MaxDepth + " levels)" : "The script nests too deep for what is left of the stack");
			return false;
		}

		internal T Peek()
		{
			LexerState s = L.Save();
			L.Next();
			T kind = L.Kind;
			L.Restore(s);
			return kind;
		}

		// The kind of the token after this one, if it stands on the same line; EOF otherwise.
		T PeekSameLine()
		{
			LexerState s = L.Save();
			L.Next();
			T kind = L.NewlineBefore ? T.EOF : L.Kind;
			L.Restore(s);
			return kind;
		}

		internal void Push(Node n)
		{
			if (m_Sp == m_Stack.Length)
				Array.Resize(ref m_Stack, m_Sp * 2);

			m_Stack[m_Sp++].Node = n;
		}

		internal T[] Take<T>(int mark) where T : Node
		{
			int n = m_Sp - mark;
			var result = new T[n];

			for (int i = 0; i < n; i++)
			{
				result[i] = (T)m_Stack[mark + i].Node;
			}

			m_Sp = mark;
			return result;
		}

		TNode Finish<TNode>(TNode node, int start) where TNode : Node
		{
			node.Start = start;
			node.End = L.LastEnd;
			return node;
		}

		internal Expression Bad()
		{
			var e = new ErrorNode();
			e.Start = e.End = L.Start;
			return e;
		}

		// ---- scopes ------------------------------------------------------------------------------------------------

		Scope OpenScope(ScopeKind kind)
		{
			Scope s = NewScope();
			s.Kind = kind;
			s.Parent = m_Scope;
			s.Strict = m_Strict;
			s.Start = L.Start;
			s.Function = kind <= ScopeKind.Arrow || kind == ScopeKind.ClassStaticBlock ? s : m_Scope.Function;

			if (m_ScopeCount == m_Scopes.Length)
				Array.Resize(ref m_Scopes, m_ScopeCount * 2);

			m_Scopes[m_ScopeCount++] = s;
			m_Scope = s;
			return s;
		}

		// The scope of a block or a loop is kept on its node only when it declares something.
		Scope CloseScope()
		{
			Scope s = m_Scope;
			m_Scope = s.Parent;
			// A text of eval among the defaults reads the parameter, and one in the body the variable of the same name.
			for (int k = 0; s.HasEval && s.BodyStart > 0 && k < s.Count; k++)
				if (s.Variables[k].Kind == VariableKind.Parameter && s.Variables[k].LastVar >= 0 && s.Variables[k].Body == null)
				{
					m_HasSplit = true;
					s.Split(s.Variables[k]);
				}

			if (s.HasEval)
			{
				s.OpenToEval();

				if (s.Function == s)
					CheckEval(s, s.Start);
			}

			return s.Count > 0 || s.Kind <= ScopeKind.Arrow || s.Kind == ScopeKind.Class || s.Kind == ScopeKind.ClassStaticBlock || s.Kind == ScopeKind.With ? s : null;
		}

		internal void AddRef(Identifier id)
		{
			if (m_RefCount == m_Refs.Length)
			{
				Array.Resize(ref m_Refs, m_RefCount * 2);
				Array.Resize(ref m_RefScopes, m_RefCount * 2);
			}

			m_Refs[m_RefCount] = id;
			m_RefScopes[m_RefCount++] = m_Scope;
		}

#pragma warning disable 0649 // a game can leave TypeScript out
		bool m_IsAlias; // import a = N.b is read
#pragma warning restore 0649
		List<Identifier> m_Twins; // the variable that has the name after an import and something else had it

		// What `declare` says can be said again.
		void FailTwice(string name, int at)
		{
			if (m_Ambient == 0)
				FailAt("Identifier '" + name + "' has already been declared", at);
		}

		Variable Declare(Identifier id, VariableKind kind)
		{
			string name = id.Name;
			Scope scope = m_Scope;

			if (m_Strict && m_Ambient == 0 && ((object)name == n_eval || (object)name == n_arguments))
				FailAt("Unexpected eval or arguments in strict mode", id.Start);

			bool lexical = kind == VariableKind.Let || kind == VariableKind.Const || kind == VariableKind.Class;

			if (lexical && (object)name == n_let)
				FailAt("let is disallowed as a lexically bound name", id.Start);

			// the parameter of a catch and the declarations of its block are one scope for this
			if ((lexical || kind == VariableKind.Function) && scope.Kind == ScopeKind.Block && scope.Parent != null && scope.Parent.Kind == ScopeKind.Catch && scope.Parent.FindHere(name) != null)
				FailTwice(name, id.Start);

			Variable caught = null;

			if (kind == VariableKind.Var)
			{
				// a var passes the blocks around it, and none of them may have the name as let, const or class
				for (; scope != scope.Function; scope = scope.Parent)
				{
					Variable inner = scope.FindHere(name);

					if (inner != null && inner.Kind != VariableKind.Var && !(inner.Kind == VariableKind.CatchParameter))
						FailTwice(name, id.Start);

					if (caught == null && inner != null && inner.Kind == VariableKind.CatchParameter)
						caught = inner;
				}
			}

			// a var inside this block has passed it on its way to the function
			if ((lexical || kind == VariableKind.Function) && scope != scope.Function)
			{
				Variable passed = scope.Function.FindHere(name);

				if (passed != null && passed.LastVar >= scope.Start)
					FailTwice(name, id.Start);
			}

			Variable v = scope.FindHere(name);

			if (v != null && v.Kind == VariableKind.FunctionName && v.Body != null)
				v = v.Body;

			if (v != null && m_TS && (kind == VariableKind.Import || m_IsAlias || v.IsImport))
			{
				// If the import is a type, no code uses it and it is dropped. The name is that of the value.
				var other = new Variable { Name = name, Kind = kind, Scope = scope, Declared = id.Start, IsImport = kind == VariableKind.Import || m_IsAlias };
				id.Variable = other;

				if (!other.IsImport)
					scope.Replace(v, other);

				m_Twins ??= new List<Identifier>();
				m_Twins.Add(new Identifier { Name = name, Start = id.Start, Variable = other.IsImport ? v : other });
				return other;
			}

			if (v != null)
			{
				bool top = scope == scope.Function && scope.Kind != ScopeKind.Module;
				bool varLike = v.Kind == VariableKind.Var || v.Kind == VariableKind.Parameter || (v.Kind == VariableKind.Function && top);
				bool newVarLike = kind == VariableKind.Var || (kind == VariableKind.Function && top) || (kind == VariableKind.Parameter && !m_Strict);

				if (v.Kind == VariableKind.FunctionName)
				{
					// The parameters see the function itself.
					if (scope.BodyStart > 0)
					{
						m_HasSplit = true;
						scope.Split(v);
						v.Body.Kind = kind;
						v.Body.StartsAs = null;
						v.Body.Captured = v.Body.Assigned = false;
						v.Body.Writes = 0;
						v.Body.Declared = id.Start;
						ForBody(id);
						v = v.Body;
					}
					else
						v.Kind = kind;
				}
				else if (v.Kind == VariableKind.Function && kind == VariableKind.Function && !top && v.PlainFunction && m_PlainFunction && (m_TS || !m_Strict))
				{
					// two plain functions of one name in a block of code that is not strict
				}
				else if (!(varLike && newVarLike))
				{
					FailTwice(name, id.Start);
				}
				else
				{
					if (kind == VariableKind.Parameter && v.Kind == VariableKind.Parameter)
						m_DuplicateParameterAt = id.Start;

					if (kind == VariableKind.Function && v.Kind == VariableKind.Parameter && v.Scope.BodyStart > 0)
					{
						m_HasSplit = true;

						if (v.Body == null)
							v.Scope.Split(v);

						ForBody(id);
					}
					else if (kind == VariableKind.Function)
						v.Kind = kind;
				}
			}
			else
			{
				v = Add(scope, name, kind, id.Start);
				v.PlainFunction = kind == VariableKind.Function && m_PlainFunction;
				v.IsImport = m_TS && (kind == VariableKind.Import || m_IsAlias);
			}

			if (kind == VariableKind.Var)
			{
				v.LastVar = id.Start;

				if (v.Kind == VariableKind.Parameter && v.Scope.BodyStart > 0)
					ForBody(id);

				if ((object)name == n_arguments && v.Kind == VariableKind.Var && scope.Kind == ScopeKind.Function)
				{
					scope.UsesArguments = true;
					v.StartsAsArguments = true;
				}
			}

			// catch (e) { var e = 1; }: the variable is one of the function, and the value goes to the parameter.
			if (caught != null)
			{
				caught.Assigned = true;
				caught.Writes++;
			}

			id.Variable = caught ?? v;

			// In a with the value goes to its object if that has the name; in a text of eval it is a variable of the function around the call.
			if (caught == null && m_Place != null && !m_Strict && scope == m_ItemScope && (kind == VariableKind.Var || kind == VariableKind.Function))
				v.IsOutside = true;

			bool inWith = false;

			for (Scope s = m_Scope; kind == VariableKind.Var && s != s.Function; s = s.Parent)
				inWith |= s.Kind == ScopeKind.With;

			if (caught == null && (v.IsOutside || inWith))
			{
				id.Variable = null;
				id.Written = true;
				AddRef(id);
			}

			return v;
		}

		// let, const and class can be read after their declarator: the variables that it added get its end.
		void DeclaredUpTo(Scope scope, int from, int end)
		{
			for (int i = from; i < scope.Count; i++)
				scope.Variables[i].Declared = end;
		}

		int m_LastMarkAt = -1;
		internal const int UseThis = 1, UseNewTarget = 2, UseSuper = 4;

		// this, new.target and super belong to the nearest function that is no arrow function; the arrows between capture them.
		internal void MarkOwner(int what)
		{
			m_LastMarkAt = L.Start;

			for (Scope f = m_Scope.Function; ; f = f.Parent.Function)
			{
				if ((what & UseThis) != 0) f.UsesThis = true;
				if ((what & UseNewTarget) != 0) f.UsesNewTarget = true;
				if ((what & UseSuper) != 0) f.UsesSuper = true;

				if (f.Kind != ScopeKind.Arrow || f.Parent == null)
				{
					if (f != m_Scope.Function)
						f.ArrowsUseThis = true;

					return;
				}
			}
		}

		void ResolveReferences()
		{
			for (int i = 0; i < m_BlockFunctionCount; i++)
				ShowOutside(m_BlockFunctions[i]);

			if (m_Holders != null)
				ResolveHolders();

			for (int i = 0; i < m_RefCount && !Failed; i++)
			{
				Identifier id = m_Refs[i];

				if (id.Variable != null)
					continue; // it turned out to be a parameter of an arrow function

				Resolve(id, m_RefScopes[i], null);
			}

			if (m_TS)
				FindTypes();

			// The names that the body has for itself.
			for (int i = 0; i < m_BodyVarCount; i++)
				ToBody(m_BodyVars[i]);

			for (int i = 0; i < m_RefCount && m_HasSplit; i++)
				ToBody(m_Refs[i]);
		}

		void ForBody(Identifier id)
		{
			if (m_BodyVarCount == m_BodyVars.Length)
				Array.Resize(ref m_BodyVars, 2 * m_BodyVarCount);

			m_BodyVars[m_BodyVarCount++] = id;
		}

		Identifier[] m_BodyVars = new Identifier[4]; // var x in the body of a function with a parameter x
		int m_BodyVarCount;
		bool m_HasSplit;

		void ToBody(Identifier id)
		{
			Variable v = id.Variable;

			if (v == null || v.Body == null || id.Start < v.Scope.BodyStart)
				return;

			id.Variable = v.Body;
		}

		// last: how far out to look, or null. False: the name is not found, and it is no `arguments` of its own function.
		bool Resolve(Identifier id, Scope from, Scope last)
		{
			{
				string name = id.Name;
				Scope outer = null; // the outermost function between the use and the declaration
				bool dynamic = false, inEval = false; // the name comes from a text of eval, and s is a scope around the call
				int at = id.Start;

				for (Scope s = from; s != null; s = s.Parent)
				{
					Variable v = s.FindHere(name);

					if (s.IsAroundLate)
					{
						id.Variable = v;
						break;
					}

					if (v != null && (v.IsOutside || v.Kind == VariableKind.FunctionName && (object)name == n_arguments || v.Kind == VariableKind.CatchParameter && id.PassesCatch))
						v = null;

					if (v != null && v.Body != null && inEval && at >= s.BodyStart)
						v = v.Body;

					if (v != null && s.BodyStart > at && v.Kind != VariableKind.Parameter && v.Kind != VariableKind.FunctionName && v.Declared >= s.BodyStart)
						v = null;

					if (v != null)
					{
						if (outer != null && !inEval && v.Kind == VariableKind.Parameter && v.LastVar >= 0 && id.Start < s.BodyStart && v.Body == null)
						{
							m_HasSplit = true;
							s.Split(v);
						}

						id.Variable = v;
						id.Dynamic = dynamic || s.DeclaresByEval && (v.Kind == VariableKind.FunctionName || v.Kind == VariableKind.Parameter && v.Body == null && s.BodyStart > 0 && at >= s.BodyStart);
						v.Used = true;

						if (outer != null)
							v.Captured = true;

						if (id.Written)
						{
							v.Assigned = true;
							v.Writes++;
						}

						if (!inEval && !v.NeedsCheck && (v.Kind == VariableKind.Let || v.Kind == VariableKind.Const || v.Kind == VariableKind.Class || v.Kind == VariableKind.Parameter))
						{
							if (dynamic || s.Kind == ScopeKind.Switch)
								v.NeedsCheck = true;
							else if (s.Kind == ScopeKind.Class)
								v.NeedsCheck = outer == null || !outer.ClassMember; // its own name in extends and in computed keys
							else if (outer == null)
								v.NeedsCheck = id.Start < v.Declared;
							else if (v.Kind == VariableKind.Parameter)
								v.NeedsCheck = outer.Start < s.BodyStart; // only a function among the parameters can run before they all have their values
							else
								v.NeedsCheck = outer.Hoisted || outer.Start < v.Declared;
						}

						break;
					}

					if ((object)name == n_arguments && (s.Kind == ScopeKind.Function || s.Kind == ScopeKind.Arrow))
					{
						s.UsesArguments = true;

						if (s.Kind == ScopeKind.Function)
						{
							s.ArrowsUseArguments |= outer != null;
							id.Dynamic = dynamic || s.DeclaresByEval;
							return true;
						}
					}

					if (s == last)
						return false;

					if (s == s.Function)
					{
						outer = s;

						// evaluated code that is not strict can declare a var here
						if (s.DeclaresByEval)
							dynamic = true;

						if (s.IsEval)
						{
							at = s.EvalAt;
							inEval = true;
						}
					}
					else if (s.Kind == ScopeKind.With)
					{
						dynamic = true;
					}
				}

				if (id.Variable == null)
					id.Dynamic = dynamic;

				return id.Variable != null;
			}
		}

		// ---- the program and the statements ------------------------------------------------------------------------

		Program ParseProgram()
		{
			var program = new Program { Module = m_Module };
			m_ItemScope = OpenScope(m_Module ? ScopeKind.Module : ScopeKind.Script);

			if (m_Place != null)
			{
				m_ItemScope.IsEval = true;
				m_ItemScope.EvalAt = m_Place.At;
			}

			L.Next();
			int mark = m_Sp, octalAt = -1;
			bool directives = true;

			if (HasParameters)
				Push(ParseWhole());

			while (L.Kind != T.EOF)
			{
				Statement s = ParseStatementListItem();
				directives = directives && Directive(s, ref octalAt);
				Push(s);
			}

			program.Body = TakeStatements(mark);
			program.Scope = m_Scope;

			if (HasJsx && !Failed)
				EndJsx(program);

			program.Scope.Strict = m_Strict;

			if (m_Scope.HasEval)
				m_Scope.OpenToEval();

			if (m_Place != null && m_InClassField && m_ArgumentsAt >= 0)
				CheckArguments(0);

			program.ContainsAwait = m_ContainsAwait;
			m_Scope = null;
			program.Start = 0;
			program.End = L.Source.Length;

			for (int i = 0; i < m_ExportRefCount && !Failed; i++)
			{
				if (program.Scope.FindHere(m_ExportRefs[i].Name) == null && !(m_TypeNames != null && m_TypeNames.Contains(m_ExportRefs[i].Name)))
					FailAt("Export '" + m_ExportRefs[i].Name + "' is not defined", m_ExportRefs[i].Start);
			}

			if (!Failed)
				ResolveReferences();
				program.Uses = m_Refs;
				program.UsedIn = m_RefScopes;
				program.UseCount = m_RefCount;

			return program;
		}

		// "use strict" at the start of a body. False when the statement ends the directives.
		bool Directive(Statement s, ref int octalAt)
		{
			var e = s as ExpressionStatement;
			var text = e == null ? null : e.Expression as StringLiteral;

			if (text == null || text.Parenthesized || Failed)
				return false;

			e.Directive = L.Source.Substring(text.Start + 1, text.End - text.Start - 2);

			if (text.LegacyOctal && octalAt < 0)
				octalAt = text.Start;

			if (e.Directive == n_useStrict)
			{
				m_Strict = true;
				m_SawUseStrict = true;

				// a directive before this one was read as code that is not strict
				if (octalAt >= 0)
					FailAt("Octal escape sequences are not allowed in strict mode", octalAt);
			}

			return true;
		}

		bool m_SawUseStrict, m_InParameters;
		int m_LastArrowAt = -1; // the start of the last arrow function whose => was read
		// where `arguments` stands in a field's value or a static block, which is an error unless it is a label
		int m_ArgumentsAt = -1;

		void NoteArguments(string name, int at)
		{
			if ((object)name == n_arguments && (m_InClassField || m_InStaticBlock) && m_ArgumentsAt < 0)
				m_ArgumentsAt = at;
		}

		void CheckArguments(int from)
		{
			if (m_ArgumentsAt >= from)
				FailAt("'arguments' is not allowed in class field initializer or static initialization block", m_ArgumentsAt);
		}

		// where the last yield, the last await and the last name `await` stand: an arrow function's parameters are read before => says what they are
		int m_LastYieldAt = -1, m_LastAwaitAt = -1, m_LastAwaitNameAt = -1;
		Identifier[] m_ExportRefs;
		int m_ExportRefCount;

		Statement ParseStatementListItem()
		{
			switch (L.Kind)
			{
				case T.Function:
					return ParseFunctionDeclaration(L.Start, false);
				case T.Class:
					return new DeclarationStatement(ParseClass(NodeKind.ClassDeclaration, true));
				case T.Const:
					if (m_TS && Peek() == T.Enum)
						return ParseTypeScriptStatement();

					return ParseVariableStatement(DeclarationKind.Const);
				case T.Import:
					{
						T next = Peek();

						if (next != T.LParen && next != T.Dot)
						{
							if (m_Scope != m_ItemScope)
								Fail("'import' and 'export' may only appear at the top level");

							return ParseImport();
						}

						break;
					}
				case T.Export:
					if (m_Scope != m_ItemScope)
						Fail("'import' and 'export' may only appear at the top level");

					return ParseExport();
				case T.At:
					{
						m_Decorators = ParseDecorators();

						if (m_TS && IsName(n_abstract) && PeekSameLine() == T.Class)
							L.Next();

						if (L.Kind != T.Export)
							return new DeclarationStatement(ParseClass(NodeKind.ClassDeclaration, true));

						if (m_Scope != m_ItemScope)
							Fail("'import' and 'export' may only appear at the top level");

						// @a export class: those of the class behind the export
						int at = L.Start;
						Statement export = ParseExport();

						if (m_Decorators != null && !Failed)
							FailAt("Decorators are not valid here", at);

						return export;
					}
				case T.Name:
					if (IsName(n_let) && IsLetDeclaration())
						return ParseVariableStatement(DeclarationKind.Let);

					if (IsUsing(false) != DeclarationKind.Var)
					{
						if (m_Scope.Kind == ScopeKind.Script || m_Scope.Kind == ScopeKind.Switch)
							Fail("'using' may not stand at the top level of a script or in a case of a switch");

						return ParseVariableStatement(IsUsing(false));
					}

					if (IsName(n_async) && PeekSameLine() == T.Function)
					{
						int start = L.Start;
						L.Next();
						return ParseFunctionDeclaration(start, true);
					}

					if (m_TS && IsTypeScriptStatement())
						return ParseTypeScriptStatement();

					break;
				case T.Enum:
					if (m_TS)
						return ParseTypeScriptStatement();

					break;
			}

			return ParseStatement(false);
		}

		// `let` is a declaration when a name, [ or { follows; otherwise it is a name itself (outside strict code).
		bool IsLetDeclaration()
		{
			T next = Peek();
			return next == T.Name || next == T.LBracket || next == T.LBrace || (next > T.RegExp && next < T.LBrace && m_Strict);
		}

		// Using for `using x`, AwaitUsing for `await using x`, all on one line; else Var.
		DeclarationKind IsUsing(bool forHead)
		{
			bool isAwait = IsName(n_await) && (m_Async || m_Module && !m_InFunction);

			if (!isAwait && !IsName(n_using))
				return DeclarationKind.Var;

			LexerState s = L.Save();
			L.Next();
			bool ok = true;

			if (isAwait)
			{
				ok = IsName(n_using) && !L.NewlineBefore;
				L.Next();
			}

			ok &= L.Kind == T.Name && !L.NewlineBefore;

			// for (using of x): a variable `using`
			if (ok && forHead && !isAwait && IsName(n_of))
			{
				L.Next();
				ok = L.Kind == T.Assign;
			}

			L.Restore(s);
			return !ok ? DeclarationKind.Var : isAwait ? DeclarationKind.AwaitUsing : DeclarationKind.Using;
		}

		// sub: the statement is the body of an if, a loop, a with or a label in one: no declaration may stand there
		Statement ParseStatement(bool sub)
		{
			if (!Enter())
				return Finish(new EmptyStatement(), L.Start);

			Statement s = ParseStatementInner(sub);
			m_Depth--;
			return s;
		}

		// how many labels stand directly before the statement that is read: a: b: while … has two that name the loop
		int m_LabelRun;

		Statement ParseStatementInner(bool sub)
		{
			int start = L.Start;
			int labelRun = m_LabelRun;
			m_LabelRun = 0;

			switch (L.Kind)
			{
				case T.LBrace:
					return ParseBlock(ScopeKind.Block);
				case T.Semicolon:
					L.Next();
					return Finish(new EmptyStatement(), start);
				case T.Var:
					return ParseVariableStatement(DeclarationKind.Var);
				case T.If:
					{
						// else if … else if …: a chain as long as the author likes, without a level each
						IfStatement first = null, last = null;

						for (; ; )
						{
							IfStatement n = NewIf();
							n.Start = L.Start;
							L.Next();
							Expect(T.LParen);
							n.Test = ParseExpression();
							Expect(T.RParen);
							n.Consequent = ParseSubStatement();
							n.End = L.LastEnd;

							if (last == null)
								first = n;
							else
								last.Alternate = n;

							last = n;

							if (!Eat(T.Else))
								break;

							if (L.Kind != T.If)
							{
								n.Alternate = ParseSubStatement();
								break;
							}
						}

						// each if of the chain ends where the chain ends
						for (IfStatement n = first; n != null; n = n.Alternate as IfStatement)
							n.End = L.LastEnd;

						return first;
					}
				case T.For:
					return ParseFor();
				case T.While:
					{
						var n = new WhileStatement(NodeKind.WhileStatement);
						L.Next();
						Expect(T.LParen);
						n.Test = ParseExpression();
						Expect(T.RParen);
						n.Body = ParseLoopBody();
						return Finish(n, start);
					}
				case T.Do:
					{
						var n = new WhileStatement(NodeKind.DoWhileStatement);
						L.Next();
						n.Body = ParseLoopBody();
						Expect(T.While);
						Expect(T.LParen);
						n.Test = ParseExpression();
						Expect(T.RParen);
						Eat(T.Semicolon); // do x; while (y) z is two statements: the ; may be left out
						return Finish(n, start);
					}
				case T.Return:
					{
						if (!m_InFunction || m_InStaticBlock)
							Fail("Illegal return statement");

						ReturnStatement n = NewReturn();
						L.Next();

						if (L.Kind != T.Semicolon && L.Kind != T.RBrace && L.Kind != T.EOF && !L.NewlineBefore)
							n.Argument = ParseExpression();

						Semicolon();
						return Finish(n, start);
					}
				case T.Break:
				case T.Continue:
					return ParseJump();
				case T.Throw:
					{
						var n = new ThrowStatement();
						L.Next();

						if (L.NewlineBefore)
							Fail("Illegal newline after throw");

						n.Argument = ParseExpression();
						Semicolon();
						return Finish(n, start);
					}
				case T.Try:
					return ParseTry();
				case T.Switch:
					return ParseSwitch();
				case T.With:
					{
						if (m_Strict)
							Fail("Strict mode code may not include a with statement");
#if JSENGINE_NO_EVAL
						Fail(LeftOut.Why("with", LeftOut.Eval));
#endif

						NeedWhole();
						var n = new WithStatement();
						L.Next();
						Expect(T.LParen);
						n.Object = ParseExpression();
						Expect(T.RParen);
						OpenScope(ScopeKind.With);
						n.Body = ParseStatement(true);
						n.Scope = CloseScope();
						return Finish(n, start);
					}
				case T.Debugger:
					L.Next();
					Semicolon();
					return Finish(new DebuggerStatement(), start);
				case T.Function:
					Fail("In strict mode code, functions can only be declared at top level or inside a block");
					return Finish(new EmptyStatement(), start);
				case T.Class:
					Unexpected();
					return Finish(new EmptyStatement(), start);
			}

			if (IsName(n_let) && Peek() == T.LBracket)
				Fail("Lexical declaration cannot appear in a single-statement context");

			if (IsName(n_async) && PeekSameLine() == T.Function)
				Fail("Async functions can only be declared at the top level or inside a block");

			// a label, or an expression
			Expression e = ParseExpression();
			var label = e as Identifier;

			if (label != null && !label.Parenthesized && L.Kind == T.Colon)
			{
				L.Next();
				m_RefCount--; // it is no use of a variable

				for (int i = m_LabelBase; i < m_LabelCount; i++)
				{
					if ((object)m_Labels[i] == label.Name)
						FailAt("Label '" + label.Name + "' has already been declared", label.Start);
				}

				if (m_LabelCount == m_Labels.Length)
				{
					Array.Resize(ref m_Labels, m_LabelCount * 2);
					Array.Resize(ref m_LabelIsLoop, m_LabelCount * 2);
				}

				m_Labels[m_LabelCount] = label.Name;
				m_LabelIsLoop[m_LabelCount++] = false;

				if (L.Kind == T.For || L.Kind == T.While || L.Kind == T.Do)
				{
					for (int i = m_LabelCount - 1 - labelRun; i < m_LabelCount; i++)
						m_LabelIsLoop[i] = true;
				}

				m_LabelRun = labelRun + 1;

				if (label.Start == m_ArgumentsAt)
					m_ArgumentsAt = -1; // a label named arguments is no use of arguments

				var n = new LabeledStatement { Label = label };
				n.Body = L.Kind == T.Function && !m_Strict && !sub && Peek() != T.Star ? ParseFunctionDeclaration(L.Start, false) : ParseStatement(sub);
				m_LabelCount--;
				return Finish(n, start);
			}

			CheckCover(start);
			ExpressionStatement statement = NewStatement(e);
			Semicolon();
			return Finish(statement, start);
		}

		// The body of an if, a loop or a with: a statement, and outside strict code a function declaration.
		Statement ParseSubStatement()
		{
			if (L.Kind == T.Function && !m_Strict && Peek() != T.Star)
			{
				OpenScope(ScopeKind.Block);
				var block = new BlockStatement { Start = L.Start };
				block.Body = new Statement[] { ParseFunctionDeclaration(L.Start, false) };
				block.End = L.LastEnd;
				block.Scope = CloseScope();
				return block;
			}

			return ParseStatement(true);
		}

		Statement ParseLoopBody()
		{
			m_Loops++;
			m_Breakables++;
			Statement s = ParseStatement(true);
			m_Loops--;
			m_Breakables--;
			return s;
		}

		BlockStatement ParseBlock(ScopeKind kind)
		{
			BlockStatement block = NewBlock();
			int start = L.Start;
			Expect(T.LBrace);

			if (kind != ScopeKind.Function)
				OpenScope(kind);

			int mark = m_Sp;

			while (L.Kind != T.RBrace && L.Kind != T.EOF)
				Push(ParseStatementListItem());

			block.Body = TakeStatements(mark);

			if (kind != ScopeKind.Function)
				block.Scope = CloseScope();

			Expect(T.RBrace);
			return Finish(block, start);
		}

		Statement ParseJump()
		{
			int start = L.Start;
			bool isBreak = L.Kind == T.Break;
			var n = new JumpStatement(isBreak ? NodeKind.BreakStatement : NodeKind.ContinueStatement);
			L.Next();

			if (L.Kind == T.Name && !L.NewlineBefore)
			{
				n.Label = ParseIdentifierName();
				bool found = false;

				for (int i = m_LabelBase; i < m_LabelCount; i++)
				{
					if ((object)m_Labels[i] == n.Label.Name)
					{
						found = true;

						if (!isBreak && !m_LabelIsLoop[i])
							FailAt("Illegal continue statement: '" + n.Label.Name + "' does not denote an iteration statement", n.Label.Start);
					}
				}

				if (!found)
					FailAt("Undefined label '" + n.Label.Name + "'", n.Label.Start);
			}
			else if (isBreak ? m_Breakables == 0 : m_Loops == 0)
			{
				FailAt(isBreak ? "Illegal break statement" : "Illegal continue statement: no surrounding iteration statement", start);
			}

			Semicolon();
			return Finish(n, start);
		}

		Statement ParseTry()
		{
			int start = L.Start;
			var n = new TryStatement();
			L.Next();
			n.Block = ParseBlock(ScopeKind.Block);

			if (L.Kind == T.Catch)
			{
				var c = new CatchClause();
				int at = L.Start;
				L.Next();
				OpenScope(ScopeKind.Catch);

				if (Eat(T.LParen))
				{
					bool isName = L.Kind == T.Name;
					c.Param = ParseBindingTarget(isName ? VariableKind.CatchParameter : VariableKind.Let);

					if (!isName)
						DeclaredUpTo(m_Scope, 0, L.Start);

					if (m_TS && L.Kind == T.Colon)
						SkipTypeAnnotation();

					Expect(T.RParen);
				}

				c.Body = ParseBlock(ScopeKind.Block);
				c.Scope = CloseScope();
				n.Handler = Finish(c, at);
			}

			if (Eat(T.Finally))
				n.Finalizer = ParseBlock(ScopeKind.Block);
			else if (n.Handler == null)
				Fail("Missing catch or finally after try");

			return Finish(n, start);
		}

		Statement ParseSwitch()
		{
			int start = L.Start;
			var n = new SwitchStatement();
			L.Next();
			Expect(T.LParen);
			n.Discriminant = ParseExpression();
			Expect(T.RParen);
			Expect(T.LBrace);
			OpenScope(ScopeKind.Switch);
			m_Breakables++;
			int mark = m_Sp;
			bool hasDefault = false;

			while (L.Kind != T.RBrace && L.Kind != T.EOF)
			{
				var c = new SwitchCase();
				int at = L.Start;

				if (Eat(T.Case))
				{
					c.Test = ParseExpression();
				}
				else
				{
					if (hasDefault)
						Fail("More than one default clause in switch statement");

					hasDefault = true;
					Expect(T.Default);
				}

				Expect(T.Colon);
				int inner = m_Sp;

				while (L.Kind != T.Case && L.Kind != T.Default && L.Kind != T.RBrace && L.Kind != T.EOF)
					Push(ParseStatementListItem());

				c.Consequent = TakeStatements(inner);
				Push(Finish(c, at));
			}

			n.Cases = Take<SwitchCase>(mark);
			m_Breakables--;
			n.Scope = CloseScope();
			Expect(T.RBrace);
			return Finish(n, start);
		}

		Statement ParseVariableStatement(DeclarationKind kind)
		{
			VariableDeclaration d = ParseVariableDeclaration(kind, false);
			Semicolon();
			d.End = L.LastEnd;
			return d;
		}

		// The token is var, let or const. In the head of a for statement `in` ends an initializer.
		VariableDeclaration ParseVariableDeclaration(DeclarationKind kind, bool forHead)
		{
			VariableDeclaration d = NewDeclaration(kind);
			int start = L.Start;

			if (kind == DeclarationKind.AwaitUsing)
			{
				m_ContainsAwait = true;
				L.Next();
			}

			L.Next();
			int mark = m_Sp;
			VariableKind variableKind = kind == DeclarationKind.Var ? VariableKind.Var : kind == DeclarationKind.Let ? VariableKind.Let : VariableKind.Const;

			do
			{
				VariableDeclarator v = NewDeclarator();
				int at = L.Start;
				Scope scope = m_Scope;
				int declaredBefore = scope.Count;
				v.Id = kind >= DeclarationKind.Using ? ParseBindingIdentifier(variableKind) : ParseBindingTarget(variableKind);

				if (m_TS)
				{
					if (L.Kind == T.Bang)
						L.Next();

					if (L.Kind == T.Colon)
						SkipTypeAnnotation();
				}

				if (Eat(T.Assign))
				{
					int valueAt = L.Start;
					v.Init = ParseMaybeAssign(forHead);
					CheckCover(valueAt);
				}
				else if (m_Ambient == 0 && (!forHead || !(L.Kind == T.In || IsName(n_of))))
				{
					if (kind >= DeclarationKind.Using || kind == DeclarationKind.Const && !m_TS)
						Fail("Missing initializer in const declaration");
					else if (v.Id.Kind != NodeKind.Identifier)
						Fail("Missing initializer in destructuring declaration");
				}

				Finish(v, at);

				if (variableKind != VariableKind.Var)
					DeclaredUpTo(scope, declaredBefore, v.End);

				Push(v);
			}
			while (Eat(T.Comma));

			d.Declarations = Take<VariableDeclarator>(mark);
			return Finish(d, start);
		}

		Statement ParseFor()
		{
			int start = L.Start;
			L.Next();
			bool isAwait = false;

			if (IsName(n_await))
			{
				if (!m_Async && !(m_Module && !m_InFunction))
					Fail("for await is only valid in async functions and the top level bodies of modules");

				isAwait = true;
				m_ContainsAwait = true;
				L.Next();
			}

			Expect(T.LParen);
			OpenScope(ScopeKind.For);
			Node init = null;
			int initAt = L.Start;

			if (L.Kind == T.Semicolon)
			{
			}
			else if (L.Kind == T.Var || L.Kind == T.Const || (IsName(n_let) && IsLetDeclaration()))
			{
				init = ParseVariableDeclaration(L.Kind == T.Var ? DeclarationKind.Var : L.Kind == T.Const ? DeclarationKind.Const : DeclarationKind.Let, true);
			}
			else if (IsUsing(true) != DeclarationKind.Var)
			{
				init = ParseVariableDeclaration(IsUsing(true), true);

				if (L.Kind == T.In)
					Unexpected();
			}
			else
			{
				bool isLet = IsName(n_let);
				Expression e = ParseExpressionNoIn();

				if (L.Kind == T.In || IsName(n_of))
				{
					if (isLet && L.Kind != T.In)
						FailAt("The left-hand side of a for-of loop may not be 'let'", initAt);

					init = CallAsTarget(e) ? e : ToAssignable(e, false);

					if (init.Kind == NodeKind.AssignmentPattern || e.Parenthesized && init.Kind != NodeKind.Identifier && init.Kind != NodeKind.MemberExpression)
						FailAt("Invalid left-hand side in for-loop", initAt);

					// for (async of …) is the start of an arrow function, and nothing else
					if (!isAwait && L.Kind != T.In && e.Kind == NodeKind.Identifier && !e.Parenthesized && (object)((Identifier)e).Name == n_async && e.End - e.Start == 5)
						FailAt("The left-hand side of a for-of loop may not be 'async'", initAt);
				}
				else
				{
					CheckCover(initAt);
				}

				init = init ?? e;
			}

			if (L.Kind == T.In || IsName(n_of))
			{
				bool isOf = L.Kind != T.In;
				var n = new ForEachStatement(isOf ? NodeKind.ForOfStatement : NodeKind.ForInStatement) { Left = init, Await = isAwait };
				var declaration = init as VariableDeclaration;

				if (declaration != null && (declaration.Declarations.Length != 1 || (declaration.Declarations[0].Init != null && (isOf || m_Strict || declaration.DeclarationKind != DeclarationKind.Var || declaration.Declarations[0].Id.Kind != NodeKind.Identifier))))
					FailAt("Invalid left-hand side in for-" + (isOf ? "of" : "in") + " loop", initAt);

				if (isAwait && !isOf)
					Unexpected();

				L.Next();
				int rightAt = L.Start;
				n.Right = isOf ? ParseMaybeAssign(false) : ParseExpression();
				CheckCover(rightAt);
				Expect(T.RParen);
				n.Body = ParseLoopBody();
				n.Scope = CloseScope();
				return Finish(n, start);
			}

			if (isAwait)
				Unexpected();

			var f = new ForStatement { Init = init };
			Expect(T.Semicolon);

			if (L.Kind != T.Semicolon)
				f.Test = ParseExpression();

			Expect(T.Semicolon);

			if (L.Kind != T.RParen)
				f.Update = ParseExpression();

			Expect(T.RParen);
			f.Body = ParseLoopBody();
			f.Scope = CloseScope();
			return Finish(f, start);
		}

		// ---- binding targets: the left of a declaration, a parameter -----------------------------------------------

		Identifier ParseBindingIdentifier(VariableKind kind)
		{
			Identifier id = NewIdentifier(L.Value ?? "");
			int start = L.Start;

			if (L.Kind != T.Name)
				Unexpected();
			else
				CheckBindingName(id.Name, start);

			L.Next();
			Finish(id, start);
			Declare(id, kind);
			return id;
		}

		void CheckBindingName(string name, int at)
		{
			if (L.Escaped && Lexer.ReservedWordOf(name) != T.Name)
				FailAt("Keyword must not contain escaped characters", at);

			if ((object)name == n_yield && (m_Generator || m_Strict) || (object)name == n_await && (m_Async || m_Module || m_InStaticBlock))
				FailAt("Unexpected reserved word '" + name + "'", at);

			if (m_Strict && ((object)name == n_let || (object)name == n_static || StrictReserved(name)))
				FailAt("Unexpected strict mode reserved word", at);
		}

		static bool StrictReserved(string name)
		{
			switch (name.Length)
			{
				case 6: return name == "public";
				case 7: return name == "package" || name == "private";
				case 9: return name == "interface" || name == "protected";
				case 10: return name == "implements";
			}

			return false;
		}

		Node ParseBindingTarget(VariableKind kind)
		{
			if (L.Kind == T.Name)
				return ParseBindingIdentifier(kind);

			if (!Enter())
				return Bad();

			int start = L.Start;
			Node result;

			if (Eat(T.LBracket))
			{
				int mark = m_Sp;

				while (L.Kind != T.RBracket && L.Kind != T.EOF)
				{
					if (L.Kind == T.Comma)
					{
						L.Next();
						Push(null);
						continue;
					}

					if (L.Kind == T.Ellipsis)
					{
						int at = L.Start;
						L.Next();
						Push(Finish(new SpreadElement(NodeKind.RestElement) { Argument = ParseBindingTarget(kind) }, at));

						if (L.Kind != T.RBracket)
							Fail("Rest element must be last element");

						break;
					}

					Push(ParseBindingElement(kind));

					if (L.Kind != T.RBracket)
						Expect(T.Comma);
				}

				var pattern = new ArrayPattern { Elements = Take<Node>(mark) };
				Expect(T.RBracket);
				result = Finish(pattern, start);
			}
			else if (Eat(T.LBrace))
			{
				int mark = m_Sp;

				while (L.Kind != T.RBrace && L.Kind != T.EOF)
				{
					int at = L.Start;

					if (Eat(T.Ellipsis))
					{
						Push(Finish(new SpreadElement(NodeKind.RestElement) { Argument = ParseBindingIdentifier(kind) }, at));

						if (L.Kind != T.RBrace)
							Fail("Rest element must be last element");

						break;
					}

					Property p = NewProperty();
					bool wasName = L.Kind == T.Name;
					bool escaped = L.Escaped;
					p.Key = ParsePropertyName(out p.Computed);

					if (Eat(T.Colon))
					{
						p.Value = ParseBindingElement(kind);
					}
					else
					{
						// {a} and {a = 1}: the name is the variable too
						var key = p.Key as Identifier;

						if (key == null || !wasName || p.Computed)
						{
							Unexpected();
							break;
						}

						Identifier id = NewIdentifier(key.Name);
						id.Start = key.Start;
						id.End = key.End;
						L.Escaped = escaped;
						CheckBindingName(id.Name, id.Start);
						Declare(id, kind);
						p.Shorthand = true;
						p.Value = id;

						if (Eat(T.Assign))
						{
							int valueAt = L.Start;
							var withDefault = new AssignmentPattern { Left = id, Right = ParseMaybeAssign(false) };
							CheckCover(valueAt);
							p.Value = Finish(withDefault, at);
						}
					}

					Push(Finish(p, at));

					if (L.Kind != T.RBrace)
						Expect(T.Comma);
				}

				var pattern = new ObjectPattern { Properties = Take<Node>(mark) };
				Expect(T.RBrace);
				result = Finish(pattern, start);
			}
			else
			{
				Unexpected();
				result = Bad();
			}

			m_Depth--;
			return result;
		}

		// A target with an optional default: an element of a pattern, a parameter.
		Node ParseBindingElement(VariableKind kind)
		{
			int start = L.Start;
			Node target = ParseBindingTarget(kind);

			if (m_TS)
			{
				if (L.Kind == T.Question)
					L.Next();

				if (L.Kind == T.Colon)
					SkipTypeAnnotation();
			}

			if (!Eat(T.Assign))
				return target;

			int valueAt = L.Start;
			var p = new AssignmentPattern { Left = target, Right = ParseMaybeAssign(false) };
			CheckCover(valueAt);
			return Finish(p, start);
		}

		// ---- functions ---------------------------------------------------------------------------------------------

		// What a function saves of the function around it.
		struct Outer
		{
			public bool Strict, InFunction, Async, Generator, InClassField, InStaticBlock, ContainsYield, ContainsAwait, SuperCall, SuperProperty, NewTarget, InParameters, InCall;
			public int Loops, Breakables, LabelCount, LabelBase, DuplicateParameterAt, LastYieldAt, LastAwaitAt, Mark;
		}

		int m_LabelBase;
		int m_DuplicateParameterAt = -1;
		bool m_PlainFunction;
		// the scope whose statements may be import and export: the file's, or a namespace's
		Scope m_ItemScope;

		// private names: those that the classes around declare, and the uses that no class has answered yet
		string[] m_PrivateNames = new string[8];
		byte[] m_PrivateKinds = new byte[8];
		int[] m_PrivateBefore = new int[8]; // the place of the same name in a class around, or -1
		Dictionary<string, int> m_PrivatePlaces; // of the innermost one of each name
		int m_PrivateCount, m_ClassDepth;
		PrivateIdentifier[] m_PrivateUses = new PrivateIdentifier[8];
		int m_PrivateUseCount;

		const byte PrivateGetter = 1, PrivateSetter = 2, PrivateOther = 3, PrivateStatic = 4;

		int PrivatePlace(string name)
		{
			int place;
			return m_PrivatePlaces != null && m_PrivatePlaces.TryGetValue(name, out place) ? place : -1;
		}

		void DeclarePrivate(string name, byte kind, int from, int at)
		{
			int i = PrivatePlace(name);

			if (i >= from)
			{
				byte had = m_PrivateKinds[i];

				if ((had & PrivateStatic) == (kind & PrivateStatic) && (had & 3) + (kind & 3) == 3 && (had & 3) != 3 && (kind & 3) != 3)
					m_PrivateKinds[i] = (byte)(had | 3);
				else
					FailAt("Identifier '#" + name + "' has already been declared", at);

				return;
			}

			if (m_PrivateCount == m_PrivateNames.Length)
			{
				Array.Resize(ref m_PrivateNames, m_PrivateCount * 2);
				Array.Resize(ref m_PrivateKinds, m_PrivateCount * 2);
				Array.Resize(ref m_PrivateBefore, m_PrivateCount * 2);
			}

			m_PrivatePlaces = m_PrivatePlaces ?? new Dictionary<string, int>();
			m_PrivatePlaces[name] = m_PrivateCount;
			m_PrivateBefore[m_PrivateCount] = i;
			m_PrivateNames[m_PrivateCount] = name;
			m_PrivateKinds[m_PrivateCount++] = kind;
		}

		// At the end of a class: a use that it does not declare is left for the class around, or is an error.
		void ResolvePrivateUses(int names, int uses)
		{
			int keep = uses;

			for (int i = uses; i < m_PrivateUseCount; i++)
			{
				PrivateIdentifier use = m_PrivateUses[i];

				if (PrivatePlace(use.Name) >= names)
					continue;

				if (m_ClassDepth == 1 && IsPrivateAround(use.Name))
					continue;

				if (m_ClassDepth == 1)
					FailAt("Private field '#" + use.Name + "' must be declared in an enclosing class", use.Start);
				else
					m_PrivateUses[keep++] = use;
			}

			for (int i = keep; i < m_PrivateUseCount; i++)
				m_PrivateUses[i] = null;

			m_PrivateUseCount = keep;

			while (m_PrivateCount > names)
			{
				m_PrivateCount--;
				m_PrivatePlaces[m_PrivateNames[m_PrivateCount]] = m_PrivateBefore[m_PrivateCount];
			}
		}

		Outer EnterFunction(bool isAsync, bool generator, bool arrow)
		{
			var o = new Outer
			{
				Strict = m_Strict, InFunction = m_InFunction, Async = m_Async, Generator = m_Generator, InClassField = m_InClassField,
				InStaticBlock = m_InStaticBlock, ContainsYield = m_ContainsYield, ContainsAwait = m_ContainsAwait,
				SuperCall = m_AllowSuperCall, SuperProperty = m_AllowSuperProperty, NewTarget = m_AllowNewTarget, InParameters = m_InParameters,
				Loops = m_Loops, Breakables = m_Breakables, LabelCount = m_LabelCount, LabelBase = m_LabelBase,
				DuplicateParameterAt = m_DuplicateParameterAt, LastYieldAt = m_LastYieldAt, LastAwaitAt = m_LastAwaitAt, Mark = Mark(), InCall = m_InCall,
			};

			m_DuplicateParameterAt = -1;

			m_LabelBase = m_LabelCount;

			m_InFunction = true;
			m_Async = isAsync;
			m_Generator = generator;
			m_ContainsYield = m_ContainsAwait = false;
			m_Loops = m_Breakables = 0;
			m_InClassField |= m_InStaticBlock; // an arrow function there has no arguments either, but `await` is a name in it
			m_InStaticBlock = false;
			m_InParameters = false;
			m_InCall = false;

			if (!arrow)
			{
				m_InClassField = false;
				m_AllowSuperCall = m_AllowSuperProperty = false;
				m_AllowNewTarget = true;
			}

			return o;
		}

		void LeaveFunction(in Outer o)
		{
			m_Strict = o.Strict; m_InFunction = o.InFunction; m_Async = o.Async; m_Generator = o.Generator; m_InClassField = o.InClassField;
			m_InStaticBlock = o.InStaticBlock; m_ContainsYield = o.ContainsYield; m_ContainsAwait = o.ContainsAwait;
			m_MarkCount = o.Mark; m_InCall = o.InCall; m_InParameters = o.InParameters; m_AllowSuperCall = o.SuperCall; m_AllowSuperProperty = o.SuperProperty; m_AllowNewTarget = o.NewTarget;
			m_Loops = o.Loops; m_Breakables = o.Breakables; m_LabelCount = o.LabelCount; m_LabelBase = o.LabelBase; m_DuplicateParameterAt = o.DuplicateParameterAt;
			m_LastYieldAt = o.LastYieldAt; m_LastAwaitAt = o.LastAwaitAt; // those of the function are not in the parameters of an arrow function around it
		}

		// The token is `function`; start is where `async` stood, if it did.
		Statement ParseFunctionDeclaration(int start, bool isAsync)
		{
			FunctionNode f = ParseFunction(NodeKind.FunctionDeclaration, start, isAsync, true);
			return f == null ? (Statement)Finish(new EmptyStatement(), start) : new DeclarationStatement(f);
		}

		// Null for an overload of TypeScript: a function without a body.
		FunctionNode ParseFunction(NodeKind kind, int start, bool isAsync, bool nameRequired)
		{
			var f = new FunctionNode(kind) { Async = isAsync };
			Expect(T.Function);
			f.Generator = Eat(T.Star);
			Identifier name = null;
			bool isNew = false; // for TypeScript: the name was not there before

			if (kind == NodeKind.FunctionDeclaration)
			{
				if (L.Kind == T.Name)
				{
					// the name belongs to the scope around: there yield and await mean what they mean around
					m_PlainFunction = !isAsync && !f.Generator;
					isNew = m_TS && m_Scope.FindHere(L.Value) == null;

					if (m_TS && !isNew && IsOverload())
					{
						name = new Identifier { Name = L.Value };
						L.Next();
					}
					else
					{
						name = ParseBindingIdentifier(VariableKind.Function);
					}
				}
				else if (nameRequired)
				{
					Unexpected();
				}
			}

			Outer outer = EnterFunction(isAsync, f.Generator, false);
			int refMark = m_RefCount, scopeMark = m_ScopeCount;
			Scope scope = OpenScope(ScopeKind.Function);
			scope.Hoisted = kind == NodeKind.FunctionDeclaration;

			if (kind == NodeKind.FunctionExpression && L.Kind == T.Name)
			{
				name = new Identifier { Name = L.Value };

				// the name of a generator or an async function expression is read as inside it
				CheckBindingName(name.Name, L.Start);

				if (m_Strict && ((object)name.Name == n_eval || (object)name.Name == n_arguments))
					Fail("Unexpected eval or arguments in strict mode");

				int at = L.Start;
				L.Next();
				Finish(name, at);
				name.Variable = Add(scope, name.Name, VariableKind.FunctionName, 0);
			}

			f.Id = name;

			int from = L.Start;
			bool hasBody = Skip(f) || ParseParametersAndBody(f, false);
			f.Scope = CloseScope();
			LeaveFunction(outer);
			Finish(f, start);

			if (hasBody)
				MakeLate(f, from, refMark, scopeMark, outer.Mark);

			if (!hasBody)
			{
				if (kind == NodeKind.FunctionExpression)
				{
					Unexpected();
					return f;
				}

				// an overload: the declaration that follows has the body
				if (isNew)
					m_Scope.RemoveLast();

				Semicolon();
				return null;
			}

			if (kind == NodeKind.FunctionDeclaration && name != null)
			{
				m_Scope.AddFunction(f);

				if (m_Scope != m_Scope.Function && !m_Strict && !isAsync && !f.Generator && f.Id != null)
				{
					if (m_BlockFunctionCount == m_BlockFunctions.Length)
						Array.Resize(ref m_BlockFunctions, 2 * m_BlockFunctionCount);

					m_BlockFunctions[m_BlockFunctionCount++] = f;
				}
			}

			return f;
		}

		FunctionNode[] m_BlockFunctions = new FunctionNode[4]; // of code that is not strict
		int m_BlockFunctionCount;

		// Old code sees a function of a block outside it too, if a var in its place would not be an error.
		void ShowOutside(FunctionNode f)
		{
			string name = f.Id.Name;
			Scope s = f.Id.Variable.Scope, function = s.Function;

			if (function.IsEval && !function.Strict && m_IsTaken != null && m_IsTaken(name))
				return;

			for (s = s.Parent; s != function; s = s.Parent)
			{
				Variable inner = s.FindHere(name);

				if (inner != null && inner.Kind != VariableKind.CatchParameter)
					return;
			}

			Variable v = function.FindHere(name);

			if ((object)name == n_arguments || v != null && v.Kind != VariableKind.Var && v.Kind != VariableKind.Function && v.Kind != VariableKind.FunctionName)
				return;

			if (v == null)
				v = Add(function, name, VariableKind.Var, f.Id.Start);
			else if (v.Kind == VariableKind.FunctionName)
				v.Kind = VariableKind.Var;

			v.Assigned = true;
			v.Writes++;
			f.Outer = new Identifier { Name = name, Start = f.Id.Start, End = f.Id.End, Variable = v };

			if (function.HasEval)
				Scope.OpenToEval(v);

			if (function.IsEval && !function.Strict)
			{
				v.IsOutside = true;
				f.Outer.Variable = null;
				f.Outer.Written = f.Outer.PassesCatch = true;
				AddRef(f.Outer);
				m_RefScopes[m_RefCount - 1] = function;
			}
		}

		// From ( to the end of the body, in the function's scope. False for a signature of TypeScript without a body.
		bool ParseParametersAndBody(FunctionNode f, bool method)
		{
			if (m_TS && L.Kind == T.Less)
				SkipTypeParameters();

			Expect(T.LParen);
			int mark = m_Sp;
			bool simple = true;
			m_InParameters = true;

			while (L.Kind != T.RParen && L.Kind != T.EOF)
			{
				int at = L.Start;

				if (m_TS && L.Kind == T.This)
				{
					// a type for `this`: no parameter
					L.Next();

					if (L.Kind == T.Colon)
						SkipTypeAnnotation();

					if (L.Kind != T.RParen)
						Expect(T.Comma);

					continue;
				}

				if (Eat(T.Ellipsis))
				{
					Node target = ParseBindingTarget(VariableKind.Parameter);

					if (m_TS && L.Kind == T.Colon)
						SkipTypeAnnotation();

					Push(Finish(new SpreadElement(NodeKind.RestElement) { Argument = target }, at));
					simple = false;

					if (L.Kind != T.RParen)
						Fail("Rest parameter must be last formal parameter");

					break;
				}

				if (m_TS && L.Kind == T.At)
				{
					f.DecoratorAt = m_LastWholeAt = L.Start;
					ParseDecorators();
				}

				Node p = m_TS ? ParseTypeScriptParameter() : ParseBindingElement(VariableKind.Parameter);
				simple = simple && (p.Kind == NodeKind.Identifier || p is TSParameterProperty && ((TSParameterProperty)p).Parameter.Kind == NodeKind.Identifier);
				Push(p);

				if (L.Kind != T.RParen)
					Expect(T.Comma);
			}

			f.Params = Take<Node>(mark);
			f.SimpleParameters = simple;
			m_InParameters = false;
			Expect(T.RParen);

			if (m_DuplicateParameterAt >= 0 && (method || !simple))
				FailAt("Duplicate parameter name not allowed in this context", m_DuplicateParameterAt);

			if (m_TS)
			{
				if (L.Kind == T.Colon)
					SkipReturnType();

				if (L.Kind != T.LBrace)
					return false;
			}

			f.Body = ParseFunctionBody(f);
			return true;
		}

		// isWhole: the text is the body, without { and }.
		BlockStatement ParseFunctionBody(FunctionNode f, bool isWhole = false)
		{
			BlockStatement block = NewBlock();

			if (!Enter())
				return block;

			int start = L.Start;
			bool strictBefore = m_Strict;

			if (!f.SimpleParameters)
				m_Scope.BodyStart = start;

			if (!isWhole)
				Expect(T.LBrace);

			int mark = m_Sp, octalAt = -1;
			bool directives = true, sawBefore = m_SawUseStrict;
			int labels = m_LabelCount;
			m_SawUseStrict = false;

			while ((isWhole || L.Kind != T.RBrace) && L.Kind != T.EOF)
			{
				Statement s = ParseStatementListItem();
				directives = directives && Directive(s, ref octalAt);
				Push(s);
			}

			m_LabelCount = labels;
			block.Body = TakeStatements(mark);

			if (m_SawUseStrict && !f.SimpleParameters)
				FailAt("Illegal 'use strict' directive in function with non-simple parameter list", start);

			m_SawUseStrict = sawBefore;

			if (m_Strict && !strictBefore)
			{
				// the names of the function and of its parameters were read before the directive
				CheckStrictNames(f);
			}

			m_Scope.Strict = m_Strict;
			f.ContainsYield = m_ContainsYield;
			f.ContainsAwait = m_ContainsAwait;
			m_Depth--;

			if (!isWhole)
				Expect(T.RBrace);

			return Finish(block, start);
		}

		void CheckStrictName(Identifier id)
		{
			if (id != null && ((object)id.Name == n_eval || (object)id.Name == n_arguments))
				FailAt("Unexpected eval or arguments in strict mode", id.Start);

			if (id != null && ((object)id.Name == n_let || (object)id.Name == n_static || (object)id.Name == n_yield || StrictReserved(id.Name)))
				FailAt("Unexpected strict mode reserved word", id.Start);
		}

		void CheckStrictNames(FunctionNode f)
		{
			CheckStrictName(f.Id);

			for (int i = 0; i < f.Params.Length; i++)
			{
				var id = f.Params[i] as Identifier;

				if (id == null)
					continue;

				CheckStrictName(id);

				for (int k = 0; k < i; k++)
				{
					var other = f.Params[k] as Identifier;

					if (other != null && (object)other.Name == id.Name)
						FailAt("Duplicate parameter name not allowed in this context", id.Start);
				}
			}
		}

		// A method of a class or of an object literal: from ( on.
		FunctionNode ParseMethod(int start, bool isAsync, bool generator, bool constructor, bool derived)
		{
			var f = new FunctionNode(NodeKind.FunctionExpression) { Async = isAsync, Generator = generator };
			Outer outer = EnterFunction(isAsync, generator, false);
			m_AllowSuperProperty = true;
			m_AllowSuperCall = constructor && derived;
			int refMark = m_RefCount, scopeMark = m_ScopeCount, from = L.Start;
			OpenScope(ScopeKind.Function);
			bool hasBody = Skip(f) || ParseParametersAndBody(f, true);
			f.Scope = CloseScope();
			LeaveFunction(outer);
			Finish(f, start);

			if (hasBody && !constructor) // what a constructor does to the fields is with their class
				MakeLate(f, from, refMark, scopeMark, outer.Mark);

			if (!hasBody)
			{
				Semicolon();
				return null;
			}

			return f;
		}

		// ---- classes -----------------------------------------------------------------------------------------------

		ClassNode ParseClass(NodeKind kind, bool nameRequired)
		{
			int start = L.Start;
			var c = new ClassNode(kind);

			if (!Enter())
				return c;

			c.Decorators = L.Kind == T.At ? ParseDecorators() : m_Decorators;
			m_Decorators = null;

			Expect(T.Class);
			bool strict = m_Strict;
			m_Strict = true;
			Identifier outerName = null;

			if (L.Kind == T.Name && !(m_TS && IsName(n_implements)))
			{
				if (kind == NodeKind.ClassDeclaration)
				{
					outerName = ParseBindingIdentifier(VariableKind.Class);
					outerName.Variable.Declared = int.MaxValue; // until the class is whole
				}
				else
				{
					outerName = new Identifier { Name = L.Value };
					CheckBindingName(outerName.Name, L.Start);
					int at = L.Start;
					L.Next();
					Finish(outerName, at);
				}
			}
			else if (nameRequired && kind == NodeKind.ClassDeclaration)
			{
				Unexpected();
			}

			c.Id = outerName;
			Scope scope = OpenScope(ScopeKind.Class);

			if (outerName != null)
			{
				Variable inner = Add(scope, outerName.Name, VariableKind.Const, int.MaxValue);

				if (kind == NodeKind.ClassExpression)
					outerName.Variable = inner;
			}

			if (m_TS && L.Kind == T.Less)
				SkipTypeParameters();

			if (Eat(T.Extends))
			{
				int at = L.Start;
				c.SuperClass = ParseLeftHandSide();
				CheckCover(at);

				if (m_TS && L.Kind == T.Less)
					SkipTypeArguments();
			}

			if (m_TS && EatName(n_implements))
			{
				do SkipHeritage();
				while (Eat(T.Comma));
			}

			Expect(T.LBrace);
			int mark = m_Sp, privateNames = m_PrivateCount, privateUses = m_PrivateUseCount;
			m_ClassDepth++;
			bool hasConstructor = false;

			while (L.Kind != T.RBrace && L.Kind != T.EOF)
			{
				if (Eat(T.Semicolon))
					continue;

				Node member = ParseClassMember(c.SuperClass != null, ref hasConstructor, privateNames);

				if (member != null)
					Push(member);
			}

			c.Body = Take<Node>(mark);
			ResolvePrivateUses(privateNames, privateUses);
			m_ClassDepth--;
			Expect(T.RBrace);
			c.Scope = CloseScope();
			m_Strict = strict;
			m_Depth--;
			Finish(c, start);

			if (kind == NodeKind.ClassDeclaration && outerName != null && outerName.Variable != null)
				outerName.Variable.Declared = c.End;

			return c;
		}

		Decorator[] m_Decorators; // before the export of the class that comes

		Decorator[] ParseDecorators()
		{
			int mark = m_Sp;
			m_LastWholeAt = L.Start;

			while (L.Kind == T.At)
			{
				int at = L.Start;
				L.Next();
				var d = new Decorator();

				if (L.Kind == T.LParen)
				{
					L.Next();
					d.Expression = ParseExpression();
					Expect(T.RParen);
				}
				else
				{
					// a name, then .name as often as wanted, then one call
					Expression e = ParseIdentifierReference();

					while (L.Kind == T.Dot)
					{
						L.Next();
						var m = new MemberExpression { Object = e };
						MemberName(m);
						e = Finish(m, at + 1);
					}

					if (L.Kind == T.LParen)
					{
						var call = new CallExpression(NodeKind.CallExpression) { Callee = e };
						L.Next();
						call.Arguments = ParseArguments();
						e = Finish(call, at + 1);
					}

					d.Expression = e;
				}

				Push(Finish(d, at));
			}

			return Take<Decorator>(mark);
		}

		Node ParseClassMember(bool derived, ref bool hasConstructor, int privateNames)
		{
			int start = L.Start, nameStart = start;
			Decorator[] decorators = L.Kind == T.At ? ParseDecorators() : null;
			bool isStatic = false, isAsync = false, generator = false, accessor = false;
			PropertyKind kind = PropertyKind.Method;

			bool ambient = m_TS && SkipTypeScriptModifiers();

			// static, and then not ( = ; } which make it a member named static
			if (IsName(n_static) && !EndsMemberName(Peek()))
			{
				L.Next();
				isStatic = true;
				nameStart = L.Start;

				if (L.Kind == T.LBrace)
				{
					var block = new StaticBlock();
					Outer outer = EnterFunction(false, false, false);
					m_AllowSuperProperty = true;
					m_InStaticBlock = true;
					OpenScope(ScopeKind.ClassStaticBlock);
					L.Next();
					int mark = m_Sp;

					while (L.Kind != T.RBrace && L.Kind != T.EOF)
						Push(ParseStatementListItem());

					block.Body = TakeStatements(mark);
					CheckArguments(start);
					block.Scope = CloseScope();
					block.Scope.ClassMember = true;
					LeaveFunction(outer);
					Expect(T.RBrace);
					return Finish(block, start);
				}

				if (m_TS && SkipTypeScriptModifiers())
					ambient = true;
			}

			if (IsName(n_accessor) && !EndsMemberName(PeekSameLine()) && PeekSameLine() != T.EOF)
			{
				L.Next();
				accessor = true;
			}

			if (IsName(n_async) && !EndsMemberName(PeekSameLine()) && PeekSameLine() != T.EOF)
			{
				L.Next();
				isAsync = true;
			}

			if (Eat(T.Star))
				generator = true;

			if (!isAsync && !generator && (IsName(n_get) || IsName(n_set)) && !EndsMemberName(Peek()) && Peek() != T.Star)
			{
				kind = IsName(n_get) ? PropertyKind.Get : PropertyKind.Set;
				L.Next();
			}

			if (m_TS && L.Kind == T.LBracket && IsIndexSignature())
			{
				L.Next();
				L.Next();
				SkipTypeAnnotation();
				Expect(T.RBracket);

				if (L.Kind == T.Colon)
					SkipTypeAnnotation();

				Semicolon();
				return null;
			}

			bool computed = false;
			bool plainName = L.Kind == T.Name || L.Kind == T.String;
			Expression key = L.Kind == T.PrivateName ? ParsePrivateName(false) : ParsePropertyName(out computed);
			string keyName = computed || !plainName ? null : key.Kind == NodeKind.Identifier ? ((Identifier)key).Name : key.Kind == NodeKind.StringLiteral ? ((StringLiteral)key).Value : null;

			if (m_TS && (L.Kind == T.Question || L.Kind == T.Bang))
				L.Next();

			if (L.Kind == T.LParen || (m_TS && L.Kind == T.Less))
			{
				bool constructor = !isStatic && keyName == "constructor";

				if (constructor)
				{
					if (kind != PropertyKind.Method || isAsync || generator)
						FailAt("Class constructor may not be an accessor, a generator or async", key.Start);

					kind = PropertyKind.Constructor;
				}
				else if (isStatic && keyName == "prototype")
				{
					FailAt("Classes may not have a static property named 'prototype'", key.Start);
				}
				else if (key.Kind == NodeKind.PrivateIdentifier && ((PrivateIdentifier)key).Name == "constructor")
				{
					FailAt("Classes may not have a private field named '#constructor'", key.Start);
				}

				if (key.Kind == NodeKind.PrivateIdentifier)
					DeclarePrivate(((PrivateIdentifier)key).Name, (byte)((kind == PropertyKind.Get ? PrivateGetter : kind == PropertyKind.Set ? PrivateSetter : PrivateOther) | (isStatic ? PrivateStatic : 0)), privateNames, key.Start);

				var m = new MethodDefinition { NameStart = nameStart, Key = key, Computed = computed, Static = isStatic, MethodKind = kind, Decorators = decorators };
				m.Value = ParseMethod(L.Start, isAsync, generator, constructor, derived);

				if (m.Value == null)
					return null; // an overload or an abstract method

				m.Value.Scope.ClassMember = true;
				m.Value.FunctionKind = kind == PropertyKind.Get ? FunctionKind.Getter : kind == PropertyKind.Set ? FunctionKind.Setter
					: !constructor ? FunctionKind.Method : derived ? FunctionKind.DerivedConstructor : FunctionKind.Constructor;

				if (constructor)
				{
					if (hasConstructor)
						FailAt("A class may only have one constructor", key.Start);

					hasConstructor = true;
				}

				if (kind == PropertyKind.Get && m.Value.Params != null && m.Value.Params.Length != 0)
					FailAt("Getter must not have any formal parameters", m.Value.Start);

				if (kind == PropertyKind.Set && m.Value.Params != null && (m.Value.Params.Length != 1 || m.Value.Params[0].Kind == NodeKind.RestElement))
					FailAt("Setter must have exactly one formal parameter", m.Value.Start);

				return Finish(m, start);
			}

			if (isAsync || generator || kind != PropertyKind.Method)
				Unexpected();

			if (keyName == "constructor" || (isStatic && keyName == "prototype"))
				FailAt("Classes may not have a field named '" + keyName + "'", key.Start);

			if (key.Kind == NodeKind.PrivateIdentifier && ((PrivateIdentifier)key).Name == "constructor")
				FailAt("Classes may not have a private field named '#constructor'", key.Start);

			if (key.Kind == NodeKind.PrivateIdentifier)
				DeclarePrivate(((PrivateIdentifier)key).Name, (byte)(PrivateOther | (isStatic ? PrivateStatic : 0)), privateNames, key.Start);

			var field = new PropertyDefinition { Key = key, Computed = computed, Static = isStatic, Accessor = accessor, Decorators = decorators };

			if (m_TS && L.Kind == T.Colon)
				SkipTypeAnnotation();

			if (Eat(T.Assign))
			{
				// the initializer runs as a method of its own, with this and without arguments
				Outer outer = EnterFunction(false, false, false);
				m_AllowSuperProperty = true;
				m_InClassField = true;
				OpenScope(ScopeKind.Function);
				int at = L.Start;
				field.Value = ParseMaybeAssign(false);
				CheckCover(at);
				CheckArguments(at);
				field.Scope = CloseScope();
				field.Scope.ClassMember = true;
				LeaveFunction(outer);
			}

			Semicolon();
			return ambient ? null : Finish(field, start);
		}

		static bool EndsMemberName(T next)
		{
			return next == T.LParen || next == T.Assign || next == T.Semicolon || next == T.RBrace || next == T.EOF || next == T.Colon || next == T.Question || next == T.Bang || next == T.Less;
		}

		// ---- modules -----------------------------------------------------------------------------------------------

		Node ParseModuleName()
		{
			if (L.Kind == T.String)
			{
				string text = L.Value;

				for (int i = 0; i < text.Length; i++)
				{
					if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
						i++;
					else if (char.IsSurrogate(text[i]))
						Fail("An export name cannot include a lone surrogate");
				}

				return ParseStringLiteral();
			}

			return ParseIdentifierName();
		}

		static string AttributeKey(ImportAttribute a) { return a.Key is Identifier id ? id.Name : ((StringLiteral)a.Key).Value; }

		internal StringLiteral ParseStringLiteral()
		{
			StringLiteral s = NewString(L.Value ?? "", L.LegacyOctal);
			int start = L.Start;

			if (L.Kind != T.String)
				Unexpected();

			if (L.LegacyOctal && m_Strict)
				Fail("Octal escape sequences are not allowed in strict mode");

			L.Next();
			return Finish(s, start);
		}

		ImportAttribute[] ParseImportAttributes()
		{
			if (L.Kind != T.With && !(m_TS && L.Kind == T.Name && L.Value == "assert" && !L.NewlineBefore))
				return null;

			L.Next();
			Expect(T.LBrace);
			int mark = m_Sp;

			while (L.Kind != T.RBrace && L.Kind != T.EOF)
			{
				int at = L.Start;
				var a = new ImportAttribute { Key = ParseModuleName() };
				Expect(T.Colon);
				a.Value = ParseStringLiteral();

				for (int i = mark; i < m_Sp; i++)
				{
					if (AttributeKey((ImportAttribute)m_Stack[i].Node) == AttributeKey(a))
						FailAt("Duplicate import attribute '" + AttributeKey(a) + "'", at);
				}

				Push(Finish(a, at));

				if (L.Kind != T.RBrace)
					Expect(T.Comma);
			}

			Expect(T.RBrace);
			return Take<ImportAttribute>(mark);
		}

		Statement ParseImport()
		{
			int start = L.Start;

			if (!m_Module && !m_TS)
				Fail("Cannot use import statement outside a module");

			L.Next();
			var n = new ImportDeclaration();
			int mark = m_Sp;

			if (m_TS && TryTypeScriptImport(start, out Statement special))
				return special;

			if (m_Scope.Parent != null && m_Ambient == 0)
				FailAt("An import in a namespace cannot name a module", start);

			if (L.Kind == T.String)
			{
				n.Source = ParseStringLiteral();
				n.Attributes = ParseImportAttributes();
				Semicolon();
				return Finish(n, start);
			}

			if (L.Kind == T.Name)
			{
				int at = L.Start;
				var s = new ModuleSpecifier(NodeKind.ImportDefaultSpecifier) { Local = ParseBindingIdentifier(VariableKind.Import) };
				Push(Finish(s, at));

				if (L.Kind != T.Comma)
					goto from;

				L.Next();
			}

			if (L.Kind == T.Star)
			{
				int at = L.Start;
				L.Next();

				if (!EatName(n_as))
					Unexpected();

				var s = new ModuleSpecifier(NodeKind.ImportNamespaceSpecifier) { Local = ParseBindingIdentifier(VariableKind.Import) };
				Push(Finish(s, at));
			}
			else
			{
				Expect(T.LBrace);

				while (L.Kind != T.RBrace && L.Kind != T.EOF)
				{
					int at = L.Start;

					if (m_TS && SkipTypeOnlySpecifier())
					{
						if (L.Kind != T.RBrace)
							Expect(T.Comma);

						continue;
					}

					var s = new ModuleSpecifier(NodeKind.ImportSpecifier);
					bool reserved = L.Kind != T.Name;
					LexerState before = L.Save();
					s.Imported = ParseModuleName();

					if (EatName(n_as))
					{
						s.Local = ParseBindingIdentifier(VariableKind.Import);
					}
					else
					{
						if (reserved)
						{
							FailAt("Unexpected reserved word or string as an imported binding", s.Imported.Start);
						}
						else
						{
							var id = new Identifier { Name = ((Identifier)s.Imported).Name, Start = s.Imported.Start, End = s.Imported.End };
							Declare(id, VariableKind.Import);
							s.Local = id;
						}
					}

					Push(Finish(s, at));

					if (L.Kind != T.RBrace)
						Expect(T.Comma);
				}

				Expect(T.RBrace);
			}

		from:
			n.Specifiers = Take<ModuleSpecifier>(mark);

			if (!EatName(n_from))
				Unexpected();

			n.Source = ParseStringLiteral();
			n.Attributes = ParseImportAttributes();
			Semicolon();
			return Finish(n, start);
		}

		System.Collections.Generic.HashSet<string> m_Exports;

		void AddExport(string name, int at)
		{
			if (m_Scope.Kind != ScopeKind.Module)
				return; // of a namespace, or of a declare module

			if (m_Exports == null)
				m_Exports = new System.Collections.Generic.HashSet<string>();

			if (!m_Exports.Add(name))
				FailAt("Duplicate export of '" + name + "'", at);
		}

		void AddExport(Node name)
		{
			if (name is Identifier id)
				AddExport(id.Name, name.Start);
			else if (name is StringLiteral text)
				AddExport(text.Value, name.Start);
		}

		void AddExports(Node pattern)
		{
			if (pattern == null)
				return;

			switch (pattern.Kind)
			{
				case NodeKind.Identifier: AddExport(pattern); break;
				case NodeKind.AssignmentPattern: AddExports(((AssignmentPattern)pattern).Left); break;
				case NodeKind.RestElement: AddExports(((SpreadElement)pattern).Argument); break;
				case NodeKind.ArrayPattern:
					foreach (Node e in ((ArrayPattern)pattern).Elements)
						AddExports(e);

					break;
				case NodeKind.ObjectPattern:
					foreach (Node e in ((ObjectPattern)pattern).Properties)
						AddExports(e.Kind == NodeKind.Property ? ((Property)e).Value : e);

					break;
			}
		}

		Statement ParseExport()
		{
			int start = L.Start;

			if (!m_Module && !m_TS)
				Fail("Unexpected token 'export'");

			L.Next();

			if (m_TS && TryTypeScriptExport(start, out Statement special))
				return special;

			if (Eat(T.Star))
			{
				var all = new ExportAllDeclaration();

				if (EatName(n_as))
				{
					all.Exported = ParseModuleName();
					AddExport(all.Exported);
				}

				if (!EatName(n_from))
					Unexpected();

				all.Source = ParseStringLiteral();
				all.Attributes = ParseImportAttributes();
				Semicolon();
				return Finish(all, start);
			}

			if (Eat(T.Default))
			{
				var d = new ExportDefaultDeclaration();

				if (m_TS && IsName(n_interface) && PeekSameLine() == T.Name)
					return ParseTypeScriptStatement();

				if (m_TS && IsName(n_abstract) && PeekSameLine() == T.Class)
				{
					L.Next();
					d.Declaration = ParseClass(NodeKind.ClassDeclaration, false);
					AddExport("default", start);
					return Finish(d, start);
				}

				if (L.Kind == T.Function || (IsName(n_async) && PeekSameLine() == T.Function))
				{
					int at = L.Start;
					bool isAsync = L.Kind != T.Function;

					if (isAsync)
						L.Next();

					d.Declaration = ParseFunction(NodeKind.FunctionDeclaration, at, isAsync, false);

					if (d.Declaration == null)
						return Finish(new EmptyStatement(), start); // an overload
				}
				else if (L.Kind == T.Class || L.Kind == T.At)
				{
					d.Declaration = ParseClass(NodeKind.ClassDeclaration, false);
				}
				else
				{
					int at = L.Start;
					d.Declaration = ParseMaybeAssign(false);

					if (m_TS)
						CanBeType(d);

					CheckCover(at);
					Semicolon();
				}

				AddExport("default", start);
				return Finish(d, start);
			}

			var n = new ExportNamedDeclaration();

			if (L.Kind == T.LBrace)
			{
				L.Next();
				int mark = m_Sp;

				while (L.Kind != T.RBrace && L.Kind != T.EOF)
				{
					int at = L.Start;

					if (m_TS && SkipTypeOnlySpecifier())
					{
						if (L.Kind != T.RBrace)
							Expect(T.Comma);

						continue;
					}

					var s = new ModuleSpecifier(NodeKind.ExportSpecifier) { Local = ParseModuleName() };
					s.Exported = EatName(n_as) ? ParseModuleName() : s.Local;
					AddExport(s.Exported);
					Push(Finish(s, at));

					if (L.Kind != T.RBrace)
						Expect(T.Comma);
				}

				Expect(T.RBrace);
				n.Specifiers = Take<ModuleSpecifier>(mark);

				if (EatName(n_from))
				{
					n.Source = ParseStringLiteral();
					n.Attributes = ParseImportAttributes();
				}
				else
				{
					// the local names are uses of variables of the module
					foreach (ModuleSpecifier s in n.Specifiers)
					{
						var id = s.Local as Identifier;

						if (id == null)
							FailAt("A string literal cannot be used as an exported binding without `from`", s.Local.Start);
						else
						{
							AddRef(id);

							if (m_Scope.Kind == ScopeKind.Module)
							{
								if (m_ExportRefs == null)
									m_ExportRefs = new Identifier[8];
								else if (m_ExportRefCount == m_ExportRefs.Length)
									Array.Resize(ref m_ExportRefs, m_ExportRefCount * 2);

								m_ExportRefs[m_ExportRefCount++] = id;
							}
						}
					}
				}

				Semicolon();
				return Finish(n, start);
			}

			n.Declaration = ParseStatementListItem();

			if (m_TS && n.Declaration.Kind == NodeKind.EmptyStatement)
				return n.Declaration; // a type, an overload, a declare

			if (n.Declaration is VariableDeclaration variables && m_Scope.Kind == ScopeKind.Module)
			{
				foreach (VariableDeclarator v in variables.Declarations)
					AddExports(v.Id);
			}
			else if (n.Declaration is DeclarationStatement declaration && m_Scope.Kind == ScopeKind.Module)
			{
				AddExport(declaration.Declaration is FunctionNode f ? f.Id : ((ClassNode)declaration.Declaration).Id);
			}

			if (n.Declaration.Kind != NodeKind.VariableDeclaration && n.Declaration.Kind != NodeKind.DeclarationStatement
				&& !(n.Declaration.Kind >= NodeKind.TSEnumDeclaration))
				FailAt("Unexpected token after export", n.Declaration.Start);

			return Finish(n, start);
		}
	}

	internal static class SourceText
	{
		/// <summary>The line of an offset, from 1, and its column, from 1, in UTF-16 units.</summary>
		public static int LineOf(string source, int offset, out int column)
		{
			int line = 1, lineStart = 0;

			if (offset > source.Length)
				offset = source.Length;

			for (int i = 0; i < offset; i++)
			{
				char c = source[i];

				if (c == '\n' || c == '\u2028' || c == '\u2029' || (c == '\r' && !(i + 1 < source.Length && source[i + 1] == '\n')))
				{
					line++;
					lineStart = i + 1;
				}
			}

			column = offset - lineStart + 1;
			return line;
		}
	}
}
