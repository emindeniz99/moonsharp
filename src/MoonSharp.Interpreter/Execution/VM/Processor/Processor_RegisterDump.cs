using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using MoonSharp.Interpreter.IO;

namespace MoonSharp.Interpreter.Execution.VM
{
	// The register code in a dump: a block after everything else, its length in bytes first, so that a Script without
	// ScriptOptions.RegisterVm goes over it. It starts with REGISTER_CODE_VERSION and the number of functions; each has its length
	// and all counts before its arrays. Addresses of stack code count from the Meta of the function. BinDumpBinaryWriter writes an
	// int from -128 to 125 as one byte.
	sealed partial class Processor
	{
		// A change of ROp, of RInstr or of what is written here needs another one.
		const byte REGISTER_CODE_VERSION = 6;

		const int OPERAND_A = 1, OPERAND_B = 2, OPERAND_C = 4, OPERAND_N = 8;
		// Which of these are not 0, -1 for VarArgs: a byte at the start of a function.
		const int HAS_VARARGS = 1, IS_CHUNK = 2, HAS_CACHES = 4, HAS_CONSTANTS = 8, HAS_NAMES = 16;
		// An instruction: ROp; a byte with the step from the stack address of the instruction before it (4 bits) and A (4 bits); what
		// is too large for that byte; then N, B and C, those that the instruction has (OperandsOf).
		const int FAR_STEP = 15, LEAST_STEP = -4, FAR_A = 15;
		// A statement: a byte with the steps from the one before it, of the register code (3 bits) and of the stack code (4 bits),
		// and whether the number of temporaries follows; the same as before when not.
		const int FAR_PC = 7, FAR_ADDRESS = 15, TEMPORARIES = 0x80;
		// A scope: a byte with the step of From (4 bits), and which of the others follow. Without them Local is the next one, To that
		// of the scope before, at first the end of the code, and Written is From.
		const int FAR_FROM = 15, SCOPE_LOCAL = 0x10, SCOPE_TO = 0x20, SCOPE_WRITTEN = 0x40;
		// A constant: a byte for what it is, then its value.
		const byte K_NIL = 0, K_FALSE = 1, K_TRUE = 2, K_SMALL_NUMBER = 3, K_NUMBER = 4, K_SMALL_INTEGER = 5, K_INTEGER = 6, K_STRING = 7;

		/// <summary>
		/// The operands that an instruction has. The others are 0, and not in a dump.
		/// </summary>
		private static int OperandsOf(ROp op)
		{
			switch (op)
			{
				case ROp.Ret0:
					return 0;
				case ROp.Jmp:
					return OPERAND_C;
				case ROp.LoadNil:
				case ROp.CloseFrom:
				case ROp.Ret1:
				case ROp.Closure:
				case ROp.Close:
					return OPERAND_A;
				case ROp.Move:
				case ROp.LoadK:
				case ROp.LoadN:
				case ROp.GetUpval:
				case ROp.SetUpval:
				case ROp.BitNot:
				case ROp.Unm:
				case ROp.Not:
				case ROp.Len:
				case ROp.LenI:
				case ROp.ToStr:
				case ROp.ForNum:
				case ROp.LastArgs:
				case ROp.Pack:
				case ROp.ToClose:
				case ROp.GlobalDef:
					return OPERAND_A | OPERAND_B;
				case ROp.JmpX:
					return OPERAND_B | OPERAND_C;
				case ROp.JmpIf:
				case ROp.JmpIfNot:
				case ROp.RetN:
					return OPERAND_A | OPERAND_C;
				case ROp.CallT:
					return OPERAND_A | OPERAND_N;
				case ROp.Open:
				case ROp.ForEachPrep:
					return OPERAND_A | OPERAND_B | OPERAND_N;
				case ROp.Bits:
				case ROp.VarArgTbl:
				case ROp.TestSet:
				case ROp.GetTableM:
				case ROp.SetTableM:
				case ROp.ForEach:
				case ROp.IterCall:
				case ROp.Call:
				case ROp.NewTable:
				case ROp.NewObject:
				case ROp.InitName:
				case ROp.InitArray:
				case ROp.Concat: // N: how many more Concats the loop joins with this one
					return OPERAND_A | OPERAND_B | OPERAND_C | OPERAND_N;
				default:
					return OPERAND_A | OPERAND_B | OPERAND_C;
			}
		}

		private static int CountRegisterCode(ByteCode chunk, int first, int length)
		{
			int functions = 0;

			for (int i = first; i <= first + length; i++)
			{
				if (chunk.RegisterCodeAt(i) != null)
					functions++;
			}

			return functions;
		}

