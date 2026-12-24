using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.IO;

namespace MoonSharp.Interpreter.Execution.VM
{
	sealed partial class Processor
	{
		const ulong DUMP_CHUNK_MAGIC = 0x1A0D234E4F4F4D1D;

		// One format: a dump belongs to the version of MoonSharp that wrote it, and every other number is refused.
		// The number changes with anything that changes what the bytes mean. After it comes a byte of flags that
		// says what the dump holds.
		const int DUMP_CHUNK_VERSION = 0x170;

		const byte DUMP_FLAG_LOCATIONS = 1; // source locations after the instructions
		const byte DUMP_FLAG_LUAU = 2;      // an opcode that only Luau's syntax uses
		const byte DUMP_FLAG_LUA55 = 4;     // what a Lua 5.5 script writes: its opcodes and integer constants. Each mode loads only its own dumps.
		const byte DUMP_FLAG_BLOCK = 8;     // one more block after everything else, with its length in bytes in front. Nothing reads one yet.
		const byte DUMP_FLAGS = DUMP_FLAG_LOCATIONS | DUMP_FLAG_LUAU | DUMP_FLAG_LUA55 | DUMP_FLAG_BLOCK;

		// Per-instruction source location markers. A new location is
		// DUMP_SOURCEREF_NEW plus flag bits, then: line delta from the previous new location,
		// end line minus start line, start column, end column minus start column.
		const byte DUMP_SOURCEREF_NONE = 0;
		const byte DUMP_SOURCEREF_SAME = 1;
		const byte DUMP_SOURCEREF_NEW = 2;
		const byte DUMP_SOURCEREF_STEPSTOP = 4;
		const byte DUMP_SOURCEREF_NOBREAKPOINT = 8;

		internal static bool IsDumpStream(Stream stream)
		{
			if (stream.Length - stream.Position >= 8)
			{
				using (BinaryReader br = new BinaryReader(stream, Encoding.UTF8))
				{
					ulong magic = br.ReadUInt64();
					stream.Seek(-8, SeekOrigin.Current);
					return magic == DUMP_CHUNK_MAGIC;
				}
			}
			return false;
		}

		internal int Dump(Stream stream, int baseAddress, bool hasUpvalues, bool includeSourceLocations = true)
		{
			using (BinaryWriter bw = new BinDumpBinaryWriter(stream, Encoding.UTF8))
			{
				Dictionary<SymbolRef, int> symbolMap = new Dictionary<SymbolRef, int>();

				if (!FindMeta(ref baseAddress))
					throw new ArgumentException("baseAddress");

				int length = m_RootChunk.Code[baseAddress].NumVal;
				byte flags = includeSourceLocations ? DUMP_FLAG_LOCATIONS : (byte)0;

				if (m_Lua55)
					flags |= DUMP_FLAG_LUA55;

				for (int i = 0; i <= length; i++)
				{
					OpCode op = m_RootChunk.Code[baseAddress + i].OpCode;

					if (op >= OpCode.ToStr && op <= OpCode.IterPrepLuau)
					{
						flags |= DUMP_FLAG_LUAU;
						break;
					}
				}

				bw.Write(DUMP_CHUNK_MAGIC);
				bw.Write(DUMP_CHUNK_VERSION);
				bw.Write(flags);
				bw.Write(hasUpvalues);
				bw.Write(length);

				for (int i = 0; i <= length; i++)
				{
					SymbolRef[] symbolList;
					SymbolRef symbol;

					m_RootChunk.GetInstruction(baseAddress + i).GetSymbolReferences(out symbolList, out symbol);

					if (symbol != null)
						AddSymbolToMap(symbolMap, symbol);

					if (symbolList != null)
						foreach (var s in symbolList)
							AddSymbolToMap(symbolMap, s);
				}

				foreach (SymbolRef sr in symbolMap.Keys.ToArray())
				{
					if (sr.i_Env != null)
						AddSymbolToMap(symbolMap, sr.i_Env);
				}

				SymbolRef[] allSymbols = new SymbolRef[symbolMap.Count];

				foreach (KeyValuePair<SymbolRef, int> pair in symbolMap)
				{
					allSymbols[pair.Value] = pair.Key;
				}

				bw.Write(symbolMap.Count);

				foreach (SymbolRef sym in allSymbols)
					sym.WriteBinary(bw);

				foreach (SymbolRef sym in allSymbols)
					sym.WriteBinaryEnv(bw, symbolMap);

				for (int i = 0; i <= length; i++)
					m_RootChunk.GetInstruction(baseAddress + i).WriteBinary(bw, baseAddress, symbolMap);

				if (includeSourceLocations)
					WriteSourceRefs(bw, baseAddress, length);

				return length + baseAddress + 1;
			}
		}

