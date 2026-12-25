using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Tree.Expressions;
using MoonSharp.Interpreter.Tree.Statements;

namespace MoonSharp.Interpreter.Tree
{
	abstract class Statement : NodeBase
	{
		// Where the statement stands, for a debugger, an error and a traceback; null for one without code.
		internal virtual SourceRef Place { get { return null; } }

		internal static Statement CreateStatement(ScriptLoadingContext lcontext, out bool forceLast)
		{
			Token tkn = lcontext.Lexer.Current;

			forceLast = false;

			switch (tkn.Type)
			{
				case TokenType.DoubleColon:
					return new LabelStatement(lcontext);
				case TokenType.Goto:
					return new GotoStatement(lcontext);
				case TokenType.SemiColon:
					lcontext.Lexer.Next();
					return new EmptyStatement();
				case TokenType.If:
					return new IfStatement(lcontext);
				case TokenType.While:
					return new WhileStatement(lcontext);
				case TokenType.Do:
					return new ScopeBlockStatement(lcontext);
				case TokenType.For:
					return DispatchForLoopStatement(lcontext);
				case TokenType.Repeat:
					return new RepeatStatement(lcontext);
				case TokenType.Function:
					return new FunctionDefinitionStatement(lcontext, false, default(Token));
				case TokenType.Local:
					Token localToken = lcontext.Lexer.Current;
					lcontext.Lexer.Next();
					if (lcontext.Lexer.Current.Type == TokenType.Function)
						return new FunctionDefinitionStatement(lcontext, true, localToken);
					else
						return new AssignmentStatement(lcontext, localToken);
				case TokenType.Return:
					forceLast = true;
					return new ReturnStatement(lcontext);
				case TokenType.Break:
					return new BreakStatement(lcontext);
				case TokenType.Name:
					if (ContinueStatement.IsAt(lcontext))
					{
						forceLast = true;
						return new ContinueStatement(lcontext);
					}
					if (TypeAnnotation.SkipAlias(lcontext))
						return new EmptyStatement();
					goto default;
				default:
					{
						if (GlobalStatement.StartsAt(lcontext, tkn))
							return new GlobalStatement(lcontext);

						Token l = lcontext.Lexer.Current;
						Expression exp = Expression.PrimaryExp(lcontext);
						FunctionCallExpression fnexp = exp as FunctionCallExpression;

						if (fnexp != null)
							return new FunctionCallStatement(lcontext, fnexp);
						else
							return new AssignmentStatement(lcontext, exp, l);
					}
			}
		}

		/// <summary>
		/// The statements up to the end of a block.
		/// </summary>
		internal static Statement[] Block(ScriptLoadingContext lcontext)
		{
			// Every nested block passes here.
			lcontext.EnterSyntaxLevel();
			int first = lcontext.Statements.Count;
			bool isLast = false;

			while (!isLast && !lcontext.Lexer.Current.IsEndOfBlock())
				lcontext.Statements.Add(CreateStatement(lcontext, out isLast));

			Statement[] statements = lcontext.Statements.Take(first);

			// Lua 5.5 mode, as Lua: one ';' may follow a return, and the block ends there.
			if (isLast && lcontext.Script.Lua55)
			{
				if (lcontext.Lexer.Current.Type == TokenType.SemiColon)
					lcontext.Lexer.Next();

				lcontext.LeaveSyntaxLevel();
				return statements;
			}

			while (lcontext.Lexer.Current.Type == TokenType.SemiColon)
				lcontext.Lexer.Next();

			// A label followed only by void statements (labels and ';') up to the end of its block is outside the
			// scope of the block's locals: Lua 5.2 3.5, a local's scope "lasts until the last non-void statement
			// of the innermost block" (lparser.c, labelstat). So "goto continue" can jump over a local to
			// "::continue:: end". Not before 'until', whose condition still sees the locals.
			if (lcontext.Lexer.Current.Type != TokenType.Until)
			{
				for (int i = statements.Length - 1; i >= 0; i--)
				{
					LabelStatement label = statements[i] as LabelStatement;

					if (label != null)
						label.SetDefinedVars(0, null);
					else if (!(statements[i] is EmptyStatement))
						break;
				}
			}

			lcontext.LeaveSyntaxLevel();
			return statements;
		}

		private static Statement DispatchForLoopStatement(ScriptLoadingContext lcontext)
		{
			//	for Name ‘=’ exp ‘,’ exp [‘,’ exp] do block end | 
			//	for namelist in explist do block end | 		

			Token forTkn = CheckTokenType(lcontext, TokenType.For);

			Token name = CheckTokenType(lcontext, TokenType.Name);
			TypeAnnotation.SkipAnnotation(lcontext);

			if (lcontext.Lexer.Current.Type == TokenType.Op_Assignment)
				return new ForLoopStatement(lcontext, name, forTkn);
			else
				return new ForEachLoopStatement(lcontext, name, forTkn);
		}
	}
}
