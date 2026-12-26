using System;
using System.Globalization;
using System.Text;
using JsEngine.Parsing;

namespace JsEngine
{
	// The JSX of one file. An element becomes the nodes of the call that TypeScript 5.9 writes for it (its src/compiler/transformers/jsx.ts), at the place of the element, so the
	// compiler and the errors know nothing of JSX. With an import source: jsx(type, props), jsxs if there is more than one child, with the key behind the props, and
	// createElement for a key behind a spread. Without: createElement(type, props or null, ...children).
	sealed class JsxFile : JsxReader
	{
		// One element of a page nests a call, an object and an array for the compiler, where one level of the parser is about one of them.
		const int LevelsForOne = 3;

		static readonly string[] s_Imports = { "jsx", "jsxs", "Fragment", "createElement" };

		string m_Source, m_Factory, m_Fragment; // m_Source null: the classic form
		readonly bool[] m_IsImported = new bool[4];
		bool m_CreateElementFirst;
		string[] m_Local; // the names of the imports here. A space is in them, so no name of the file is the same.

		public JsxFile(string source, string factory, string fragment)
		{
			m_Source = source;
			m_Factory = factory ?? "React.createElement";
			m_Fragment = fragment ?? "React.Fragment";
		}

		// ---- what the file says at its start ----

		// The first element is read: the comments before the first token, as TypeScript looks at them, the last @word of which counts for two and the first for the others.
		void ReadComments(Parser p)
		{
			string s = p.L.Source, source = null, runtime = null, factory = null, fragment = null;
			int k = 0;

			if (s.StartsWith("#!", StringComparison.Ordinal))
				while (k < s.Length && !IsLineEnd(s[k])) k++;

			for (; ; )
			{
				while (k < s.Length && (IsLineEnd(s[k]) || IsSpace(s[k]))) k++;

				if (k + 1 >= s.Length || s[k] != '/')
					break;

				if (s[k + 1] == '/')
				{
					while (k < s.Length && !IsLineEnd(s[k])) k++;

					continue;
				}

				int end = s[k + 1] == '*' ? s.IndexOf("*/", k + 2, StringComparison.Ordinal) + 2 : 0;

				if (end < 2)
					break;

				for (k = s.IndexOf('@', k, end - k); k >= 0; k = k < end ? s.IndexOf('@', k, end - k) : -1)
				{
					string name = Word(s, ref k, end), value;

					if (name.Length == 1)
						continue;

					while (k < end && char.IsWhiteSpace(s[k])) k++;

					value = Word(s, ref k, end);

					while (k < end && !IsLineEnd(s[k])) k++;

					if (value.Length == 0)
						continue;

					switch (name.ToLowerInvariant())
					{
						case "@jsximportsource": source = value; break;
						case "@jsxruntime": runtime = value; break;
						case "@jsx": factory ??= value; break;
						case "@jsxfrag": fragment ??= value; break;
					}
				}

				k = end;
			}

			if (runtime == "classic")
				m_Source = null;
			else if (source != null || runtime == "automatic")
				m_Source = source ?? m_Source ?? "react";

			if (IsPath(factory))
				m_Factory = factory;

			if (IsPath(fragment))
				m_Fragment = fragment;
		}

		static string Word(string s, ref int k, int end)
		{
			int from = k;

			while (k < end && !char.IsWhiteSpace(s[k])) k++;

			return s.Substring(from, k - from);
		}

		// a.b.c
		public static bool IsPath(string s)
		{
			bool starts = true;

			for (int k = 0; s != null && k < s.Length; k++)
			{
				if (s[k] == '.' ? starts : !Lexer.IsNameCodePoint(s[k], starts))
					return false;

				starts = s[k] == '.';
			}

			return !starts;
		}

		// ---- elements ----

