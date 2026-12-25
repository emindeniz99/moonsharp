using MoonSharp.Interpreter.DataStructs;
using System;
using System.Collections.Generic;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.VM;

using MoonSharp.Interpreter.Tree.Statements;

namespace MoonSharp.Interpreter.Tree.Expressions
{
	class FunctionDefinitionExpression : Expression, IClosureBuilder
	{
		// The small fields first, behind the number of the base class: 16 bytes less on IL2CPP.
		bool m_HasVarArgs = false;
		bool m_UsesGlobalEnv;
		int m_ClosureCount;
		SymbolRef[] m_ParamNames = null;
		Statement m_Statement;
		RuntimeScopeFrame m_StackFrame;
		// The upvalues: what each is in the function around this one, and here.
		struct Captured
		{
			public SymbolRef Outer, Inner;
		}

		Captured[] m_Closure = new Captured[2];
		// The index of each name in m_Closure, once there are more than 32: looking through them took seconds for
		// a function with 50,000 upvalues.
		Dictionary<string, int> m_ClosureIndex;
		// _ENV as an upvalue of functions in this one, whose place here is known at its end (AddEnv).
		GrowingArray<SymbolRef> m_InnerEnvs;

		// The named vararg parameter of Lua 5.5 ('...t'): its name and the local that holds the table.
		string m_VarArgTableName;
		SymbolRef m_VarArgTable;

		SymbolRef m_Env;

		internal SourceRef m_Begin, m_End;


		public FunctionDefinitionExpression(ScriptLoadingContext lcontext, bool usesGlobalEnv)
			: this(lcontext, false, usesGlobalEnv, false)
		{ }

		public FunctionDefinitionExpression(ScriptLoadingContext lcontext, bool pushSelfParam, bool isLambda)
			: this(lcontext, pushSelfParam, false, isLambda)
		{ }


		private FunctionDefinitionExpression(ScriptLoadingContext lcontext, bool pushSelfParam, bool usesGlobalEnv, bool isLambda)
			: base(lcontext)
		{
			if (lcontext.IsDynamicExpression)
				throw new DynamicExpressionException("Dynamic Expressions cannot define new functions.");

			if (m_UsesGlobalEnv = usesGlobalEnv)
				CheckTokenType(lcontext, TokenType.Function);

			int start = lcontext.Hot != null ? lcontext.Hot.At : 0;

			TypeAnnotation.SkipGenerics(lcontext, false);

			// here lexer should be at the '(' or at the '|'
			Token openRound = CheckTokenType(lcontext, isLambda ? TokenType.Lambda : TokenType.Brk_Open_Round);

			// The names of the parameters wait until the function has its scope.
			int firstParam = lcontext.Names.Count;
			BuildParamList(lcontext, pushSelfParam, openRound, isLambda);

			if (!isLambda)
				TypeAnnotation.SkipAnnotation(lcontext, true);

			// here lexer is at first token of body

			m_Begin = openRound.GetSourceRefUpTo(lcontext.Lexer.Current);

			// A function with _ENV as a local (Script.LoadFunction) has none around it.
			IClosureBuilder outer = null;
			SymbolRef env = m_UsesGlobalEnv ? null : lcontext.Scope.FindLocalEnv(out outer);

			// create scope
			lcontext.Scope.PushFunction(this, m_HasVarArgs);

			m_ParamNames = DefineArguments(firstParam, lcontext);

			// After the parameters: register code has an argument in the register of its position.
			if (m_UsesGlobalEnv)
				m_Env = lcontext.Scope.DefineLocal(WellKnownSymbols.ENV);

			if (m_VarArgTableName != null)
			{
				m_VarArgTable = lcontext.Scope.DefineLocal(m_VarArgTableName);
				lcontext.Scope.MarkConst(m_VarArgTable);
				lcontext.Scope.CurrentVarArgTable = m_VarArgTable;
			}

			// A goto cannot leave the function, so its loops count from zero.
			int loopStackValues = lcontext.LoopStackValues;
			lcontext.LoopStackValues = 0;
			int callCount = lcontext.CallCount;

			if(isLambda)
				m_Statement = CreateLambdaBody(lcontext);
			else
				m_Statement = CreateBody(lcontext, openRound.FromLine);

			lcontext.LoopStackValues = loopStackValues;
			lcontext.CallCount = callCount;

			m_StackFrame = lcontext.Scope.PopFunction();

			if (!m_UsesGlobalEnv)
				AddEnv(env, outer);

			lcontext.Refs.Add(m_Begin);

			if (m_End != null) // |x| x has no end
				lcontext.Refs.Add(m_End);

			if (lcontext.Hot != null)
				lcontext.Hot.Function(this, start);
		}


		private Statement CreateLambdaBody(ScriptLoadingContext lcontext)
		{
			Token start = lcontext.Lexer.Current;
			Expression e = Expression.Expr(lcontext);
			Token end = lcontext.Lexer.Current;
			SourceRef sref = start.GetSourceRefUpTo(end);
			Statement s = new ReturnStatement(lcontext, e, sref);
			return s;
		}


		private Statement CreateBody(ScriptLoadingContext lcontext, int line)
		{
			Statement s = new CompositeStatement(lcontext);

			m_End = CheckBlockEnd(lcontext, TokenType.End, "function", line).GetSourceRef();
			return s;
		}

		private void BuildParamList(ScriptLoadingContext lcontext, bool pushSelfParam, Token openBracketToken, bool isLambda)
		{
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
						m_VarArgTableName = lcontext.Lexer.Current.Text;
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
					return;
				}
			}

