using System;
using System.Collections.Generic;
using MoonSharp.Interpreter.Tree;
using MoonSharp.Interpreter.Tree.Statements;

namespace MoonSharp.Interpreter.Execution.Scopes
{
	internal class BuildTimeScopeBlock
	{
		internal BuildTimeScopeBlock Parent { get; private set; }
		// The blocks inside this one, or null: most blocks have none.
		List<BuildTimeScopeBlock> m_ChildNodes;

		internal RuntimeScopeBlock ScopeBlock { get; private set; }

		// The locals of the block, or null: many blocks define none.
		Dictionary<string, SymbolRef> m_DefinedNames;

		// Of the block of a loop: its first 'continue', and the locals that were defined there.
		internal bool IsLoop;
		Token m_Continue;
		HashSet<SymbolRef> m_DefinedAtContinue;

		internal void RegisterContinue(Token token)
		{
			if (!m_Continue.HasValue)
			{
				m_Continue = token;
				m_DefinedAtContinue = m_DefinedNames != null ? new HashSet<SymbolRef>(m_DefinedNames.Values) : new HashSet<SymbolRef>();
			}
		}

		/// <summary>
		/// Fails when a 'continue' of this loop jumps over the definition of <paramref name="local"/>, which the
		/// condition after 'until' reads.
		/// </summary>
		internal void CheckContinue(SymbolRef local)
		{
			if (m_Continue.HasValue && m_DefinedNames != null && m_DefinedNames.ContainsValue(local) && !m_DefinedAtContinue.Contains(local))
				throw new SyntaxErrorException(m_Continue,
					"<continue> at line {0} jumps over the local '{1}' that the condition of the loop uses", m_Continue.FromLine, local.Name);
		}



		internal void Rename(string name)
		{
			SymbolRef sref = m_DefinedNames[name];
			m_DefinedNames.Remove(name);
			m_DefinedNames.Add(string.Format("@{0}_{1}", name, Guid.NewGuid().ToString("N")), sref);
		}

		internal BuildTimeScopeBlock(BuildTimeScopeBlock parent)
		{
			Parent = parent;
			ScopeBlock = new RuntimeScopeBlock();
		}


		/// <summary>
		/// Whether code here runs while a value waits to be closed: after a &lt;close&gt; variable of this block or
		/// of one around it, or inside a generic for of Lua 5.5 (lparser.c, insidetbc). A return, a goto and a
		/// break from here close first.
		/// </summary>
		internal bool InsideToBeClosed { get; set; }

		/// <summary>A &lt;close&gt; variable was declared in this block.</summary>
		internal void MarkToBeClosed()
		{
			InsideToBeClosed = true;

			for (BuildTimeScopeBlock block = this; block != null; block = block.Parent)
				block.ScopeBlock.HasToBeClosed = true;
		}

		internal BuildTimeScopeBlock AddChild()
		{
			BuildTimeScopeBlock block = new BuildTimeScopeBlock(this);
			block.InsideToBeClosed = InsideToBeClosed;

			if (m_ChildNodes == null)
				m_ChildNodes = new List<BuildTimeScopeBlock>();

			m_ChildNodes.Add(block);
			return block;
		}

		internal SymbolRef Find(string name)
		{
			SymbolRef found = null;

			if (m_DefinedNames != null)
				m_DefinedNames.TryGetValue(name, out found);

			return found;
		}

		// The global declarations of Lua 5.5 in this block: the names of 'global x', each with whether it is
		// const, 1 or 0 (as a bool it would be 18 KB of code in an IL2CPP player); whether one was ever made here; and the last 'global *' (1) or 'global <const> *' (2).
		Dictionary<string, int> m_Globals;
		internal bool HasNamedGlobal { get; private set; }
		internal int CollectiveGlobal { get; private set; }

		/// <summary>'global name', or 'global *' when <paramref name="name"/> is null. Hides a local of the name.</summary>
		List<string> m_GlobalDeclarations;

		internal void DeclareGlobal(string name, bool isConst)
		{
			// In the order of the declarations, for a goto that jumps over one.
			if (m_GlobalDeclarations == null)
				m_GlobalDeclarations = new List<string>();

			m_GlobalDeclarations.Add(name ?? "*");

			if (name == null)
			{
				CollectiveGlobal = isConst ? 2 : 1;
				return;
			}

			if (m_DefinedNames != null && m_DefinedNames.ContainsKey(name))
				Rename(name);

			if (m_Globals == null)
				m_Globals = new Dictionary<string, int>();

			m_Globals[name] = isConst ? 1 : 0;
			HasNamedGlobal = true;
		}

		/// <summary>Whether the name is declared global in this block, and const.</summary>
		internal bool FindDeclaredGlobal(string name, out bool isConst)
		{
			int constant = 0;
			bool found = m_Globals != null && m_Globals.TryGetValue(name, out constant);
			isConst = constant != 0;
			return found;
		}