		public override Expression Element(Parser p)
		{
			if (m_Local == null)
			{
				m_Local = new string[s_Imports.Length];

				for (int k = 0; k < m_Local.Length; k++)
					m_Local[k] = p.m_Names.Intern("jsx " + s_Imports[k]);

				ReadComments(p);
			}

			return Element(p, false, null);
		}

		// The token is <. isChild: the last > of it stays the token, since text follows. outer: the name of the element around it.
		Expression Element(Parser p, bool isChild, string outer)
		{
			int depth = p.m_Depth;

			for (int k = 0; k < LevelsForOne; k++)
				if (!p.Enter())
					return p.Bad();

			Lexer l = p.L;
			int start = l.Start, mark = p.m_Sp, nameAt, keyAt = -1;
			bool hasSpread = false, keyIsLate = false, isBare = true;
			string name = null; // null: a fragment
			Expression tag = null, key = null;

			if (l.CharAt(l.End) == '/' && l.CharAt(l.End + 1) != '*')
				p.Unexpected(); // </ is one token

			l.Next();
			nameAt = l.Start;

			if (l.Kind != T.Greater)
			{
				tag = Tag(p, true, out name);

				if (p.m_TS && (l.Kind == T.Less || l.Kind == T.Shl))
				{
					l.SplitLess();
					p.SkipTypeArguments();
				}

				while (l.Kind != T.Greater && l.Kind != T.Slash && l.Kind != T.EOF)
				{
					isBare = false;

					if (l.Kind == T.LBrace)
					{
						hasSpread |= Spread(p);
						continue;
					}

					int at = l.Start;
					bool isKey;
					string attribute = AttributeName(p, out isKey);
					var one = new Property { Start = at, Key = KeyNode(attribute, at, l.LastEnd), Value = AttributeValue(p, at) };
					one.End = l.LastEnd;

					if (isKey)
					{
						keyIsLate |= hasSpread;

						if (key == null)
						{
							key = (Expression)one.Value;
							keyAt = p.m_Sp;
						}
					}

					p.Push(one);
				}
			}

			bool isAutomatic = m_Source != null && !keyIsLate;

			if (isAutomatic && key != null)
			{
				// It is an argument and no property.
				for (int k = keyAt + 1; k < p.m_Sp; k++)
					p.m_Stack[k - 1] = p.m_Stack[k];

				p.m_Stack[--p.m_Sp] = default;
			}

			int childMark = p.m_Sp;

			if (l.Kind == T.Slash)
				l.Next();
			else if (l.Kind == T.Greater)
				Children(p, start, nameAt, name, outer);

			if (l.Kind != T.Greater)
				p.Unexpected();

			int end = l.End;

			if (!isChild)
				l.Next();

			p.m_Depth = depth;
			return Call(p, start, end, isAutomatic, isBare, tag, key, mark, childMark);
		}

		// The nodes of the attributes are on the parser's stack from mark on, and those of the children from childMark on.
		Expression Call(Parser p, int start, int end, bool isAutomatic, bool isBare, Expression tag, Expression key, int mark, int childMark)
		{
			Expression[] children = p.Take<Expression>(childMark);
			Expression callee, props;
			bool isFragment = tag == null;
			var arguments = new Expression[2 + (isAutomatic ? key != null ? 1 : 0 : children.Length)];

			if (isAutomatic)
			{
				bool isList = children.Length > 1 || children.Length == 1 && children[0].Kind == NodeKind.SpreadElement;

				if (children.Length > 0)
				{
					Expression value = isList ? At(new ArrayExpression { Elements = children }, children[0].Start, children[children.Length - 1].End) : children[0];
					p.Push(new Property { Key = KeyNode("children", start, start), Value = value, Start = start, End = end });
				}

				callee = Imported(p, isList ? 1 : 0, start);
				tag ??= Imported(p, 2, start);
				props = At(new ObjectExpression { Properties = p.Take<Node>(mark) }, start, end);

				if (key != null)
					arguments[2] = key;
			}
			else
			{
				callee = m_Source != null ? Imported(p, 3, start) : Path(p, m_Factory, start);
				tag ??= Path(p, m_Fragment, start);
				props = !isBare ? At(new ObjectExpression { Properties = p.Take<Node>(mark) }, start, end) : At<Expression>(new NullLiteral(), start, start);
				children.CopyTo(arguments, 2);
			}

			arguments[0] = tag;
			arguments[1] = props;
			return At(new CallExpression(NodeKind.CallExpression) { Callee = callee, Arguments = arguments }, start, end);
		}

