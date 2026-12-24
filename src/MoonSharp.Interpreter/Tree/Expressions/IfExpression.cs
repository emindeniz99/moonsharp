using System.Collections.Generic;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.Tree.Expressions
{
	/// <summary>
	/// Luau's 'if a then b elseif c then d else e' as an expression, which gives one value.
	/// </summary>
	class IfExpression : Expression
	{
		// A condition and its value, one after the other, and the value after 'else'.
		List<Expression> m_Parts = new List<Expression>();

		public IfExpression(ScriptLoadingContext lcontext)
			: base(lcontext)
		{
			do
			{
				lcontext.Lexer.Next(); // skip 'if' or 'elseif'
				m_Parts.Add(Expr(lcontext));
				CheckTokenType(lcontext, TokenType.Then);
				m_Parts.Add(Expr(lcontext));
			}
			while (lcontext.Lexer.Current.Type == TokenType.ElseIf);

			Token t = lcontext.Lexer.Current;

			if (t.Type != TokenType.Else)
				throw new SyntaxErrorException(t, "'else' expected near '{0}', an if expression needs one", t.Text) { IsPrematureStreamTermination = (t.Type == TokenType.Eof) };

			lcontext.Lexer.Next();
			m_Parts.Add(Expr(lcontext));
		}

		public override void Compile(ByteCode bc)
		{
			var endJumps = new List<Instruction>();

			for (int i = 0; i + 1 < m_Parts.Count; i += 2)
			{
				m_Parts[i].Compile(bc);
				Instruction otherwise = bc.Emit_Jump(OpCode.Jf, -1);
				m_Parts[i + 1].CompileScalar(bc);
				endJumps.Add(bc.Emit_Jump(OpCode.Jump, -1));
				otherwise.NumVal = bc.GetJumpPointForNextInstruction();
			}

			m_Parts[m_Parts.Count - 1].CompileScalar(bc);

			foreach (Instruction jump in endJumps)
				jump.NumVal = bc.GetJumpPointForNextInstruction();
		}

		public override DynValue Eval(ScriptExecutionContext context)
		{
			int i = 0;

			while (i + 1 < m_Parts.Count && !m_Parts[i].Eval(context).ToScalar().CastToBool())
				i += 2;

			return m_Parts[i + 1 < m_Parts.Count ? i + 1 : i].Eval(context).ToScalar();
		}
	}
}
