using MoonSharp.Interpreter.DataStructs;
using System;
using System.Collections.Generic;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution;

using MoonSharp.Interpreter.Tree.Statements;

namespace MoonSharp.Interpreter.Tree.Expressions
{
	sealed class FunctionDefinitionExpression : Expression
	{
		// The small fields first, behind the number of the base class: 16 bytes less on IL2CPP.
		bool m_HasVarArgs;
		internal readonly bool IsChunk;
		internal bool Closes; // Lua 5.5: a local with <close>
		internal readonly bool IsLambda; // |x| x, whose body is one 'return' with no 'end'
		int m_ClosureCount;
		internal readonly int Parameters;
		internal readonly int VarArgs = -1; // the local that holds '...'

		internal string Name; // null for one that a traceback names by its place
		internal readonly Statement[] Body;
		internal SymbolRef[] Locals; // the parameters first
		// The upvalues: what each is in the function around this one, and here.
		struct Captured
		{
			public SymbolRef Outer, Inner;
		}

		Captured[] m_Closure;
		// The index of each name in m_Closure, once there are more than 32: looking through them took seconds for
		// a function with 50,000 upvalues.
		Dictionary<string, int> m_ClosureIndex;
		// _ENV as an upvalue of functions in this one, whose place here is known at its end (AddEnv).
		GrowingArray<SymbolRef> m_InnerEnvs;

		// The named vararg parameter of Lua 5.5 ('...t'): the local that holds the table.
		internal readonly SymbolRef VarArgTable;

		// Script.LoadFunction with an environment: the local _ENV, which the function reads from its first upvalue. Else null.
		internal readonly SymbolRef Env;

		internal readonly SourceRef m_Begin, m_End; // 'function' and its 'end', null for a chunk

		/// <summary>
		/// A whole text.
		/// </summary>
		internal static FunctionDefinitionExpression Chunk(ScriptLoadingContext lcontext)
		{
			return new FunctionDefinitionExpression(true, lcontext);
		}

		private FunctionDefinitionExpression(bool isChunk, ScriptLoadingContext lcontext)
		{
			IsChunk = m_HasVarArgs = isChunk;
			lcontext.Scope.PushFunction(this, true);
			lcontext.Scope.DefineLocal(WellKnownSymbols.ENV);
			SymbolRef varArgs = lcontext.Scope.DefineLocal(WellKnownSymbols.VARARGS);
			varArgs.i_VarArgs = true;

			Body = lcontext.Hot != null ? HotTop(lcontext) : Statement.Block(lcontext);

			if (lcontext.Lexer.Current.Type != TokenType.Eof)
				throw new SyntaxErrorException(lcontext.Lexer.Current, "<eof> expected near '{0}'", lcontext.Lexer.Current.Text);

			lcontext.Scope.PopFunction();
			VarArgs = varArgs.i_Index;

			if (lcontext.Hot != null)
				lcontext.Hot.NumberVariables();
		}

		// The statements one by one, for a text that can be exchanged while the script lives.
		static Statement[] HotTop(ScriptLoadingContext lcontext)
		{
			bool isLast = false;

			while (!isLast && !lcontext.Lexer.Current.IsEndOfBlock())
			{
				int from = lcontext.Hot.At;
				lcontext.Hot.Add(lcontext, Statement.CreateStatement(lcontext, out isLast), from);
			}

			while (lcontext.Lexer.Current.Type == TokenType.SemiColon)
				lcontext.Lexer.Next();

			return lcontext.Hot.Refused == null ? lcontext.Hot.End(lcontext) : DataStructs.NoItems<Statement>.Array;
		}

