using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.IO;

namespace MoonSharp.Interpreter.Execution.VM
{
	sealed partial class Processor
	{
		const ulong DUMP_CHUNK_MAGIC = 0x1A0D234E4F4F4D1D;

		// One format: a dump belongs to the version of MoonSharp that wrote it, and every other number is refused.
		// The number changes with anything that changes what the bytes mean, also between two releases. After it comes a
		// byte of flags that says what the dump holds, and Script.VERSION: a release never loads the dump of another one.
		internal const int DUMP_CHUNK_VERSION = 0x172;

		const byte DUMP_FLAG_LOCATIONS = 1; // source locations after the instructions
		const byte DUMP_FLAG_LUAU = 2;      // an opcode that only Luau's syntax uses
		const byte DUMP_FLAG_LUA55 = 4;     // what a Lua 5.5 script writes: its opcodes and integer constants. Each mode loads only its own dumps.
		const byte DUMP_FLAG_REGISTERS = 8; // register code (Processor_RegisterDump.cs), and no stack code
		const byte DUMP_FLAGS = DUMP_FLAG_LOCATIONS | DUMP_FLAG_LUAU | DUMP_FLAG_LUA55 | DUMP_FLAG_REGISTERS;

		// Flags of a location in a dump. The low 5 bits say how many more instructions have it (WriteSourceRefs).
		const int LOCATION_STEPSTOP = 0x80, LOCATION_NOBREAKPOINT = 0x40, LOCATION_SAMELINE = 0x20, LOCATION_MANY = 30, LOCATION_NONE = 31;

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

		private static void WriteHeader(BinDumpBinaryWriter bw, byte flags, bool hasUpvalues)
		{
			bw.Write(DUMP_CHUNK_MAGIC);
			bw.Write(DUMP_CHUNK_VERSION);
			bw.Write(flags);

			foreach (char c in Script.VERSION)
				bw.Write((byte)c);

			bw.Write((byte)0);
			bw.Write(hasUpvalues);
		}

		internal void Dump(Stream stream, ByteCode chunk, int baseAddress, bool hasUpvalues, bool includeSourceLocations)
		{
			using (BinDumpBinaryWriter bw = new BinDumpBinaryWriter(stream, Encoding.UTF8))
			{
				Dictionary<SymbolRef, int> symbolMap = new Dictionary<SymbolRef, int>();

				if (!chunk.FindMeta(ref baseAddress))
					throw new ArgumentException("baseAddress");

				byte flags = includeSourceLocations ? DUMP_FLAG_LOCATIONS : (byte)0;

				if (m_Lua55)
					flags |= DUMP_FLAG_LUA55;

				if (chunk.RegisterCodeAt(baseAddress) != null)
				{
					List<RegisterProto> functions = WithInnerFunctions(chunk.RegisterCodeAt(baseAddress));
					WriteHeader(bw, (byte)(flags | DUMP_FLAG_REGISTERS | (HasLuau(functions) ? DUMP_FLAG_LUAU : 0)), hasUpvalues);
					WriteRegisterCode(chunk, bw, functions, includeSourceLocations);
					return;
				}

				int length = chunk.Code[baseAddress].NumVal;

				for (int i = 0; i <= length; i++)
				{
					OpCode op = chunk.Code[baseAddress + i].OpCode;

					if (op >= OpCode.ToStr && op <= OpCode.IterPrepLuau)
					{
						flags |= DUMP_FLAG_LUAU;
						break;
					}
				}

				WriteHeader(bw, flags, hasUpvalues);
				bw.Write(length);

				for (int i = 0; i <= length; i++)
				{
					SymbolRef[] symbolList;
					SymbolRef symbol;

					chunk.GetInstruction(baseAddress + i).GetSymbolReferences(out symbolList, out symbol);

					if (symbol != null)
						AddSymbolToMap(symbolMap, symbol);

					if (symbolList != null)
						foreach (var s in symbolList)
							AddSymbolToMap(symbolMap, s);
				}

				foreach (SymbolRef sr in new List<SymbolRef>(symbolMap.Keys))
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
					chunk.GetInstruction(baseAddress + i).WriteBinary(bw, baseAddress, symbolMap);

				if (includeSourceLocations)
					WriteSourceRefs(chunk, bw, baseAddress, length);
			}
		}

