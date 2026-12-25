using System.Collections.Generic;

using MoonSharp.Interpreter.Execution;


namespace MoonSharp.Interpreter.Tree.Statements
{
	class CompositeStatement : Statement 
	{
		internal Statement[] m_Statements;

		public CompositeStatement(ScriptLoadingContext lcontext)
			: base(lcontext)
		{
			// Every nested block passes here.
			lcontext.EnterSyntaxLevel();
			int first = lcontext.Statements.Count;

			while (true)
			{
				Token t = lcontext.Lexer.Current;
				if (t.IsEndOfBlock()) break;

				bool forceLast;
				
				Statement s = Statement.CreateStatement(lcontext, out forceLast);
				lcontext.Statements.Add(s);

				if (forceLast)
				{
					// Lua 5.5 mode, as Lua: one ';' may follow a return, and the block ends there.
					if (lcontext.Script.Lua55)
					{
						if (lcontext.Lexer.Current.Type == TokenType.SemiColon)
							lcontext.Lexer.Next();

						m_Statements = lcontext.Statements.Take(first);
						lcontext.LeaveSyntaxLevel();
						return;
					}

					break;
				}
			}

			m_Statements = lcontext.Statements.Take(first);

			// eat away all superfluos ';'s
			while (lcontext.Lexer.Current.Type == TokenType.SemiColon)
				lcontext.Lexer.Next();

			// A label followed only by void statements (labels and ';') up to the end of its block is outside the
			// scope of the block's locals: Lua 5.2 3.5, a local's scope "lasts until the last non-void statement
			// of the innermost block" (lparser.c, labelstat). So "goto continue" can jump over a local to
			// "::continue:: end". Not before 'until', whose condition still sees the locals.
			if (lcontext.Lexer.Current.Type != TokenType.Until)
			{
				for (int i = m_Statements.Length - 1; i >= 0; i--)
				{
					LabelStatement label = m_Statements[i] as LabelStatement;

					if (label != null)
						label.SetDefinedVars(0, null);
					else if (!(m_Statements[i] is EmptyStatement))
						break;
				}
			}

			lcontext.LeaveSyntaxLevel();
		}


		internal CompositeStatement(ScriptLoadingContext lcontext, params Statement[] statements)
			: base(lcontext)
		{
			m_Statements = statements;
		}

		public override void Compile(Execution.VM.ByteCode bc)
		{
			if (m_Statements != null)
			{
				foreach (Statement s in m_Statements)
					s.Compile(bc);
			}
		}
	}
}