		/// <summary>
		/// The lexer is behind 'function' and a name, at the '(' or the '|'. <paramref name="usesGlobalEnv"/>: at 'function' itself, for
		/// Script.LoadFunction with an environment.
		/// </summary>
		public FunctionDefinitionExpression(ScriptLoadingContext lcontext, bool pushSelfParam = false, bool usesGlobalEnv = false, bool isLambda = false)
		{
			if (lcontext.IsDynamicExpression)
				throw new DynamicExpressionException("Dynamic Expressions cannot define new functions.");

			IsLambda = isLambda;

			if (usesGlobalEnv)
				CheckTokenType(lcontext, TokenType.Function);

			int start = lcontext.Hot != null ? lcontext.Hot.At : 0;

			TypeAnnotation.SkipGenerics(lcontext, false);

			// here lexer should be at the '(' or at the '|'
			Token openRound = CheckTokenType(lcontext, isLambda ? TokenType.Lambda : TokenType.Brk_Open_Round);

			// The names of the parameters wait until the function has its scope.
			int firstParam = lcontext.Names.Count;
			string varArgTable = BuildParamList(lcontext, pushSelfParam, openRound, isLambda);

			if (!isLambda)
				TypeAnnotation.SkipAnnotation(lcontext, true);

			// here lexer is at first token of body

			m_Begin = openRound.GetSourceRefUpTo(lcontext.Lexer.Current);

			// A function with _ENV as a local (Script.LoadFunction) has none around it.
			FunctionDefinitionExpression outer = null;
			SymbolRef env = usesGlobalEnv ? null : lcontext.Scope.FindLocalEnv(out outer);

			// create scope
			lcontext.Scope.PushFunction(this, m_HasVarArgs);

			Parameters = DefineArguments(firstParam, lcontext, ref VarArgs);

			// After the parameters: register code has an argument in the register of its position.
			if (usesGlobalEnv)
				Env = lcontext.Scope.DefineLocal(WellKnownSymbols.ENV);

			if (varArgTable != null)
			{
				VarArgTable = lcontext.Scope.DefineLocal(varArgTable);
				lcontext.Scope.MarkConst(VarArgTable);
				lcontext.Scope.CurrentVarArgTable = VarArgTable;
			}

			int callCount = lcontext.CallCount;

			if (isLambda)
			{
				Token first = lcontext.Lexer.Current;
				Expression e = Expr(lcontext);
				Body = new Statement[] { new ReturnStatement(lcontext, e, first.GetSourceRefUpTo(lcontext.Lexer.Current)) };
			}
			else
			{
				Body = Statement.Block(lcontext);
				m_End = CheckBlockEnd(lcontext, TokenType.End, "function", openRound.FromLine).GetSourceRef();
			}

			lcontext.CallCount = callCount;

			lcontext.Scope.PopFunction();

			if (!usesGlobalEnv)
				AddEnv(env, outer);

			lcontext.Refs.Add(m_Begin);

			if (m_End != null) // |x| x has no end
				lcontext.Refs.Add(m_End);

			if (lcontext.Hot != null)
				lcontext.Hot.Function(this, start);
		}

		// Returns the name of the table of '...name', or null.
		private string BuildParamList(ScriptLoadingContext lcontext, bool pushSelfParam, Token openBracketToken, bool isLambda)
		{
			string varArgTable = null;
			TokenType closeToken = isLambda ? TokenType.Lambda : TokenType.Brk_Close_Round;

			// method decls with ':' must push an implicit 'self' param
			if (pushSelfParam)
				lcontext.Names.Add("self");

			while (lcontext.Lexer.Current.Type != closeToken)
			{
				Token t = lcontext.Lexer.Current;

				if (t.Type == TokenType.Name)
				{
					lcontext.Names.Add(t.Text);
				}
				else if (t.Type == TokenType.VarArgs)
				{
					m_HasVarArgs = true;
					lcontext.Names.Add(WellKnownSymbols.VARARGS);

					// Lua 5.5: '...name' also gives the extra arguments as a table.
					if (lcontext.Script.Lua55 && lcontext.Lexer.PeekNext().Type == TokenType.Name)
					{
						lcontext.Lexer.Next();
						varArgTable = lcontext.Lexer.Current.Text;
					}
				}
				else
					UnexpectedTokenType(t);

				lcontext.Lexer.Next();

				if (!isLambda) // a '|' ends the parameters of a lambda, not a type
					TypeAnnotation.SkipAnnotation(lcontext, t.Type == TokenType.VarArgs);

				t = lcontext.Lexer.Current;

				if (t.Type == TokenType.Comma)
				{
					// The fork's Lua 5.2 lets parameters follow '...'; Lua 5.5 mode does not.
					if (m_HasVarArgs && lcontext.Script.Lua55)
						throw new SyntaxErrorException(t, "')' expected near ','");

					lcontext.Lexer.Next();

					if (lcontext.Lexer.Current.Type == closeToken)
						throw new SyntaxErrorException(lcontext.Lexer.Current, "<name> or '...' expected near {0}", Near(lcontext.Lexer.Current));
				}
				else
				{
					CheckMatch(lcontext, openBracketToken, closeToken, isLambda ? "|" : ")");
					return varArgTable;
				}
			}

			lcontext.Lexer.Next();
			return varArgTable;
		}

		// More parameters than this are compared through a set of their names.
		const int ComparedOneByOne = 8;

