// Expressions, and the two places where the same text can turn out to be a pattern: the left of `=` and the
// parameters of an arrow function. Both are read as an expression first and converted (ToAssignable).
using System;

namespace JsEngine.Parsing
{
	internal sealed partial class Parser
	{
		// The places of `{a = 1}`, which is right only inside a pattern. They rise; a place that is surely an
		// expression fails when one is left inside it (CheckCover), and a conversion to a pattern takes them away.
		int[] m_Cover = new int[4];
		// true: the place of a second __proto__, which is right only inside a pattern too
		bool[] m_CoverProto = new bool[4];
		int m_CoverCount;

		internal void CheckCover(int from)
		{
			if (m_CoverCount > 0 && m_Cover[m_CoverCount - 1] >= from)
			{
				FailAt(m_CoverProto[m_CoverCount - 1] ? "Duplicate __proto__ fields are not allowed in object literals" : "Invalid shorthand property initializer", m_Cover[m_CoverCount - 1]);
				m_CoverCount = 0;
			}
		}

		void PushCover(int at, bool proto)
		{
			if (m_CoverCount == m_Cover.Length)
			{
				Array.Resize(ref m_Cover, m_CoverCount * 2);
				Array.Resize(ref m_CoverProto, m_CoverCount * 2);
			}

			m_Cover[m_CoverCount] = at;
			m_CoverProto[m_CoverCount++] = proto;
		}

		void PopCover(int from)
		{
			while (m_CoverCount > 0 && m_Cover[m_CoverCount - 1] >= from)
				m_CoverCount--;
		}

		internal Expression ParseExpression() { return ParseExpression(false); }
		Expression ParseExpressionNoIn() { return ParseExpression(true); }

		Expression ParseExpression(bool noIn)
		{
			int start = L.Start;
			Expression e = ParseMaybeAssign(noIn);

			if (L.Kind != T.Comma)
				return e;

			int mark = m_Sp;
			Push(e);

			while (Eat(T.Comma))
			{
				CheckCover(start);
				Push(ParseMaybeAssign(noIn));
			}

			CheckCover(start);
			return Finish(new SequenceExpression { Expressions = TakeExpressions(mark) }, start);
		}

		Expression ParseMaybeAssign(bool noIn)
		{
			if (!Enter())
				return Bad();

			bool around = m_NoIn;
			m_NoIn = noIn;
			Expression e = ParseMaybeAssignInner(noIn);
			m_NoIn = around;
			m_Depth--;
			return e;
		}

		bool m_NoIn; // for the body of an arrow function: in the head of a for its `in` is that of the for

		static bool IsArrow(Expression e) { return e.Kind == NodeKind.ArrowFunctionExpression && !e.Parenthesized; }

		Expression ParseMaybeAssignInner(bool noIn)
		{
			if (m_Generator && IsName(n_yield))
				return ParseYield(noIn);

			int start = L.Start;
			LateFunction late = m_Inner != null ? InnerAt(start) : null;

			if (late != null)
				return SkipArrow(late);

			int arrowAt = m_ArrowAt;
			m_ArrowAt = start;
			Expression left = ParseConditional(noIn);
			m_ArrowAt = arrowAt;

			if (IsArrow(left))
				return left;

			L.RescanGreater();

			if (L.Kind < T.Assign || L.Kind > T.QuestionQuestionAssign)
				return left;

			AssignmentExpression n = NewAssignment(AssignOp(L.Kind));

			if (CallAsTarget(left) && n.Operator < Operator.Assign + (byte)Operator.And)
				n.Left = left;
			else
				n.Left = n.Operator == Operator.Assign ? ToAssignable(left, false) : CheckSimpleTarget(left);

			L.Next();
			int at = L.Start;
			n.Right = ParseMaybeAssign(noIn);
			CheckCover(at);
			return Finish(n, start);
		}

		static Operator AssignOp(T kind)
		{
			if (kind == T.Assign) return Operator.Assign;
			if (kind <= T.AmpAssign) return Operator.Assign + (byte)(Operator.ShiftLeft + (kind - T.ShlAssign));
			return Operator.Assign + (byte)(kind == T.AmpAmpAssign ? Operator.And : kind == T.BarBarAssign ? Operator.Or : Operator.Nullish);
		}

		Expression ParseYield(bool noIn)
		{
			int start = L.Start;
			var n = new YieldExpression(NodeKind.YieldExpression);
			m_ContainsYield = true;
			m_LastYieldAt = start;

			if (m_InParameters)
				Fail("Yield expression not allowed in formal parameter");

			L.Next();

			if (!L.NewlineBefore && L.Kind != T.RParen && L.Kind != T.RBracket && L.Kind != T.RBrace && L.Kind != T.Comma && L.Kind != T.Semicolon
				&& L.Kind != T.Colon && L.Kind != T.EOF && L.Kind != T.In && !(L.Kind == T.Name && IsName(n_of)) && L.Kind != T.Question)
			{
				n.Delegate = Eat(T.Star);
				int at = L.Start;
				n.Argument = ParseMaybeAssign(noIn);
				CheckCover(at);
			}

			return Finish(n, start);
		}

		Expression ParseConditional(bool noIn)
		{
			int start = L.Start;
			Expression test = ParseBinary(ParseUnary(), start, 0, noIn);

			if (L.Kind != T.Question || IsArrow(test))
				return test;

			if (m_TS && m_ParenDepthForOptional > 0)
			{
				// (a?: T) => and (a?) =>: the mark of an optional parameter
				T next = Peek();

				if (next == T.Colon || next == T.Comma || next == T.RParen || next == T.Assign)
					return test;
			}

			CheckCover(start);
			ConditionalExpression n = NewConditional(test);
			L.Next();
			int at = L.Start;
			int paren = m_ParenDepthForOptional;
			m_ParenDepthForOptional = 0;
			n.Consequent = m_TS ? ParseConsequent() : ParseMaybeAssign(false);
			m_ParenDepthForOptional = paren;
			CheckCover(at);
			Expect(T.Colon);
			at = L.Start;
			n.Alternate = ParseMaybeAssign(noIn);
			CheckCover(at);
			return Finish(n, start);
		}

		int m_ParenDepthForOptional;

