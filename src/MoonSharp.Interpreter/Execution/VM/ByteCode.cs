using MoonSharp.Interpreter.DataStructs;
using System;
using System.Collections.Generic;
using MoonSharp.Interpreter.Debugging;

namespace MoonSharp.Interpreter.Execution.VM
{
	/// <summary>
	/// The code of one chunk, with everything its instructions refer to. The closures made from it hold it, and so do
	/// the frames that run them: when none is left, the collector frees it. An address is that of a function, which counts from
	/// <see cref="FirstFunction"/> on, or one of the places below, where calls return to.
	/// </summary>
	internal class ByteCode : RefIdObject
	{
		public Script Script { get; private set; }

		/// <summary>
		/// The text and the positions of the chunk; null while it is loaded, when the source holds them.
		/// </summary>
		internal SourceText Text;

		/// <summary>The text, when it can be exchanged while the script lives (ScriptOptions.HotReload); else null.</summary>
		internal Reload.HotSource Hot;

		// What the array below comes from, until Seal.
		LoadBuffers m_Buffers = LoadBuffers.Take();
		SourceRef[] m_Sources;
		int m_SourceCount;

		/// <summary>
		/// The address after the last function.
		/// </summary>
		internal int Count { get { return FirstFunction + m_FunctionCount; } }

		/// <summary>
		/// The identifiers of the source, each once: the Script keeps them for later chunks while a chunk uses them.
		/// </summary>
		internal readonly List<string> Names = new List<string>();
		// The long strings among the constants, the keys and the names. The script can hold them too, so a measurement
		// visits them. The bytes of the short ones are the chunk's: when the script holds one too, it counts twice.
		internal readonly List<string> LongStrings = new List<string>(0);
		long m_StringBytes;

		// The code of the chunk's functions.
		internal FunctionCode[] Functions = new FunctionCode[0];
		int m_FunctionCount;
		long m_FunctionBytes;
		/// <summary>What the compiler holds of the function that it compiles.</summary>
		internal long UnfinishedBytes;

		// The addresses below the first function mean the same in every chunk (Processor.ExecuteInstructions).
		internal const int FirstFunction = 6;
		// A call that an instruction makes returns to the first, a tail call to the second, and a coroutine that yielded by itself goes on
		// at the third. The address before each is that of the call, "the one before the return address" (Processor.SourceOfFrame).
		internal const int Resume = 1, TailReturn = 3, Continue = 5;
		internal const int Call = Resume - 1;

		/// <summary>
		/// Adds a function. Its address is where every call from C# enters it.
		/// </summary>
		internal void AddFunction(FunctionCode code)
		{
			Script.LargestFrame = Math.Max(Script.LargestFrame, code.FrameSize);
			Append(ref Functions, ref m_FunctionCount, code);
			UnfinishedBytes = 0;
			m_FunctionBytes += code.Bytes;
		}

		/// <summary>
		/// Ends what <see cref="Tree.Compiler.CompileAll"/> or the load of a dump did.
		/// </summary>
		internal void SealFunctions()
		{
			Array.Resize(ref Functions, m_FunctionCount);

			for (int k = 0; k < m_FunctionCount; k++)
			{
				RFunction[] functions = Functions[k].Functions;

				for (int f = 0; functions != null && f < functions.Length; f++)
					functions[f].Code = FunctionAt(functions[f].Address);
			}
		}

		/// <summary>
		/// The code of the function with the address <paramref name="address"/>, or null for a place where calls return to.
		/// </summary>
		internal FunctionCode FunctionAt(int address)
		{
			return address < FirstFunction ? null : Functions[address - FirstFunction];
		}

		public ByteCode(Script script)
		{
			Script = script;
			m_Sources = m_Buffers.Sources;
			Append(ref m_Sources, ref m_SourceCount, null);
		}

		/// <summary>
		/// The instructions as text, for a debugger (<see cref="IDebugger.SetByteCode"/>): one function after the
		/// other, each instruction with its operands A, B, C and N.
		/// </summary>
		internal string[] ToText()
		{
			var text = new List<string>();

			foreach (FunctionCode p in Functions)
				foreach (RInstr i in p.Code)
					text.Add(string.Format("{0} {1} {2} {3} {4}", i.Op.ToString().ToUpperInvariant(), i.A, i.B, i.C, i.N));

			return text.ToArray();
		}

		/// <summary>
		/// Where <see cref="ToText"/> has an instruction.
		/// </summary>
		internal int LineOfText(FunctionCode function, int pc)
		{
			for (int k = 0; Functions[k] != function; k++)
				pc += Functions[k].Code.Length;

			return pc;
		}

		/// <summary>
		/// Ends a load: the chunk gets arrays of the exact length.
		/// </summary>
		internal void Seal()
		{
			Script.CountCode(this);

			Names.TrimExcess();
			LoadBuffers buffers = m_Buffers;
			m_Buffers = null;
			LoadBuffers.CopyOut(ref m_Sources, m_SourceCount, ref buffers.Sources);
			buffers.Release();
		}