		// Consecutive instructions usually share a location, so a repeat costs one byte; a new
		// location usually costs five (BinDumpBinaryWriter writes small ints in one byte).
		private void WriteSourceRefs(BinaryWriter bw, int baseAddress, int count)
		{
			SourceRef previous = null;
			int previousLine = 0;

			for (int i = 0; i <= count; i++)
			{
				SourceRef sref = m_RootChunk.SourceOf(baseAddress + i);

				if (sref == null)
				{
					bw.Write(DUMP_SOURCEREF_NONE);
				}
				else if (previous != null && SameLocation(previous, sref))
				{
					bw.Write(DUMP_SOURCEREF_SAME);
				}
				else
				{
					byte marker = DUMP_SOURCEREF_NEW;

					if (sref.IsStepStop)
						marker |= DUMP_SOURCEREF_STEPSTOP;

					if (sref.CannotBreakpoint)
						marker |= DUMP_SOURCEREF_NOBREAKPOINT;

					bw.Write(marker);
					bw.Write(sref.FromLine - previousLine);
					bw.Write(sref.ToLine - sref.FromLine);
					bw.Write(sref.FromChar);
					bw.Write(sref.ToChar - sref.FromChar);
					previousLine = sref.FromLine;
					previous = sref;
				}
			}
		}

		private static bool SameLocation(SourceRef a, SourceRef b)
		{
			return a.FromLine == b.FromLine && a.ToLine == b.ToLine && a.FromChar == b.FromChar && a.ToChar == b.ToChar
				&& a.IsStepStop == b.IsStepStop && a.CannotBreakpoint == b.CannotBreakpoint;
		}

		private static void ReadSourceRefs(BinaryReader br, ByteCode code, int first, int count, int sourceID)
		{
			SourceRef previous = null;
			int previousLine = 0;

			for (int i = 0; i <= count; i++)
			{
				byte marker = br.ReadByte();

				if (marker == DUMP_SOURCEREF_NONE)
				{
					code.SetSource(first + i, null);
				}
				else if (marker == DUMP_SOURCEREF_SAME && previous != null)
				{
					code.SetSource(first + i, previous);
				}
				else if ((marker & DUMP_SOURCEREF_NEW) != 0)
				{
					int fromLine = previousLine + br.ReadInt32();
					int toLine = fromLine + br.ReadInt32();
					int fromChar = br.ReadInt32();
					int toChar = fromChar + br.ReadInt32();

					previous = new SourceRef(sourceID, fromChar, toChar, fromLine, toLine, (marker & DUMP_SOURCEREF_STEPSTOP) != 0);

					if ((marker & DUMP_SOURCEREF_NOBREAKPOINT) != 0)
						previous.SetNoBreakPoint();

					previousLine = fromLine;

					code.SetSource(first + i, previous);
				}
				else
				{
					throw new ArgumentException("Invalid source location in dump");
				}
			}
		}

		private void AddSymbolToMap(Dictionary<SymbolRef, int> symbolMap, SymbolRef s)
		{
			if (!symbolMap.ContainsKey(s))
				symbolMap.Add(s, symbolMap.Count);
		}

