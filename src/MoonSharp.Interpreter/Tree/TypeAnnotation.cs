using MoonSharp.Interpreter.Execution;

namespace MoonSharp.Interpreter.Tree
{
	/// <summary>
	/// Reads past Luau's types (LuauFeatures.TypeAnnotations). They must be well formed and are ignored otherwise.
	/// Each method does nothing when the feature is off.
	/// </summary>
	abstract class TypeAnnotation : NodeBase // for its checks of tokens; there are no instances
	{
		private TypeAnnotation()
			: base(null)
		{ }

		// In a Lua 5.5 script '|' and '&' are that version's operators; in a type they are Luau's.
		private static bool Is(ScriptLoadingContext lcontext, TokenType type)
		{
			TokenType current = lcontext.Lexer.Current.Type;
			return current == type || (current == TokenType.Op_BOr && type == TokenType.Lambda) || (current == TokenType.Op_BAnd && type == TokenType.Op_Ampersand);
		}

		private static bool Skip(ScriptLoadingContext lcontext, TokenType type)
		{
			if (!Is(lcontext, type))
				return false;

			lcontext.Lexer.Next();
			return true;
		}

		private static bool IsEnabled(ScriptLoadingContext lcontext)
		{
			return lcontext.Lexer.Has(LuauFeatures.TypeAnnotations);
		}

		/// <summary>
		/// ': type' after a variable, or with <paramref name="pack"/> after '...' and the parameters of a function,
		/// where it can stand for several values.
		/// </summary>
		internal static void SkipAnnotation(ScriptLoadingContext lcontext, bool pack = false)
		{
			if (!Is(lcontext, TokenType.Colon) || !IsEnabled(lcontext))
				return;

			lcontext.Lexer.Next();

			if (pack)
				SkipPackOrType(lcontext);
			else
				SkipType(lcontext);
		}

		/// <summary>
		/// ':: type' after a value; false if there is none. '::name::' is a label, as in Lua.
		/// </summary>
		internal static bool SkipAssertion(ScriptLoadingContext lcontext)
		{
			if (!IsEnabled(lcontext) || lcontext.Lexer.LookAhead(true).Type == TokenType.DoubleColon)
				return false;

			lcontext.Lexer.Next();
			SkipType(lcontext);
			return true;
		}

		/// <summary>
		/// 'type Name = type' and 'export type Name = type'; false if the statement is not one. 'type' and 'export'
		/// are names everywhere else.
		/// </summary>
		internal static bool SkipAlias(ScriptLoadingContext lcontext)
		{
			if (!IsEnabled(lcontext))
				return false;

			string text = lcontext.Lexer.Current.Text;

			if (text != "type" && text != "export")
				return false;

			Token next = lcontext.Lexer.LookAhead();

			if (next.Type != TokenType.Name || (text == "export" && next.Text != "type"))
				return false;

			if (text == "export")
				lcontext.Lexer.Next();

			lcontext.Lexer.Next();
			CheckTokenType(lcontext, TokenType.Name);
			SkipGenerics(lcontext, true);
			CheckTokenType(lcontext, TokenType.Op_Assignment);
			SkipType(lcontext);
			return true;
		}

		/// <summary>
		/// The generic parameters of a function or an alias, '&lt;T, U...&gt;'. Only those of an alias have defaults.
		/// </summary>
		internal static void SkipGenerics(ScriptLoadingContext lcontext, bool defaults)
		{
			if (!Is(lcontext, TokenType.Op_LessThan) || !IsEnabled(lcontext))
				return;

			do
			{
				lcontext.Lexer.Next(); // '<' or ','
				CheckTokenType(lcontext, TokenType.Name);
				Skip(lcontext, TokenType.VarArgs);

				if (defaults && Skip(lcontext, TokenType.Op_Assignment))
					SkipPackOrType(lcontext);
			}
			while (Is(lcontext, TokenType.Comma));

			CheckTokenType(lcontext, TokenType.Op_GreaterThan);
		}

		// '...type', 'Name...', '(type, type)' or a type.
		private static void SkipPackOrType(ScriptLoadingContext lcontext)
		{
			if (!SkipVariadic(lcontext))
				SkipType(lcontext, true);
		}

		private static bool SkipVariadic(ScriptLoadingContext lcontext)
		{
			if (Skip(lcontext, TokenType.VarArgs))
			{
				SkipType(lcontext);
				return true;
			}

			if (!Is(lcontext, TokenType.Name) || lcontext.Lexer.LookAhead().Type != TokenType.VarArgs)
				return false;

			lcontext.Lexer.Next();
			lcontext.Lexer.Next();
			return true;
		}

		private static void SkipType(ScriptLoadingContext lcontext, bool packAllowed = false)
		{
			// Every nested type passes here.
			lcontext.EnterSyntaxLevel();

			// A union can start with its operator, for one type a line.
			if (!Skip(lcontext, TokenType.Lambda))
				Skip(lcontext, TokenType.Op_Ampersand);

			if (!SkipSimpleType(lcontext, packAllowed))
			{
				bool union = false;
				bool intersection = false;

				while (Is(lcontext, TokenType.Op_Question) || Is(lcontext, TokenType.Lambda) || Is(lcontext, TokenType.Op_Ampersand))
				{
					Token op = lcontext.Lexer.Current;
					lcontext.Lexer.Next();

					if (op.Type != TokenType.Op_Question)
						SkipSimpleType(lcontext, false);

					bool and = op.Type == TokenType.Op_Ampersand || op.Type == TokenType.Op_BAnd;
					union |= !and;
					intersection |= and;

					if (union && intersection)
						throw new SyntaxErrorException(op, "a type with '|' or '?' and '&' needs parentheses near '{0}'", op.Text);
				}
			}

			lcontext.LeaveSyntaxLevel();
		}