		// Returns how many parameters there are, without the '...' at their end, whose place varArgs gets.
		private static int DefineArguments(int firstParam, ScriptLoadingContext lcontext, ref int varArgs)
		{
			string[] paramnames = lcontext.Names.Take(firstParam);
			var names = paramnames.Length > ComparedOneByOne ? new DataStructs.KeySet<string>() : null;

			// A parameter that a later one of its name hides is "name@" and its number.
			for (int i = paramnames.Length - 1; i >= 0; i--)
			{
				if (names != null ? !names.Add(paramnames[i]) : System.Array.IndexOf(paramnames, paramnames[i], i + 1) >= 0)
					paramnames[i] = paramnames[i] + "@" + i.ToString();
			}

			// The first locals, in order: a call leaves the arguments where they are (Processor.StartFunction).
			for (int i = 0; i < paramnames.Length; i++)
			{
				SymbolRef parameter = lcontext.Scope.DefineLocal(paramnames[i]);

				// The parser's own name: no parameter of a script has it. In f(..., a), which Lua 5.2 here takes, it is one of them.
				if (i == paramnames.Length - 1 && paramnames[i] == WellKnownSymbols.VARARGS)
				{
					parameter.i_VarArgs = true;
					return varArgs = i;
				}
			}

			return paramnames.Length;
		}

		/// <summary>
		/// Gives a function that uses no global _ENV too, as its last upvalue: dynamic.eval, load and require find the
		/// environment of their caller there. One that uses a global has it where Lua has it, at the first use. The place
		/// in the function around it (<paramref name="outer"/>), unless _ENV is a local there, is known at the end of that one.
		/// </summary>
		void AddEnv(SymbolRef env, FunctionDefinitionExpression outer)
		{
			SymbolRef symbol = env ?? SymbolRef.Upvalue(WellKnownSymbols.ENV, -1);
			int index = CreateUpvalue(symbol).i_Index;

			if (env == null && ReferenceEquals(m_Closure[index].Outer, symbol))
			{
				if (outer.m_InnerEnvs == null)
					outer.m_InnerEnvs = new GrowingArray<SymbolRef>();

				outer.m_InnerEnvs.Add(symbol);
			}

			if (m_InnerEnvs != null)
				for (int k = 0; k < m_InnerEnvs.Count; k++)
					m_InnerEnvs[k].i_Index = index;
		}

		public SymbolRef CreateUpvalue(BuildTimeScope scope, SymbolRef symbol)
		{
			SymbolRef upvalue = CreateUpvalue(symbol);

			if (scope.IsConst(symbol))
				scope.MarkConst(upvalue);

			return upvalue;
		}

		// Methods of their own: il2cpp sets up what a method uses when it runs first, also what is behind an 'if'.
		void IndexUpvalues(string next)
		{
			m_ClosureIndex = new Dictionary<string, int> { { next, m_ClosureCount } };

			for (int i = 0; i < m_ClosureCount; i++)
				m_ClosureIndex.Add(m_Closure[i].Outer.i_Name, i);
		}

		// Where the name is, or, for a new one, will be.
		int IndexUpvalue(string name)
		{
			int index;

			if (!m_ClosureIndex.TryGetValue(name, out index))
				m_ClosureIndex.Add(name, index = m_ClosureCount);

			return index;
		}

		SymbolRef CreateUpvalue(SymbolRef symbol)
		{
			int index;

			if (symbol.i_Type == SymbolRefType.Local)
				symbol.i_Captured = true;

			if (m_ClosureIndex != null)
			{
				index = IndexUpvalue(symbol.i_Name);

				if (index < m_ClosureCount)
					return m_Closure[index].Inner;
			}
			else
			{
				for (index = 0; index < m_ClosureCount; index++)
				{
					if (m_Closure[index].Outer.i_Name == symbol.i_Name)
						return m_Closure[index].Inner;
				}

				if (index == 32)
					IndexUpvalues(symbol.i_Name);
			}

			if (m_Closure == null)
				m_Closure = new Captured[2];
			else if (m_ClosureCount == m_Closure.Length)
				Array.Resize(ref m_Closure, 2 * m_ClosureCount);

			m_Closure[m_ClosureCount].Outer = symbol;
			return m_Closure[m_ClosureCount].Inner = SymbolRef.Upvalue(symbol.i_Name, m_ClosureCount++);
		}

		public override DynValue Eval(ScriptExecutionContext context)
		{
			throw new DynamicExpressionException("Dynamic Expressions cannot define new functions.");
		}

		/// <summary>
		/// The local or the upvalue of the function around this one that each of its upvalues is.
		/// </summary>
		internal SymbolRef[] Upvalues()
		{
			SymbolRef[] upvalues = m_ClosureCount > 0 ? new SymbolRef[m_ClosureCount] : DataStructs.NoItems<SymbolRef>.Array;

			for (int i = 0; i < upvalues.Length; i++)
				upvalues[i] = m_Closure[i].Outer;

			return upvalues;
		}
	}
}
