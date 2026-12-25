using MoonSharp.Interpreter.Tree.Expressions;
using MoonSharp.Interpreter.Tree.Statements;

namespace MoonSharp.Interpreter.Execution.Scopes
{
	internal sealed class BuildTimeScopeFrame
	{
		BuildTimeScopeBlock m_ScopeTreeRoot;
		BuildTimeScopeBlock m_ScopeTreeHead;
		internal readonly FunctionDefinitionExpression Function;
		readonly BuildTimeScope m_Scope;
		// The locals that the blocks define, and how many of them have their slot (ResolveLRefs).
		int m_Defined, m_Allocated;

		internal readonly bool HasVarArgs;

		internal BuildTimeScopeFrame(BuildTimeScope scope, FunctionDefinitionExpression function, bool hasVarArgs)
		{
			m_Scope = scope;
			Function = function;
			HasVarArgs = hasVarArgs;
			m_ScopeTreeHead = m_ScopeTreeRoot = scope.NewBlock(null);
		}

		internal BuildTimeScopeBlock PushBlock()
		{
			return m_ScopeTreeHead = m_ScopeTreeHead.AddChild(m_Scope);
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
			m_Defined++;
			return m_ScopeTreeHead.Define(name);
		}

		/// <summary>
		/// The function is parsed: its locals get their slots, and nobody asks its blocks any more.
		/// </summary>
		internal void End()
		{
			if (m_ScopeTreeHead != m_ScopeTreeRoot)
				throw new InternalErrorException("Misaligned scope frames/blocks!");

			m_ScopeTreeRoot.ResolveGotos();
			Function.Locals = m_Defined > 0 ? new SymbolRef[m_Defined] : DataStructs.NoItems<SymbolRef>.Array;
			m_ScopeTreeRoot.ResolveLRefs(this);
			Function.Closes = m_ScopeTreeRoot.ScopeBlock.HasToBeClosed;
			m_Scope.Free(m_ScopeTreeRoot);
		}

		internal void AllocVar(SymbolRef var)
		{
			Function.Locals[m_Allocated] = var;
			var.i_Index = m_Allocated++;
		}

		internal int GetPosForNextVar()
		{
			return m_Allocated;
		}

		internal void DefineLabel(LabelStatement label, bool uniqueInFunction)
		{
			m_ScopeTreeHead.DefineLabel(label, uniqueInFunction);
		}

		/// <summary>
		/// The block of the innermost loop of the function around the statement, or null.
		/// </summary>
		internal BuildTimeScopeBlock CurrentLoop
		{
			get
			{
				var tree = m_ScopeTreeHead;

				while (tree != null && !tree.IsLoop)
					tree = tree.Parent;

				return tree;
			}
		}

		/// <summary>
		/// False when no loop of the function is around the statement.
		/// </summary>
		internal bool RegisterContinue(Tree.Token token)
		{
			var loop = CurrentLoop;

			if (loop != null)
				loop.RegisterContinue(token);

			return loop != null;
		}

		internal void RegisterGoto(GotoStatement gotostat)
		{
			m_ScopeTreeHead.RegisterGoto(gotostat);
		}
	}
}
