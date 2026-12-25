using System.Collections.Generic;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution;

using MoonSharp.Interpreter.Tree.Expressions;

namespace MoonSharp.Interpreter.Tree.Statements
{
	sealed class FunctionDefinitionStatement : Statement
	{
		internal SymbolRef m_FuncSymbol;
		SourceRef m_SourceRef;

		internal bool m_Local = false;
		bool m_IsMethodCallingConvention = false;
		internal string m_MethodName = null;

		internal List<string> m_TableAccessors;
		internal FunctionDefinitionExpression m_FuncDef;

		internal override SourceRef Place { get { return m_SourceRef; } }

		public FunctionDefinitionStatement(ScriptLoadingContext lcontext, bool local, Token localToken)
		{
			// here lexer must be at the 'function' keyword
			Token funcKeyword = CheckTokenType(lcontext, TokenType.Function);
			funcKeyword = localToken.HasValue ? localToken : funcKeyword; // for debugger purposes
			
			m_Local = local;
			string friendlyName;

			if (m_Local)
			{
				Token name = CheckTokenType(lcontext, TokenType.Name);
				m_FuncSymbol = lcontext.DefineVariable(name.Text);
				friendlyName = name.Text + " (local)";
				m_SourceRef = funcKeyword.GetSourceRef(name);
			}
			else
			{
				Token name = CheckTokenType(lcontext, TokenType.Name);
				string firstName = name.Text;

				m_SourceRef = funcKeyword.GetSourceRef(name);

				m_FuncSymbol = lcontext.Scope.Find(name);
				friendlyName = firstName;

				if (lcontext.Scope.IsConst(m_FuncSymbol) && IsEndOfName(lcontext.Lexer.Current))
					throw new SyntaxErrorException(name, "attempt to assign to const variable '{0}'", firstName);

				if (!IsEndOfName(lcontext.Lexer.Current))
				{
					m_TableAccessors = new List<string>();
					// for a name of more than two parts: a name can have very many
					System.Text.StringBuilder longName = null;

					while (!IsEndOfName(lcontext.Lexer.Current))
					{
						Token separator = lcontext.Lexer.Current;

						if (separator.Type != TokenType.Colon && separator.Type != TokenType.Dot)
							UnexpectedTokenType(separator);
						
						lcontext.Lexer.Next();

						Token field = CheckTokenType(lcontext, TokenType.Name);

						if (m_TableAccessors.Count == 0)
							friendlyName = firstName + separator.Text + field.Text;
						else
							(longName ?? (longName = new System.Text.StringBuilder(friendlyName))).Append(separator.Text).Append(field.Text);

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

					if (longName != null)
						friendlyName = longName.ToString();

					if (m_MethodName == null && m_TableAccessors.Count > 0)
					{
						m_MethodName = m_TableAccessors[m_TableAccessors.Count - 1];
						m_TableAccessors.RemoveAt(m_TableAccessors.Count - 1);
					}
				}
			}

			m_FuncDef = new FunctionDefinitionExpression(lcontext, m_IsMethodCallingConvention) { Name = friendlyName };
			lcontext.Refs.Add(m_SourceRef);
		}

		/// <summary>Null for 'function name'; else what follows the name, "." or ":".</summary>
		internal string AfterName
		{
			get { return m_TableAccessors == null ? null : m_IsMethodCallingConvention && m_TableAccessors.Count == 0 ? ":" : "."; }
		}

		// A '<' starts Luau's generic parameters, or is the error of the '(' that is missing.
		private static bool IsEndOfName(Token t)
		{
			return t.Type == TokenType.Brk_Open_Round || t.Type == TokenType.Op_LessThan;
		}
	}
}