		internal SymbolRef Define(string name)
		{
			// A local hides a global declaration of its name made before it in the block.
			if (m_Globals != null)
				m_Globals.Remove(name);

			SymbolRef l = SymbolRef.Local(name, -1);
			if (m_DefinedNames == null)
				m_DefinedNames = new Dictionary<string, SymbolRef>();

			m_DefinedNames.Add(name, l);
			m_LastDefinedName = name;
			return l;
		}

		internal int ResolveLRefs(BuildTimeScopeFrame buildTimeScopeFrame)
		{
			int firstVal = -1;
			int lastVal = buildTimeScopeFrame.GetPosForNextVar() - 1;

			if (m_DefinedNames != null)
			{
				foreach (SymbolRef lref in m_DefinedNames.Values)
				{
					int pos = buildTimeScopeFrame.AllocVar(lref);

					if (firstVal < 0)
						firstVal = pos;

					lastVal = pos;
				}
			}

			this.ScopeBlock.From = firstVal;
			this.ScopeBlock.ToInclusive = this.ScopeBlock.To = lastVal;

			if (firstVal < 0)
			{
				this.ScopeBlock.From = buildTimeScopeFrame.GetPosForNextVar();
				this.ScopeBlock.ToInclusive = this.ScopeBlock.To = this.ScopeBlock.From - 1;
			}

			if (m_ChildNodes != null)
			{
				foreach (var child in m_ChildNodes)
				{
					this.ScopeBlock.ToInclusive = Math.Max(this.ScopeBlock.ToInclusive, child.ResolveLRefs(buildTimeScopeFrame));
				}
			}

			if (m_LocalLabels != null)
				foreach (var label in m_LocalLabels.Values)
					label.SetScope(this.ScopeBlock);

			return this.ScopeBlock.ToInclusive;
		}


		List<GotoStatement> m_PendingGotos;
		Dictionary<string, LabelStatement> m_LocalLabels;
		string m_LastDefinedName;

		/// <summary>
		/// Defines a label of this block. <paramref name="uniqueInFunction"/>: since Lua 5.4 a label cannot
		/// repeat one that is visible from here, in a block around this one.
		/// </summary>
		internal void DefineLabel(LabelStatement label, bool uniqueInFunction)
		{
			if (m_LocalLabels == null)
				m_LocalLabels = new Dictionary<string, LabelStatement>();

			for (BuildTimeScopeBlock block = this; block != null; block = uniqueInFunction ? block.Parent : null)
			{
				if (block.m_LocalLabels != null && block.m_LocalLabels.ContainsKey(label.Label))
					throw new SyntaxErrorException(label.NameToken, "label '{0}' already defined on line {1}", label.Label, block.m_LocalLabels[label.Label].SourceRef.FromLine);
			}

			m_LocalLabels.Add(label.Label, label);
			label.SetDefinedVars(m_DefinedNames != null ? m_DefinedNames.Count : 0, m_LastDefinedName, m_GlobalDeclarations != null ? m_GlobalDeclarations.Count : 0);
		}

		internal void RegisterGoto(GotoStatement gotostat)
		{
			if (m_PendingGotos == null)
				m_PendingGotos = new List<GotoStatement>();

			m_PendingGotos.Add(gotostat);
			gotostat.SetDefinedVars(m_DefinedNames != null ? m_DefinedNames.Count : 0, m_LastDefinedName);
			gotostat.DeclaredGlobals = m_GlobalDeclarations != null ? m_GlobalDeclarations.Count : 0;
		}

		internal void ResolveGotos()
		{
			if (m_PendingGotos == null)
				return;

			foreach (GotoStatement gotostat in m_PendingGotos)
			{
				LabelStatement label;

				if (m_LocalLabels != null && m_LocalLabels.TryGetValue(gotostat.Label, out label))
				{
					if (label.DefinedVarsCount > gotostat.DefinedVarsCount)
						throw new SyntaxErrorException(gotostat.GotoToken,
							"<goto {0}> at line {1} jumps into the scope of {3}'{2}'", gotostat.Label, 
							gotostat.GotoToken.FromLine,
							label.LastDefinedVarName, label.Lua55 ? "" : "local ");

					// The same for a declaration of globals (Lua 5.5), which Lua keeps in one list with the locals.
					if (label.DeclaredGlobals > gotostat.DeclaredGlobals)
						throw new SyntaxErrorException(gotostat.GotoToken, "<goto {0}> at line {1} jumps into the scope of '{2}'",
							gotostat.Label, gotostat.GotoToken.FromLine, m_GlobalDeclarations[gotostat.DeclaredGlobals]);

					label.RegisterGoto(gotostat);
				}
				else
				{
					if (Parent == null)
						throw new SyntaxErrorException(gotostat.GotoToken, "no visible label '{0}' for <goto> at line {1}", gotostat.Label,
							gotostat.GotoToken.FromLine);

					Parent.RegisterGoto(gotostat);
				}
			}

			m_PendingGotos.Clear();
		}
	}
}