		static int Precedence(T kind, bool noIn)
		{
			switch (kind)
			{
				case T.QuestionQuestion: return 1;
				case T.BarBar: return 2;
				case T.AmpAmp: return 3;
				case T.Bar: return 4;
				case T.Caret: return 5;
				case T.Amp: return 6;
				case T.EqEq: case T.NotEq: case T.EqEqEq: case T.NotEqEq: return 7;
				case T.Less: case T.LessEq: case T.Greater: case T.GreaterEq: case T.InstanceOf: return 8;
				case T.In: return noIn ? 0 : 8;
				case T.Shl: case T.Shr: case T.Ushr: return 9;
				case T.Plus: case T.Minus: return 10;
				case T.Star: case T.Slash: case T.Percent: return 11;
			}

			return 0;
		}

		static Operator BinaryOp(T kind)
		{
			switch (kind)
			{
				case T.AmpAmp: return Operator.And;
				case T.BarBar: return Operator.Or;
				case T.QuestionQuestion: return Operator.Nullish;
				case T.In: return Operator.In;
				case T.InstanceOf: return Operator.InstanceOf;
			}

			return Operator.Equal + (byte)(kind - T.EqEq);
		}

		Expression ParseBinary(Expression left, int leftStart, int minPrecedence, bool noIn)
		{
			for (; ; )
			{
				L.RescanGreater();

				if (m_TS && L.Kind == T.Name && !L.NewlineBefore && minPrecedence < 8 && (IsName(n_as) || IsName(n_satisfies)))
				{
					bool canBeConst = IsName(n_as);
					L.Next();

					if (!canBeConst || !Eat(T.Const))
						SkipType();

					continue;
				}

				int precedence = Precedence(L.Kind, noIn);

				if (precedence <= minPrecedence || IsArrow(left))
					return left;

				if (left.Kind == NodeKind.PrivateIdentifier && L.Kind != T.In)
					Unexpected();

				CheckCover(leftStart);
				Operator op = BinaryOp(L.Kind);
				bool logical = op >= Operator.And && op <= Operator.Nullish;
				L.Next();
				int rightStart = L.Start;
				Expression right = ParseBinary(ParseUnary(), rightStart, precedence, noIn);
				CheckCover(rightStart);

				if (right.Kind == NodeKind.PrivateIdentifier)
					FailAt("Unexpected private name", right.Start);

				if (logical && (MixesNullish(op, left) || MixesNullish(op, right)))
					FailAt("Nullish coalescing operator(??) requires parens when mixing with logical operators", leftStart);

				BinaryExpression n = NewBinary(logical ? NodeKind.LogicalExpression : NodeKind.BinaryExpression, op, left, right);
				left = Finish(n, leftStart);
			}
		}

		static bool MixesNullish(Operator op, Expression operand)
		{
			if (operand.Kind != NodeKind.LogicalExpression || operand.Parenthesized)
				return false;

			return (op == Operator.Nullish) != (((BinaryExpression)operand).Operator == Operator.Nullish);
		}

		Expression ParseUnary() { return ParseUnary(false); }

		// operand: the operand of a unary operator, which takes no ** (-a ** b is an error, and ++a ** b is (++a) ** b).
		Expression ParseUnary(bool operand)
		{
			if (!Enter())
				return Bad();

			Expression e = ParseUnaryInner(operand);
			m_Depth--;
			return e;
		}

		Expression ParseUnaryInner(bool operand)
		{
			int start = L.Start;
			Operator op = Operator.None;

			switch (L.Kind)
			{
				case T.Bang: op = Operator.Not; break;
				case T.Tilde: op = Operator.BitNot; break;
				case T.Plus: op = Operator.Plus; break;
				case T.Minus: op = Operator.Minus; break;
				case T.TypeOf: op = Operator.TypeOf; break;
				case T.Void: op = Operator.Void; break;
				case T.Delete: op = Operator.Delete; break;
				case T.PlusPlus: op = Operator.Increment; break;
				case T.MinusMinus: op = Operator.Decrement; break;
			}

			if (op != Operator.None)
			{
				bool update = op >= Operator.Increment;
				UnaryExpression n = NewUnary(update ? NodeKind.UpdateExpression : NodeKind.UnaryExpression, op, true);
				L.Next();
				int at = m_CalledAt = L.Start;
				n.Argument = ParseUnary(true);
				CheckCover(at);

				if (update)
				{
					if (!CallAsTarget(n.Argument))
						CheckSimpleTarget(n.Argument);
				}
				else if (op == Operator.Delete && n.Argument is MemberExpression of && IsArguments(of.Object))
					ArgumentsGoOut(1);
				else if (op == Operator.Delete && m_Strict && n.Argument.Kind == NodeKind.Identifier)
					FailAt("Delete of an unqualified identifier in strict mode", at);
				else if (op == Operator.Delete && (n.Argument is ChainExpression chain ? chain.Expression : n.Argument) is MemberExpression m && m.Property != null && !m.Computed)
					FailAt("Private fields can not be deleted", at);

				Finish(n, start);

				if (!update && L.Kind == T.StarStar)
					Fail("Unary operator used immediately before exponentiation expression. Parenthesis must be used to disambiguate operator precedence");

				return update && !operand ? Exponent(n, start) : n;
			}

			if (IsName(n_await) && (m_Async || (m_Module && !m_InFunction) || m_InStaticBlock))
			{
				if (m_InStaticBlock || m_InClassField && !m_Async)
					Fail("await is not valid here");

				var n = new YieldExpression(NodeKind.AwaitExpression);
				m_ContainsAwait = true;
				m_LastAwaitAt = start;

				if (m_InParameters)
					Fail("Illegal await-expression in formal parameters of async function");

				L.Next();
				int at = L.Start;
				n.Argument = ParseUnary(true);
				CheckCover(at);
				Finish(n, start);

				if (L.Kind == T.StarStar)
					Fail("Unary operator used immediately before exponentiation expression. Parenthesis must be used to disambiguate operator precedence");

				return n;
			}

			if (L.Kind == T.Less && (m_TS || HasJsx))
			{
				if (HasJsx && !(m_TS && m_ArrowAt == start && IsArrowInJsx()))
				{
					Expression element = JsxElement();

					if (operand)
						return element;

					// Also <a /> < b, as in TypeScript.
					if (L.Kind == T.Less)
						FailAt("JSX expressions must have one parent element", start);

					return Exponent(element, start);
				}

				// <T>(x) => x, or the old cast <T>x
				m_CastAt = start;

				if (m_ArrowAt == start)
				{
					Expression arrow = TryGenericArrow(start);

					if (arrow != null)
						return arrow;
				}

				L.Next();

				if (!Eat(T.Const))
					SkipType();

				Expect(T.Greater);
				return ParseUnary(operand);
			}

			Expression e = ParseSubscripts(ParseAtom(), start, false);

			if (!L.NewlineBefore && (L.Kind == T.PlusPlus || L.Kind == T.MinusMinus))
			{
				if (!CallAsTarget(e))
					CheckSimpleTarget(e);

				UnaryExpression n = NewUnary(NodeKind.UpdateExpression, L.Kind == T.PlusPlus ? Operator.Increment : Operator.Decrement, false);
				n.Argument = e;
				L.Next();
				e = Finish(n, start);
			}

			return operand ? e : Exponent(e, start);
		}

