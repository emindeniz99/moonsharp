using MoonSharp.Interpreter.Tree.Statements;

namespace MoonSharp.Interpreter.Execution.Scopes
{
	internal class BuildTimeScopeFrame
	{
		BuildTimeScopeBlock m_ScopeTreeRoot;
		BuildTimeScopeBlock m_ScopeTreeHead;
		RuntimeScopeFrame m_ScopeFrame = new RuntimeScopeFrame();

		public bool HasVarArgs { get; private set;}

		internal BuildTimeScopeFrame(bool hasVarArgs)
		{
			HasVarArgs = hasVarArgs;
			m_ScopeTreeHead = m_ScopeTreeRoot = new BuildTimeScopeBlock(null);
		}

		internal BuildTimeScopeBlock PushBlock()
		{
			return m_ScopeTreeHead = m_ScopeTreeHead.AddChild();
		}

		internal RuntimeScopeBlock PopBlock()
		{
			var tree = m_ScopeTreeHead;

			m_ScopeTreeHead.ResolveGotos();

			m_ScopeTreeHead = m_ScopeTreeHead.Parent;

			if (m_ScopeTreeHead == null)
				throw new InternalErrorException("Can't pop block - stack underflow");

			return tree.ScopeBlock;
		}

		internal RuntimeScopeFrame GetRuntimeFrameData()
		{
			if (m_ScopeTreeHead != m_ScopeTreeRoot)
				throw new InternalErrorException("Misaligned scope frames/blocks!");

			m_ScopeFrame.ToFirstBlock = m_ScopeTreeRoot.ScopeBlock.To;
			m_ScopeFrame.HasToBeClosed = m_ScopeTreeRoot.ScopeBlock.HasToBeClosed;

			return m_ScopeFrame;
		}

		internal SymbolRef Find(string name)
		{
			for (var tree = m_ScopeTreeHead; tree != null; tree = tree.Parent)
			{
				SymbolRef l = tree.Find(name);

				if (l != null)
					return l;
			}

			return null;
		}

		/// <summary>
		/// <see cref="Find(string)"/> where global declarations exist (Lua 5.5): a 'global name' hides the locals
		/// of the blocks around it, so the search ends there with <paramref name="declaredGlobal"/> set.
		/// </summary>
		internal SymbolRef Find(string name, out bool declaredGlobal, out bool isConst)
		{
			declaredGlobal = isConst = false;

			for (var tree = m_ScopeTreeHead; tree != null; tree = tree.Parent)
			{
				SymbolRef l = tree.Find(name);

				if (l != null || (declaredGlobal = tree.FindDeclaredGlobal(name, out isConst)))
					return l;
			}

			return null;
		}

		// The name under which 'global _ENV' is kept: the lookup of _ENV itself, which every global makes, must not find it.
		internal const string EnvDeclaredGlobal = "(_ENV)";

		/// <summary>Whether a block of this function has a local _ENV, before one that declared _ENV global.</summary>
		internal bool FindEnv(out bool declaredGlobal)
		{
			bool isConst;
			declaredGlobal = false;

			// The declaration first: the block of a chunk has the chunk's own _ENV.
			for (var tree = m_ScopeTreeHead; tree != null; tree = tree.Parent)
			{
				if (declaredGlobal = tree.FindDeclaredGlobal(EnvDeclaredGlobal, out isConst))
					return false;

				if (tree.Find(WellKnownSymbols.ENV) != null)
					return true;
			}

			return false;
		}

		/// <summary>
		/// For a name that no block declares: the innermost 'global *' of this function (1, or 2 when const)
		/// in <paramref name="collective"/>, and whether a 'global name' is in scope.
		/// </summary>
		internal void GlobalDeclarations(ref int collective, ref bool named)
		{
			for (var tree = m_ScopeTreeHead; tree != null && collective == 0; tree = tree.Parent)
			{
				collective = tree.CollectiveGlobal;
				named |= tree.HasNamedGlobal;
			}
		}

		/// <summary>The table of a named vararg parameter ('...t', Lua 5.5), or null.</summary>
		internal SymbolRef VarArgTable { get; set; }

		internal BuildTimeScopeBlock CurrentBlock
		{
			get { return m_ScopeTreeHead; }
		}

		internal SymbolRef DefineLocal(string name)
		{
			return m_ScopeTreeHead.Define(name);
		}

		internal SymbolRef TryDefineLocal(string name)
		{
			return m_ScopeTreeHead.Define(name);
		}

		internal void ResolveLRefs()
		{
			m_ScopeTreeRoot.ResolveGotos();

			m_ScopeTreeRoot.ResolveLRefs(this);
		}

		internal int AllocVar(SymbolRef var)
		{
			var.i_Index = m_ScopeFrame.DebugSymbols.Count;
			m_ScopeFrame.DebugSymbols.Add(var);
			return var.i_Index;
		}

		internal int GetPosForNextVar()
		{
			return m_ScopeFrame.DebugSymbols.Count;
		}

		internal void DefineLabel(LabelStatement label, bool uniqueInFunction)
		{
			m_ScopeTreeHead.DefineLabel(label, uniqueInFunction);
		}

		/// <summary>
		/// False when no loop of the function is around the statement.
		/// </summary>
		internal bool RegisterContinue(Tree.Token token)
		{
			var tree = m_ScopeTreeHead;

			while (tree != null && !tree.IsLoop)
				tree = tree.Parent;

			if (tree != null)
				tree.RegisterContinue(token);

			return tree != null;
		}

		internal void RegisterGoto(GotoStatement gotostat)
		{
			m_ScopeTreeHead.RegisterGoto(gotostat);
		}
	}
}