		private static void WriteRegisterCode(ByteCode chunk, BinDumpBinaryWriter bw, int baseAddress, int length, int functions)
		{
			using (MemoryStream block = new MemoryStream())
			using (MemoryStream function = new MemoryStream())
			using (BinDumpBinaryWriter blockWriter = new BinDumpBinaryWriter(block, Encoding.UTF8, bw))
			using (BinDumpBinaryWriter functionWriter = new BinDumpBinaryWriter(function, Encoding.UTF8, bw))
			{
				blockWriter.Write(REGISTER_CODE_VERSION);
				blockWriter.Write(functions);

				for (int meta = baseAddress; meta <= baseAddress + length; meta++)
				{
					RegisterProto p = chunk.RegisterCodeAt(meta);

					if (p == null)
						continue;

					function.SetLength(0);
					WriteRegisterFunction(functionWriter, p, meta);
					functionWriter.Flush();

					blockWriter.Write(meta - baseAddress);
					blockWriter.Write((int)function.Length);
					blockWriter.Flush();
					function.WriteTo(block);
				}

				blockWriter.Flush();

				bw.Write((int)block.Length);
				bw.Flush();
				block.WriteTo(bw.BaseStream);
			}
		}

		private static void WriteRegisterFunction(BinaryWriter bw, RegisterProto p, int meta)
		{
			bw.Write((byte)((p.VarArgs >= 0 ? HAS_VARARGS : 0) | (p.IsChunk ? IS_CHUNK : 0) | (p.Caches.Length != 0 ? HAS_CACHES : 0)
				| (p.K.Length != 0 ? HAS_CONSTANTS : 0) | (p.Names.Length != 0 ? HAS_NAMES : 0)));
			bw.Write(p.Parameters);
			bw.Write(p.Locals);
			bw.Write(p.FrameSize);
			bw.Write(p.Code.Length);
			bw.Write(p.Statements.Length);
			bw.Write(p.Scopes.Length);

			if (p.VarArgs >= 0)
				bw.Write(p.VarArgs);

			if (p.Caches.Length != 0)
				bw.Write(p.Caches.Length);

			if (p.K.Length != 0)
				bw.Write(p.K.Length);

			if (p.Names.Length != 0)
				bw.Write(p.Names.Length);

			foreach (LuaValue k in p.K)
			{
				if (k.Type == DataType.Boolean)
				{
					bw.Write(k.Number != 0 ? K_TRUE : K_FALSE);
				}
				else if (k.Type == DataType.Number)
				{
					// Most are small integers. -0 is not one.
					if (k.Number == (int)k.Number && !double.IsNegativeInfinity(1 / k.Number))
					{
						bw.Write(K_SMALL_NUMBER);
						bw.Write((int)k.Number);
					}
					else
					{
						bw.Write(K_NUMBER);
						bw.Write(k.Number);
					}
				}
				else if (k.Type == LuaValue.IntegerType)
				{
					if (k.Integer == (int)k.Integer)
					{
						bw.Write(K_SMALL_INTEGER);
						bw.Write((int)k.Integer);
					}
					else
					{
						bw.Write(K_INTEGER);
						bw.Write(k.Integer);
					}
				}
				else if (k.Type == DataType.String)
				{
					bw.Write(K_STRING);
					bw.Write((string)k.Object);
				}
				else
				{
					bw.Write(K_NIL);
				}
			}

			int address = meta;

			for (int i = 0; i < p.Code.Length; i++)
			{
				ref RInstr ins = ref p.Code[i];
				int operands = OperandsOf(ins.Op);
				int step = p.Stack[i] - address;
				bool isFar = step < LEAST_STEP || step >= LEAST_STEP + FAR_STEP;
				int a = ins.A >= 0 && ins.A < FAR_A ? ins.A : FAR_A;
				address = p.Stack[i];

				bw.Write((byte)ins.Op);
				bw.Write((byte)((isFar ? FAR_STEP : step - LEAST_STEP) | a << 4));

				if (isFar)
					bw.Write(step);

				if (a == FAR_A)
					bw.Write((int)ins.A);

				if ((operands & OPERAND_N) != 0)
					bw.Write(ins.N);

				if ((operands & OPERAND_B) != 0)
					bw.Write((int)ins.B);

				if ((operands & OPERAND_C) != 0)
					bw.Write((int)ins.C);
			}

			RStatement previous = new RStatement() { Address = meta };

			foreach (RStatement s in p.Statements)
			{
				int pc = s.Pc - previous.Pc, step = s.Address - previous.Address;
				bool isFar = pc < 0 || pc >= FAR_PC || step < 0 || step >= FAR_ADDRESS;
				bool isOther = s.Temporaries != previous.Temporaries;
				bw.Write((byte)((isFar ? FAR_PC | FAR_ADDRESS << 3 : pc | step << 3) | (isOther ? TEMPORARIES : 0)));

				if (isFar)
				{
					bw.Write(pc);
					bw.Write(step);
				}

				if (isOther)
					bw.Write(s.Temporaries);

				previous = s;
			}

			int from = 0, to = p.Code.Length, local = -1;

			foreach (RScope s in p.Scopes)
			{
				int step = s.From - from;
				int follow = (s.Local != local + 1 ? SCOPE_LOCAL : 0) | (s.To != to ? SCOPE_TO : 0) | (s.Written != s.From ? SCOPE_WRITTEN : 0);

				bool isFar = step < 0 || step >= FAR_FROM;
				bw.Write((byte)((isFar ? FAR_FROM : step) | follow));

				if (isFar)
					bw.Write(step);

				if ((follow & SCOPE_LOCAL) != 0)
					bw.Write(s.Local);

				if ((follow & SCOPE_TO) != 0)
					bw.Write(s.To - s.From);

				if ((follow & SCOPE_WRITTEN) != 0)
					bw.Write(s.Written - s.From);

				from = s.From;
				to = s.To;
				local = s.Local;
			}

			foreach (RNames n in p.Names)
			{
				bw.Write(n.Positional);
				bw.Write(n.Keys.Length);

				foreach (string key in n.Keys)
					bw.Write(key);
			}
		}