		// a ** b ** c is a ** (b ** c)
		Expression Exponent(Expression left, int start)
		{
			if (L.Kind != T.StarStar || IsArrow(left))
				return left;

			CheckCover(start);
			L.Next();
			int at = L.Start;
			var n = new BinaryExpression(NodeKind.BinaryExpression) { Operator = Operator.Exponent, Left = left, Right = ParseUnary() };
			CheckCover(at);
			return Finish(n, start);
		}

		// new X, new X(a), new.target
		Expression ParseNew()
		{
			int start = L.Start;
			L.Next();

			if (Eat(T.Dot))
			{
				if (!IsName(n_target))
					Unexpected();

				if (!m_AllowNewTarget)
					FailAt("new.target expression is not allowed here", start);

				L.Next();
				MarkOwner(UseNewTarget);
				return Finish(new MetaProperty { Meta = n_new, Property = n_target }, start);
			}

			CallExpression n = NewCall(NodeKind.NewExpression);
			int at = L.Start;

			if (!Enter())
				return n;

			if (L.Kind == T.Import && Peek() == T.LParen)
				Fail("Cannot use new with import");

			n.Callee = ParseSubscripts(ParseAtom(), at, true);
			CheckCover(at);

			if (m_TS && (L.Kind == T.Less || L.Kind == T.Shl))
				TrySkipTypeArgumentsInExpression();

			if (Eat(T.LParen))
			{
				int argumentsAt = L.Start;
				n.Arguments = ParseArguments();
				CheckCover(argumentsAt);
			}
			else
			{
				n.Arguments = Array.Empty<Expression>();
			}

			m_Depth--;
			return Finish(n, start);
		}

		Expression ParseLeftHandSide()
		{
			int start = L.Start;
			return ParseSubscripts(ParseAtom(), start, false);
		}

		// After the (: the arguments and the ).
		Expression[] ParseArguments()
		{
			int mark = m_Sp;

			while (L.Kind != T.RParen && L.Kind != T.EOF)
			{
				if (L.Kind == T.Ellipsis)
				{
					int at = L.Start;
					L.Next();
					Push(Finish(new SpreadElement(NodeKind.SpreadElement) { Argument = ParseMaybeAssign(false) }, at));
				}
				else
				{
					Push(ParseMaybeAssign(false));
				}

				if (L.Kind != T.RParen)
					Expect(T.Comma);
			}

			Expression[] arguments = TakeExpressions(mark);
			Expect(T.RParen);
			return arguments;
		}