		internal int Undump(Stream stream, int sourceID, Table envTable, bool whole, out bool hasUpvalues)
		{
			int baseAddress = m_RootChunk.Count;
			SourceRef sourceRef = new SourceRef(sourceID, 0, 0, 0, 0, false);

			using (BinaryReader br = new BinDumpBinaryReader(stream, Encoding.UTF8))
			{
				ulong headerMark = br.ReadUInt64();

				if (headerMark != DUMP_CHUNK_MAGIC)
					throw new ArgumentException("Not a MoonSharp chunk");

				if (br.ReadInt32() != DUMP_CHUNK_VERSION)
					throw new ArgumentException("the chunk was made by another version of MoonSharp: compile it again");

				byte flags = br.ReadByte();

				if ((flags & ~DUMP_FLAGS) != 0)
					throw new ArgumentException("Invalid flags");

				bool lua55 = (flags & DUMP_FLAG_LUA55) != 0;
				bool luau = (flags & DUMP_FLAG_LUAU) != 0;

				if (lua55 != m_Lua55)
					throw new ArgumentException(string.Format("the chunk was compiled for Lua {0} and this script runs Lua {1}",
						lua55 ? "5.5" : "5.2", m_Lua55 ? "5.5" : "5.2"));

				// What the source could not ask for, its dump cannot either.
				if (luau && m_Script.Options.LuauFeatures == LuauFeatures.None)
					throw new ArgumentException("the chunk was compiled with Luau syntax, which this script does not have (ScriptOptions.LuauFeatures)");

				hasUpvalues = br.ReadBoolean();

				int len = br.ReadInt32();

				int numSymbs = br.ReadInt32();

				// A symbol takes four bytes or more: the count is not believed before the array is made.
				if (numSymbs < 0 || numSymbs > (stream.Length - stream.Position) / 4)
					throw new ArgumentException("Invalid symbol count");

				m_Script.ChargeLoad(64L * numSymbs);
				SymbolRef[] allSymbs = new SymbolRef[numSymbs];

				for (int i = 0; i < numSymbs; i++)
					allSymbs[i] = SymbolRef.ReadBinary(br);

				for (int i = 0; i < numSymbs; i++)
					allSymbs[i].ReadBinaryEnv(br, allSymbs);

				// An instruction takes a byte or more.
				if (len > 0 && len < stream.Length - stream.Position)
					m_RootChunk.Reserve(len + 1);

				using (m_RootChunk.EnterSource(sourceRef))
				{
					Instruction instruction;

					for (int i = 0; i <= len; i++)
					{
						Instruction.ReadBinary(out instruction, br, baseAddress, envTable, allSymbs);
						m_RootChunk.Add(ref instruction);
					}
				}

				// The first instruction says how long the function is, too. With another count the code would end in
				// its middle or go on after it.
				if (len < 1 || m_RootChunk.Code[baseAddress].OpCode != OpCode.Meta || m_RootChunk.Code[baseAddress].NumVal != len)
					throw new ArgumentException("Invalid instruction count");

				// Before any of it runs, and before the fusion pass reads it as code of the compiler.
				DumpCheck.Check(this, m_RootChunk, baseAddress, len, hasUpvalues, lua55, luau);

				if ((flags & DUMP_FLAG_LOCATIONS) != 0)
					ReadSourceRefs(br, m_RootChunk, baseAddress, len, sourceID);

				if ((flags & DUMP_FLAG_BLOCK) != 0)
				{
					// Skipped, never believed: the code above is complete without it.
					int blockLength = br.ReadInt32();

					if (blockLength < 0 || blockLength > stream.Length - stream.Position)
						throw new ArgumentException("Invalid block length");

					stream.Seek(blockLength, SeekOrigin.Current);
				}

				// A string or a file is one dump. A stream of the host can hold more behind it, for the next load.
				if (whole && stream.Position != stream.Length)
					throw new ArgumentException("Bytes after the end of the chunk");

				m_RootChunk.Seal(baseAddress);

				return baseAddress;
			}
		}
	}
}
