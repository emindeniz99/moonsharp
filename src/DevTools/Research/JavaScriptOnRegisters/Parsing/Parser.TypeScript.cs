#if !JSENGINE_NO_TYPESCRIPT // a tick of a Unity game: LeftOut.cs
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
			n_type = Word("type"); n_interface = Word("interface"); n_declare = Word("declare");
			n_abstract = Word("abstract"); n_namespace = Word("namespace"); n_module = Word("module");
			n_global = Word("global"); n_implements = Word("implements"); n_satisfies = Word("satisfies");
			n_is = Word("is"); n_asserts = Word("asserts"); n_keyof = Word("keyof");
			n_unique = Word("unique"); n_readonly = Word("readonly"); n_infer = Word("infer");
			n_public = Word("public"); n_private = Word("private"); n_protected = Word("protected");
			n_override = Word("override"); n_require = Word("require"); n_out = Word("out");
		}

		// Back to a token that was saved while there was no error.
		void Rewind(in LexerState state, int depth)
		{
			L.Restore(state);
			L.Error = null;
			m_Depth = depth;
			m_PatternCount = PatternsBefore(L.Start);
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
			bool no = m_NoConditional;
			m_NoConditional = false;
			SkipResultType();
			m_NoConditional = no;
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

				if (Eat(T.Assign))
				{
					// a value that nobody takes: the checker of TypeScript complains
					int refs = m_RefCount, scopes = m_ScopeCount, at = L.Start;
					ParseMaybeAssign(false);
					CheckCover(at);
					m_RefCount = refs;
					m_ScopeCount = scopes;
				}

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
		internal void SkipTypeArguments()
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

			if (m_NoResultTypes != null && m_NoResultTypes.Contains(state.Start))
				return;

			L.Next();
			SkipResultType();

			if (!Failed && L.Kind == T.Arrow)
				m_ResultTypeAt = state.Start;

			if (Failed)
			{
				m_TriedError = L.Error;
				m_TriedErrorAt = L.ErrorAt;
				m_TriedAt = state.Start;
			}

			if (Failed || L.Kind != T.Arrow)
				Rewind(state, depth);
		}

		// The colon of the last result type of an arrow function, and those that are none.
		int m_ResultTypeAt;
		HashSet<int> m_NoResultTypes;

		// Behind the ? of a condition. In a ? (b) : c => d the b is no parameter, although (b): c => d could be a function: then no : follows it.
		Expression ParseConsequent()
		{
			LexerState state = L.Save();
			int depth = m_Depth, refs = m_RefCount, scopes = m_ScopeCount, covers = m_CoverCount, sp = m_Sp, at = L.Start, errorAt = 0, before = m_ResultTypeAt;
			Scope scope = m_Scope;
			string error = null;

			for (; ; )
			{
				m_ResultTypeAt = -1;
				Expression e = ParseMaybeAssign(false);

				bool isWhole = !Failed && L.Kind == T.Colon;
				int last = m_ResultTypeAt;

				if (last < at)
					m_ResultTypeAt = before;

				if (isWhole)
					return e;

				if (error == null && Failed)
				{
					error = L.Error;
					errorAt = L.ErrorAt;
				}

				if (last < at)
				{
					if (Failed)
					{
						L.Error = error;
						L.ErrorAt = errorAt;
					}

					return e;
				}

				m_NoResultTypes ??= new HashSet<int>();
				m_NoResultTypes.Add(last);
				Rewind(state, depth);
				m_RefCount = refs;
				m_ScopeCount = scopes;
				m_CoverCount = covers;
				m_Sp = sp;
				m_Scope = scope;
			}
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

			if (property && !((parameter is AssignmentPattern ? ((AssignmentPattern)parameter).Left : parameter) is Identifier))
				m_LastWholeAt = start; // the compiler refuses it, which has to be said now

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

			if ((object)name == n_global)
				return PeekSameLine() == T.LBrace;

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
				NoteType(L.Value);
				L.Next();

				if (L.Kind == T.Less)
					SkipTypeParameters();

				Expect(T.Assign);
				SkipType();
				Semicolon();
				return Finish(new EmptyStatement { IsType = true }, start);
			}

			if (IsName(n_interface))
			{
				L.Next();
				NoteType(L.Value);
				L.Next();

				if (L.Kind == T.Less)
					SkipTypeParameters();

				if (Eat(T.Extends))
				{
					do SkipHeritage();
					while (Eat(T.Comma));
				}

				SkipObjectBody();
				return Finish(new EmptyStatement { IsType = true }, start);
			}

			if (IsName(n_abstract))
			{
				L.Next();
				return new DeclarationStatement(ParseClass(NodeKind.ClassDeclaration, true));
			}

			if (IsName(n_declare))
			{
				L.Next();
				return ParseAmbient(start);
			}

			if (IsName(n_global) || IsName(n_module) && Peek() == T.String)
				return ParseAmbient(start);

			return ParseNamespace(start);
		}

		// What is declared exists somewhere else: it is read in a scope of its own and dropped.
		Statement ParseAmbient(int start)
		{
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

			for (int k = 0; k < m_Scope.Count; k++)
				NoteType(m_Scope.Variables[k].Name, scope);

			m_Scope = scope;
			m_ItemScope = items;
			m_Holders = holders;
			m_RefCount = refs;
			m_ScopeCount = scopes;
			return Finish(new EmptyStatement(), start);
		}

		int m_Ambient;

		// What the module declares and that has no value: `export { A }` of such a name says nothing.
		HashSet<string> m_TypeNames;

		// The same in any scope, to ask for a name that nothing has.
		HashSet<string> m_AllTypes;
		List<Statement> m_CanBeTypes; // import a = N.b and export default a

		void NoteType(string name) { NoteType(name, m_Scope); }

		void CanBeType(Statement s)
		{
			m_CanBeTypes ??= new List<Statement>();
			m_CanBeTypes.Add(s);
		}

		// After all names are resolved.
		void FindTypes()
		{
			foreach (Identifier twin in m_Twins ?? new List<Identifier>())
				if (twin.Variable.IsImport && twin.Variable.Used)
					FailAt("Identifier '" + twin.Name + "' has already been declared", twin.Start);

			foreach (Statement s in m_CanBeTypes ?? new List<Statement>())
			{
				var a = s as TSImportEqualsDeclaration;
				Expression e = a != null ? a.Reference : ((ExportDefaultDeclaration)s).Declaration;

				while (e is MemberExpression)
					e = ((MemberExpression)e).Object;

				if (!(e is Identifier) || ((Identifier)e).Variable != null || m_AllTypes == null || !m_AllTypes.Contains(((Identifier)e).Name))
					continue;

				if (a != null)
					a.IsType = true;
				else
					((ExportDefaultDeclaration)s).IsType = true;
			}
		}

		void NoteType(string name, Scope scope)
		{
			if (name == null)
				return;

			m_AllTypes ??= new HashSet<string>();
			m_AllTypes.Add(name);

			if (scope.Kind != ScopeKind.Module)
				return;

			m_TypeNames ??= new HashSet<string>();
			m_TypeNames.Add(name);
		}

		// The token is the name of a function that is there already: does the declaration end without a body?
		bool IsOverload()
		{
			LexerState state = L.Save();
			int depth = m_Depth;
			L.Next();

			if (L.Kind == T.Less)
				SkipTypeParameters();

			if (L.Kind == T.LParen)
				SkipBalanced();

			if (L.Kind == T.Colon)
				SkipReturnType();

			bool result = !Failed && L.Kind != T.LBrace;
			Rewind(state, depth);
			return result;
		}

		// declare module "x" { } and declare global { }
		void SkipAmbientBody()
		{
			m_ItemScope = m_Scope;
			Expect(T.LBrace);

			while (L.Kind != T.RBrace && L.Kind != T.EOF && !Failed)
				ParseStatementListItem();

			Expect(T.RBrace);
		}

		// A namespace or an enum may be declared again, and adds to a class or a function of its name. As tsc writes them: var, and in a block let.
		void DeclareMerging(Identifier id)
		{
			Variable v = m_Scope.FindHere(id.Name);

			if (v == null)
			{
				v = m_Scope.Add(id.Name, m_Scope == m_Scope.Function ? VariableKind.Var : VariableKind.Let, id.Start);
				v.LastVar = m_Scope == m_Scope.Function ? id.Start : -1;
			}

			id.Variable = v;
		}

		// Whether a namespace has anything that is no type.
		static bool HasCode(TSModuleDeclaration n)
		{
			foreach (Statement s in n.Body)
			{
				Statement d = s is ExportNamedDeclaration && ((ExportNamedDeclaration)s).Declaration != null ? ((ExportNamedDeclaration)s).Declaration : s;
				bool isType = d is EmptyStatement ? ((EmptyStatement)d).IsType : d is TSModuleDeclaration ? !((TSModuleDeclaration)d).HasCode
					: d is TSImportEqualsDeclaration && !((TSImportEqualsDeclaration)d).Export;

				if (!isType)
					return true;
			}

			return false;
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

				n.Body = TakeStatements(mark);
				Expect(T.RBrace);
			}

			m_Scope = scope.Parent;
			m_ItemScope = items;
			n.Scope = scope;
			m_Depth--;
			n.HasCode = HasCode(n);

			if (!n.HasCode)
			{
				NoteType(n.Id.Name);
				return Finish(new EmptyStatement { IsType = true }, start);
			}

			DeclareMerging(n.Id);
			AddHolder(n, start);
			return n;
		}

		// ---- what is a property of the object of a namespace or an enum --------------------------------------------

		List<Statement> m_Holders; // the namespaces and enums, the inner ones first

		void AddHolder(Statement n, int start)
		{
			Finish(n, start);
			m_LastWholeAt = start;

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
						NoteType(L.Value);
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
							statement = Finish(new EmptyStatement { IsType = true }, start);
							return true;
						}

						if (L.Kind != T.Comma)
						{
							SkipFrom();
							Semicolon();
							statement = Finish(new EmptyStatement { IsType = true }, start);
							return true;
						}

						L.Next();
					}

					if (Eat(T.Star))
					{
						if (!EatName(n_as) || L.Kind != T.Name)
							Unexpected();

						NoteType(L.Value);
						L.Next();
					}
					else if (L.Kind == T.LBrace)
						SkipSpecifiers();

					SkipFrom();
					Semicolon();
					statement = Finish(new EmptyStatement { IsType = true }, start);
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
					Node name = ParseModuleName();

					if (EatName(n_as))
						name = ParseModuleName();

					NoteType((name as Identifier)?.Name);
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
			m_IsAlias = true;
			var n = new TSImportEqualsDeclaration { Export = export, Id = ParseBindingIdentifier(VariableKind.Const) };
			m_IsAlias = false;
			CanBeType(n);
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

			Node name = ParseModuleName();

			if (EatName(n_as))
				name = ParseModuleName();

			NoteType((name as Identifier)?.Name);
			return true;
		}
	}
}
#else // left out
using System.Collections.Generic;