		/// <summary>
		/// The number of a new position (<see cref="SourceAt"/>): <paramref name="place"/>, or the line of it that an error names, as
		/// Lua does; 0 for all of it.
		/// </summary>
		internal int AddPosition(SourceRef place, int line = 0)
		{
			return AddSource(line != 0 && Script.Options.UseLuaErrorLocations && place != null && place.FromLine != line
				? new SourceRef(place.SourceIdx, 0, 0, line, line, false).SetNoBreakPoint() : place);
		}

		/// <summary>
		/// Adds the position of a dump that has the number <see cref="NextSource"/>.
		/// </summary>
		internal void AppendSource(SourceRef source)
		{
			Append(ref m_Sources, ref m_SourceCount, source);
		}

		internal int NextSource
		{
			get { return m_SourceCount; }
		}

		/// <summary>
		/// The places that can have a breakpoint, in the order of the text: each statement has a position (Compiler.Mark).
		/// </summary>
		internal List<SourceRef> Places()
		{
			var places = new KeySet<SourceRef>(); // the code can come back to a position

			foreach (SourceRef place in m_Sources)
				if (place != null && !place.CannotBreakpoint)
					places.Add(place);

			List<SourceRef> sorted = places.ToList();
			sorted.Sort((a, b) => a.FromLine != b.FromLine ? a.FromLine - b.FromLine : a.FromChar - b.FromChar);
			return sorted;
		}

		int AddSource(SourceRef source)
		{
			if (m_SourceCount == 0 || m_Sources[m_SourceCount - 1] != source)
				Append(ref m_Sources, ref m_SourceCount, source);

			return m_SourceCount - 1;
		}

		/// <summary>
		/// Counts the name of a field, once.
		/// </summary>
		internal void AddKey(string name)
		{
			if (!m_Buffers.Keys.ContainsKey(name))
			{
				AddString(name);
				m_Buffers.Keys.Add(name, null);
			}
		}

		internal void AddString(string s)
		{
			if (s == "__mode")
				Script.HasWeakTables = true;

			if (s == null)
				return;

			long bytes = MemoryMeter.StringBytes(s.Length);

			if (s.Length < 64)
			{
				m_StringBytes += bytes;
			}
			else
			{
				Script.Charge(bytes);
				LongStrings.Add(s);
			}
		}

		static void Append<T>(ref T[] items, ref int count, T item)
		{
			Reserve(ref items, count + 1);
			items[count++] = item;
		}

		static void Reserve<T>(ref T[] items, int count)
		{
			if (count > items.Length)
				Array.Resize(ref items, Math.Max(count, items.Length < 64 ? items.Length * 2 : items.Length + (items.Length >> 1)));
		}

		/// <summary>
		/// The name of a function for a traceback, or null.
		/// </summary>
		internal string NameOf(FunctionCode function)
		{
			// Made once: each caught error asks for the names on the stack, and the text was a quarter of its time.
			if (function.Name == null && function.NameSource >= 0)
				function.Name = "<" + m_Sources[function.NameSource].FormatLocation(Script, true) + ">";

			return function.Name;
		}

		// Where an error can ask for a position with an address, an instruction gives the number of its position (SourceAt), as an
		// address from here down.
		const int FirstPosition = -1000;

		internal static int AddressOfPosition(int source)
		{
			return FirstPosition - source;
		}

		internal static bool IsPosition(int address)
		{
			return address <= FirstPosition;
		}

		internal bool IsAddress(int address)
		{
			return IsPosition(address) || (uint)address < (uint)Count;
		}

		internal SourceRef SourceOf(int address)
		{
			return m_Sources[IsPosition(address) ? FirstPosition - address : address < FirstFunction || FunctionAt(address).IsChunk ? 0 : FunctionAt(address).FirstSource];
		}

		internal bool HasBreakpoint()
		{
			for (int k = 0; k < m_SourceCount; k++)
			{
				if (m_Sources[k] != null && m_Sources[k].Breakpoint)
					return true;
			}

			return false;
		}

		// A position by its number, which a function has for each of its instructions (FunctionCode.Sources).
		internal SourceRef SourceAt(int index)
		{
			return m_Sources[index];
		}

		/// <summary>
		/// What the code holds, for <see cref="MemoryMeter"/>. An access with a
		/// constant key counts the cache that it gets when it runs.
		/// </summary>
		internal long Bytes
		{
			get
			{
				return (long)MemoryMeter.SourceRefBytes * m_SourceCount + m_FunctionBytes + UnfinishedBytes + m_StringBytes
					+ MemoryMeter.ChunkBytes + 8L * Names.Count;
			}
		}

		/// <summary>
		/// What <see cref="Script.CountCode"/> has counted of the chunk while it is loaded.
		/// </summary>
		internal long CountedBytes;
		internal int CountedFunctions;
	}
}
