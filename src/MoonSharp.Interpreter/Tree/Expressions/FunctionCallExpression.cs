using System.Collections.Generic;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution;

namespace MoonSharp.Interpreter.Tree.Expressions
{
	class FunctionCallExpression : Expression
	{
		internal List<Expression> m_Arguments;
		internal Expression m_Function;
		internal string m_Name;
		internal string m_DebugErr;
		internal int SelfAddress = -1;
		internal int m_Line; // where the expression starts, the line of a call in Lua

		internal SourceRef SourceRef { get; private set; }


		public FunctionCallExpression(ScriptLoadingContext lcontext, Expression function, Token thisCallName, int line)
			: base(lcontext)
		{
			Token callToken = thisCallName.HasValue ? thisCallName : lcontext.Lexer.Current;

			m_Name = thisCallName.HasValue ? thisCallName.Text : null;
			m_DebugErr = function.GetFriendlyDebugName();
			m_Function = function;
			m_Line = line;
			lcontext.CallCount++;

			switch (lcontext.Lexer.Current.Type)
			{
				case TokenType.Brk_Open_Round:
					Token openBrk = lcontext.Lexer.Current;
					lcontext.Lexer.Next();
					Token t = lcontext.Lexer.Current;
					if (t.Type == TokenType.Brk_Close_Round)
					{
						m_Arguments = new List<Expression>();
						SourceRef = callToken.GetSourceRef(t);
						lcontext.Lexer.Next();
					}
					else
					{
						m_Arguments = ExprList(lcontext);
						SourceRef = callToken.GetSourceRef(CheckMatch(lcontext, openBrk, TokenType.Brk_Close_Round, ")"));
					}
					break;
				case TokenType.String:
				case TokenType.String_Long:
					{
						m_Arguments = new List<Expression>();
						Expression le = new LiteralExpression(lcontext, lcontext.Lexer.Current);
						m_Arguments.Add(le);
						SourceRef = callToken.GetSourceRef(lcontext.Lexer.Current);
					}
					break;
				case TokenType.Brk_Open_Curly:
				case TokenType.Brk_Open_Curly_Shared:
					{
						m_Arguments = new List<Expression>();
						m_Arguments.Add(new TableConstructor(lcontext, lcontext.Lexer.Current.Type == TokenType.Brk_Open_Curly_Shared));
						SourceRef = callToken.GetSourceRefUpTo(lcontext.Lexer.Current);
					}
					break;
				default:
					throw new SyntaxErrorException(lcontext.Lexer.Current, "function arguments expected near {0}", Near(lcontext.Lexer.Current))
					{
						IsPrematureStreamTermination = (lcontext.Lexer.Current.Type == TokenType.Eof)
					};
			}
		}

		internal override Expression SuffixBase
		{
			get { return m_Function; }
		}

		public override void Compile(Execution.VM.ByteCode bc)
		{
			CompileSuffixBase(bc, m_Function);
			CompileSuffix(bc);
		}

		internal override void CompileSuffix(Execution.VM.ByteCode bc)
		{
			int argslen = m_Arguments.Count;

			if (!string.IsNullOrEmpty(m_Name))
			{
				bc.Emit_Copy(0);
				bc.Emit_Index(DynValue.NewString(m_Name), true);
				bc.SetLuaLine(bc.GetJumpPointForLastInstruction(), SourceRef.FromLine);
				SelfAddress = bc.GetJumpPointForLastInstruction();
				bc.Emit_Swap(0, 1);
				++argslen;
			}

			for (int i = 0; i < m_Arguments.Count; i++)
				m_Arguments[i].Compile(bc);

			if (!string.IsNullOrEmpty(m_Name))
			{
				bc.Emit_ThisCall(argslen, m_DebugErr);
			}
			else
			{
				bc.Emit_Call(argslen, m_DebugErr);
			}

			bc.SetLuaLine(bc.GetJumpPointForLastInstruction(), m_Line);
			Address = bc.GetJumpPointForLastInstruction();
		}

		public override DynValue Eval(ScriptExecutionContext context)
		{
			throw new DynamicExpressionException("Dynamic Expressions cannot call functions.");
		}

	}
}