		Expression ParseSubscripts(Expression e, int start, bool noCalls)
		{
			if (IsArrow(e))
				return e;

			bool chain = false;

			for (; ; )
			{
				switch (L.Kind)
				{
					case T.Dot:
						{
							CheckCover(start);
							L.Next();
							MemberExpression m = NewMember(e, false);

							if (L.Kind == T.PrivateName && e.Kind == NodeKind.Super)
								Fail("Unexpected private field");

							MemberName(m);
							e = Finish(m, start);
							continue;
						}
					case T.QuestionDot:
						{
							if (noCalls)
								Fail("Invalid optional chain from new expression");

							CheckCover(start);
							chain = true;
							L.Next();

							if (m_TS && (L.Kind == T.Less || L.Kind == T.Shl))
							{
								L.SplitLess();
								SkipTypeArguments();

								if (L.Kind != T.LParen)
									Unexpected();
							}

							if (L.Kind == T.LParen)
							{
								L.Next();
								int at = L.Start;
								var call = new CallExpression(NodeKind.CallExpression) { Callee = e, Optional = true, Arguments = ParseArguments() };
								CheckCover(at);
								e = Finish(call, start);
							}
							else if (L.Kind == T.LBracket)
							{
								L.Next();
								var m = new MemberExpression { Object = e, Computed = true, Optional = true, Property = ParseExpression() };
								Expect(T.RBracket);
								e = Finish(m, start);
							}
							else if (L.Kind == T.Template)
							{
								Fail("Invalid tagged template on optional chain");
							}
							else
							{
								var m = new MemberExpression { Object = e, Optional = true };
								MemberName(m);
								e = Finish(m, start);
							}

							continue;
						}
					case T.LBracket:
						{
							CheckCover(start);
							L.Next();
							int at = L.Start;
							MemberExpression m = NewMember(e, true);
							m.Property = ParseExpression();
							CheckCover(at);
							Expect(T.RBracket);
							e = Finish(m, start);
							continue;
						}
					case T.LParen:
						{
							if (noCalls)
								break;

							CheckCover(start);
							var name = e as Identifier;
							bool maybeAsyncArrow = name != null && (object)name.Name == n_async && !name.Parenthesized && m_ArrowAt == start && !L.NewlineBefore && name.End - name.Start == 5;
							int refMark = m_RefCount, scopeMark = m_ScopeCount;
							L.Next();
							int at = L.Start;

							if (maybeAsyncArrow)
								m_ParenDepthForOptional++;

							int typedAt = -1;
							bool commaAtEnd = false, inCall = m_InCall;
							m_InCall |= e.Kind == NodeKind.FunctionExpression;
							Expression[] arguments = maybeAsyncArrow ? ParseParenItems(out commaAtEnd, out _, out typedAt, true) : ParseArguments();
							m_InCall = inCall;

							if (maybeAsyncArrow)
							{
								m_ParenDepthForOptional--;
								Expect(T.RParen);

								if (m_TS && L.Kind == T.Colon)
									TrySkipArrowReturnType();

								if (L.Kind == T.Arrow && !L.NewlineBefore)
								{
									if (commaAtEnd && arguments.Length > 0 && arguments[arguments.Length - 1].Kind == NodeKind.RestElement)
										Fail("Rest parameter must be last formal parameter");

									// `async` goes, and those after it move up: the first of the parameters is at refMark - 1 then.
									int left = RemoveRef(name, refMark);
									refMark -= m_RefCount - left;
									m_RefCount = left;
									return ParseArrow(start, arguments, true, refMark, scopeMark);
								}

								if (typedAt >= 0)
									FailTyped(typedAt);

								for (int k = 0; k < arguments.Length; k++)
								{
									if (arguments[k].Kind == NodeKind.RestElement)
									{
										var rest = (SpreadElement)arguments[k];
										arguments[k] = new SpreadElement(NodeKind.SpreadElement) { Argument = rest.Argument, Start = rest.Start, End = rest.End };
									}
								}
							}

							CheckCover(at);
							CallExpression call = NewCall(NodeKind.CallExpression);
							call.Callee = e;
							call.Arguments = arguments;
							var callee = e as MemberExpression;

							if (callee != null && IsArguments(callee.Object))
								ArgumentsGoOut(1); // as the `this` of the call

							// f.apply(this, arguments), slice.call(arguments), f(...arguments): nobody writes to it.
							foreach (Expression a in arguments)
								if (a is SpreadElement s0 ? IsArguments(s0.Argument) : IsArguments(a) && callee != null && !callee.Computed && (callee.Name == "apply" || callee.Name == "call") && !Changes(callee.Object))
									ArgumentsGoOut(-1);

							if (name != null && (object)name.Name == n_eval && ParserOptions.HasEval)
							{
								m_LastWholeAt = start; // it sees what all functions around it have

								for (Scope s = m_Scope; s != null; s = s.Parent)
									s.HasEval = true;

								if (!m_Strict)
									m_Scope.Function.DeclaresByEval = true;

								m_LastEvalAt = start;
								call.Eval = new EvalPlace { At = start, InClassField = m_InClassField || m_InStaticBlock, NewTarget = m_AllowNewTarget, SuperProperty = m_AllowSuperProperty, SuperCall = m_AllowSuperCall, Names = m_Names };
								MarkOwner(UseThis | UseNewTarget | (m_AllowSuperProperty ? UseSuper : 0));
								Scope owner = m_Scope.Function;

								while (owner.Kind == ScopeKind.Arrow && owner.Parent != null)
									owner = owner.Parent.Function;

								owner.ArrowsUseThis = true;

								if (owner.Kind == ScopeKind.Function)
								{
									owner.UsesArguments = true;
									owner.ArgumentsGoOut++;
								}
							}

							e = Finish(call, start);
							continue;
						}
					case T.Template:
						{
							if (chain)
								Fail("Invalid tagged template on optional chain");

							CheckCover(start);
							var tagged = new TaggedTemplateExpression { Tag = e, Quasi = ParseTemplate(true) };
							e = Finish(tagged, start);
							continue;
						}
					case T.Bang:
						if (m_TS && !L.NewlineBefore)
						{
							L.Next(); // x!: no node
							continue;
						}

						break;
					case T.Less:
					case T.Shl:
						// async <const T,>(a: T) => a
						if (m_TS && m_ArrowAt == start && e.Kind == NodeKind.Identifier && (object)((Identifier)e).Name == n_async && !((Identifier)e).Parenthesized && (!HasJsx || IsArrowInJsx()) && TrySkipArrowTypeParameters())
							continue;

						if (m_TS && TrySkipTypeArgumentsInExpression())
							continue;

						break;
				}

				break;
			}

			if (chain)
			{
				var c = new ChainExpression { Expression = e };
				c.Start = e.Start;
				c.End = e.End;
				e = c;
			}

			return e;
		}

		// `async` was read as a use of a variable before the ( showed that it is none.
		int RemoveRef(Identifier id, int upTo)
		{
			for (int i = upTo - 1; i >= 0 && i >= upTo - 1; i--)
			{
				if (m_Refs[i] == id)
				{
					Array.Copy(m_Refs, i + 1, m_Refs, i, m_RefCount - i - 1);
					Array.Copy(m_RefScopes, i + 1, m_RefScopes, i, m_RefCount - i - 1);
					return m_RefCount - 1;
				}
			}

			return m_RefCount;
		}

		// ---- atoms -------------------------------------------------------------------------------------------------

		// After the dot: a name, which may be a reserved word, or a #name.
		internal void MemberName(MemberExpression m)
		{
			if (L.Kind == T.PrivateName)
			{
				m.Property = ParsePrivateName();
				return;
			}

			if (L.Kind != T.Name && !(L.Kind >= T.Break && L.Kind <= T.With))
				Unexpected();

			m.Name = L.Value ?? "";
			m.NameStart = L.Start;
			L.Next();
		}

		Identifier ParseIdentifierName()
		{
			Identifier id = NewIdentifier(L.Value ?? "");
			int start = L.Start;

			if (L.Kind != T.Name && !(L.Kind >= T.Break && L.Kind <= T.With))
				Unexpected();

			L.Next();
			return Finish(id, start);
		}

		Expression ParsePrivateName() { return ParsePrivateName(true); }

		// use: not the name of a member that is being declared
		Expression ParsePrivateName(bool use)
		{
			var id = new PrivateIdentifier { Name = L.Value ?? "" };
			int start = L.Start;

			if (L.Kind != T.PrivateName)
				Unexpected();

			L.Next();
			Finish(id, start);

			if (use)
			{
				if (m_ClassDepth == 0 && !IsPrivateAround(id.Name))
					FailAt("Private field '#" + id.Name + "' must be declared in an enclosing class", start);

				if (m_PrivateUseCount == m_PrivateUses.Length)
					Array.Resize(ref m_PrivateUses, m_PrivateUseCount * 2);

				m_PrivateUses[m_PrivateUseCount++] = id;
			}

			return id;
		}

		internal Identifier ParseIdentifierReference()
		{
			Identifier id = NewIdentifier(L.Value ?? "");
			int start = L.Start;

			if (L.Kind != T.Name)
				Unexpected();
			else
				CheckBindingName(id.Name, start);

			NoteArguments(id.Name, start);

			if ((object)id.Name == n_await)
				m_LastAwaitNameAt = start;

			L.Next();
			Finish(id, start);
			AddRef(id);
			return id;
		}