		static N At<N>(N node, int start, int end) where N : Node
		{
			node.Start = start;
			node.End = end;
			return node;
		}

		static Expression KeyNode(string name, int start, int end)
		{
			return At(new StringLiteral { Value = name }, start, end);
		}

		// The function of the runtime that the file imports for this.
		Expression Imported(Parser p, int which, int at)
		{
			m_CreateElementFirst |= which == 3 && !m_IsImported[0] && !m_IsImported[1] && !m_IsImported[2];
			m_IsImported[which] = true;
			return Name(p, m_Local[which], at);
		}

		static Expression Name(Parser p, string name, int at)
		{
			Identifier id = At(new Identifier { Name = name }, at, at);
			p.AddRef(id);
			return id;
		}

		// React.createElement
		static Expression Path(Parser p, string path, int at)
		{
			string[] names = path.Split('.');
			Expression e;

			if (names[0] == "this")
			{
				p.MarkOwner(Parser.UseThis);
				e = At(new ThisExpression(), at, at);
			}
			else
				e = Name(p, p.m_Names.Intern(names[0]), at);

			for (int k = 1; k < names.Length; k++)
				e = At(new MemberExpression { Object = e, Name = p.m_Names.Intern(names[k]), NameStart = at }, at, at);

			return e;
		}

		public override void End(Parser p, Program program)
		{
			bool isUsed = m_IsImported[0] || m_IsImported[1] || m_IsImported[2];

			if (!isUsed && !m_IsImported[3])
				return;

			if (!program.Module)
			{
				p.FailAt("JSX that imports \"" + m_Source + "/jsx-runtime\" needs a module: load the file with Import, or write /** @jsxRuntime classic */ at its start", 0);
				return;
			}

			// The one that is needed later comes first, as in the output of TypeScript.
			if (m_IsImported[3] && m_CreateElementFirst)
				Import(p, program, m_Source, 3, 4);

			if (isUsed)
				Import(p, program, m_Source + "/jsx-runtime", 0, 3);

			if (m_IsImported[3] && !m_CreateElementFirst)
				Import(p, program, m_Source, 3, 4);
		}

		void Import(Parser p, Program program, string source, int from, int to)
		{
			var names = new ModuleSpecifier[to - from];
			int count = 0;

			for (int k = from; k < to; k++)
				if (m_IsImported[k])
				{
					Variable v = program.Scope.Add(m_Local[k], VariableKind.Import, 0);
					names[count++] = new ModuleSpecifier(NodeKind.ImportSpecifier) { Local = new Identifier { Name = m_Local[k], Variable = v }, Imported = new Identifier { Name = s_Imports[k] } };
				}

			Array.Resize(ref names, count);
			var body = new Statement[program.Body.Length + 1];
			body[0] = new ImportDeclaration { Specifiers = names, Source = new StringLiteral { Value = source } };
			program.Body.CopyTo(body, 1);
			program.Body = body;
		}

		// ---- names and attributes ----

		static void GoTo(Lexer l, int at)
		{
			LexerState s = l.Save();
			s.Pos = s.End = at;
			l.Restore(s);
		}

		static bool IsWord(Lexer l) { return (l.Kind == T.Name || l.Kind >= T.Break && l.Kind <= T.With) && !l.Escaped; }

