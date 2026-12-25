using System;
using System.Collections.Generic;
using MoonSharp.Interpreter.Tree;
using MoonSharp.Interpreter.Tree.Statements;

namespace MoonSharp.Interpreter.Execution.Scopes
{
	internal class BuildTimeScopeBlock
	{
		internal BuildTimeScopeBlock Parent { get; private set; }
		// The blocks inside this one, in their order: the first, the last and, of each, the one after it.
		BuildTimeScopeBlock m_FirstChild, m_LastChild, m_NextSibling;

		internal RuntimeScopeBlock ScopeBlock { get; private set; }

		// The locals of the block in the order of their definitions, or null: many blocks define none. One that a
		// later local of its name or a 'global' hides keeps its place and has no name here.
		struct Local
		{
			public string Name;
			public SymbolRef Symbol;
		}

		Local[] m_Locals;
		int m_LocalCount;
		// The places of the locals by their names, once the block has more than IndexFrom: comparing every name
		// would cost a source with thousands of locals a time that grows with their square.
		Dictionary<string, int> m_LocalIndex;
		const int IndexFrom = 16;

		// Of the block of a loop: its first 'continue', and how many locals were defined there. An object of its
		// own, so that the blocks without one, nearly all, are 40 bytes smaller.
		sealed class Continue
		{
			public Token Token;
			public int Defined;
		}

		internal bool IsLoop;
		Continue m_Continue;

		internal void RegisterContinue(Token token)
		{
			if (m_Continue == null)
				m_Continue = new Continue { Token = token, Defined = m_LocalCount };
		}

		/// <summary>
		/// Fails when a 'continue' of this loop jumps over the definition of <paramref name="local"/>, which the
		/// condition after 'until' reads.
		/// </summary>
		internal void CheckContinue(SymbolRef local)
		{
			if (m_Continue == null)
				return;

			for (int i = m_Continue.Defined; i < m_LocalCount; i++)
				if (m_Locals[i].Symbol == local)
					throw new SyntaxErrorException(m_Continue.Token,
						"<continue> at line {0} jumps over the local '{1}' that the condition of the loop uses", m_Continue.Token.FromLine, local.Name);
		}



		/// <summary>Hides the local of this name: no later search finds it.</summary>
		internal void Rename(string name)
		{
			m_Locals[IndexOf(name)].Name = null;

			if (m_LocalIndex != null)
				m_LocalIndex.Remove(name);
		}

		// The rare cases are methods of their own: il2cpp sets up what a method uses when it runs first, also what is behind an 'if'.
		int IndexInMap(string name)
		{
			int found;
			return m_LocalIndex.TryGetValue(name, out found) ? found : -1;
		}

		void HideGlobal(string name)
		{
			m_Globals.Remove(name);
		}

		void AddToMap(string name)
		{
			m_LocalIndex[name] = m_LocalCount;
		}

		int IndexOf(string name)
		{
			if (m_LocalIndex != null)
			{
				return IndexInMap(name);
			}

			// From the end: of two parameters with one name, the later one is meant.
			for (int i = m_LocalCount - 1; i >= 0; i--)
			{
				string local = m_Locals[i].Name;

				// Names of one load are one string each, and most others differ in their length: few are compared.
				if ((object)local == name || (local != null && local.Length == name.Length && local == name))
					return i;
			}

			return -1;
		}

		internal void Begin(BuildTimeScopeBlock parent)
		{
			Parent = parent;
			ScopeBlock = new RuntimeScopeBlock();
		}

		/// <summary>
		/// Puts this block and those inside it before the free ones, as they were before Begin, and returns the first. A
		/// field that is new in this class has to be here too. Most are null already, and a store of null costs on IL2CPP.
		/// </summary>
		internal BuildTimeScopeBlock Free(BuildTimeScopeBlock free)
		{
			for (BuildTimeScopeBlock child = m_FirstChild, next; child != null; child = next)
			{
				next = child.m_NextSibling;
				free = child.Free(free);
			}

			if (m_LocalCount > 0)
			{
				Array.Clear(m_Locals, 0, m_LocalCount);
				m_LocalCount = 0;
				m_LocalIndex = null;
				m_LastDefinedName = null;
			}

			if (m_FirstChild != null)
				m_FirstChild = m_LastChild = null;

			if (m_Continue != null)
				m_Continue = null;

			if (m_GlobalDeclarations != null)
			{
				m_GlobalDeclarations = null;
				m_Globals = null;
				HasNamedGlobal = false;
				CollectiveGlobal = 0;
			}

			if (m_PendingGotos != null)
				m_PendingGotos = null;

			if (m_LocalLabels != null)
				m_LocalLabels = null;

			IsLoop = InsideToBeClosed = false;
			m_NextSibling = free;
			return this;
		}

