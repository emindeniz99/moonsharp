using System.Collections.Generic;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution;

using MoonSharp.Interpreter.Tree.Expressions;

namespace MoonSharp.Interpreter.Tree.Statements
{
	class FunctionDefinitionStatement : Statement
	{
		internal SymbolRef m_FuncSymbol;
		SourceRef m_SourceRef;

		internal int StoreAddress = -1;

		internal bool m_Local = false;
		bool m_IsMethodCallingConvention = false;
		internal string m_MethodName = null;

		string m_FriendlyName;
		internal List<string> m_TableAccessors;
		internal FunctionDefinitionExpression m_FuncDef;

		public FunctionDefinitionStatement(ScriptLoadingContext lcontext, bool local, Token localToken)
			: base(lcontext)
		{
			// here lexer must be at the 'function' keyword
			Token funcKeyword = CheckTokenType(lcontext, TokenType.Function);
			funcKeyword = localToken.HasValue ? localToken : funcKeyword; // for debugger purposes
			
			m_Local = local;

			if (m_Local)
			{
				Token name = CheckTokenType(lcontext, TokenType.Name);
				m_FuncSymbol = lcontext.Scope.TryDefineLocal(name.Text);
				m_FriendlyName = name.Text + " (local)";
				m_SourceRef = funcKeyword.GetSourceRef(name);
			}
			else
			{
				Token name = CheckTokenType(lcontext, TokenType.Name);
				string firstName = name.Text;

				m_SourceRef = funcKeyword.GetSourceRef(name);

				m_FuncSymbol = lcontext.Scope.Find(name);
				m_FriendlyName = firstName;

				if (lcontext.Scope.IsConst(m_FuncSymbol) && IsEndOfName(lcontext.Lexer.Current))
					throw new SyntaxErrorException(name, "attempt to assign to const variable '{0}'", firstName);

				if (!IsEndOfName(lcontext.Lexer.Current))
				{
					m_TableAccessors = new List<string>();
					// for a name of more than two parts: a name can have very many
					System.Text.StringBuilder friendlyName = null;

					while (!IsEndOfName(lcontext.Lexer.Current))
					{
						Token separator = lcontext.Lexer.Current;

						if (separator.Type != TokenType.Colon && separator.Type != TokenType.Dot)
							UnexpectedTokenType(separator);
						
						lcontext.Lexer.Next();

						Token field = CheckTokenType(lcontext, TokenType.Name);

						if (m_TableAccessors.Count == 0)
							m_FriendlyName = firstName + separator.Text + field.Text;
						else
							(friendlyName ?? (friendlyName = new System.Text.StringBuilder(m_FriendlyName))).Append(separator.Text).Append(field.Text);

						m_SourceRef = funcKeyword.GetSourceRef(field);

						if (separator.Type == TokenType.Colon)
						{
							m_MethodName = field.Text;
							m_IsMethodCallingConvention = true;
							break;
						}
						else
						{
							m_TableAccessors.Add(field.Text);
						}
					}

					if (friendlyName != null)
						m_FriendlyName = friendlyName.ToString();

					if (m_MethodName == null && m_TableAccessors.Count > 0)
					{
						m_MethodName = m_TableAccessors[m_TableAccessors.Count - 1];
						m_TableAccessors.RemoveAt(m_TableAccessors.Count - 1);
					}
				}
			}

			m_FuncDef = new FunctionDefinitionExpression(lcontext, m_IsMethodCallingConvention, false);
			lcontext.Source.Refs.Add(m_SourceRef);
		}

		/// <summary>Null for 'function name'; else what follows the name, "." or ":".</summary>
		internal string AfterName
		{
			get { return m_TableAccessors == null ? null : m_IsMethodCallingConvention && m_TableAccessors.Count == 0 ? ":" : "."; }
		}

		public override void Compile(Execution.VM.ByteCode bc)
		{
			using (bc.EnterSource(m_SourceRef))
			{
				if (m_Local)
				{
					bc.Emit_Literal(DynValue.Nil);
					bc.Emit_Store(m_FuncSymbol, 0, 0);
				}

				m_FuncDef.Compile(bc, this, m_FriendlyName);
			}
		}

		/// <summary>Stores the closure on the stack under the name, and returns the number of instructions.</summary>
		internal int CompileStore(Execution.VM.ByteCode bc)
		{
			return m_Local ? SetFunction(bc, 2) : m_MethodName == null ? SetFunction(bc, 1) : SetMethod(bc);
		}

		// A '<' starts Luau's generic parameters, or is the error of the '(' that is missing.
		private static bool IsEndOfName(Token t)
		{
			return t.Type == TokenType.Brk_Open_Round || t.Type == TokenType.Op_LessThan;
		}

		private int SetMethod(Execution.VM.ByteCode bc)
		{
			int cnt = 0;
			StoreAddress = bc.GetJumpPointForNextInstruction();

			cnt += bc.Emit_Load(m_FuncSymbol);

			foreach (string str in m_TableAccessors)
			{
				bc.Emit_Index(DynValue.NewString(str), true);
				cnt += 1;
			}

			bc.Emit_IndexSet(0, 0, DynValue.NewString(m_MethodName), true);
			bc.Emit_Pop();

			return 2 + cnt;
		}

		private int SetFunction(Execution.VM.ByteCode bc, int numPop)
		{
			int num = bc.Emit_Store(m_FuncSymbol, 0, 0);
			StoreAddress = bc.GetJumpPointForLastInstruction();
			bc.Emit_Pop(numPop);
			return num + 1;
		}

	}
}