		/// <summary>
		/// Reads what <see cref="WriteRegisterCode(ByteCode, BinDumpBinaryWriter, int, int, int)"/> wrote: the functions by the address of their
		/// Meta. What is read here can neither ask for more memory than the dump has bytes nor point out of the chunk;
		/// <see cref="DumpCheck.CheckRegisterCode"/> checks what the instructions do.
		/// </summary>
		private DataStructs.GrowingArray<RFunction> ReadRegisterCode(BinDumpBinaryReader br, ByteCode bytecode, int baseAddress, int length, DumpCheck check)
		{
			int bytes = br.ReadInt32();

			if (bytes < 0 || bytes > br.Left)
				throw new ArgumentException("Invalid block length");

			long blockEnd = br.Position + bytes;

			if (!m_Script.Options.RegisterVm)
			{
				br.Position = blockEnd;
				return null;
			}

			if (br.ReadByte() != REGISTER_CODE_VERSION)
				throw InvalidRegisterCode();

			var functions = new DataStructs.GrowingArray<RFunction>();

			for (int left = Count(br); left > 0; left--)
			{
				int meta = baseAddress + Within(br.ReadInt32(), length - 1);
				long end = Count(br) + br.Position;

				if (bytecode.Code[meta].OpCode != OpCode.Meta || bytecode.Code[meta + 1].OpCode != OpCode.BeginFn)
					throw InvalidRegisterCode();

				RegisterProto p = ReadRegisterFunction(br, bytecode, meta, baseAddress + length);

				// Before any of it runs: a file can hold anything (DumpCheck_Registers.cs).
				if (check != null)
					check.CheckRegisterCode(meta, p);

				AddWhatStackCodeHas(bytecode, p, meta);
				functions.Add(new RFunction() { Address = meta, Code = p });

				if (br.Position != end)
					throw InvalidRegisterCode();
			}

			if (br.Position != blockEnd)
				throw InvalidRegisterCode();

			return functions;
		}