		// A name in which - can stand.
		static string LongName(Parser p)
		{
			Lexer l = p.L;

			if (!IsWord(l))
			{
				p.Unexpected();
				return "";
			}

			string name = l.Value;
			int end = l.End;

			if (l.CharAt(end) == '-')
			{
				while (l.CharAt(end) == '-' || Lexer.IsNameCodePoint(l.CharAt(end), false)) end++;

				name = l.Source.Substring(l.Start, end - l.Start);
				GoTo(l, end);
			}

			l.Next();
			return name;
		}

		// isUse: of the element that begins, and not of its </..>, which has no code.
		static Expression Tag(Parser p, bool isUse, out string name)
		{
			Lexer l = p.L;
			int start = l.Start;
			bool isPlain = IsWord(l) && l.CharAt(l.End) != '-';
			T kind = l.Kind, next = isPlain ? p.Peek() : T.EOF;
			Expression e = null;

			if (isPlain && next != T.Colon && (next == T.Dot || kind == T.This || !(l.Value[0] >= 'a' && l.Value[0] <= 'z')))
			{
				name = l.Value;

				if (kind == T.This)
				{
					l.Next();

					if (isUse)
					{
						p.MarkOwner(Parser.UseThis);
						e = At(new ThisExpression(), start, l.LastEnd);
					}
				}
				else if (isUse)
					e = p.ParseIdentifierReference();
				else
					l.Next();

				var all = new System.Text.StringBuilder(name); // a text can have thousands of names here

				while (p.Eat(T.Dot))
				{
					if (l.Kind == T.PrivateName || l.Escaped)
						p.Unexpected();

					var m = new MemberExpression { Object = e };
					p.MemberName(m);
					all.Append('.').Append(m.Name);
					e = At(m, start, l.LastEnd);
				}

				name = all.ToString();
				return e;
			}

			name = LongName(p);

			if (p.Eat(T.Colon))
				name += ":" + LongName(p);

			return At(new StringLiteral { Value = name }, start, l.LastEnd);
		}

		static string AttributeName(Parser p, out bool isKey)
		{
			string name = LongName(p);
			isKey = name == "key" && p.L.Kind != T.Colon;
			return p.Eat(T.Colon) ? name + ":" + LongName(p) : name;
		}

		// Behind the name.
		Expression AttributeValue(Parser p, int start)
		{
			Lexer l = p.L;

			if (l.Kind != T.Assign)
				return At(new BooleanLiteral { Value = true }, start, l.LastEnd);

			int at = l.End;
			char quote = l.CharAt(at);

			// No \ in it means anything, and it can have several lines.
			if (quote == '"' || quote == '\'')
			{
				int end = l.Source.IndexOf(quote, at + 1);

				if (end < 0)
				{
					p.FailAt("Unterminated string literal", at);
					return p.Bad();
				}

				var text = At(new StringLiteral { Value = Decode(l.Source.Substring(at + 1, end - at - 1)) }, at, end + 1);
				GoTo(l, end + 1);
				l.Next();
				return text;
			}

			l.Next();

			switch (l.Kind)
			{
				case T.String: // behind a space it is one of JavaScript, for TypeScript too
					{
						StringLiteral text = p.ParseStringLiteral();
						text.Value = Decode(text.Value);
						return text;
					}
				case T.Less:
					return Element(p, false, null);
				case T.LBrace:
					{
						Expression e = null;
						l.Next();

						if (l.Kind != T.RBrace)
							e = Inner(p);

						p.Expect(T.RBrace);
						return e ?? At(new BooleanLiteral { Value = true }, start, l.LastEnd); // a={}: as TypeScript has it
					}
			}

			p.Unexpected();
			return p.Bad();
		}

		static Expression Inner(Parser p)
		{
			int at = p.L.Start;
			Expression e = p.ParseExpression();
			p.CheckCover(at);
			return e;
		}

