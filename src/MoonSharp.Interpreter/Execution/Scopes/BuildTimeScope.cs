using System.Collections.Generic;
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
			m_Frames.Add(new BuildTimeScopeFrame(this, hasVarArgs));
		}

		// The blocks of the functions that are parsed, for the next ones: a block takes 200 bytes with its first locals.
		BuildTimeScopeBlock m_FreeBlocks;

		internal BuildTimeScopeBlock NewBlock(BuildTimeScopeBlock parent)
		{
			BuildTimeScopeBlock block = m_FreeBlocks;

			if (block == null)
				block = new BuildTimeScopeBlock();
			else
				m_FreeBlocks = block.TakeFree();

			block.Begin(parent);
			return block;
		}

		internal void Free(BuildTimeScopeBlock root)
		{
			m_FreeBlocks = root.Free(m_FreeBlocks);
		}

		// The blocks of the 'repeat' statements whose conditions are being parsed: more than one when a function in
		// a condition has a 'repeat' of its own.
		internal readonly List<BuildTimeScopeBlock> UntilBlocks = new List<BuildTimeScopeBlock>();

		private void CheckContinue(SymbolRef local)
		{
			for (int i = 0; i < UntilBlocks.Count; i++)
				UntilBlocks[i].CheckContinue(local);
		}

		public void PushBlock()
		{
			m_Frames[m_Frames.Count - 1].PushBlock();
		}

		/// <summary>
		/// Pushes the block of a loop, which 'continue' ends an iteration of.
		/// </summary>
		public BuildTimeScopeBlock PushLoopBlock()
		{
			BuildTimeScopeBlock block = m_Frames[m_Frames.Count - 1].PushBlock();
			block.IsLoop = true;
			return block;
		}

		public bool IsInLoop
		{
			get { return m_Frames[m_Frames.Count - 1].CurrentLoop != null; }
		}

		public bool RegisterContinue(Tree.Token token)
		{
			return m_Frames[m_Frames.Count - 1].RegisterContinue(token);
		}

		public RuntimeScopeBlock PopBlock()
		{
			return m_Frames[m_Frames.Count - 1].PopBlock();
		}

		public RuntimeScopeFrame PopFunction()
		{
			var last = m_Frames[m_Frames.Count - 1];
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
			CurrentBlock.DeclareGlobal(name == WellKnownSymbols.ENV ? BuildTimeScopeFrame.EnvDeclaredGlobal : name, isConst);
		}

		/// <summary>
		/// <see cref="Find(string)"/> for a name the script wrote: a syntax error when global declarations
		/// are in scope and none of them covers the name.
		/// </summary>
		internal SymbolRef Find(Tree.Token name)
		{
			// Every global is a field of _ENV, so a script that declared _ENV itself global can reach none.
			SymbolRef symbol = name.Text == WellKnownSymbols.ENV && m_GlobalDeclarations && EnvIsDeclaredGlobal() ? null : Find(name.Text);

			if (symbol == null && name.Text != WellKnownSymbols.ENV)
				throw new SyntaxErrorException(name, "variable '{0}' not declared", name.Text);

			if (symbol == null || (m_GlobalDeclarations && symbol.Type == SymbolRefType.Global && EnvIsDeclaredGlobal()))
				throw new SyntaxErrorException(name, "{0} is global when accessing variable '{1}'", WellKnownSymbols.ENV, name.Text);

			return symbol;
		}

		// Whether 'global _ENV' is in scope, with no local _ENV inside it.
		bool EnvIsDeclaredGlobal()
		{
			bool declared = false;

			for (int i = m_Frames.Count - 1; i >= 0 && !declared; i--)
			{
				if (m_Frames[i].FindEnv(out declared))
					return false;
			}

			return declared;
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

			if (isConst)
				MarkConst(global);

			return global;
		}

		// The symbols the script cannot assign to (Lua 5.4's <const> and <close>, the control variable of a loop in
		// Lua 5.5). Kept here and not in the symbol, which a Lua 5.2 script would pay for in every load.
		DataStructs.KeySet<SymbolRef> m_Consts;

		internal void MarkConst(SymbolRef symbol)
		{
			if (m_Consts == null)
				m_Consts = new DataStructs.KeySet<SymbolRef>();

			m_Consts.Add(symbol);
		}

		internal bool IsConst(SymbolRef symbol)
		{
			return m_Consts != null && m_Consts.Contains(symbol);
		}

		/// <summary>The table of the named vararg parameter of the function being parsed, or null.</summary>
		internal SymbolRef CurrentVarArgTable
		{
			get { return m_Frames[m_Frames.Count - 1].VarArgTable; }
			set { m_Frames[m_Frames.Count - 1].VarArgTable = value; }
		}

		public SymbolRef Find(string name)
		{
			if (m_GlobalDeclarations && name != WellKnownSymbols.ENV)
				return FindWithGlobalDeclarations(name);

			SymbolRef local = m_Frames[m_Frames.Count - 1].Find(name);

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


		/// <summary>
		/// _ENV as the function that is being parsed has it: the local, or null when it comes from a function around it.
		/// </summary>
		internal SymbolRef FindLocalEnv(out IClosureBuilder function)
		{
			function = m_ClosureBuilders[m_ClosureBuilders.Count - 1];
			return m_Frames[m_Frames.Count - 1].Find(WellKnownSymbols.ENV);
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
			return m_Frames[m_Frames.Count - 1].DefineLocal(name);
		}

		public SymbolRef TryDefineLocal(string name)
		{
			return m_Frames[m_Frames.Count - 1].TryDefineLocal(name);
		}

		/// <summary>The innermost block of the function being parsed.</summary>
		internal BuildTimeScopeBlock CurrentBlock
		{
			get { return m_Frames[m_Frames.Count - 1].CurrentBlock; }
		}

		public bool CurrentFunctionHasVarArgs()
		{
			return m_Frames[m_Frames.Count - 1].HasVarArgs;
		}

		internal void DefineLabel(LabelStatement label, bool uniqueInFunction)
		{
			m_Frames[m_Frames.Count - 1].DefineLabel(label, uniqueInFunction);
		}

		internal void RegisterGoto(GotoStatement gotostat)
		{
			m_Frames[m_Frames.Count - 1].RegisterGoto(gotostat);
		}

	}
}