		// A type without '|', '&' and '?'. True for a list of types in parentheses, which is not one type.
		private static bool SkipSimpleType(ScriptLoadingContext lcontext, bool packAllowed)
		{
			Token t = lcontext.Lexer.Current;

			switch (t.Type)
			{
				case TokenType.Nil:
				case TokenType.True:
				case TokenType.False:
				case TokenType.String:
				case TokenType.String_Long:
					lcontext.Lexer.Next();
					return false;
				case TokenType.Op_LessThan:
					SkipGenerics(lcontext, false);
					SkipParentheses(lcontext, CheckTokenType(lcontext, TokenType.Brk_Open_Round), false, true);
					return false;
				case TokenType.Brk_Open_Round:
					lcontext.Lexer.Next();
					return SkipParentheses(lcontext, t, packAllowed, false);
				case TokenType.Brk_Open_Curly:
					lcontext.Lexer.Next();
					SkipTable(lcontext, t);
					return false;
				case TokenType.Name:
					lcontext.Lexer.Next();
					SkipNamedType(lcontext, t);
					return false;
				default:
					throw new SyntaxErrorException(t, "type expected near '{0}'", t.Text) { IsPrematureStreamTermination = (t.Type == TokenType.Eof) };
			}
		}

		// Name, module.Name, Name<types> or typeof(expression).
		private static void SkipNamedType(ScriptLoadingContext lcontext, Token name)
		{
			Token open = lcontext.Lexer.Current;

			if (name.Text == "typeof" && Skip(lcontext, TokenType.Brk_Open_Round))
			{
				// The expression never runs, so its functions have no lines to stop at.
				int refs = lcontext.Source.Refs.Count;
				int calls = lcontext.CallCount;
				Expression.Expr(lcontext);
				lcontext.Source.Refs.RemoveRange(refs, lcontext.Source.Refs.Count - refs);
				lcontext.CallCount = calls;
				CheckMatch(lcontext, open, TokenType.Brk_Close_Round, ")");
				return;
			}

			if (Skip(lcontext, TokenType.Dot))
				CheckTokenType(lcontext, TokenType.Name);

			// In a Lua 5.5 script '<const>' and '<close>' after a type are the attribute of the variable, so no
			// type can have an argument of that name alone.
			if (lcontext.Script.Lua55 && Is(lcontext, TokenType.Op_LessThan))
			{
				Token argument = lcontext.Lexer.PeekNext();

				if (argument.Type == TokenType.Name && (argument.Text == "const" || argument.Text == "close"))
					return;
			}

			if (Skip(lcontext, TokenType.Op_LessThan))
			{
				if (!Is(lcontext, TokenType.Op_GreaterThan))
				{
					do
						SkipPackOrType(lcontext);
					while (Skip(lcontext, TokenType.Comma));
				}

				CheckTokenType(lcontext, TokenType.Op_GreaterThan);
			}
		}

		// After a '(': the parameters of a function type, which can have names, and its results; a list of types, or
		// one type.
		private static bool SkipParentheses(ScriptLoadingContext lcontext, Token open, bool packAllowed, bool isFunction)
		{
			int types = 0;
			bool isList = false;

			if (!Is(lcontext, TokenType.Brk_Close_Round))
			{
				do
				{
					if (Is(lcontext, TokenType.Name) && lcontext.Lexer.LookAhead().Type == TokenType.Colon)
					{
						lcontext.Lexer.Next();
						lcontext.Lexer.Next();
						isFunction = true;
					}

					types++;

					if (SkipVariadic(lcontext))
						isList = true;
					else
						SkipType(lcontext);
				}
				while (Skip(lcontext, TokenType.Comma));
			}

			CheckMatch(lcontext, open, TokenType.Brk_Close_Round, ")");

			if (Skip(lcontext, TokenType.Op_Arrow))
			{
				SkipPackOrType(lcontext);
				return false;
			}

			isList |= types != 1;

			if (isFunction || (isList && !packAllowed))
			{
				Token t = lcontext.Lexer.Current;
				throw new SyntaxErrorException(t, "'->' expected near '{0}'", t.Text) { IsPrematureStreamTermination = (t.Type == TokenType.Eof) };
			}

			return isList;
		}

		// After a '{': an array type, or fields 'name: type' and '[type]: type', which can be 'read' or 'write'.
		private static void SkipTable(ScriptLoadingContext lcontext, Token open)
		{
			bool isFirst = true;

			while (!Is(lcontext, TokenType.Brk_Close_Curly))
			{
				Token t = lcontext.Lexer.Current;
				TokenType next = t.Type == TokenType.Name ? lcontext.Lexer.LookAhead().Type : TokenType.Invalid;

				if ((t.Text == "read" || t.Text == "write") && (next == TokenType.Name || next == TokenType.Brk_Open_Square))
				{
					lcontext.Lexer.Next();
					t = lcontext.Lexer.Current;
					next = TokenType.Colon;
				}

				if (t.Type == TokenType.Brk_Open_Square)
				{
					lcontext.Lexer.Next();
					SkipType(lcontext);
					CheckMatch(lcontext, t, TokenType.Brk_Close_Square, "]");
				}
				else if (isFirst && next != TokenType.Colon)
				{
					SkipType(lcontext);
					break;
				}
				else
				{
					CheckTokenType(lcontext, TokenType.Name);
				}

				CheckTokenType(lcontext, TokenType.Colon);
				SkipType(lcontext);
				isFirst = false;

				if (!Skip(lcontext, TokenType.Comma) && !Skip(lcontext, TokenType.SemiColon))
					break;
			}

			CheckMatch(lcontext, open, TokenType.Brk_Close_Curly, "}");
		}
	}
}
