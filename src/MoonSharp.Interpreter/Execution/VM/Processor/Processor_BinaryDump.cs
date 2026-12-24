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
		// 0x15E carries source locations, 0x15D does not. 0x153 and 0x154, which no release wrote, held fused
		// opcodes and do not load.
		const int DUMP_CHUNK_VERSION = 0x15E;
		const int DUMP_CHUNK_VERSION_NO_LOCATIONS = 0x15D;

		// Added to one of the two for a dump with an opcode that only Luau's syntax uses (0x160, 0x15F), so readers
		// without them reject it and every other dump stays as it is.
		const int DUMP_CHUNK_LUAU = 2;

		// Added to one of the two, and to DUMP_CHUNK_LUAU when that applies, for what a Lua 5.5 script writes
		// (0x162 and 0x161, 0x164 and 0x163 with Luau's opcodes): the same format, with the opcodes and the
		// integer constants of that mode. Each mode loads only its own dumps.
		const int DUMP_CHUNK_LUA55 = 4;

		// The previous formats still load, unless they hold a generic for, whose instructions keep it in three
		// places on the stack since 0x15D: 0x156 and 0x155, with 0x158 and 0x157 for Luau's opcodes, 0x152 and
		// 0x151. Their other opcodes kept their values. 0x151 dumps carry no source locations and load with every
		// location at line 0.
		const int DUMP_CHUNK_VERSION_0x158 = 0x158;
		const int DUMP_CHUNK_VERSION_0x156 = 0x156;
		const int DUMP_CHUNK_VERSION_0x155 = 0x155;
		const int DUMP_CHUNK_VERSION_0x152 = 0x152;
		const int DUMP_CHUNK_VERSION_0x151 = 0x151;

		// Per-instruction source location markers (formats 0x152 and 0x156). A new location is
		// DUMP_SOURCEREF_NEW plus flag bits, then: line delta from the previous new location,
		// end line minus start line, start column, end column minus start column.
		const byte DUMP_SOURCEREF_NONE = 0;
		const byte DUMP_SOURCEREF_SAME = 1;
		const byte DUMP_SOURCEREF_NEW = 2;
		const byte DUMP_SOURCEREF_STEPSTOP = 4;
		const byte DUMP_SOURCEREF_NOBREAKPOINT = 8;

		internal static bool IsDumpStream(Stream stream)
		{
			if (stream.Length >= 8)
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
				int version = includeSourceLocations ? DUMP_CHUNK_VERSION : DUMP_CHUNK_VERSION_NO_LOCATIONS;

				for (int i = 0; i <= length; i++)
				{
					OpCode op = m_RootChunk.Code[baseAddress + i].OpCode;

					if (op >= OpCode.ToStr && op <= OpCode.IterPrepLuau)
					{
						version += DUMP_CHUNK_LUAU;
						break;
					}
				}

				bool registers = HasRegisterCode(baseAddress, length);

				bw.Write(DUMP_CHUNK_MAGIC);
				bw.Write(version + (m_Lua55 ? DUMP_CHUNK_LUA55 : 0) + (registers ? DUMP_CHUNK_REGISTERS : 0));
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

				if (registers)
					WriteRegisterCode(bw, baseAddress, length);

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

		internal int Undump(Stream stream, int sourceID, Table envTable, out bool hasUpvalues)
		{
			int baseAddress = m_RootChunk.Count;
			SourceRef sourceRef = new SourceRef(sourceID, 0, 0, 0, 0, false);

			using (BinaryReader br = new BinDumpBinaryReader(stream, Encoding.UTF8))
			{
				ulong headerMark = br.ReadUInt64();

				if (headerMark != DUMP_CHUNK_MAGIC)
					throw new ArgumentException("Not a MoonSharp chunk");

				int version = br.ReadInt32();
				bool registers = version > DUMP_CHUNK_REGISTERS + DUMP_CHUNK_VERSION_0x158;

				if (registers)
					version -= DUMP_CHUNK_REGISTERS;

				bool lua55 = version > DUMP_CHUNK_VERSION + DUMP_CHUNK_LUAU;

				if (lua55)
					version -= DUMP_CHUNK_LUA55;

				bool previous = version <= DUMP_CHUNK_VERSION_0x158;

				if (version > (previous ? DUMP_CHUNK_VERSION_0x156 : DUMP_CHUNK_VERSION))
					version -= DUMP_CHUNK_LUAU;

				bool hasLocations = version == DUMP_CHUNK_VERSION || version == DUMP_CHUNK_VERSION_0x156 || version == DUMP_CHUNK_VERSION_0x152;

				if (!hasLocations && version != DUMP_CHUNK_VERSION_NO_LOCATIONS && version != DUMP_CHUNK_VERSION_0x155 && version != DUMP_CHUNK_VERSION_0x151)
					throw new ArgumentException("Invalid version");

				if (lua55 != m_Lua55)
					throw new ArgumentException(string.Format("the chunk was compiled for Lua {0} and this script runs Lua {1}",
						lua55 ? "5.5" : "5.2", m_Lua55 ? "5.5" : "5.2"));

				hasUpvalues = br.ReadBoolean();

				int len = br.ReadInt32();

				int numSymbs = br.ReadInt32();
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

						if (previous && (instruction.OpCode == OpCode.IterPrep || instruction.OpCode == OpCode.IterPrepLuau))
							throw new ArgumentException("a 'for ... in' loop of an older version: compile the script again");

						m_RootChunk.Add(ref instruction);
					}
				}

				// The first instruction says how long the function is, too. With another count the code would end in
				// its middle or go on after it.
				if (len < 1 || m_RootChunk.Code[baseAddress].OpCode != OpCode.Meta || m_RootChunk.Code[baseAddress].NumVal != len)
					throw new ArgumentException("Invalid instruction count");

				if (hasLocations)
					ReadSourceRefs(br, m_RootChunk, baseAddress, len, sourceID);

				List<KeyValuePair<int, RegisterProto>> functions = registers ? ReadRegisterCode(br, m_RootChunk, baseAddress, len) : null;
				m_RootChunk.Seal(baseAddress, m_Script.Options.RegisterVm ? functions : null);

				return baseAddress;
			}
		}
	}
}