		// A location, and how many more instructions have it: a byte with the flags and that number, or LOCATION_MANY and then the
		// number. The lines follow when they are not those of the location before, and the columns always.
		private void WriteSourceRefs(ByteCode chunk, BinaryWriter bw, int baseAddress, int count)
		{
			int line = 0;

			for (int i = 0; i <= count; )
			{
				SourceRef sref = chunk.SourceOf(baseAddress + i);
				int first = i++;

				while (i <= count && SameLocation(sref, chunk.SourceOf(baseAddress + i)))
					i++;

				int more = i - first - 1;

				if (sref == null)
				{
					bw.Write((byte)LOCATION_NONE);
					bw.Write(more);
					continue;
				}

				bool isOneLine = sref.FromLine == line && sref.ToLine == line;

				bw.Write((byte)(Math.Min(more, LOCATION_MANY) | (sref.IsStepStop ? LOCATION_STEPSTOP : 0)
					| (sref.CannotBreakpoint ? LOCATION_NOBREAKPOINT : 0) | (isOneLine ? LOCATION_SAMELINE : 0)));

				if (more >= LOCATION_MANY)
					bw.Write(more);

				if (!isOneLine)
				{
					bw.Write(sref.FromLine - line);
					bw.Write(sref.ToLine - sref.FromLine);
					line = sref.FromLine;
				}

				bw.Write(sref.FromChar);
				bw.Write(sref.ToChar - sref.FromChar);
			}
		}

		private static bool SameLocation(SourceRef a, SourceRef b)
		{
			if (a == null || b == null)
				return a == b;

			return a.FromLine == b.FromLine && a.ToLine == b.ToLine && a.FromChar == b.FromChar && a.ToChar == b.ToChar
				&& a.IsStepStop == b.IsStepStop && a.CannotBreakpoint == b.CannotBreakpoint;
		}

		private static void ReadSourceRefs(BinDumpBinaryReader br, ByteCode code, int first, int count, int sourceID)
		{
			int line = 0;

			for (int i = 0; i <= count; )
			{
				int packed = br.ReadByte();
				int more = packed & LOCATION_NONE;
				SourceRef sref = null;

				if (more >= LOCATION_MANY)
					more = br.ReadInt32();

				if ((packed & LOCATION_NONE) != LOCATION_NONE)
				{
					int toLine = line;

					if ((packed & LOCATION_SAMELINE) == 0)
					{
						line += br.ReadInt32();
						toLine = line + br.ReadInt32();
					}

					int fromChar = br.ReadInt32();
					int toChar = fromChar + br.ReadInt32();
					sref = new SourceRef(sourceID, fromChar, toChar, line, toLine, (packed & LOCATION_STEPSTOP) != 0);

					if ((packed & LOCATION_NOBREAKPOINT) != 0)
						sref.SetNoBreakPoint();
				}

				if (more < 0 || more > count - i)
					throw new ArgumentException("Invalid source location in dump");

				for (int last = i + more; i <= last; i++)
					code.SetSource(first + i, sref);
			}
		}

		private void AddSymbolToMap(Dictionary<SymbolRef, int> symbolMap, SymbolRef s)
		{
			if (!symbolMap.ContainsKey(s))
				symbolMap.Add(s, symbolMap.Count);
		}

		// Why this Script does not load a dump that starts like this, or null.
		private string ReadHeader(BinDumpBinaryReader br, out byte flags)
		{
			flags = 0;

			if (br.ReadUInt64() != DUMP_CHUNK_MAGIC)
				return "Not a MoonSharp chunk";

			const string again = "make this bytecode again with this version";
			const string otherVersion = "the chunk was made by another version of MoonSharp: " + again;

			if (br.ReadInt32() != DUMP_CHUNK_VERSION)
				return otherVersion;

			flags = br.ReadByte();

			if ((flags & ~DUMP_FLAGS) != 0)
				return "Invalid flags";

			for (int i = 0; i <= Script.VERSION.Length; i++)
				if (br.ReadByte() != (i < Script.VERSION.Length ? Script.VERSION[i] : 0))
					return otherVersion;

			// Register code runs in every Script, stack code where the host asked for it.
			if ((flags & DUMP_FLAG_REGISTERS) == 0 && m_Script.Options.RegisterVm)
				return "the chunk has no register code: " + again;

			bool lua55 = (flags & DUMP_FLAG_LUA55) != 0;

			if (lua55 != m_Lua55)
				return string.Format("the chunk was compiled for Lua {0} and this script runs Lua {1}", lua55 ? "5.5" : "5.2", m_Lua55 ? "5.5" : "5.2");

			// What the source could not ask for, its dump cannot either.
			if ((flags & DUMP_FLAG_LUAU) != 0 && m_Script.Options.LuauFeatures == LuauFeatures.None)
				return "the chunk was compiled with Luau syntax, which this script does not have (ScriptOptions.LuauFeatures)";

			return null;
		}