		// {...props}. The members of an object that is written there count as attributes, but with __proto__. False: it is such an object without a spread in it.
		static bool Spread(Parser p)
		{
			int start = p.L.Start;
			p.L.Next();
			p.Expect(T.Ellipsis);
			Expression e = Inner(p);
			p.Expect(T.RBrace);
			var o = e as ObjectExpression;

			if (o == null || o.Parenthesized || Array.Exists(o.Properties, IsProto))
			{
				p.Push(At(new SpreadElement(NodeKind.SpreadElement) { Argument = e }, start, p.L.LastEnd));
			}
			else
			{
				foreach (Node n in o.Properties)
					p.Push(n);
			}

			return o == null || o.Parenthesized || Array.Exists(o.Properties, n => n.Kind == NodeKind.SpreadElement);
		}

		static bool IsProto(Node n)
		{
			var one = n as Property;

			if (one == null || one.Computed || one.Shorthand || one.Method || one.PropertyKind != PropertyKind.Init)
				return false;

			var id = one.Key as Identifier;
			var text = one.Key as StringLiteral;
			return (id != null ? id.Name : text != null ? text.Value : null) == "__proto__";
		}

		// ---- children ----

		// The token is the > of the element that begins; afterwards it is that of its </..>. The nodes are on the parser's stack.
		void Children(Parser p, int start, int nameAt, string name, string outer)
		{
			Lexer l = p.L;
			string s = l.Source;
			int at = l.End;

			for (; ; )
			{
				int from = at;

				while (at < s.Length && s[at] != '<' && s[at] != '{')
				{
					if (s[at] == '>' || s[at] == '}')
					{
						p.FailAt("Unexpected token '" + s[at] + "'. In the text of JSX it is " + (s[at] == '>' ? "{'>'} or &gt;" : "{'}'}"), at);
						return;
					}

					at++;
				}

				string text = Text(s, from, at);

				if (text != null)
					p.Push(At(new StringLiteral { Value = text }, from, at));

				if (at == s.Length)
				{
					p.FailAt(name == null ? "JSX fragment has no corresponding closing tag" : "JSX element '" + name + "' has no corresponding closing tag", name == null ? start : nameAt);
					return;
				}

				if (s[at] == '<' && l.CharAt(at + 1) == '/')
				{
					GoTo(l, at + 2);
					break;
				}

				GoTo(l, at);
				l.Next();

				if (l.Kind == T.LBrace)
				{
					Child(p);

					if (l.Kind != T.RBrace)
					{
						p.Unexpected();
						return;
					}
				}
				else
				{
					l.SplitLess();

					if (l.Kind != T.Less)
					{
						p.Unexpected();
						return;
					}

					p.Push(Element(p, true, name));
				}

				if (p.Failed)
					return;

				at = l.End;
			}

			l.Next();
			int closing = l.Start;
			string other = null;

			if (l.Kind != T.Greater)
				Tag(p, false, out other);

			if (p.Failed || other == name)
				return;

			if (name == null)
				p.FailAt("Expected corresponding closing tag for JSX fragment", closing);
			else if (other != null && other == outer)
				p.FailAt("JSX element '" + name + "' has no corresponding closing tag", nameAt);
			else
				p.FailAt("Expected corresponding JSX closing tag for '" + name + "'", closing);
		}

		// {x}, {...x}, or { /* nothing */ }. The token is the {, and then the }.
		static void Child(Parser p)
		{
			Lexer l = p.L;
			int start = l.Start;
			l.Next();

			if (l.Kind == T.RBrace)
				return;

			bool isSpread = p.Eat(T.Ellipsis);
			Expression e = Inner(p);
			p.Push(isSpread ? At(new SpreadElement(NodeKind.SpreadElement) { Argument = e }, start, l.LastEnd) : e);
		}

		// ---- text ----

		static bool IsLineEnd(char c) { return c == '\n' || c == '\r' || c == '\u2028' || c == '\u2029'; }

		// What TypeScript takes for a space here, which is not the list of JavaScript.
		static bool IsSpace(char c)
		{
			return c == ' ' || c == '\t' || c == '\v' || c == '\f' || c == '\u00a0' || c == '\u0085' || c == '\u1680' || c >= '\u2000' && c <= '\u200b' || c == '\u202f' || c == '\u205f' || c == '\u3000' || c == '\ufeff';
		}

