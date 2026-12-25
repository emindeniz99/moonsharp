using System;

namespace MoonSharp.Interpreter.Execution.VM
{
	// debug.getlocal and debug.setlocal: the local variables of a call by their names, which the function keeps
	// for the debugger and for error messages.
	sealed partial class Processor
	{
		/// <summary>
		/// The name of the <paramref name="n"/>-th local variable that is in scope in the frame
		/// <paramref name="frameIndex"/>, counted from 1 in the order of their declarations, and its value; null when
		/// there are fewer, or the frame is of a C# function. With <paramref name="assign"/> the variable gets that
		/// value first.
		/// </summary>
		internal string Local(int frameIndex, int n, out DynValue value, DynValue assign)
		{
			value = null;

			ref CallStackItem frame = ref CompleteFrame(frameIndex);

			if (frame.Debug_Symbols <= 0 || frame.BasePointer < 0)
				return null;

			SymbolRef[] symbols = frame.Function.Chunk.SymbolLists[frame.Debug_Symbols - 1];
			int count = Math.Min(symbols.Length, m_ValueStack.Count - frame.BasePointer);

			for (int i = 0; i < count; i++)
			{
				string name = symbols[i].i_Name;

				// '...' and the _ENV of a chunk are no variables of the function in Lua.
				if (name == WellKnownSymbols.VARARGS || name == WellKnownSymbols.ENV && symbols[i].i_Index == 0 || !IsDeclared(ref frame, i) || --n != 0)
					continue;

				ref LuaValue slot = ref m_ValueStack.Items[frame.BasePointer + i];

				if (assign != null)
					slot.Set(assign.ToLuaValue());

				value = slot.ToDynValue();
				return name;
			}

			return null;
		}

		/// <summary>The name of the <paramref name="n"/>-th parameter of a function, null when it has fewer.</summary>
		internal string ParameterName(Closure closure, int n)
		{
			bool isVarArg;

			if (n < 1 || n > GetParameterCount(closure, out isVarArg))
				return null;

			ByteCode chunk = closure.Chunk;

			if (closure.Register != null)
				return chunk.SymbolLists[closure.Register.SymbolList][n - 1].i_Name;

			CodeInstruction[] code = chunk.Code;
			int meta = MetaAddress(closure);

			for (int i = meta + 2; ; i++)
			{
				if (code[i].OpCode == OpCode.Args)
					return chunk.SymbolLists[code[i].Ref][n - 1].i_Name;
			}
		}
	}
}
