using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Tree;

namespace MoonSharp.Interpreter.Execution
{
	/// <summary>
	/// A stack of the items that wait for the end of their list. One array type for each kind of item: copying
	/// from an object[] into a typed array checks every element, 900 instructions for a list on Mono.
	/// </summary>
	struct WaitingList<T> where T : class
	{
		T[] m_Items;
		public int Count;

		public void Add(T item)
		{
			if (m_Items == null)
				m_Items = new T[16];
			else if (Count == m_Items.Length)
				System.Array.Resize(ref m_Items, Count * 2);

			m_Items[Count++] = item;
		}

		public T this[int index]
		{
			get { return m_Items[index]; }
		}

		/// <summary>The items from number <paramref name="first"/> on, which wait no longer.</summary>
		public T[] Take(int first)
		{
			T[] items = new T[Count - first];

			// Most lists have one or two items, and Array.Copy takes 130 instructions on Mono before it copies. With
			// more items, the check of each store into a T[] costs .NET more than the call.
			if (items.Length > 2)
				System.Array.Copy(m_Items, first, items, 0, items.Length);
			else
				for (int i = 0; i < items.Length; i++)
					items[i] = m_Items[first + i];

			Release(first);
			return items;
		}

		public void Release(int first)
		{
			while (Count > first)
				m_Items[--Count] = null;
		}
	}

	sealed class ScriptLoadingContext
	{
		public Script Script { get; private set; }
		public BuildTimeScope Scope { get; set; }
		// The places that can have a breakpoint: SourceText.Refs gets them when the source is parsed.
		public DataStructs.GrowingArray<SourceRef> Refs { get; set; }
		// The first 'break' that no loop is around.
		public SourceRef BreakOutsideLoop;
		public bool IsDynamicExpression { get; set; }
		public Lexer Lexer { get; set; }
		// For a text that can be exchanged while the script lives (ScriptOptions.HotReload); else null.
		public Reload.HotSource Hot;

		// Nesting of the expressions and blocks being parsed. After an error the context is dropped, so nothing
		// needs to leave its level.
		int m_SyntaxDepth;

		// Levels between two probes of the stack (Processor.HasStackLeft). A level takes up to 0.7 KB on Mono, with the
		// compiler's own recursion, so these take less than 12 KB of the 32 KB that a probe leaves for them.
		const int LevelsPerProbe = 16;

		// The lowest level since the last probe. The stack was longer then than it is at that level now, so only
		// the levels above it are new. Before a first probe at level 8: as if there was one 16 levels below.
		int m_LowestLevel = 8 - LevelsPerProbe;

		// The operands and operators of the chains that are being parsed (BinaryOperatorExpression.ChainItem).
		internal Tree.Expressions.BinaryOperatorExpression.ChainItem[] Chain;
		internal int ChainCount;

		// The items of the lists that are being parsed: the arguments of a call, the statements of a block, the names
		// of a local statement. Those of a list inside another stand above it. A list is then one array of its
		// exact length.
		public WaitingList<Expression> Expressions;
		public WaitingList<Statement> Statements;
		public WaitingList<string> Names;

		// Where the call that was parsed last stands. Only one that is a statement gets an object for it (PlaceOfCall).
		int m_CallLine, m_CallCol, m_CallEndLine, m_CallEndCol;

		public void SetCall(in Token from, int endLine, int endCol)
		{
			m_CallLine = from.FromLine;
			m_CallCol = from.FromCol;
			m_CallEndLine = endLine;
			m_CallEndCol = endCol;
		}

		public SourceRef PlaceOfCall()
		{
			return new SourceRef(Lexer.Current.SourceId, m_CallCol, m_CallEndCol, m_CallLine, m_CallEndLine, true);
		}

		// Calls parsed so far, without those in the bodies of functions already parsed (TableConstructor).
		public int CallCount;

		public void EnterSyntaxLevel()
		{
			bool probe = ++m_SyntaxDepth - m_LowestLevel >= LevelsPerProbe;

			if (probe)
				m_LowestLevel = m_SyntaxDepth;

			if (m_SyntaxDepth > VM.Processor.MAX_NATIVE_NESTING || !VM.Processor.HasStackLeft(probe, m_SyntaxDepth))
				throw new SyntaxErrorException(Lexer.Current, "chunk has too many syntax levels");
		}

		public void LeaveSyntaxLevel()
		{
			if (--m_SyntaxDepth < m_LowestLevel)
				m_LowestLevel = m_SyntaxDepth;
		}

		/// <summary>
		/// Counts the time that an error takes to leave the parser, for the interrupt handler: that of an error at run
		/// time, and more for each level, which is several calls of C#. A script can load a wrong text in a loop.
		/// </summary>
		public void CountFailure()
		{
			Script.MainProcessor.CountLoadWork(1000 + 50 * m_SyntaxDepth);
		}

		/// <summary>The variable of a local statement.</summary>
		public SymbolRef DefineVariable(string name)
		{
			SymbolRef variable = Scope.DefineLocal(name);

			if (Hot != null && Scope.IsAtTop)
				Hot.Define(variable);

			return variable;
		}

		public ScriptLoadingContext(Script s)
		{
			Script = s;
		}

	}
}