		/// <summary>
		/// The positions, the names of the fields, the functions inside the function, its name and where it stands: not in
		/// the block, because the stack instructions have them. The register compiler takes them from there too.
		/// </summary>
		private static void AddWhatStackCodeHas(ByteCode bytecode, RegisterProto p, int meta)
		{
			p.Sources = new int[p.Code.Length];
			p.Keys = new string[p.Caches.Length];
			int functions = 0;

			if (!bytecode.NameAndPlace(p, meta))
				throw InvalidRegisterCode();

			for (int i = 0; i < p.Code.Length; i++)
			{
				if (p.Code[i].Op == ROp.Closure)
					functions++;
			}

			// A Closure names its function by a number, in the order of the code, as the compiler counts them.
			p.Functions = functions == 0 ? null : new RFunction[functions];
			functions = 0;

			for (int i = 0; i < p.Code.Length; i++)
			{
				ref RInstr ins = ref p.Code[i];
				p.Sources[i] = bytecode.SourceIndexOf(p.Stack[i]);
				OpCode same = bytecode.Code[p.Stack[i]].OpCode;
				int cache;

				switch (ins.Op)
				{
					case ROp.Closure:
						{
							// The check does not look at code that nothing reaches, and a verified dump has no check.
							CodeInstruction made = bytecode.Code[p.Stack[i]];

							if (made.OpCode != OpCode.Closure || (uint)made.Ref >= (uint)bytecode.SymbolLists.Length || (uint)made.NumVal >= (uint)bytecode.Count)
								throw InvalidRegisterCode();

							ins.Wide = functions;
							p.Functions[functions++] = new RFunction() { Address = made.NumVal, Upvalues = bytecode.SymbolLists[made.Ref] };
						}
						continue;
					case ROp.Call:
					case ROp.CallT:
						if (same == OpCode.ThisCall)
							p.Sources[i] = ~p.Sources[i];
						continue;
					case ROp.GetTable:
					case ROp.GetTableI:
					case ROp.GetTableM:
					case ROp.SetTable:
					case ROp.SetTableI:
					case ROp.SetTableM:
						if (same == OpCode.IndexN || same == OpCode.IndexSetN || same == OpCode.IndexL || same == OpCode.IndexSetL)
							p.Sources[i] = ~p.Sources[i];
						continue;
					case ROp.GetField:
					case ROp.GetTabUp:
					case ROp.Self:
						cache = ins.C;
						break;
					case ROp.SetField:
					case ROp.SetTabUp:
					case ROp.InitName:
						cache = ins.B;
						break;
					default:
						continue;
				}

				if (same == OpCode.Index || same == OpCode.IndexSet)
					p.Sources[i] = ~p.Sources[i];

				// The check does not look at code that nothing reaches.
				if ((uint)cache >= (uint)p.Keys.Length)
					continue;

				int site = bytecode.Code[p.Stack[i]].Ref;

				if (ins.Op == ROp.InitName)
					p.Keys[cache] = (uint)ins.N < (uint)p.K.Length ? p.K[ins.N].Object as string : null;
				else if (bytecode.Fields != null && (uint)site < (uint)bytecode.Fields.Length && bytecode.Fields[site].Key != null)
					p.Keys[cache] = bytecode.Fields[site].Key.CastToString();
			}
		}