namespace JsEngine.Parsing
{
	// Parse refuses a TypeScript file, so m_TS is never set and nothing here runs.
	internal sealed partial class Parser
	{
#pragma warning disable 0649
		// No name of a text is one of these.
		const string n_abstract = "abstract?", n_implements = "implements?", n_interface = "interface?", n_satisfies = "satisfies?";
		readonly string m_TriedError;
		readonly int m_TriedErrorAt, m_TriedAt;
		readonly HashSet<string> m_TypeNames;
		readonly List<Identifier> m_Holders;
		int m_Ambient;
#pragma warning restore 0649

		void InternTypeScriptNames() { }
		void CanBeType(Statement s) { throw LeftOut.Never(); }
		void FindTypes() { throw LeftOut.Never(); }
		void ResolveHolders() { throw LeftOut.Never(); }
		void SkipHeritage() { throw LeftOut.Never(); }
		void SkipReturnType() { throw LeftOut.Never(); }
		void SkipType() { throw LeftOut.Never(); }
		void SkipTypeAnnotation() { throw LeftOut.Never(); }
		internal void SkipTypeArguments() { throw LeftOut.Never(); }
		void SkipTypeParameters() { throw LeftOut.Never(); }
		void TrySkipArrowReturnType() { throw LeftOut.Never(); }
		bool SkipTypeOnlySpecifier() { throw LeftOut.Never(); }
		bool SkipTypeScriptModifiers() { throw LeftOut.Never(); }
		bool TrySkipArrowTypeParameters() { throw LeftOut.Never(); }
		bool TrySkipTypeArgumentsInExpression() { throw LeftOut.Never(); }
		bool IsIndexSignature() { throw LeftOut.Never(); }
		bool IsOverload() { throw LeftOut.Never(); }
		bool IsTypeScriptStatement() { throw LeftOut.Never(); }
		Expression ParseConsequent() { throw LeftOut.Never(); }
		Expression TryGenericArrow(int start) { throw LeftOut.Never(); }
		Node ParseTypeScriptParameter() { throw LeftOut.Never(); }
		Statement ParseTypeScriptStatement() { throw LeftOut.Never(); }

		bool TryTypeScriptExport(int start, out Statement statement)
		{
			statement = null;
			return false;
		}

		bool TryTypeScriptImport(int start, out Statement statement)
		{
			statement = null;
			return false;
		}
	}
}
#endif
