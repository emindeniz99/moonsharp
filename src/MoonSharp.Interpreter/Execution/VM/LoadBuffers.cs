using System;
using System.Collections.Generic;
using System.Threading;
using MoonSharp.Interpreter.DataStructs;
using MoonSharp.Interpreter.Debugging;

namespace MoonSharp.Interpreter.Execution.VM
{
	/// <summary>
	/// The arrays that a load fills, before <see cref="ByteCode.Seal"/> makes copies of the exact length. They are kept for
	/// the next load of the process, which takes them: a load meanwhile, inside this one or on another thread, makes its own.
	/// </summary>
	internal sealed class LoadBuffers
	{
		// Those of a source of up to about 10 KB stay. Longer ones stay until the next collection: a game that starts loads
		// one file after the other.
		static LoadBuffers s_Small;
		static WeakReference s_Large;
		const int MaxSmall = 3500; // instructions, 126 KB; what the others hold is about half of that

		internal CodeInstruction[] Code = NoItems<CodeInstruction>.Array;
		internal int[] SourceOf = NoItems<int>.Array;
		internal LuaValue[] Constants = new LuaValue[64];
		internal FieldSite[] Fields = new FieldSite[64];
		internal SymbolRef[] Symbols = new SymbolRef[64];
		internal SymbolRef[][] SymbolLists = new SymbolRef[64][];
		internal string[] Names = new string[64];
		internal SourceRef[] Sources = new SourceRef[64];
		internal readonly Dictionary<string, DynValue> Keys = new Dictionary<string, DynValue>();
		// The places that can have a breakpoint, for SourceText.Refs.
		internal readonly GrowingArray<SourceRef> Refs = new GrowingArray<SourceRef>();

		internal static LoadBuffers Take()
		{
			WeakReference large = Interlocked.Exchange(ref s_Large, null);
			return (large != null ? (LoadBuffers)large.Target : null) ?? Interlocked.Exchange(ref s_Small, null) ?? new LoadBuffers();
		}

		/// <summary>
		/// Keeps the buffers, which hold no items any more.
		/// </summary>
		internal void Release()
		{
			Keys.Clear();
			Refs.Clear();

			if (Code.Length <= MaxSmall && Sources.Length <= MaxSmall)
				Interlocked.Exchange(ref s_Small, this);
			else
				Interlocked.Exchange(ref s_Large, new WeakReference(this));
		}

		/// <summary>
		/// Gives <paramref name="items"/> the length <paramref name="count"/>. The array before it, with
		/// <paramref name="used"/> items, becomes the <paramref name="buffer"/>.
		/// </summary>
		internal static void CopyOut<T>(ref T[] items, int count, int used, ref T[] buffer)
		{
			if (items.Length == count)
			{
				// The room of a dump, or a buffer that is full: the chunk keeps it.
				buffer = NoItems<T>.Array;
				return;
			}

			T[] filled = items;
			items = count > 0 ? new T[count] : NoItems<T>.Array;
			Array.Copy(filled, items, used);
			Array.Clear(filled, 0, used);
			buffer = filled;
		}
	}
}