		/// <summary>
		/// Takes this block, the first of the free ones, and returns the one after it.
		/// </summary>
		internal BuildTimeScopeBlock TakeFree()
		{
			BuildTimeScopeBlock next = m_NextSibling;
			m_NextSibling = null;
			return next;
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

		internal BuildTimeScopeBlock AddChild(BuildTimeScope scope)
		{
			BuildTimeScopeBlock block = scope.NewBlock(this);
			block.InsideToBeClosed = InsideToBeClosed;

			if (m_LastChild == null)
				m_FirstChild = block;
			else
				m_LastChild.m_NextSibling = block;

			return m_LastChild = block;
		}

		internal SymbolRef Find(string name)
		{
			int i = m_LocalCount != 0 ? IndexOf(name) : -1;
			return i >= 0 ? m_Locals[i].Symbol : null;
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

			if (Find(name) != null)
				Rename(name);

			if (m_Globals == null)
				m_Globals = new Dictionary<string, int>();

			m_Globals[name] = isConst ? 1 : 0;
			HasNamedGlobal = true;
		}

		/// <summary>Whether the name is declared global in this block, and const.</summary>
		internal bool FindDeclaredGlobal(string name, out bool isConst)
		{
			isConst = false;
			return m_Globals != null && FindInGlobals(name, out isConst);
		}

		bool FindInGlobals(string name, out bool isConst)
		{
			int constant;
			bool found = m_Globals.TryGetValue(name, out constant);
			isConst = found && constant != 0;
			return found;
		}

		internal SymbolRef Define(string name)
		{
			// A local hides a global declaration of its name made before it in the block.
			if (m_Globals != null)
				HideGlobal(name);

			SymbolRef l = SymbolRef.Local(name, -1);

			// It also hides a local of its name in the block.
			int hidden = m_LocalCount != 0 ? IndexOf(name) : -1;

			if (hidden >= 0)
				m_Locals[hidden].Name = null;

			if (m_Locals == null)
				m_Locals = new Local[4];
			else if (m_LocalCount == m_Locals.Length)
				Array.Resize(ref m_Locals, m_LocalCount * 2);

			if (m_LocalIndex != null)
				AddToMap(name);
			else if (m_LocalCount == IndexFrom)
				IndexLocals(name);

			m_Locals[m_LocalCount].Name = name;
			m_Locals[m_LocalCount++].Symbol = l;
			m_LastDefinedName = name;
			return l;
		}

		void IndexLocals(string name)
		{
			m_LocalIndex = new Dictionary<string, int>();

			for (int i = 0; i < m_LocalCount; i++)
				if (m_Locals[i].Name != null)
					m_LocalIndex[m_Locals[i].Name] = i;

			m_LocalIndex[name] = m_LocalCount;
		}

		internal int ResolveLRefs(BuildTimeScopeFrame buildTimeScopeFrame)
		{
			int firstVal = -1;
			int lastVal = buildTimeScopeFrame.GetPosForNextVar() - 1;

			for (int i = 0; i < m_LocalCount; i++)
			{
				int pos = buildTimeScopeFrame.AllocVar(m_Locals[i].Symbol);

				if (firstVal < 0)
					firstVal = pos;

				lastVal = pos;
			}

			this.ScopeBlock.From = firstVal;
			this.ScopeBlock.ToInclusive = this.ScopeBlock.To = lastVal;

			if (firstVal < 0)
			{
				this.ScopeBlock.From = buildTimeScopeFrame.GetPosForNextVar();
				this.ScopeBlock.ToInclusive = this.ScopeBlock.To = this.ScopeBlock.From - 1;
			}

			for (BuildTimeScopeBlock child = m_FirstChild; child != null; child = child.m_NextSibling)
				this.ScopeBlock.ToInclusive = Math.Max(this.ScopeBlock.ToInclusive, child.ResolveLRefs(buildTimeScopeFrame));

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
			label.SetDefinedVars(m_LocalCount, m_LastDefinedName, m_GlobalDeclarations != null ? m_GlobalDeclarations.Count : 0);
		}

		internal void RegisterGoto(GotoStatement gotostat)
		{
			if (m_PendingGotos == null)
				m_PendingGotos = new List<GotoStatement>();

			m_PendingGotos.Add(gotostat);
			gotostat.SetDefinedVars(m_LocalCount, m_LastDefinedName);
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
