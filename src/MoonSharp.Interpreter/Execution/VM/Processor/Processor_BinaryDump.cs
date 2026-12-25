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
		const byte DUMP_FLAG_LUAU = 2;      // an instruction that only Luau's syntax uses
		const byte DUMP_FLAG_LUA55 = 4;     // what a Lua 5.5 script writes: its instructions and integer constants. Each mode loads only its own dumps.
		const byte DUMP_FLAG_REGISTERS = 8; // always set. A dump without it is of a script that had RegisterVm = false, when that chose another engine.
		const byte DUMP_FLAGS = DUMP_FLAG_LOCATIONS | DUMP_FLAG_LUAU | DUMP_FLAG_LUA55 | DUMP_FLAG_REGISTERS;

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
				byte flags = includeSourceLocations ? DUMP_FLAG_LOCATIONS : (byte)0;

				if (m_Lua55)
					flags |= DUMP_FLAG_LUA55;

				List<RegisterProto> functions = WithInnerFunctions(chunk.RegisterCodeAt(baseAddress));
				WriteHeader(bw, (byte)(flags | DUMP_FLAG_REGISTERS | (HasLuau(functions) ? DUMP_FLAG_LUAU : 0)), hasUpvalues);
				WriteRegisterCode(chunk, bw, functions, includeSourceLocations);
			}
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

			if ((flags & DUMP_FLAG_REGISTERS) == 0)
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

		internal int Undump(ByteCode chunk, Stream stream, int sourceID, bool whole, bool verified, out bool hasUpvalues)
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

				ReadRegisterCode(br, chunk, sourceID, (flags & DUMP_FLAG_LOCATIONS) != 0, hasUpvalues, verified ? null : new RegisterCheck(this, chunk, lua55, luau));
				EndOfDump(br, whole);
				chunk.Seal();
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
