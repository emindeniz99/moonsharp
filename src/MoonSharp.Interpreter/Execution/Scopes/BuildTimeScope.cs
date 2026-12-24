using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter.Execution.Scopes;
using MoonSharp.Interpreter.Tree.Statements;

namespace MoonSharp.Interpreter.Execution
{
	internal class BuildTimeScope
	{
		List<BuildTimeScopeFrame> m_Frames = new List<BuildTimeScopeFrame>();
		List<IClosureBuilder> m_ClosureBuilders = new List<IClosureBuilder>();


		public void PushFunction(IClosureBuilder closureBuilder, bool hasVarArgs)
		{
			m_ClosureBuilders.Add(closureBuilder);
			m_Frames.Add(new BuildTimeScopeFrame(hasVarArgs));
		}

		// The blocks of the 'repeat' statements whose conditions are being parsed: more than one when a function in
		// a condition has a 'repeat' of its own.
		internal readonly List<BuildTimeScopeBlock> UntilBlocks = new List<BuildTimeScopeBlock>();

		private void CheckContinue(SymbolRef local)
		{
			foreach (BuildTimeScopeBlock block in UntilBlocks)
				block.CheckContinue(local);
		}

		public void PushBlock()
		{
			m_Frames.Last().PushBlock();
		}

		/// <summary>
		/// Pushes the block of a loop, which 'continue' ends an iteration of.
		/// </summary>
		public BuildTimeScopeBlock PushLoopBlock()
		{
			BuildTimeScopeBlock block = m_Frames.Last().PushBlock();
			block.IsLoop = true;
			return block;
		}

		public bool RegisterContinue(Tree.Token token)
		{
			return m_Frames.Last().RegisterContinue(token);
		}

		public RuntimeScopeBlock PopBlock()
		{
			return m_Frames.Last().PopBlock();
		}

		public RuntimeScopeFrame PopFunction()
		{
			var last = m_Frames.Last();
			last.ResolveLRefs();
			m_Frames.RemoveAt(m_Frames.Count - 1);

			m_ClosureBuilders.RemoveAt(m_ClosureBuilders.Count - 1);

			return last.GetRuntimeFrameData();
		}


		// A global declaration of Lua 5.5 was made in this chunk: names are looked up with them in mind.
		bool m_GlobalDeclarations;

		/// <summary>'global name' in the current block, or 'global *' when <paramref name="name"/> is null.</summary>
		internal void DeclareGlobal(string name, bool isConst)
		{
			m_GlobalDeclarations = true;
			CurrentBlock.DeclareGlobal(name, isConst);
		}

		/// <summary>
		/// <see cref="Find(string)"/> for a name the script wrote: a syntax error when global declarations
		/// are in scope and none of them covers the name.
		/// </summary>
		internal SymbolRef Find(Tree.Token name)
		{
			SymbolRef symbol = Find(name.Text);

			if (symbol == null)
				throw new SyntaxErrorException(name, "variable '{0}' not declared", name.Text);

			return symbol;
		}

		// Find with global declarations (lparser.c, searchvar and buildvar). Null for an undeclared name.
		SymbolRef FindWithGlobalDeclarations(string name)
		{
			bool declared = false, isConst = false;
			SymbolRef symbol = null;

			for (int i = m_Frames.Count - 1; i >= 0 && symbol == null && !declared; i--)
			{
				symbol = m_Frames[i].Find(name, out declared, out isConst);

				if (symbol != null && i < m_Frames.Count - 1)
					symbol = CreateUpValue(this, symbol, i, m_Frames.Count - 2);
			}

			if (symbol != null)
				return symbol;

			if (!declared)
			{
				int collective = 0;
				bool named = false;

				for (int i = m_Frames.Count - 1; i >= 0 && collective == 0; i--)
					m_Frames[i].GlobalDeclarations(ref collective, ref named);

				if (collective == 0 && named)
					return null;

				isConst = collective == 2;
			}

			SymbolRef global = CreateGlobalReference(name);
			global.i_Const = isConst;
			return global;
		}

		/// <summary>The table of the named vararg parameter of the function being parsed, or null.</summary>
		internal SymbolRef CurrentVarArgTable
		{
			get { return m_Frames.Last().VarArgTable; }
			set { m_Frames.Last().VarArgTable = value; }
		}

		public SymbolRef Find(string name)
		{
			if (m_GlobalDeclarations && name != WellKnownSymbols.ENV)
				return FindWithGlobalDeclarations(name);

			SymbolRef local = m_Frames.Last().Find(name);

			if (local != null)
			{
				CheckContinue(local);
				return local;
			}

			for (int i = m_Frames.Count - 2; i >= 0; i--)
			{
				SymbolRef symb = m_Frames[i].Find(name);

				if (symb != null)
				{
					CheckContinue(symb);
					symb = CreateUpValue(this, symb, i, m_Frames.Count - 2);
						
					if (symb != null)
						return symb;
				}
			}

			return CreateGlobalReference(name);
		}

		public SymbolRef CreateGlobalReference(string name)
		{
			if (name == WellKnownSymbols.ENV)
				throw new InternalErrorException("_ENV passed in CreateGlobalReference");

			SymbolRef env = Find(WellKnownSymbols.ENV);
			return SymbolRef.Global(name, env);
		}


		public void ForceEnvUpValue()
		{
			Find(WellKnownSymbols.ENV);
		}

		private SymbolRef CreateUpValue(BuildTimeScope buildTimeScope, SymbolRef symb, int closuredFrame, int currentFrame)
		{
			// it's a 0-level upvalue. Just create it and we're done.
			if (closuredFrame == currentFrame)
				return m_ClosureBuilders[currentFrame + 1].CreateUpvalue(this, symb);

			SymbolRef upvalue = CreateUpValue(buildTimeScope, symb, closuredFrame, currentFrame - 1);

			return m_ClosureBuilders[currentFrame + 1].CreateUpvalue(this, upvalue);
		}

		public SymbolRef DefineLocal(string name)
		{
			return m_Frames.Last().DefineLocal(name);
		}

		public SymbolRef TryDefineLocal(string name)
		{
			return m_Frames.Last().TryDefineLocal(name);
		}

		/// <summary>The innermost block of the function being parsed.</summary>
		internal BuildTimeScopeBlock CurrentBlock
		{
			get { return m_Frames.Last().CurrentBlock; }
		}

		public bool CurrentFunctionHasVarArgs()
		{
			return m_Frames.Last().HasVarArgs;
		}

		internal void DefineLabel(LabelStatement label, bool uniqueInFunction)
		{
			m_Frames.Last().DefineLabel(label, uniqueInFunction);
		}

		internal void RegisterGoto(GotoStatement gotostat)
		{
			m_Frames.Last().RegisterGoto(gotostat);
		}

	}
}
