#if JSENGINE_PACKAGES || !UNITY_5_3_OR_NEWER // a tick of a Unity game
namespace JsEngine.Parsing
{
	internal sealed partial class ParserOptions
	{
		/// <summary>Not null: the text is the body of a function with these parameters, such as a module of CommonJS. The program is an expression with the function.</summary>
		public string[] Parameters;
	}

	internal sealed partial class Parser
	{
		string[] m_Parameters;
		bool HasParameters { get { return m_Parameters != null; } }
		void SetParameters(ParserOptions options) { m_Parameters = options.Parameters; }

		Statement ParseWhole()
		{
			var f = new FunctionNode(NodeKind.FunctionExpression) { Params = new Node[m_Parameters.Length], SimpleParameters = true };
			Outer outer = EnterFunction(false, false, false);
			OpenScope(ScopeKind.Function);

			for (int k = 0; k < m_Parameters.Length; k++)
			{
				var id = new Identifier { Name = m_Names.Intern(m_Parameters[k]) };
				Declare(id, VariableKind.Parameter);
				f.Params[k] = id;
			}

			f.Body = ParseFunctionBody(f, true);
			f.Scope = CloseScope();
			LeaveFunction(outer);
			return Finish(new ExpressionStatement { Expression = Finish(f, 0) }, 0);
		}
	}
}
#else // left out
namespace JsEngine.Parsing
{
	internal sealed partial class ParserOptions
	{
		public string[] Parameters { set { } }
	}

	internal sealed partial class Parser
	{
		static bool HasParameters { get { return false; } }
		static void SetParameters(ParserOptions options) { }
		static Statement ParseWhole() { throw LeftOut.Never(); }
	}
}
#endif
