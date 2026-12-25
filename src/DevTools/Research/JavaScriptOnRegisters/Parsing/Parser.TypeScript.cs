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
		//
		// The grammar is that of TypeScript 5.9's parser: what it refuses is refused here, and what its checker finds is not looked for.

		// In the B of A extends B ? C : D: `infer U extends V` is a condition on U there, and no other conditional type can follow.
		bool m_NoConditional;

		/// <summary>The token is the colon before a type.</summary>
		void SkipTypeAnnotation()
		{
			Expect(T.Colon);
			SkipType();
		}

		/// <summary>The same for the result of a function, which can also be `x is T`.</summary>
		void SkipReturnType()
		{
			Expect(T.Colon);
			SkipResultType();
		}

		void SkipResultType()
		{
			if (L.Kind == T.Name)
			{
				LexerState state = L.Save();
				L.Next();

				if (IsName(n_is) && !L.NewlineBefore)
				{
					L.Next();
					SkipType();
					return;
				}

				L.Restore(state);
			}

			SkipType();
		}

		void SkipType()
		{
			if (!Enter())
				return;

			if (StartsFunctionType())
			{
				SkipFunctionType();
				m_Depth--;
				return;
			}

			if (Eat(T.Bar))
				RefuseFunctionType();

			SkipIntersection();

			while (Eat(T.Bar))
			{
				RefuseFunctionType();
				SkipIntersection();
			}

			// A extends B ? C : D
			if (!m_NoConditional && L.Kind == T.Extends && !L.NewlineBefore)
			{
				L.Next();
				m_NoConditional = true;
				SkipType();
				m_NoConditional = false;
				Expect(T.Question);
				SkipType();
				Expect(T.Colon);
				SkipType();
			}

			m_Depth--;
		}

		void SkipIntersection()
		{
			if (Eat(T.Amp))
				RefuseFunctionType();

			SkipTypeOperand();

			while (Eat(T.Amp))
			{
				RefuseFunctionType();
				SkipTypeOperand();
			}
		}

		// A | () => B
		void RefuseFunctionType()
		{
			if (StartsFunctionType())
				Fail("A function type must stand in parentheses here");
		}

		// A type in brackets of some kind, where a conditional type can stand again.
		void SkipInnerType()
		{
			bool no = m_NoConditional;
			m_NoConditional = false;
			SkipType();
			m_NoConditional = no;
		}

		// <T>(a: T) => R, (a: T) => R, new (a: T) => R, abstract new () => R. A ( can also begin a type in parentheses.
		bool StartsFunctionType()
		{
			if (L.Kind == T.Less || L.Kind == T.New)
				return true;

			if (IsName(n_abstract))
				return Peek() == T.New;

			if (L.Kind != T.LParen || Failed)
				return false;

			LexerState state = L.Save();
			int depth = m_Depth;
			L.Next();
			bool result = L.Kind == T.RParen || L.Kind == T.Ellipsis;

			if (!result)
			{
				while (L.Kind == T.Name && IsModifier() && Peek() == T.Name)
					L.Next();

				if (L.Kind == T.LBrace || L.Kind == T.LBracket)
					SkipPattern();
				else if (L.Kind == T.Name || L.Kind == T.This)
					L.Next();
				else
					L.Fail("", L.Start);

				if (!Failed)
					result = L.Kind == T.Colon || L.Kind == T.Comma || L.Kind == T.Question || L.Kind == T.Assign || (Eat(T.RParen) && L.Kind == T.Arrow);
			}

			Rewind(state, depth);
			return result;
		}

		void SkipFunctionType()
		{
			if (IsName(n_abstract))
				L.Next();

			Eat(T.New);

			if (L.Kind == T.Less)
				SkipTypeParameters();

			SkipParameterTypes();
			Expect(T.Arrow);
			SkipResultType();
		}

		// (this: A, b?: B, { c }: C, ...rest: D[]) of a type
		void SkipParameterTypes()
		{
			bool no = m_NoConditional;
			m_NoConditional = false;
			Expect(T.LParen);

			while (L.Kind != T.RParen && L.Kind != T.EOF && !Failed)
			{
				while (L.Kind == T.Name && IsModifier() && Peek() == T.Name)
					L.Next();

				Eat(T.Ellipsis);

				if (L.Kind == T.LBrace || L.Kind == T.LBracket)
					SkipPattern();
				else if (L.Kind == T.Name || L.Kind == T.This)
					L.Next();
				else
					Unexpected();

				Eat(T.Question);

				if (L.Kind == T.Colon)
					SkipTypeAnnotation();

				if (L.Kind != T.RParen)
					Expect(T.Comma);
			}

			Expect(T.RParen);
			m_NoConditional = no;
		}

		// { a, b: [c] } as a parameter of a type: its names are read and nobody can use them.
		void SkipPattern()
		{
			Scope scope = m_Scope;
			int refs = m_RefCount, scopes = m_ScopeCount;
			m_Scope = new Scope { Kind = ScopeKind.Function, Strict = m_Strict };
			m_Scope.Function = m_Scope;
			ParseBindingTarget(VariableKind.Parameter);
			m_Scope = scope;
			m_RefCount = refs;
			m_ScopeCount = scopes;
		}

		// From an opening bracket to the one that closes it.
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
				SkipInnerType();

				if (Failed)
					return;

				L.RescanTemplate();
			}

			if (L.Kind == T.Template)
				L.Next();
		}

		void SkipTypeOperand()
		{
			if (!Enter())
				return;

			if (IsName(n_keyof) || IsName(n_unique) || IsName(n_readonly))
			{
				L.Next();
				SkipTypeOperand();
				m_Depth--;
				return;
			}

			if (IsName(n_infer))
			{
				L.Next();

				if (L.Kind != T.Name)
					Unexpected();

				L.Next();

				if (L.Kind == T.Extends && !Failed)
				{
					// infer U extends V, unless this extends is that of a conditional type
					LexerState state = L.Save();
					int depth = m_Depth;
					bool no = m_NoConditional;
					L.Next();
					m_NoConditional = true;
					SkipType();
					m_NoConditional = no;

					if (Failed || (!no && L.Kind == T.Question))
						Rewind(state, depth);
				}

				m_Depth--;
				return;
			}

			switch (L.Kind)
			{
				case T.Name:
					if (IsName(n_asserts))
					{
						T next = PeekSameLine();

						if (next == T.Name || next == T.This)
						{
							L.Next();
							L.Next();

							if (EatName(n_is))
								SkipType();

							break;
						}
					}

					SkipTypeName();
					break;
				case T.This:
					L.Next();

					if (IsName(n_is) && !L.NewlineBefore)
					{
						L.Next();
						SkipType();
					}

					break;
				case T.TypeOf:
					L.Next();

					if (L.Kind == T.Import)
						goto case T.Import;

					if (L.Kind != T.Name && L.Kind != T.This)
						Unexpected();

					SkipTypeName(false);
					break;
				case T.Import:
					L.Next();
					Expect(T.LParen);
					SkipInnerType();

					if (Eat(T.Comma) && L.Kind == T.LBrace)
					{
						SkipBalanced(); // { with: { .. } }
						Eat(T.Comma);
					}

					Expect(T.RParen);

					if (Eat(T.Dot))
					{
						if (L.Kind != T.Name && !(L.Kind >= T.Break && L.Kind <= T.With))
							Unexpected();

						SkipTypeName();
					}
					else
						SkipTypeArgumentsOfName();

					break;
				case T.String: case T.Number: case T.BigInt: case T.True: case T.False: case T.Null: case T.Void:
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
				case T.LBrace:
					SkipObjectType();
					break;
				case T.LBracket:
					SkipTupleType();
					break;
				case T.LParen:
					L.Next();
					SkipInnerType();
					Expect(T.RParen);
					break;
				default:
					Unexpected();
					break;
			}

			// T[] and T[K]
			while (L.Kind == T.LBracket && !L.NewlineBefore)
			{
				L.Next();

				if (L.Kind != T.RBracket)
					SkipInnerType();

				Expect(T.RBracket);
			}

			m_Depth--;
		}

		// A.B.C<arguments>. A name after a dot can be a word of the language.
		void SkipTypeName(bool splits = true)
		{
			L.Next();

			while (L.Kind == T.Dot)
			{
				L.Next();

				if (L.Kind == T.PrivateName)
					L.Next(); // typeof this.#x
				else
					ParseIdentifierName();
			}

			SkipTypeArgumentsOfName(splits);
		}

		// A.B<C> after implements, or extends of an interface.
		void SkipHeritage()
		{
			if (L.Kind != T.Name)
				Unexpected();

			do ParseIdentifierName();
			while (Eat(T.Dot));

			// TypeScript reads an expression here, where << stays an operator before the {
			if (L.Kind == T.Shl)
				TrySkipTypeArgumentsInExpression();
			else if (L.Kind == T.Less)
				SkipTypeArguments();
		}

		// splits: A<<T>() => T> is meant. After typeof x it is not, as in TypeScript.
		void SkipTypeArgumentsOfName(bool splits = true)
		{
			if (L.NewlineBefore)
				return;

			if (splits)
				L.SplitLess();

			if (L.Kind == T.Less)
				SkipTypeArguments();
		}

		// [A, b: B, c?: C, D?, ...E[]]
		void SkipTupleType()
		{
			Expect(T.LBracket);

			while (L.Kind != T.RBracket && L.Kind != T.EOF && !Failed)
			{
				Eat(T.Ellipsis);
				LexerState state = L.Save();
				bool isWord = L.Kind == T.Name || (L.Kind >= T.Break && L.Kind <= T.With);

				if (isWord)
				{
					L.Next();
					Eat(T.Question);
				}

				if (!isWord || !Eat(T.Colon))
					L.Restore(state);

				SkipInnerType();
				Eat(T.Question);

				if (L.Kind != T.RBracket)
					Expect(T.Comma);
			}

			Expect(T.RBracket);
		}

		// { a: A; b?(c: C): D; [e: string]: F; new (): G; (h: H): I; get j(): J; readonly k: K } and the body of an interface
		void SkipObjectType()
		{
			if (!Enter())
				return;

			bool no = m_NoConditional;
			m_NoConditional = false;

			if (!SkipMappedType())
				SkipObjectBody();

			m_NoConditional = no;
			m_Depth--;
		}

		void SkipObjectBody()
		{
			Expect(T.LBrace);

			while (L.Kind != T.RBrace && L.Kind != T.EOF && !Failed)
			{
				SkipTypeMember();

				if (L.Kind == T.Comma || L.Kind == T.Semicolon)
					L.Next();
				else if (L.Kind != T.RBrace && !L.NewlineBefore)
					Unexpected();
			}

			Expect(T.RBrace);
		}

		// { readonly [K in A as B]?: C }
		bool SkipMappedType()
		{
			LexerState state = L.Save();
			L.Next();

			if (L.Kind == T.Plus || L.Kind == T.Minus)
			{
				L.Next();

				if (!EatName(n_readonly))
					Unexpected();
			}
			else if (IsName(n_readonly))
				L.Next();

			bool isMapped = Eat(T.LBracket) && Eat(T.Name) && L.Kind == T.In;

			if (!isMapped)
			{
				if (!Failed)
					L.Restore(state);

				return Failed;
			}

			L.Next();
			SkipType();

			if (EatName(n_as))
				SkipType();

			Expect(T.RBracket);

			if (L.Kind == T.Plus || L.Kind == T.Minus)
			{
				L.Next();
				Expect(T.Question);
			}
			else
				Eat(T.Question);

			if (L.Kind == T.Colon)
				SkipTypeAnnotation();

			if (!Eat(T.Semicolon))
				Eat(T.Comma);

			Expect(T.RBrace);
			return true;
		}

		void SkipTypeMember()
		{
			if (L.Kind == T.New)
			{
				T next = Peek();

				if (next == T.LParen || next == T.Less)
					L.Next();
			}

			if (L.Kind == T.LParen || L.Kind == T.Less)
			{
				SkipSignature();
				return;
			}

			while (L.Kind == T.Name && IsModifier() && !EndsTypeMemberName())
				L.Next();

			if (L.Kind == T.LBracket && IsIndexSignature())
			{
				L.Next();
				L.Next();
				SkipTypeAnnotation();
				Expect(T.RBracket);

				if (L.Kind == T.Colon)
					SkipTypeAnnotation();

				return;
			}

			if ((IsName(n_get) || IsName(n_set)) && !EndsTypeMemberName())
			{
				L.Next();
				SkipMemberTypeName();
				SkipSignature();
				return;
			}

			SkipMemberTypeName();
			Eat(T.Question);

			if (L.Kind == T.LParen || L.Kind == T.Less)
				SkipSignature();
			else if (L.Kind == T.Colon)
				SkipTypeAnnotation();
		}

		// The word before is a name itself and no modifier: { get: A; set, readonly?: B }
		bool EndsTypeMemberName()
		{
			T next = Peek();
			return next == T.Comma || EndsMemberName(next);
		}

		void SkipMemberTypeName()
		{
			switch (L.Kind)
			{
				case T.String: case T.Number: case T.BigInt: case T.PrivateName:
					L.Next();
					break;
				case T.LBracket:
					{
						// a name such as Symbol.iterator: read like code, but it is no use of a variable
						int refs = m_RefCount, scopes = m_ScopeCount;
						L.Next();
						int at = L.Start;
						ParseExpression();
						CheckCover(at);
						Expect(T.RBracket);
						m_RefCount = refs;
						m_ScopeCount = scopes;
						break;
					}
				default:
					ParseIdentifierName();
					break;
			}
		}

		// <T>(a: A): B
		void SkipSignature()
		{
			if (L.Kind == T.Less)
				SkipTypeParameters();

			SkipParameterTypes();

			if (L.Kind == T.Colon)
				SkipReturnType();
		}

		/// <summary>&lt;T, U extends V = W&gt; of a declaration.</summary>
		void SkipTypeParameters()
		{
			bool no = m_NoConditional;
			m_NoConditional = false;
			Expect(T.Less);

			while (L.Kind != T.Greater && L.Kind != T.EOF && !Failed)
			{
				// const, in and out before the name
				while (L.Kind == T.Const || L.Kind == T.In || (IsName(n_out) && Peek() == T.Name))
					L.Next();

				if (L.Kind != T.Name)
				{
					Unexpected();
					break;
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
			m_NoConditional = no;
		}

		/// <summary>&lt;A, B&gt; of a use.</summary>
		void SkipTypeArguments()
		{
			bool no = m_NoConditional;
			m_NoConditional = false;
			Expect(T.Less);

			while (L.Kind != T.Greater && L.Kind != T.EOF && !Failed)
			{
				SkipType();

				if (L.Kind != T.Greater)
					Expect(T.Comma);
			}

			Expect(T.Greater);
			m_NoConditional = no;
		}

		// f<T>(a) or a < b > (c): type arguments if they can be read as such and what follows says so, as tsc decides it.
		bool TrySkipTypeArgumentsInExpression()
		{
			if (Failed)
				return false;

			LexerState state = L.Save();
			int depth = m_Depth;
			L.SplitLess();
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

		bool TrySkipArrowTypeParameters()
		{
			if (Failed || L.Kind != T.Less)
				return false;

			LexerState state = L.Save();
			int depth = m_Depth;
			SkipTypeParameters();

			if (!Failed && L.Kind == T.LParen)
				return true;

			Rewind(state, depth);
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
			SkipResultType();

			if (Failed)
			{
				m_TriedError = L.Error;
				m_TriedErrorAt = L.ErrorAt;
				m_TriedAt = state.Start;
			}

			if (Failed || L.Kind != T.Arrow)
				Rewind(state, depth);
		}

		// Why the last result type could not be read, and the colon before it.
		string m_TriedError;
		int m_TriedErrorAt, m_TriedAt;

		// Where a < begins no arrow function, so that casts in casts are not tried again and again.
		HashSet<int> m_NoArrows;

		// <T>(a: T) => a. The token is <. Null when it is none.
		Expression TryGenericArrow(int start)
		{
			if (Failed || Peek() == T.Greater || (m_NoArrows != null && m_NoArrows.Contains(start)))
				return null;

			LexerState state = L.Save();
			int depth = m_Depth, refs = m_RefCount, scopes = m_ScopeCount, covers = m_CoverCount, sp = m_Sp;
			Scope scope = m_Scope;
			SkipTypeParameters();

			if (!Failed && L.Kind == T.LParen)
			{
				int arrowAt = m_ArrowAt, at = L.Start;
				m_ArrowAt = at;
				Expression e = ParseParenthesized();
				m_ArrowAt = arrowAt;

				// after the => an error is one of the function
				if (m_LastArrowAt == at)
				{
					e.Start = start;
					return e;
				}
			}

			m_NoArrows ??= new HashSet<int>();
			m_NoArrows.Add(start);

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
					do SkipHeritage();
					while (Eat(T.Comma));
				}

				SkipObjectBody();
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

				m_Ambient++;

				if (IsName(n_global) && Peek() == T.LBrace)
				{
					L.Next();
					SkipAmbientBody();
				}
				else if (IsName(n_module) && Peek() == T.String)
				{
					L.Next();
					L.Next();

					if (L.Kind == T.LBrace)
						SkipAmbientBody();
					else
						Semicolon();
				}
				else
					ParseStatementListItem();

				m_Ambient--;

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

		// declare module "x" { } and declare global { }
		void SkipAmbientBody()
		{
			m_ItemScope = m_Scope;
			Expect(T.LBrace);

			while (L.Kind != T.RBrace && L.Kind != T.EOF && !Failed)
				ParseStatementListItem();

			Expect(T.RBrace);
		}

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

			if (!Enter())
				return Finish(n, start);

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
			m_Depth--;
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

		const int MostHeld = 200000;

		// A namespace or an enum, and what it gives its other blocks.
		sealed class HolderNames
		{
			public Statement Statement;
			public List<string> Names;
		}

		// `export let x` of a namespace is no variable but a property of its object, inside too: both sides see each change. The same for the
		// members of an enum. What another block of the same namespace or enum has can be used without its name.
		void ResolveHolders()
		{
			var blocks = new Dictionary<string, List<HolderNames>>();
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
				List<HolderNames> same;

				if (!blocks.TryGetValue(key, out same))
					blocks.Add(key, same = new List<HolderNames>());

				same.Add(new HolderNames { Statement = s, Names = names });
			}

			int most = 0;

			foreach (List<HolderNames> same in blocks.Values)
			{
				int names = 0;

				foreach (HolderNames one in same)
					names += one.Names.Count;

				// Each block gets a variable for each name of the other ones.
				if ((long)names * (same.Count - 1) > MostHeld - most)
				{
					FailAt("The blocks of one namespace or enum are too many", same[0].Statement.Start);
					return;
				}

				most += names * (same.Count - 1);

				foreach (HolderNames to in same)
				{
					var n = to.Statement as TSModuleDeclaration;
					Scope scope = n != null ? n.Scope : ((TSEnumDeclaration)to.Statement).Scope;

					foreach (HolderNames from in same)
						foreach (string name in from.Names)
							if (from != to && scope.FindHere(name) == null)
								Hold(scope.Add(name, VariableKind.Let, 0), n != null ? n.Object : ((TSEnumDeclaration)to.Statement).Object);
				}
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
					if (L.Kind == T.Name)
					{
						L.Next();

						if (Eat(T.Assign))
						{
							if (IsName(n_require) && Peek() == T.LParen)
							{
								L.Next();
								L.Next();
								ParseStringLiteral();
								Expect(T.RParen);
							}
							else if (L.Kind == T.Name)
								SkipTypeName();
							else
								Unexpected();

							Semicolon();
							statement = Finish(new EmptyStatement(), start);
							return true;
						}

						if (L.Kind != T.Comma)
						{
							SkipFrom();
							Semicolon();
							statement = Finish(new EmptyStatement(), start);
							return true;
						}

						L.Next();
					}

					if (Eat(T.Star))
					{
						if (!EatName(n_as) || L.Kind != T.Name)
							Unexpected();

						L.Next();
					}
					else if (L.Kind == T.LBrace)
						SkipSpecifiers();

					SkipFrom();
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

		// { A, B as C, type D }
		void SkipSpecifiers()
		{
			Expect(T.LBrace);

			while (L.Kind != T.RBrace && L.Kind != T.EOF && !Failed)
			{
				if (!SkipTypeOnlySpecifier())
				{
					ParseModuleName();

					if (EatName(n_as))
						ParseModuleName();
				}

				if (L.Kind != T.RBrace)
					Expect(T.Comma);
			}

			Expect(T.RBrace);
		}

		void SkipFrom()
		{
			if (!EatName(n_from) || L.Kind != T.String)
				Unexpected();

			ParseStringLiteral();
			ParseImportAttributes();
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
						SkipSpecifiers();

						if (IsName(n_from))
							SkipFrom();
					}
					else
					{
						L.Next();

						if (EatName(n_as))
							ParseModuleName();

						SkipFrom();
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
					ParseModuleName();
					return true;
				}

				L.Restore(state);
				return false; // type as X: the value named type
			}

			ParseModuleName();

			if (EatName(n_as))
				ParseModuleName();

			return true;
		}
	}
}