		Expression ParsePropertyName(out bool computed)
		{
			computed = false;
			int start = L.Start;

			switch (L.Kind)
			{
				case T.LBracket:
					{
						L.Next();
						computed = true;
						int at = L.Start;
						Expression e = ParseMaybeAssign(false);
						CheckCover(at);
						Expect(T.RBracket);
						return e;
					}
				case T.String:
					return ParseStringLiteral();
				case T.Number:
					return ParseNumber();
				case T.BigInt:
					{
						var n = new BigIntLiteral { Digits = L.Value };
						L.Next();
						return Finish(n, start);
					}
			}

			if (L.Kind == T.Name || (L.Kind >= T.Break && L.Kind <= T.With))
				return ParseIdentifierName();

			Unexpected();
			return Bad();
		}

		Expression ParseNumber()
		{
			NumericLiteral n = NewNumber(L.Number);
			int start = L.Start;

			if (L.LegacyOctal && (m_Strict || m_TS))
				Fail("Octal literals are not allowed in strict mode");

			L.Next();
			return Finish(n, start);
		}

		Expression ParseAtom()
		{
			int start = L.Start;

			switch (L.Kind)
			{
				case T.Name:
					{
						if (IsName(n_async))
						{
							T next = PeekSameLine();

							if (next == T.Function)
							{
								L.Next();
								return ParseFunction(NodeKind.FunctionExpression, start, true, false);
							}

							if (next == T.Name && m_ArrowAt == start)
							{
								// async x => …
								LexerState before = L.Save();
								L.Next();
								int at = L.Start;
								var parameter = new Identifier { Name = L.Value };
								bool escaped = L.Escaped;
								L.Next();

								if (L.Kind == T.Arrow && !L.NewlineBefore)
								{
									Finish(parameter, at);
									return ParseArrow(start, new Expression[] { parameter }, true, m_RefCount, m_ScopeCount);
								}

								L.Restore(before);
							}
						}

						int refMark = m_RefCount, scopeMark = m_ScopeCount;
						Identifier id = ParseIdentifierReference();

						if (L.Kind == T.Arrow && !L.NewlineBefore && m_ArrowAt == start)
						{
							m_RefCount = refMark;
							return ParseArrow(start, new Expression[] { id }, false, refMark, scopeMark);
						}

						if ((object)id.Name == n_arguments && L.Kind != T.Dot && L.Kind != T.LBracket)
							ArgumentsGoOut(1);

						return id;
					}
				case T.Number:
					return ParseNumber();
				case T.String:
					return ParseStringLiteral();
				case T.BigInt:
					{
						var n = new BigIntLiteral { Digits = L.Value };
						L.Next();
						return Finish(n, start);
					}
				case T.Template:
					return ParseTemplate(false);
				case T.Slash:
				case T.SlashAssign:
					{
						L.RescanRegExp();
						var n = new RegExpLiteral { Pattern = L.Value, Flags = L.Raw };
						L.Next();
						Finish(n, start);

						if (m_MakesLate)
							NotePattern(n);

						return n;
					}
				case T.True:
				case T.False:
					{
						var n = new BooleanLiteral { Value = L.Kind == T.True };
						L.Next();
						return Finish(n, start);
					}
				case T.Null:
					L.Next();
					return Finish(new NullLiteral(), start);
				case T.This:
					L.Next();
					MarkOwner(UseThis);
					return Finish(NewThis(), start);
				case T.Super:
					{
						L.Next();

						if (L.Kind == T.LParen ? !m_AllowSuperCall : (L.Kind != T.Dot && L.Kind != T.LBracket) || !m_AllowSuperProperty)
							FailAt("'super' keyword unexpected here", start);

						MarkOwner(UseSuper | UseThis);
						return Finish(new Super(), start);
					}
				case T.LParen:
					return ParseParenthesized();
				case T.LBracket:
					return ParseArrayLiteral();
				case T.LBrace:
					return ParseObjectLiteral();
				case T.Function:
					return ParseFunction(NodeKind.FunctionExpression, start, false, false);
				case T.Class:
				case T.At:
					return ParseClass(NodeKind.ClassExpression, false);
				case T.New:
					return ParseNew();
				case T.Import:
					{
						L.Next();

						if (Eat(T.Dot))
						{
							if (!IsName(n_meta) || !m_Module)
								Fail("Cannot use 'import.meta' outside a module");

							L.Next();
							m_LastWholeAt = start; // a module gives it to its own functions
							return Finish(new MetaProperty { Meta = n_import, Property = n_meta }, start);
						}

						var n = new ImportExpression();
						Expect(T.LParen);
						int at = L.Start;
						n.Source = ParseMaybeAssign(false);

						if (Eat(T.Comma) && L.Kind != T.RParen)
						{
							n.Options = ParseMaybeAssign(false);
							Eat(T.Comma);
						}

						CheckCover(at);
						Expect(T.RParen);
						return Finish(n, start);
					}
				case T.PrivateName:
					{
						// #x in o
						Expression name = ParsePrivateName();

						if (L.Kind != T.In)
							FailAt("Unexpected private name", start);

						return name;
					}
			}

			Unexpected();
			return Bad();
		}

		TemplateLiteral ParseTemplate(bool tagged)
		{
			int start = L.Start;
			var cooked = new string[2];
			var raw = new string[2];
			int count = 0;
			int mark = m_Sp;

			for (; ; )
			{
				if (L.Kind != T.Template)
				{
					Unexpected();
					break;
				}

				if (L.Value == null && !tagged)
					Fail("Invalid escape sequence in template");

				if (count == cooked.Length)
				{
					Array.Resize(ref cooked, count * 2);
					Array.Resize(ref raw, count * 2);
				}

				cooked[count] = L.Value;
				raw[count++] = L.Raw;
				bool tail = L.Tail;
				L.Next();

				if (tail)
					break;

				Push(ParseExpression());
				L.RescanTemplate();
			}

			if (count != cooked.Length)
			{
				Array.Resize(ref cooked, count);
				Array.Resize(ref raw, count);
			}

			return Finish(new TemplateLiteral { Cooked = cooked, Raw = raw, Expressions = TakeExpressions(mark) }, start);
		}

		Expression ParseArrayLiteral()
		{
			int start = L.Start;
			L.Next();
			int mark = m_Sp, commaAfterSpread = -1;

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
					Push(Finish(new SpreadElement(NodeKind.SpreadElement) { Argument = ParseMaybeAssign(false) }, at));

					if (L.Kind == T.Comma && commaAfterSpread < 0)
						commaAfterSpread = L.Start;
				}
				else
				{
					Push(ParseMaybeAssign(false));
				}

				if (L.Kind != T.RBracket)
					Expect(T.Comma);
			}

