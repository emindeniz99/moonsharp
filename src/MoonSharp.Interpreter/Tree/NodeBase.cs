using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.Tree
{
	abstract class NodeBase
	{
		public Script Script { get; private set; }
		protected ScriptLoadingContext LoadingContext { get; private set; }

		public NodeBase(ScriptLoadingContext lcontext)
		{
			Script = lcontext.Script;
		}


		public abstract void Compile(ByteCode bc);


		protected static Token UnexpectedTokenType(Token t)
		{
			throw new SyntaxErrorException(t, "unexpected symbol near {0}", Near(t))
			{
				IsPrematureStreamTermination = (t.Type == TokenType.Eof)
			};
		}

		/// <summary>
		/// The token as Lua's messages name it: in quotes, or &lt;eof&gt; at the end of the chunk.
		/// </summary>
		protected static string Near(Token t)
		{
			return t.Type == TokenType.Eof ? "<eof>" : "'" + t.Text + "'";
		}

		// What Lua's parser says is expected ("'then' expected near '='"), for the tokens that have one spelling.
		private static string Expected(TokenType type)
		{
			switch (type)
			{
				case TokenType.Name: return "<name>";
				case TokenType.Then: return "'then'";
				case TokenType.Do: return "'do'";
				case TokenType.End: return "'end'";
				case TokenType.In: return "'in'";
				case TokenType.Until: return "'until'";
				case TokenType.Comma: return "','";
				case TokenType.Op_Assignment: return "'='";
				case TokenType.DoubleColon: return "'::'";
				case TokenType.Brk_Open_Round: return "'('";
				case TokenType.Brk_Close_Round: return "')'";
				case TokenType.Brk_Close_Curly: return "'}'";
				case TokenType.Brk_Close_Square: return "']'";
				case TokenType.Eof: return "<eof>";
				default: return null;
			}
		}

		private static Token Missing(Token t, TokenType wanted)
		{
			string expected = Expected(wanted);

			if (expected == null)
				return UnexpectedTokenType(t);

			throw new SyntaxErrorException(t, "{0} expected near {1}", expected, Near(t))
			{
				IsPrematureStreamTermination = (t.Type == TokenType.Eof)
			};
		}

		protected static Token CheckTokenType(ScriptLoadingContext lcontext, TokenType tokenType)
		{
			Token t = lcontext.Lexer.Current;
			if (t.Type != tokenType)
				return Missing(t, tokenType);

			lcontext.Lexer.Next();

			return t;
		}



		protected static Token CheckTokenType(ScriptLoadingContext lcontext, TokenType tokenType1, TokenType tokenType2)
		{
			Token t = lcontext.Lexer.Current;
			if (t.Type != tokenType1 && t.Type != tokenType2)
				return UnexpectedTokenType(t);

			lcontext.Lexer.Next();

			return t;
		}
		protected static Token CheckTokenType(ScriptLoadingContext lcontext, TokenType tokenType1, TokenType tokenType2, TokenType tokenType3)
		{
			Token t = lcontext.Lexer.Current;
			if (t.Type != tokenType1 && t.Type != tokenType2 && t.Type != tokenType3)
				return UnexpectedTokenType(t);

			lcontext.Lexer.Next();

			return t;
		}

		protected static void CheckTokenTypeNotNext(ScriptLoadingContext lcontext, TokenType tokenType)
		{
			Token t = lcontext.Lexer.Current;
			if (t.Type != tokenType)
				Missing(t, tokenType);
		}

		/// <summary>
		/// The 'end' or 'until' of a block. As check_match in lparser.c, the message names the keyword that
		/// opened the block when it is on another line: "'end' expected (to close 'if' at line 1) near &lt;eof&gt;".
		/// </summary>
		protected static Token CheckBlockEnd(ScriptLoadingContext lcontext, TokenType closer, string opener, int line)
		{
			Token t = lcontext.Lexer.Current;

			if (t.Type != closer)
			{
				throw new SyntaxErrorException(t,
					line == t.FromLine ? "{0} expected near {3}" : "{0} expected (to close '{1}' at line {2}) near {3}",
					Expected(closer), opener, line, Near(t))
				{
					IsPrematureStreamTermination = (t.Type == TokenType.Eof)
				};
			}

			lcontext.Lexer.Next();
			return t;
		}

		protected static Token CheckMatch(ScriptLoadingContext lcontext, Token originalToken, TokenType expectedTokenType, string expectedTokenText)
		{
			Token t = lcontext.Lexer.Current;
			if (t.Type != expectedTokenType)
			{
				// As check_match in lparser.c: the opening token is named when it is on another line.
				throw new SyntaxErrorException(lcontext.Lexer.Current,
					originalToken.FromLine == t.FromLine ? "'{0}' expected near {3}" : "'{0}' expected (to close '{1}' at line {2}) near {3}",
					expectedTokenText, originalToken.Text, originalToken.FromLine, Near(t))
										{
											IsPrematureStreamTermination = (t.Type == TokenType.Eof)
										};
			}

			lcontext.Lexer.Next();

			return t;
		}
	}
}
