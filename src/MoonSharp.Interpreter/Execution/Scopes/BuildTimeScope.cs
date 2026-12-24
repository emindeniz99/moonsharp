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
			m_Frames.Add(new BuildTimeScopeFrame(hasVarArgs));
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


		public SymbolRef Find(string name)
		{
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
			return m_Frames[m_Frames.Count - 1].DefineLocal(name);
		}

		public SymbolRef TryDefineLocal(string name)
		{
			return m_Frames[m_Frames.Count - 1].TryDefineLocal(name);
		}

		public bool CurrentFunctionHasVarArgs()
		{
			return m_Frames[m_Frames.Count - 1].HasVarArgs;
		}

		internal void DefineLabel(LabelStatement label)
		{
			m_Frames[m_Frames.Count - 1].DefineLabel(label);
		}

		internal void RegisterGoto(GotoStatement gotostat)
		{
			m_Frames[m_Frames.Count - 1].RegisterGoto(gotostat);
		}

	}
}
