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


		internal BuildTimeScopeBlock AddChild()
		{
			BuildTimeScopeBlock block = new BuildTimeScopeBlock(this);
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

		internal SymbolRef Define(string name)
		{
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

		internal void DefineLabel(LabelStatement label)
		{
			if (m_LocalLabels == null)
				m_LocalLabels = new Dictionary<string, LabelStatement>();

			if (m_LocalLabels.ContainsKey(label.Label))
			{
				throw new SyntaxErrorException(label.NameToken, "label '{0}' already defined on line {1}", label.Label, m_LocalLabels[label.Label].SourceRef.FromLine);
			}
			else
			{
				m_LocalLabels.Add(label.Label, label);
				label.SetDefinedVars(m_DefinedNames != null ? m_DefinedNames.Count : 0, m_LastDefinedName);
			}
		}

		internal void RegisterGoto(GotoStatement gotostat)
		{
			if (m_PendingGotos == null)
				m_PendingGotos = new List<GotoStatement>();

			m_PendingGotos.Add(gotostat);
			gotostat.SetDefinedVars(m_DefinedNames != null ? m_DefinedNames.Count : 0, m_LastDefinedName);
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
							"<goto {0}> at line {1} jumps into the scope of local '{2}'", gotostat.Label, 
							gotostat.GotoToken.FromLine,
							label.LastDefinedVarName);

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