		private static RegisterProto ReadRegisterFunction(BinDumpBinaryReader br, ByteCode bytecode, int meta, int lastAddress)
		{
			RegisterProto p = new RegisterProto();
			p.SymbolList = bytecode.Code[meta + 1].Ref;
			int has = br.ReadByte();
			p.Parameters = br.ReadInt32();
			p.Locals = br.ReadInt32();
			p.FrameSize = br.ReadInt32();
			p.Code = new RInstr[Count(br)];
			p.Run = p.Code;
			p.Stack = new int[p.Code.Length];
			p.Statements = new RStatement[Count(br)];
			p.Scopes = new RScope[Count(br)];
			p.VarArgs = (has & HAS_VARARGS) != 0 ? Within(br.ReadInt32(), p.Locals - 1) : -1;
			p.IsChunk = (has & IS_CHUNK) != 0;
			p.Caches = new FieldCache[(has & HAS_CACHES) != 0 ? Within(br.ReadInt32(), short.MaxValue + 1) : 0];
			p.K = new LuaValue[(has & HAS_CONSTANTS) != 0 ? Count(br) : 0];
			p.Names = new RNames[(has & HAS_NAMES) != 0 ? Count(br) : 0];

			if (p.Locals != bytecode.SymbolLists[p.SymbolList].Length || p.Parameters < 0 || p.Parameters > p.Locals
				|| p.FrameSize < p.Locals || p.FrameSize > short.MaxValue || (p.IsChunk && p.Locals == 0))
				throw InvalidRegisterCode();

			for (int i = 0; i < p.K.Length; i++)
			{
				switch (br.ReadByte())
				{
					case K_NIL: break;
					case K_FALSE: p.K[i] = LuaValue.FromBoolean(false); break;
					case K_TRUE: p.K[i] = LuaValue.FromBoolean(true); break;
					case K_SMALL_NUMBER: p.K[i] = LuaValue.FromNumber(br.ReadInt32()); break;
					case K_NUMBER: p.K[i] = LuaValue.FromNumber(br.ReadDouble()); break;
					case K_SMALL_INTEGER: p.K[i] = LuaValue.FromInteger(br.ReadInt32()); break;
					case K_INTEGER: p.K[i] = LuaValue.FromInteger(br.ReadInt64()); break;
					case K_STRING: p.K[i] = LuaValue.FromString(br.ReadString()); break;
					default: throw InvalidRegisterCode();
				}
			}

			int address = meta;

			for (int i = 0; i < p.Code.Length; i++)
			{
				ref RInstr ins = ref p.Code[i];
				ins.Op = (ROp)br.ReadByte();
				int packed = br.ReadByte();
				int step = packed & 15, a = packed >> 4;
				int operands = OperandsOf(ins.Op);

				address += step == FAR_STEP ? br.ReadInt32() : step + LEAST_STEP;
				Within(address - meta, lastAddress - meta);
				p.Stack[i] = address;
				ins.A = (short)(a == FAR_A ? br.ReadInt32() : a);

				if ((operands & OPERAND_N) != 0)
					ins.N = br.ReadSByte();

				if ((operands & OPERAND_B) != 0)
					ins.B = (short)br.ReadInt32();

				if ((operands & OPERAND_C) != 0)
					ins.C = (short)br.ReadInt32();
			}

			RStatement s = new RStatement() { Address = meta };

			for (int i = 0; i < p.Statements.Length; i++)
			{
				int packed = br.ReadByte();
				int pc = packed & 7, step = packed >> 3 & 15;

				s.Pc += pc == FAR_PC ? br.ReadInt32() : pc;
				s.Address += pc == FAR_PC ? br.ReadInt32() : step;

				if ((packed & TEMPORARIES) != 0)
					s.Temporaries = br.ReadInt32();

				Within(s.Address - meta, lastAddress - meta);
				Within(s.Temporaries, p.FrameSize - p.Locals);
				p.Statements[i] = s;
			}

			int from = 0, to = p.Code.Length, local = -1;
			int[] last = LastStatements(p);

			for (int i = 0; i < p.Scopes.Length; i++)
			{
				int packed = br.ReadByte();
				from += (packed & 15) == FAR_FROM ? br.ReadInt32() : packed & 15;
				local = Within((packed & SCOPE_LOCAL) != 0 ? br.ReadInt32() : local + 1, p.Locals - 1);

				if ((packed & SCOPE_TO) != 0)
					to = from + br.ReadInt32();

				p.Scopes[i] = new RScope()
				{
					Local = local,
					From = from,
					To = to,
					Written = (packed & SCOPE_WRITTEN) != 0 ? from + br.ReadInt32() : from,
					FromAddress = AddressBefore(p, last, from),
					ToAddress = to == int.MaxValue ? 0 : AddressBefore(p, last, to),
				};
			}

			for (int i = 0; i < p.Names.Length; i++)
			{
				RNames n = new RNames() { Positional = Within(br.ReadInt32(), short.MaxValue) };
				n.Keys = new string[Count(br)];
				n.Hashes = new int[n.Keys.Length];

				for (int k = 0; k < n.Keys.Length; k++)
				{
					n.Keys[k] = br.ReadString();
					n.Hashes[k] = Table.HashString(n.Keys[k]);
				}

				p.Names[i] = n;
			}

			return p;
		}

		/// <summary>
		/// For each instruction the last statement that starts before it or with it, -1 for none: the compiler notes for
		/// a scope the statement that had started when it wrote the first and the last instruction of the scope
		/// (RScope.FromAddress, ToAddress), for a debugger at a statement without code, and a dump does not hold that.
		/// One scope in 13,000 differs: the last statement of its block has no code, as a label. There a debugger of a
		/// dump does not show the locals of the block.
		/// </summary>
		private static int[] LastStatements(RegisterProto p)
		{
			int[] last = new int[p.Code.Length + 1];

			for (int pc = 0; pc < last.Length; pc++)
				last[pc] = -1;

			for (int k = 0; k < p.Statements.Length; k++)
			{
				if ((uint)p.Statements[k].Pc < (uint)last.Length)
					last[p.Statements[k].Pc] = k;
			}

			for (int pc = 1; pc < last.Length; pc++)
				last[pc] = Math.Max(last[pc], last[pc - 1]);

			return last;
		}

		private static int AddressBefore(RegisterProto p, int[] last, int pc)
		{
			int statement = pc <= 0 ? -1 : last[Math.Min(pc, last.Length) - 1];
			return statement < 0 ? -1 : p.Statements[statement].Address;
		}

		private static ArgumentException InvalidRegisterCode()
		{
			return new ArgumentException("Invalid register code");
		}

		private static int Within(int value, int last)
		{
			if (value < 0 || value > last)
				throw InvalidRegisterCode();

			return value;
		}

		/// <summary>
		/// The length of an array that follows. Each element takes a byte or more.
		/// </summary>
		private static int Count(BinDumpBinaryReader br)
		{
			return Within(br.ReadInt32(), (int)Math.Min(br.Left, int.MaxValue));
		}
	}
}