		internal bool CanLoadDump(Stream stream)
		{
			try
			{
				byte flags;

				using (BinDumpBinaryReader br = new BinDumpBinaryReader(stream, Encoding.UTF8))
					return ReadHeader(br, out flags) == null;
			}
			catch (Exception ex) when (!(ex is ObjectDisposedException))
			{
				return false; // cut or no dump: the reader fails in many ways
			}
		}

		internal int Undump(ByteCode chunk, Stream stream, int sourceID, Table envTable, bool whole, bool verified, out bool hasUpvalues)
		{
			int baseAddress = chunk.Count;
			SourceRef sourceRef = new SourceRef(sourceID, 0, 0, 0, 0, false);

			using (BinDumpBinaryReader br = new BinDumpBinaryReader(stream, Encoding.UTF8, 4096, true))
			{
				byte flags;
				string refusal = ReadHeader(br, out flags);

				if (refusal != null)
					throw new ArgumentException(refusal);

				bool lua55 = (flags & DUMP_FLAG_LUA55) != 0;
				bool luau = (flags & DUMP_FLAG_LUAU) != 0;
				hasUpvalues = br.ReadBoolean();

				if ((flags & DUMP_FLAG_REGISTERS) != 0)
				{
					ReadRegisterCode(br, chunk, sourceID, (flags & DUMP_FLAG_LOCATIONS) != 0, hasUpvalues, verified ? null : new RegisterCheck(this, chunk, lua55, luau));
					EndOfDump(br, whole);
					chunk.Seal();
					return baseAddress;
				}

				int len = br.ReadInt32();

				int numSymbs = br.ReadInt32();

				// A symbol takes four bytes or more: the count is not believed before the array is made.
				if (numSymbs < 0 || numSymbs > br.Left / 4)
					throw new ArgumentException("Invalid symbol count");

				m_Script.ChargeLoad(64L * numSymbs);
				SymbolRef[] allSymbs = new SymbolRef[numSymbs];

				for (int i = 0; i < numSymbs; i++)
					allSymbs[i] = SymbolRef.ReadBinary(br);

				for (int i = 0; i < numSymbs; i++)
					allSymbs[i].ReadBinaryEnv(br, allSymbs);

				// An instruction takes a byte or more.
				if (len > 0 && len < br.Left)
					chunk.ReserveAll(len + 1);

				using (chunk.EnterSource(sourceRef))
				{
					Instruction instruction;

					for (int i = 0; i <= len; i++)
					{
						Instruction.ReadBinary(out instruction, br, baseAddress, envTable, allSymbs);
						chunk.Add(ref instruction);
					}
				}

				// The first instruction says how long the function is, too. With another count the code would end in
				// its middle or go on after it.
				if (len < 1 || chunk.Code[baseAddress].OpCode != OpCode.Meta || chunk.Code[baseAddress].NumVal != len)
					throw new ArgumentException("Invalid instruction count");

				// Before any of it runs, and before the fusion pass reads it as code of the compiler. Not for bytes that the
				// host has verified itself (Script.LoadVerifiedDump).
				if (!verified)
					DumpCheck.Check(this, chunk, baseAddress, len, hasUpvalues, lua55, luau);

				if ((flags & DUMP_FLAG_LOCATIONS) != 0)
					ReadSourceRefs(br, chunk, baseAddress, len, sourceID);

				EndOfDump(br, whole);
				chunk.Seal(baseAddress);
				return baseAddress;
			}
		}

		// A string or a file is one dump. A stream of the host can hold more behind it, for the next load.
		private static void EndOfDump(BinDumpBinaryReader br, bool whole)
		{
			br.Position = br.Position;

			if (whole && br.Left != 0)
				throw new ArgumentException("Bytes after the end of the chunk");
		}
	}
}
