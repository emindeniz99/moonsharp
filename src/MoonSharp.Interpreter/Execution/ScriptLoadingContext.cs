using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Tree;

namespace MoonSharp.Interpreter.Execution
{
	class ScriptLoadingContext
	{
		public Script Script { get; private set; }
		public BuildTimeScope Scope { get; set; }
		public SourceCode Source { get; set; }
		public bool Anonymous { get; set; }
		public bool IsDynamicExpression { get; set; }
		public Lexer Lexer { get; set; }
		// How many names the Script had before this load (NameTable).
		public int FirstName;

		// Nesting of the expressions and blocks being parsed. After an error the context is dropped, so nothing
		// needs to leave its level.
		int m_SyntaxDepth;

		// Levels between two probes of the stack (Processor.HasStackLeft). A level takes up to 0.7 KB on Mono, with the
		// compiler's own recursion, so these take less than 12 KB of the 32 KB that a probe leaves for them.
		const int LevelsPerProbe = 16;

		// The lowest level since the last probe. The stack was longer then than it is at that level now, so only
		// the levels above it are new. Before a first probe at level 8: as if there was one 16 levels below.
		int m_LowestLevel = 8 - LevelsPerProbe;

		// Values the loops around the statement being parsed keep on the value stack, within the current
		// function: 3 per numeric for (limit, step, counter), 1 per generic for (its iterator state). A goto
		// that leaves loops pops the difference (GotoStatement).
		public int LoopStackValues;

		// The operands and operators of the chains that are being parsed (BinaryOperatorExpression.ChainItem).
		internal Tree.Expressions.BinaryOperatorExpression.ChainItem[] Chain;
		internal int ChainCount;

		// The nodes and names of the lists that are being parsed: the arguments of a call, the statements of a
		// block. Those of a list inside another stand above it. A list is then one array of its exact length.
		object[] m_Waiting = new object[32];
		public int WaitingCount;

		public void Wait(object item)
		{
			if (WaitingCount == m_Waiting.Length)
				System.Array.Resize(ref m_Waiting, WaitingCount * 2);

			m_Waiting[WaitingCount++] = item;
		}

		public object Waiting(int index)
		{
			return m_Waiting[index];
		}

		/// <summary>The items that wait from number <paramref name="first"/> on, which wait no longer.</summary>
		public T[] Take<T>(int first) where T : class
		{
			T[] items = new T[WaitingCount - first];
			System.Array.Copy(m_Waiting, first, items, 0, items.Length);
			Release(first);
			return items;
		}

		public void Release(int first)
		{
			System.Array.Clear(m_Waiting, first, WaitingCount - first);
			WaitingCount = first;
		}

		// Calls parsed so far, without those in the bodies of functions already parsed (TableConstructor).
		public int CallCount;

		public void EnterSyntaxLevel()
		{
			bool probe = ++m_SyntaxDepth - m_LowestLevel >= LevelsPerProbe;

			if (probe)
				m_LowestLevel = m_SyntaxDepth;

			if (m_SyntaxDepth > VM.Processor.MAX_NATIVE_NESTING || !VM.Processor.HasStackLeft(probe))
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

		public ScriptLoadingContext(Script s)
		{
			Script = s;
		}

	}
}