		// The lines without the spaces at both ends, but for the start of the first and the end of the last, with one space between them. Empty ones are gone. Null: nothing is left.
		static string Text(string s, int from, int to)
		{
			string all = null;
			int first = from, last = -1; // of the line

			for (int k = from; k < to; k++)
			{
				if (IsLineEnd(s[k]))
				{
					if (first >= 0 && last >= 0)
						all = Join(all, s.Substring(first, last - first + 1));

					first = -1;
				}
				else if (!IsSpace(s[k]))
				{
					last = k;

					if (first < 0)
						first = k;
				}
			}

			return first >= 0 && first < to ? Join(all, s.Substring(first, to - first)) : all;
		}

		static string Join(string all, string line) { return all == null ? Decode(line) : all + " " + Decode(line); }

		// &amp; &#38; &#x26;. What is none of them stays as it is.
		static string Decode(string s)
		{
			int at = s.IndexOf('&');

			if (at < 0)
				return s;

			var text = new StringBuilder(s, 0, at, s.Length);

			for (; at < s.Length; at++)
			{
				int end = at + 1, code = -1;

				if (s[at] == '&')
				{
					while (end < s.Length && (s[end] == '#' || s[end] == '_' || s[end] < 128 && char.IsLetterOrDigit(s[end]))) end++;

					if (end < s.Length && s[end] == ';')
						code = Code(s.Substring(at + 1, end - at - 1));
				}

				if (code < 0)
				{
					text.Append(s[at]);
					continue;
				}

				if (code > 0xffff)
					text.Append((char)(0xd800 + (code - 0x10000 >> 10))).Append((char)(0xdc00 + (code - 0x10000 & 0x3ff)));
				else
					text.Append((char)code);

				at = end;
			}

			return text.ToString();
		}

		static int Code(string name)
		{
			if (name.Length < 2)
				return -1;

			if (name[0] != '#')
			{
				int at = s_Latin.IndexOf(" " + name + " ", StringComparison.Ordinal), code = 0xa0;

				if (at >= 0)
				{
					while (--at > 0)
						if (s_Latin[at] == ' ')
							code++;

					return at < 0 ? 0xa0 : code + 1;
				}

				at = s_Entities.IndexOf(" " + name + "=", StringComparison.Ordinal);
				return at < 0 ? -1 : Number(s_Entities, at + name.Length + 2, 16);
			}

			return name[1] == 'x' ? Number(name, 2, 16) : Number(name, 1, 10);
		}

		// Up to a space or the end. -1: it is no number, or no character.
		static int Number(string s, int at, int radix)
		{
			int n = 0, from = at;

			for (; at < s.Length && s[at] != ' '; at++)
			{
				char c = s[at];
				int digit = c >= '0' && c <= '9' ? c - '0' : c >= 'a' && c <= 'f' ? c - 'a' + 10 : c >= 'A' && c <= 'F' ? c - 'A' + 10 : 99;

				if (digit >= radix || (n = n * radix + digit) > 0x10ffff)
					return -1;
			}

			return at > from ? n : -1;
		}