			lcontext.Lexer.Next();
		}

		// More parameters than this are compared through a set of their names.
		const int ComparedOneByOne = 8;

		private SymbolRef[] DefineArguments(int firstParam, ScriptLoadingContext lcontext)
		{
			string[] paramnames = lcontext.Names.Take(firstParam);
			SymbolRef[] ret = new SymbolRef[paramnames.Length];
			var names = paramnames.Length > ComparedOneByOne ? new DataStructs.KeySet<string>() : null;

			// A parameter that a later one of its name hides is "name@" and its number.
			for (int i = paramnames.Length - 1; i >= 0; i--)
			{
				if (names != null ? !names.Add(paramnames[i]) : System.Array.IndexOf(paramnames, paramnames[i], i + 1) >= 0)
					paramnames[i] = paramnames[i] + "@" + i.ToString();
			}

			// The first locals, in order: a call leaves the arguments where they are (Processor.StartFunction).
			for (int i = 0; i < ret.Length; i++)
			{
				ret[i] = lcontext.Scope.DefineLocal(paramnames[i]);
				// The parser's own name: no parameter of a script has it. In f(..., a), which Lua 5.2 here takes, it is one of them.
				ret[i].i_VarArgs = i == ret.Length - 1 && paramnames[i] == WellKnownSymbols.VARARGS;
			}

			return ret;
		}

		/// <summary>
		/// Gives a function that uses no global _ENV too, as its last upvalue: dynamic.eval, load and require find the
		/// environment of their caller there. One that uses a global has it where Lua has it, at the first use. The place
		/// in the function around it (<paramref name="outer"/>), unless _ENV is a local there, is known at the end of that one.
		/// </summary>
		void AddEnv(SymbolRef env, IClosureBuilder outer)
		{
			SymbolRef symbol = env ?? SymbolRef.Upvalue(WellKnownSymbols.ENV, -1);
			int index = CreateUpvalue(symbol).i_Index;

			if (env == null && ReferenceEquals(m_Closure[index].Outer, symbol))
			{
				FunctionDefinitionExpression function = (FunctionDefinitionExpression)outer;

				if (function.m_InnerEnvs == null)
					function.m_InnerEnvs = new GrowingArray<SymbolRef>();

				function.m_InnerEnvs.Add(symbol);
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

			// The parser finds every variable, so Compile, which reads the list, comes later.
			if (m_ClosureCount == m_Closure.Length)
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

		/// <summary>
		/// For the compiler of register code.
		/// </summary>
		internal RegisterCandidate Candidate(string name)
		{
			int parameters = m_ParamNames.Length;

			if (parameters > 0 && m_ParamNames[parameters - 1].i_VarArgs)
				parameters--;

			return new RegisterCandidate()
			{
				Body = m_Statement,
				Locals = m_StackFrame.DebugSymbols,
				Parameters = parameters,
				VarArgs = parameters < m_ParamNames.Length ? parameters : -1,
				Env = m_UsesGlobalEnv ? m_Env.i_Index : -1,
				VarArgTable = m_VarArgTable,
				Closes = m_StackFrame.HasToBeClosed,
				Name = name,
				Begin = m_Begin,
				End = m_End,
			};
		}

		public int CompileBody(ByteCode bc, string friendlyName)
		{
			bc.PushSourceRef(m_Begin);

			int jump = bc.Emit_Jump(OpCode.Jump, -1);

			int meta = bc.Emit_FunctionEntry(friendlyName);

			bc.Emit_BeginFn(m_StackFrame);

			bc.LoopTracker.Loops.Add(new LoopBoundary());

			int entryPoint = bc.GetJumpPointForLastInstruction();

			if (m_UsesGlobalEnv)
			{
				bc.Emit_Load(SymbolRef.Upvalue(WellKnownSymbols.ENV, 0));
				bc.Emit_Store(m_Env, 0, 0);
				bc.Emit_Pop();
			}

			if (m_ParamNames.Length > 0)
				bc.Emit_Args(m_ParamNames);

			if (m_VarArgTable != null)
			{
				bc.Emit_Load(m_ParamNames[m_ParamNames.Length - 1]);
				bc.Emit_VarArgTable(true);
				bc.Emit_Store(m_VarArgTable, 0, 0);
				bc.Emit_Pop();
			}

			m_Statement.Compile(bc);

			bc.PopSourceRef();
			bc.PushSourceRef(m_End);

			if (m_StackFrame.HasToBeClosed)
				bc.Emit_Close(0);

			bc.Emit_Ret(0);

			bc.LoopTracker.Loops.RemoveLast();

			bc.SetNumVal(jump, bc.GetJumpPointForNextInstruction());
			bc.SetNumVal(meta, bc.GetJumpPointForLastInstruction() - meta);

			bc.PopSourceRef();

			return entryPoint;
		}

		/// <summary>
		/// Compiles the function. <paramref name="declaration"/>, or null, is the statement that stores it under
		/// its name, between the closure and the body.
		/// </summary>
		public int Compile(ByteCode bc, Statements.FunctionDefinitionStatement declaration, string friendlyName)
		{
			using (bc.EnterSource(m_Begin))
			{
				int closure = bc.Emit_Closure(Upvalues(), bc.GetJumpPointForNextInstruction());
				int ops = declaration != null ? declaration.CompileStore(bc) : 0;

				bc.SetNumVal(closure, closure + 2 + ops);
			}

			return CompileBody(bc, friendlyName);
		}


		public override void Compile(ByteCode bc)
		{
			Compile(bc, null, null);
		}
	}
}
