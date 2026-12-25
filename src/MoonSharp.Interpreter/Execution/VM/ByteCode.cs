using MoonSharp.Interpreter.DataStructs;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using MoonSharp.Interpreter.Debugging;

namespace MoonSharp.Interpreter.Execution.VM
{
	/// <summary>
	/// The code of one chunk, with everything its instructions refer to. The closures made from it hold it, and so do
	/// the frames that run them: when none is left, the collector frees it. An address is that of a function, which counts from
	/// <see cref="RegisterReturns"/> on, or one of the places below, where calls return to.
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

		// What the arrays below come from, until Seal.
		LoadBuffers m_Buffers = LoadBuffers.Take();
		internal SymbolRef[][] SymbolLists;
		SourceRef[] m_Sources;
		int m_SymbolListCount, m_SourceCount;

		/// <summary>
		/// The address after the last function.
		/// </summary>
		internal int Count;

		/// <summary>
		/// The identifiers of the source, each once: the Script keeps them for later chunks while a chunk uses them.
		/// </summary>
		internal readonly List<string> Names = new List<string>();
		// The long strings among the constants, the keys and the names. The script can hold them too, so a measurement
		// visits them. The bytes of the short ones are the chunk's: when the script holds one too, it counts twice.
		internal readonly List<string> LongStrings = new List<string>(0);
		long m_StringBytes;

		// The code of the chunk's functions.
		internal RegisterProto[] Registers = new RegisterProto[0];
		int m_RegisterCount;
		long m_RegisterBytes;
		/// <summary>What the register compiler holds of the function that it compiles.</summary>
		internal long UnfinishedBytes;

		// The addresses below the first function mean the same in every chunk (Processor.ExecuteInstructions).
		internal const int RegisterReturns = 6;
		// A call that an instruction makes returns to the first, a tail call to the second, and a coroutine that yielded by itself goes on
		// at the third. The address before each is that of the call, "the one before the return address" (Processor.RegisterSource).
		internal const int RegisterResume = 1, RegisterTailReturn = 3, RegisterContinue = 5;
		internal const int RegisterCall = RegisterResume - 1;

		/// <summary>
		/// Adds a function. Its address is where every call from C# enters it.
		/// </summary>
		internal void AddRegisterCode(RegisterProto code)
		{
			Script.LargestFrame = Math.Max(Script.LargestFrame, code.FrameSize);
			Append(ref Registers, ref m_RegisterCount, code);
			UnfinishedBytes = 0;
			m_RegisterBytes += code.Bytes;
			Count++;
		}

		/// <summary>
		/// Ends what <see cref="Tree.RegisterCompiler.CompileAll"/> or the load of a dump did.
		/// </summary>
		internal void SealRegisters()
		{
			Script.AllowRegisters();
			Array.Resize(ref Registers, m_RegisterCount);

			for (int k = 0; k < m_RegisterCount; k++)
			{
				RFunction[] functions = Registers[k].Functions;

				for (int f = 0; functions != null && f < functions.Length; f++)
					functions[f].Code = RegisterCodeAt(functions[f].Address);
			}
		}

		/// <summary>
		/// The code of the function with the address <paramref name="address"/>, or null for a place where calls return to.
		/// </summary>
		internal RegisterProto RegisterCodeAt(int address)
		{
			return address < RegisterReturns ? null : Registers[address - RegisterReturns];
		}

		public ByteCode(Script script)
		{
			Script = script;
			SymbolLists = m_Buffers.SymbolLists;
			m_Sources = m_Buffers.Sources;
			Append(ref m_Sources, ref m_SourceCount, null);
			Count = RegisterReturns;
		}

		/// <summary>
		/// The instructions as text, for a debugger (<see cref="IDebugger.SetByteCode"/>): one function after the
		/// other, each instruction with its operands A, B, C and N.
		/// </summary>
		internal string[] ToText()
		{
			var text = new List<string>();

			foreach (RegisterProto p in Registers)
				foreach (RInstr i in p.Code)
					text.Add(string.Format("{0} {1} {2} {3} {4}", i.Op.ToString().ToUpperInvariant(), i.A, i.B, i.C, i.N));

			return text.ToArray();
		}

		/// <summary>
		/// Where <see cref="ToText"/> has an instruction.
		/// </summary>
		internal int LineOfText(RegisterProto function, int pc)
		{
			for (int k = 0; Registers[k] != function; k++)
				pc += Registers[k].Code.Length;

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
			LoadBuffers.CopyOut(ref SymbolLists, m_SymbolListCount, m_SymbolListCount, ref buffers.SymbolLists);
			LoadBuffers.CopyOut(ref m_Sources, m_SourceCount, m_SourceCount, ref buffers.Sources);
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
		/// Adds the places that can have a breakpoint.
		/// </summary>
		internal void AddPlacesTo(GrowingArray<SourceRef> places)
		{
			for (int k = 0; k < m_SourceCount; k++)
				if (m_Sources[k] != null)
					places.Add(m_Sources[k]);
		}

		int AddSource(SourceRef source)
		{
			if (m_SourceCount == 0 || m_Sources[m_SourceCount - 1] != source)
				Append(ref m_Sources, ref m_SourceCount, source);

			return m_SourceCount - 1;
		}

		/// <summary>Until <see cref="Seal"/>.</summary>
		internal LoadBuffers Buffers { get { return m_Buffers; } }

		internal int AddSymbolList(SymbolRef[] symbols)
		{
			Append(ref SymbolLists, ref m_SymbolListCount, symbols);

			// The list itself, which a dump can make as long as it is: counted with the strings, the other part of
			// the code without a size of its own.
			m_StringBytes += 8L * symbols.Length;
			return m_SymbolListCount - 1;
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
		internal string NameOf(RegisterProto function)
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
			return m_Sources[IsPosition(address) ? FirstPosition - address : address < RegisterReturns || RegisterCodeAt(address).IsChunk ? 0 : RegisterCodeAt(address).FirstSource];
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

		// A position by its number, which a function has for each of its instructions (RegisterProto.Sources).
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
				return (long)MemoryMeter.SymbolBytes * m_SymbolListCount + (long)MemoryMeter.SourceRefBytes * m_SourceCount + m_RegisterBytes + UnfinishedBytes + m_StringBytes
					+ MemoryMeter.ChunkBytes + 8L * Names.Count;
			}
		}

		/// <summary>
		/// What <see cref="Script.CountCode"/> has counted of the chunk while it is loaded.
		/// </summary>
		internal long CountedBytes;
		internal int CountedInstructions;
	}

	/// <summary>
	/// An address with the chunk it is in. Every chunk counts from 0, so for anything that outlives an instruction the
	/// address alone says nothing.
	/// </summary>
	internal struct CodeAddress
	{
		public readonly ByteCode Chunk;
		public readonly int Address;

		public CodeAddress(ByteCode chunk, int address)
		{
			Chunk = chunk;
			Address = address;
		}

		public bool Exists
		{
			get { return Chunk != null && Address >= 0 && Address < Chunk.Count; }
		}

		public SourceRef Source
		{
			get { return Exists ? Chunk.SourceOf(Address) : null; }
		}
	}
}