		// The names of HTML 4: those from U+00A0 to U+00FF in their order, and the others.
		const string s_Latin = " nbsp iexcl cent pound curren yen brvbar sect uml copy ordf laquo not shy reg macr deg plusmn sup2 sup3 acute micro para middot cedil sup1 ordm raquo frac14 frac12 frac34 iquest"
			+ " Agrave Aacute Acirc Atilde Auml Aring AElig Ccedil Egrave Eacute Ecirc Euml Igrave Iacute Icirc Iuml ETH Ntilde Ograve Oacute Ocirc Otilde Ouml times Oslash Ugrave Uacute Ucirc Uuml Yacute THORN szlig"
			+ " agrave aacute acirc atilde auml aring aelig ccedil egrave eacute ecirc euml igrave iacute icirc iuml eth ntilde ograve oacute ocirc otilde ouml divide oslash ugrave uacute ucirc uuml yacute thorn yuml ";
		const string s_Entities = " quot=22 amp=26 apos=27 lt=3C gt=3E OElig=152 oelig=153 Scaron=160 scaron=161 Yuml=178 fnof=192 circ=2C6 tilde=2DC Alpha=391 Beta=392 Gamma=393 Delta=394 Epsilon=395 Zeta=396"
			+ " Eta=397 Theta=398 Iota=399 Kappa=39A Lambda=39B Mu=39C Nu=39D Xi=39E Omicron=39F Pi=3A0 Rho=3A1 Sigma=3A3 Tau=3A4 Upsilon=3A5 Phi=3A6 Chi=3A7 Psi=3A8 Omega=3A9 alpha=3B1 beta=3B2 gamma=3B3"
			+ " delta=3B4 epsilon=3B5 zeta=3B6 eta=3B7 theta=3B8 iota=3B9 kappa=3BA lambda=3BB mu=3BC nu=3BD xi=3BE omicron=3BF pi=3C0 rho=3C1 sigmaf=3C2 sigma=3C3 tau=3C4 upsilon=3C5 phi=3C6 chi=3C7 psi=3C8"
			+ " omega=3C9 thetasym=3D1 upsih=3D2 piv=3D6 ensp=2002 emsp=2003 thinsp=2009 zwnj=200C zwj=200D lrm=200E rlm=200F ndash=2013 mdash=2014 lsquo=2018 rsquo=2019 sbquo=201A ldquo=201C rdquo=201D bdquo=201E"
			+ " dagger=2020 Dagger=2021 bull=2022 hellip=2026 permil=2030 prime=2032 Prime=2033 lsaquo=2039 rsaquo=203A oline=203E frasl=2044 euro=20AC image=2111 weierp=2118 real=211C trade=2122 alefsym=2135"
			+ " larr=2190 uarr=2191 rarr=2192 darr=2193 harr=2194 crarr=21B5 lArr=21D0 uArr=21D1 rArr=21D2 dArr=21D3 hArr=21D4 forall=2200 part=2202 exist=2203 empty=2205 nabla=2207 isin=2208 notin=2209 ni=220B"
			+ " prod=220F sum=2211 minus=2212 lowast=2217 radic=221A prop=221D infin=221E ang=2220 and=2227 or=2228 cap=2229 cup=222A int=222B there4=2234 sim=223C cong=2245 asymp=2248 ne=2260 equiv=2261 le=2264"
			+ " ge=2265 sub=2282 sup=2283 nsub=2284 sube=2286 supe=2287 oplus=2295 otimes=2297 perp=22A5 sdot=22C5 lceil=2308 rceil=2309 lfloor=230A rfloor=230B lang=2329 rang=232A loz=25CA spades=2660 clubs=2663"
			+ " hearts=2665 diams=2666 ";

		// ---- generic functions in .tsx ----

		// As TypeScript decides it: <T, .., <T = .., and <T extends .. unless extends is an attribute.
		public override bool IsArrow(Parser p)
		{
			Lexer l = p.L;

			if (l.Kind != T.Less || p.Failed)
				return false;

			LexerState state = l.Save();
			l.Next();
			p.Eat(T.Const);
			bool isArrow = false;

			if (l.Kind == T.Name)
			{
				l.Next();
				isArrow = l.Kind == T.Comma || l.Kind == T.Assign;

				if (l.Kind == T.Extends)
				{
					l.Next();
					isArrow = l.Kind != T.Assign && l.Kind != T.Greater && l.Kind != T.Slash;
				}
			}

			if (l.Error != null)
				return false; // it stays, since nothing else can come of the text either

			l.Restore(state);
			return isArrow;
		}
	}
}