			var n = new ArrayExpression { Elements = TakeExpressions(mark), CommaAfterSpread = commaAfterSpread };
			Expect(T.RBracket);
			return Finish(n, start);
		}

		static bool EndsKey(T next)
		{
			return next == T.LParen || next == T.Colon || next == T.Comma || next == T.RBrace || next == T.Assign || next == T.EOF || next == T.Less;
		}

		Expression ParseObjectLiteral()
		{
			int start = L.Start;
			L.Next();
			int mark = m_Sp, commaAfterSpread = -1;
			bool hasProto = false;

			while (L.Kind != T.RBrace && L.Kind != T.EOF)
			{
				int at = L.Start;

				if (Eat(T.Ellipsis))
				{
					Push(Finish(new SpreadElement(NodeKind.SpreadElement) { Argument = ParseMaybeAssign(false) }, at));

					if (L.Kind == T.Comma && commaAfterSpread < 0)
						commaAfterSpread = L.Start;
				}
				else
				{
					Property p = NewProperty();
					bool isAsync = false, generator = false;

					if (IsName(n_async) && !EndsKey(PeekSameLine()))
					{
						L.Next();
						isAsync = true;
					}

					if (Eat(T.Star))
						generator = true;

					if (!isAsync && !generator && (IsName(n_get) || IsName(n_set)) && !EndsKey(Peek()))
					{
						p.PropertyKind = IsName(n_get) ? PropertyKind.Get : PropertyKind.Set;
						L.Next();
					}

					bool wasName = L.Kind == T.Name;
					bool escaped = L.Escaped;
					p.Key = ParsePropertyName(out p.Computed);

					if (L.Kind == T.LParen || (m_TS && L.Kind == T.Less))
					{
						FunctionNode f = ParseMethod(L.Start, isAsync, generator, false, false);
						p.Value = f;
						p.Method = p.PropertyKind == PropertyKind.Init;

						if (f == null)
						{
							Unexpected();
						}
						else
						{
							f.FunctionKind = p.PropertyKind == PropertyKind.Get ? FunctionKind.Getter : p.PropertyKind == PropertyKind.Set ? FunctionKind.Setter : FunctionKind.Method;

							if (p.PropertyKind == PropertyKind.Get && f.Params != null && f.Params.Length != 0)
								FailAt("Getter must not have any formal parameters", f.Start);

							if (p.PropertyKind == PropertyKind.Set && f.Params != null && (f.Params.Length != 1 || f.Params[0].Kind == NodeKind.RestElement))
								FailAt("Setter must have exactly one formal parameter", f.Start);
						}
					}
					else if (isAsync || generator || p.PropertyKind != PropertyKind.Init)
					{
						Unexpected();
					}
					else if (Eat(T.Colon))
					{
						p.Value = ParseMaybeAssign(false);

						if (!p.Computed && (p.Key.Kind == NodeKind.Identifier ? ((Identifier)p.Key).Name == "__proto__" : p.Key.Kind == NodeKind.StringLiteral && ((StringLiteral)p.Key).Value == "__proto__"))
						{
							if (hasProto)
								PushCover(at, true);

							hasProto = true;
						}
					}
					else
					{
						// {a}, and {a = 1}, which is right only if the whole turns out to be a pattern
						var key = p.Key as Identifier;

						if (key == null || !wasName || p.Computed)
						{
							Unexpected();
							break;
						}

						Identifier id = NewIdentifier(key.Name);
						id.Start = key.Start;
						id.End = key.End;
						bool nowEscaped = L.Escaped;
						L.Escaped = escaped;
						CheckBindingName(id.Name, id.Start);
						L.Escaped = nowEscaped;
						AddRef(id);
						NoteArguments(id.Name, id.Start);
						p.Shorthand = true;
						p.Value = id;

						if (L.Kind == T.Assign)
						{
							int cover = L.Start;
							L.Next();
							int valueAt = L.Start;
							var withDefault = new AssignmentPattern { Left = id, Right = ParseMaybeAssign(false) };
							CheckCover(valueAt);
							p.Value = Finish(withDefault, at);

							PushCover(cover, false);
						}
					}

					Push(Finish(p, at));
				}

				if (L.Kind != T.RBrace)
					Expect(T.Comma);
			}

			var n = new ObjectExpression { Properties = Take<Node>(mark), CommaAfterSpread = commaAfterSpread };
			Expect(T.RBrace);
			return Finish(n, start);
		}

		// typedAt: the first ? or : after an item, which only a parameter can have.
		// The items between ( and ), which may be the parameters of an arrow function: a rest and a comma at the end are let through.
		// isCall: they can also be the arguments of a function with the name async, where anything may follow ...a.
		Expression[] ParseParenItems(out bool trailingComma, out bool rest, out int typedAt, bool isCall = false)
		{
			int mark = m_Sp;
			trailingComma = rest = false;
			typedAt = -1;

			while (L.Kind != T.RParen && L.Kind != T.EOF)
			{
				int at = L.Start;

				if (Eat(T.Ellipsis))
				{
					Expression target = ParseMaybeAssign(false);

					if (m_TS && L.Kind == T.Colon)
					{
						if (typedAt < 0)
							typedAt = L.Start;

						SkipTypeAnnotation();
					}

					Push(Finish(new SpreadElement(NodeKind.RestElement) { Argument = target }, at));
					rest = true;

					if (!isCall || !Eat(T.Comma))
						break;

					trailingComma = L.Kind == T.RParen;
					continue;
				}

				Expression item = ParseMaybeAssign(false);

				if (m_TS)
				{
					bool typed = L.Kind == T.Question || L.Kind == T.Colon;

					if (typed && typedAt < 0)
						typedAt = L.Start;

					Eat(T.Question);

					if (L.Kind == T.Colon)
						SkipTypeAnnotation();

					if (typed && L.Kind == T.Assign)
					{
						// (a: number = 1) =>
						var withDefault = new AssignmentExpression { Operator = Operator.Assign, Left = ToAssignable(item, false) };
						L.Next();
						int valueAt = L.Start;
						withDefault.Right = ParseMaybeAssign(false);
						CheckCover(valueAt);
						item = Finish(withDefault, at);
					}
				}

				Push(item);

				if (L.Kind != T.Comma)
					break;

				L.Next();
				trailingComma = L.Kind == T.RParen;
			}

			return TakeExpressions(mark);
		}

		void FailTyped(int at)
		{
			if (Failed)
				return;

			if (m_TriedError != null && L.Start == m_TriedAt)
				Fail(m_TriedError); // the result type after the parameters
			else
				FailAt("Unexpected token '" + L.CharAt(at) + "'", at);
		}

		Expression ParseParenthesized()
		{
			int start = L.Start;
			bool canBeArrow = m_ArrowAt == start;
			int refMark = m_RefCount, scopeMark = m_ScopeCount;
			L.Next();
			m_CalledAt = L.Start;
			m_ParenDepthForOptional++;
			Expression[] items = ParseParenItems(out bool trailingComma, out bool rest, out int typedAt);
			m_ParenDepthForOptional--;
			int innerEnd = L.LastEnd;
			Expect(T.RParen);

			if (canBeArrow)
			{
				if (m_TS && L.Kind == T.Colon)
					TrySkipArrowReturnType();

				if (L.Kind == T.Arrow && !L.NewlineBefore)
					return ParseArrow(start, items, false, refMark, scopeMark);
			}

			if (typedAt >= 0)
			{
				FailTyped(typedAt);
				return Bad();
			}

			if (items.Length == 0 || trailingComma || rest)
			{
				if (!Failed)
					FailAt(rest ? "Unexpected token '...'" : "Unexpected token ')'", L.LastEnd - 1);

				return Bad();
			}

			CheckCover(start);
			Expression e = items[0];

			if (items.Length > 1)
			{
				e = new SequenceExpression { Expressions = items };
				e.Start = items[0].Start;
				e.End = innerEnd;
			}

			e.Parenthesized = true;
			return e;
		}

		// The token is =>. The items were read as expressions in the scope around; they and what they hold move into the function's.
		Expression ParseArrow(int start, Expression[] items, bool isAsync, int refMark, int scopeMark)
		{
			var f = new FunctionNode(NodeKind.ArrowFunctionExpression) { Async = isAsync, FunctionKind = FunctionKind.Arrow };
			Scope around = m_Scope;
			m_LastArrowAt = start;

			if (m_LastYieldAt >= start)
				FailAt("Yield expression not allowed in formal parameter", m_LastYieldAt);

			if (m_LastAwaitAt >= start)
				FailAt("Illegal await-expression in formal parameters of async function", m_LastAwaitAt);

			if (isAsync && m_LastAwaitNameAt >= start)
				FailAt("Unexpected reserved word 'await'", m_LastAwaitNameAt);

			Outer outer = EnterFunction(isAsync, false, true);
			int scopesBefore = m_ScopeCount;
			Scope scope = OpenScope(ScopeKind.Arrow);

			if (m_LastEvalAt >= start)
			{
				scope.HasEval = true;
				scope.DeclaresByEval = !m_Strict;
			}

			// this and super() among the parameters were read as those of the function around.
			if (m_LastMarkAt >= start)
				MarkOwner(UseThis | UseNewTarget | (m_AllowSuperProperty ? UseSuper : 0));

			for (int i = scopeMark; i < scopesBefore; i++)
			{
				Scope s = m_Scopes[i];

				if (s.Parent == around)
					s.Parent = scope;

				if (s.Function == around.Function && s.Function != s)
					s.Function = scope;
			}

			for (int i = refMark; i < m_RefCount; i++)
			{
				if (m_RefScopes[i] == around)
					m_RefScopes[i] = scope;
			}

			var parameters = new Node[items.Length];
			bool simple = true;
			PopCover(start);

			for (int i = 0; i < items.Length; i++)
			{
				Expression item = items[i];

				if (item.Kind == NodeKind.RestElement)
				{
					var restElement = (SpreadElement)item;
					restElement.Argument = ToAssignable(restElement.Argument, true);

					if (i < items.Length - 1)
						FailAt("Rest parameter must be last formal parameter", item.Start);

					if (restElement.Argument.Kind == NodeKind.AssignmentPattern)
						FailAt("Rest parameter may not have a default initializer", item.Start);

					DeclareParameters(restElement.Argument);
					parameters[i] = item;
					simple = false;
				}
				else
				{
					parameters[i] = ToAssignable(item, true);
					DeclareParameters(parameters[i]);
					simple = simple && parameters[i].Kind == NodeKind.Identifier;
				}
			}

			f.Params = parameters;
			f.SimpleParameters = simple;
			L.Next(); // =>

			if (L.Kind == T.LBrace)
			{
				f.Body = ParseFunctionBody(f);
			}
			else
			{
				int at = L.Start;

				if (!simple)
					m_Scope.BodyStart = at;

				f.Body = ParseMaybeAssign(m_NoIn);
				CheckCover(at);
				f.ContainsAwait = m_ContainsAwait;
			}

			f.Scope = CloseScope();
			LeaveFunction(outer);
			m_LastArrowAt = start; // after those in its body
			Finish(f, start);

			CheckEval(f.Scope, start); // also those among its parameters

			// super, new.target and a field's `this` come from the compiler of the function around.
			if (!f.Scope.UsesSuper && !f.Scope.UsesNewTarget && !outer.InClassField && !outer.InStaticBlock)
				MakeLate(f, start, refMark, scopeMark, outer.Mark);

			return f;
		}

		void DeclareParameters(Node pattern)
		{
			if (pattern == null)
				return;

			switch (pattern.Kind)
			{
				case NodeKind.Identifier:
					{
						var id = (Identifier)pattern;

						if (m_Scope.FindHere(id.Name) != null)
							FailAt("Duplicate parameter name not allowed in this context", id.Start);

						if ((object)id.Name == n_await && (m_Async || m_Module) || (object)id.Name == n_yield && m_Strict)
							FailAt("Unexpected reserved word '" + id.Name + "'", id.Start);

						Declare(id, VariableKind.Parameter);
						break;
					}
				case NodeKind.ObjectPattern:
					foreach (Node p in ((ObjectPattern)pattern).Properties)
						DeclareParameters(p.Kind == NodeKind.Property ? ((Property)p).Value : ((SpreadElement)p).Argument);

					break;
				case NodeKind.ArrayPattern:
					foreach (Node e in ((ArrayPattern)pattern).Elements)
						DeclareParameters(e);

					break;
				case NodeKind.AssignmentPattern:
					DeclareParameters(((AssignmentPattern)pattern).Left);
					break;
				case NodeKind.RestElement:
					DeclareParameters(((SpreadElement)pattern).Argument);
					break;
			}
		}

		// ---- from an expression to a target ------------------------------------------------------------------------

		// f() = 1 is an error when it runs, not when it is read, in code that is not strict: old pages rely on it
		bool CallAsTarget(Expression e) { return !m_Strict && e.Kind == NodeKind.CallExpression; }

		// [].shift.call(arguments) takes the first parameter away.
		static bool Changes(Expression method)
		{
			string name = (method as MemberExpression)?.Name ?? (method as Identifier)?.Name;
			return name == "shift" || name == "unshift" || name == "push" || name == "pop" || name == "splice" || name == "sort" || name == "reverse" || name == "fill" || name == "copyWithin";
		}

		bool IsArguments(Node n) { return n is Identifier id && (object)id.Name == n_arguments && !id.Parenthesized; }

		void ArgumentsGoOut(int times)
		{
			Scope f = m_Scope.Function;

			while (f.Kind == ScopeKind.Arrow && f.Parent != null)
				f = f.Parent.Function;

			f.ArgumentsGoOut += times;
		}

		Expression CheckSimpleTarget(Expression e)
		{
			if (e is MemberExpression m && IsArguments(m.Object))
				ArgumentsGoOut(1);

			if (e.Kind == NodeKind.Identifier)
			{
				var id = (Identifier)e;

				if (m_Strict && ((object)id.Name == n_eval || (object)id.Name == n_arguments))
					FailAt("Unexpected eval or arguments in strict mode", e.Start);

				id.Written = true;
			}
			else if (e.Kind != NodeKind.MemberExpression)
			{
				FailAt("Invalid left-hand side in assignment", e.Start);
			}

			return e;
		}

		// binding: the names are declared by the pattern (parameters of an arrow function), so only names and patterns are right.
		Node ToAssignable(Node n, bool binding)
		{
			switch (n.Kind)
			{
				case NodeKind.Identifier:
					{
						var id = (Identifier)n;

						if (m_Strict && ((object)id.Name == n_eval || (object)id.Name == n_arguments))
							FailAt("Unexpected eval or arguments in strict mode", n.Start);

						if (binding && id.Parenthesized)
							FailAt("Invalid destructuring assignment target", n.Start);

						if (!binding)
							id.Written = true;

						return n;
					}
				case NodeKind.MemberExpression:
					if (binding)
						FailAt("Invalid destructuring assignment target", n.Start);

					if (IsArguments(((MemberExpression)n).Object))
						ArgumentsGoOut(1);

					return n;
				case NodeKind.ObjectExpression:
					{
						var o = (ObjectExpression)n;

						if (o.Parenthesized)
							FailAt("Invalid destructuring assignment target", n.Start);

						if (o.CommaAfterSpread >= 0)
							FailAt("Rest element must be last element", o.CommaAfterSpread);

						PopCover(n.Start);

						for (int i = 0; i < o.Properties.Length; i++)
						{
							Node p = o.Properties[i];

							if (p.Kind == NodeKind.SpreadElement)
							{
								var rest = new SpreadElement(NodeKind.RestElement) { Start = p.Start, End = p.End };
								rest.Argument = ToAssignable(((SpreadElement)p).Argument, binding);

								if (i != o.Properties.Length - 1)
									FailAt("Rest element must be last element", p.Start);

								if (rest.Argument.Kind != NodeKind.Identifier && rest.Argument.Kind != NodeKind.MemberExpression)
									FailAt("`...` must be followed by an assignable reference in assignment contexts", p.Start);

								o.Properties[i] = rest;
							}
							else
							{
								var property = (Property)p;

								if (property.PropertyKind != PropertyKind.Init || property.Method)
									FailAt("Invalid destructuring assignment target", p.Start);
								else
									property.Value = ToAssignable(property.Value, binding);
							}
						}

						return new ObjectPattern { Properties = o.Properties, Start = n.Start, End = n.End };
					}
				case NodeKind.ArrayExpression:
					{
						var a = (ArrayExpression)n;

						if (a.Parenthesized)
							FailAt("Invalid destructuring assignment target", n.Start);

						if (a.CommaAfterSpread >= 0)
							FailAt("Rest element must be last element", a.CommaAfterSpread);

						PopCover(n.Start);

						for (int i = 0; i < a.Elements.Length; i++)
						{
							Expression e = a.Elements[i];

							if (e == null)
								continue;

							if (e.Kind == NodeKind.SpreadElement)
							{
								var rest = new SpreadElement(NodeKind.RestElement) { Start = e.Start, End = e.End };
								rest.Argument = ToAssignable(((SpreadElement)e).Argument, binding);

								if (i != a.Elements.Length - 1)
									FailAt("Rest element must be last element", e.Start);

								if (rest.Argument.Kind == NodeKind.AssignmentPattern)
									FailAt("Rest elements cannot have a default value", e.Start);

								a.Elements[i] = rest;
							}
							else
							{
								a.Elements[i] = (Expression)ToAssignable(e, binding);
							}
						}

						return new ArrayPattern { Elements = a.Elements, Start = n.Start, End = n.End };
					}
				case NodeKind.AssignmentExpression:
					{
						var a = (AssignmentExpression)n;

						if (a.Operator != Operator.Assign || a.Parenthesized)
						{
							FailAt("Invalid destructuring assignment target", n.Start);
							return n;
						}

						return new AssignmentPattern { Left = ToAssignable(a.Left, binding), Right = a.Right, Start = n.Start, End = n.End };
					}
				case NodeKind.AssignmentPattern:
					{
						var a = (AssignmentPattern)n;
						a.Left = ToAssignable(a.Left, binding);
						return n;
					}
				case NodeKind.ObjectPattern:
					{
						var o = (ObjectPattern)n;

						if (binding)
						{
							foreach (Node p in o.Properties)
							{
								if (p.Kind == NodeKind.Property)
									((Property)p).Value = ToAssignable(((Property)p).Value, true);
								else
									ToAssignable(((SpreadElement)p).Argument, true);
							}
						}

						return n;
					}
				case NodeKind.ArrayPattern:
					{
						if (binding)
						{
							foreach (Node e in ((ArrayPattern)n).Elements)
							{
								if (e != null)
									ToAssignable(e, true);
							}
						}

						return n;
					}
				case NodeKind.RestElement:
					ToAssignable(((SpreadElement)n).Argument, binding);
					return n;
			}

			FailAt(binding ? "Invalid destructuring assignment target" : "Invalid left-hand side in assignment", n.Start);
			return n;
		}
	}
}
