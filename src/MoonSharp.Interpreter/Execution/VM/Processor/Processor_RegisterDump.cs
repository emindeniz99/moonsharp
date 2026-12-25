using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.IO;

namespace MoonSharp.Interpreter.Execution.VM
{
	// A dump of register code: after the header (Processor_BinaryDump.cs) the number of functions, then the function that was dumped and
	// those inside it, each after all that were met before it. A function says how many functions are in it, and the next ones that no
	// other has taken are these. Everything that register code needs is here. BinDumpBinaryWriter writes an int from -128 to 125 as one
	// byte. A change of ROp, of RInstr or of what is written here needs another DUMP_CHUNK_VERSION.
	sealed partial class Processor
	{
		const int OPERAND_A = 1, OPERAND_B = 2, OPERAND_C = 4, OPERAND_N = 8;
		// Which of these are not 0, -1 for VarArgs: a byte at the start of a function.
		const int HAS_VARARGS = 1, IS_CHUNK = 2, HAS_CACHES = 4, HAS_CONSTANTS = 8, HAS_NAMES = 16, HAS_FUNCTIONS = 32, HAS_NAME = 64;
		// A position: these flags, then the step from the first line of the position before it and the number of lines, unless both are
		// that line, then the columns. Without DUMP_FLAG_LOCATIONS a function has none and stands at line 0.
		const int POSITION_NONE = 1, POSITION_STEPSTOP = 2, POSITION_NOBREAKPOINT = 4, POSITION_SAMELINE = 8;
		// An instruction: ROp, and whether it is flagged (RegisterProto.IsFlagged); a byte with the step from the position of the
		// instruction before it (4 bits) and A (4 bits); what is too large for that byte; then N, B and C, those that the instruction
		// has (OperandsOf).
		const int FLAGGED = 0x80, FAR_STEP = 15, LEAST_STEP = -4, FAR_A = 15;
		// A statement: a byte with the steps from the one before it, of its instruction (3 bits) and of its position (4 bits), and whether
		// the number of temporaries follows; the same as before when not.
		const int FAR_PC = 7, FAR_POSITION = 15, TEMPORARIES = 0x80;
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
				case ROp.InitArray:
				case ROp.Concat: // N: how many more Concats the loop joins with this one
					return OPERAND_A | OPERAND_B | OPERAND_C | OPERAND_N;
				default:
					return OPERAND_A | OPERAND_B | OPERAND_C;
			}
		}

		/// <summary>
		/// The function and those inside it, in the order of a dump.
		/// </summary>
		private static List<RegisterProto> WithInnerFunctions(RegisterProto function)
		{
			List<RegisterProto> all = new List<RegisterProto>() { function };

			for (int k = 0; k < all.Count; k++)
				for (int f = 0; all[k].Functions != null && f < all[k].Functions.Length; f++)
					all.Add(all[k].Functions[f].Code);

			return all;
		}

		/// <summary>
		/// Whether only Luau's syntax gives an instruction like it.
		/// </summary>
		private static bool IsOfLuau(ref RInstr i)
		{
			return i.Op == ROp.ToStr || i.Op == ROp.JoinStr || i.Op == ROp.FloorDivRR || i.Op == ROp.FloorDivRK || i.Op == ROp.FloorDivKR
				|| (i.Op == ROp.ForEachPrep && i.N == 1);
		}

		private static bool HasLuau(List<RegisterProto> functions)
		{
			foreach (RegisterProto p in functions)
				for (int pc = 0; pc < p.Code.Length; pc++)
					if (IsOfLuau(ref p.Code[pc]))
						return true;

			return false;
		}

		private static void WriteRegisterCode(ByteCode chunk, BinDumpBinaryWriter bw, List<RegisterProto> functions, bool locations)
		{
			bw.Write(functions.Count);

			foreach (RegisterProto p in functions)
				WriteRegisterFunction(chunk, bw, p, locations);
		}

		private static void WriteRegisterFunction(ByteCode chunk, BinaryWriter bw, RegisterProto p, bool locations)
		{
			SymbolRef[] symbols = chunk.SymbolLists[p.SymbolList];

			// A name that a traceback made of the position (ByteCode.NameOf) is made again.
			bool named = p.Name != null && p.NameSource < 0;

			bw.Write((byte)((p.VarArgs >= 0 ? HAS_VARARGS : 0) | (p.IsChunk ? IS_CHUNK : 0) | (p.Caches.Length != 0 ? HAS_CACHES : 0)
				| (p.K.Length != 0 ? HAS_CONSTANTS : 0) | (p.Names.Length != 0 ? HAS_NAMES : 0) | (p.Functions != null ? HAS_FUNCTIONS : 0)
				| (named ? HAS_NAME : 0)));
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

			if (p.Functions != null)
				bw.Write(p.Functions.Length);

			if (named)
				bw.Write(p.Name);

			foreach (SymbolRef symbol in symbols)
				bw.Write(symbol.i_Name);

			// The names of upvalues are those of the variables that they are.
			for (int f = 0; p.Functions != null && f < p.Functions.Length; f++)
			{
				bw.Write(p.Functions[f].Upvalues.Length);

				foreach (SymbolRef upvalue in p.Functions[f].Upvalues)
					bw.Write(2 * upvalue.i_Index + (upvalue.i_Type == SymbolRefType.Upvalue ? 1 : 0));
			}

			// The positions of a function have numbers side by side (RegisterCompiler.NumberOf).
			int firstPosition = locations ? WritePositions(chunk, bw, p) : 0;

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

			foreach (string key in p.Keys)
				bw.Write(key);

			int position = 0;

			for (int i = 0; i < p.Code.Length; i++)
			{
				ref RInstr ins = ref p.Code[i];
				int operands = OperandsOf(ins.Op);
				int here = locations ? p.SourceNumber(i) - firstPosition : 0;
				int step = here - position;
				bool isFar = step < LEAST_STEP || step >= LEAST_STEP + FAR_STEP;
				int a = ins.A >= 0 && ins.A < FAR_A ? ins.A : FAR_A;
				position = here;

				bw.Write((byte)((int)ins.Op | (p.IsFlagged(i) ? FLAGGED : 0)));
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

			RStatement previous = new RStatement() { Source = firstPosition };

			foreach (RStatement s in p.Statements)
			{
				int pc = s.Pc - previous.Pc, step = locations ? s.Source - previous.Source : 0;
				bool isFar = pc < 0 || pc >= FAR_PC || step < 0 || step >= FAR_POSITION;
				bool isOther = s.Temporaries != previous.Temporaries;
				bw.Write((byte)((isFar ? FAR_PC | FAR_POSITION << 3 : pc | step << 3) | (isOther ? TEMPORARIES : 0)));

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
		/// Writes the positions of the function and returns the number of the first.
		/// </summary>
		private static int WritePositions(ByteCode chunk, BinaryWriter bw, RegisterProto p)
		{
			int first = Math.Min(p.FirstSource, p.LastSource), last = Math.Max(p.FirstSource, p.LastSource);

			for (int pc = 0; pc < p.Sources.Length; pc++)
			{
				first = Math.Min(first, p.SourceNumber(pc));
				last = Math.Max(last, p.SourceNumber(pc));
			}

			foreach (RStatement s in p.Statements)
			{
				first = Math.Min(first, s.Source);
				last = Math.Max(last, s.Source);
			}

			bw.Write(last - first + 1);
			bw.Write(p.FirstSource - first);
			bw.Write(p.LastSource - first);
			int line = 0;

			for (int k = first; k <= last; k++)
			{
				SourceRef source = chunk.SourceAt(k);

				if (source == null)
				{
					bw.Write((byte)POSITION_NONE);
					continue;
				}

				bool sameLine = source.FromLine == line && source.ToLine == line;
				bw.Write((byte)((source.IsStepStop ? POSITION_STEPSTOP : 0) | (source.CannotBreakpoint ? POSITION_NOBREAKPOINT : 0) | (sameLine ? POSITION_SAMELINE : 0)));

				if (!sameLine)
				{
					bw.Write(source.FromLine - line);
					bw.Write(source.ToLine - source.FromLine);
					line = source.FromLine;
				}

				bw.Write(source.FromChar);
				bw.Write(source.ToChar - source.FromChar);
			}

			return first;
		}

		/// <summary>
		/// Reads the positions of a function into the chunk and returns the number of the first.
		/// </summary>
		private static int ReadPositions(BinDumpBinaryReader br, ByteCode chunk, RegisterProto p, int sourceID, out int count)
		{
			count = Count(br);
			int first = chunk.NextSource, line = 0;
			p.FirstSource = first + Within(br.ReadInt32(), count - 1);
			p.LastSource = first + Within(br.ReadInt32(), count - 1);

			for (int k = 0; k < count; k++)
			{
				int flags = br.ReadByte();
				SourceRef source = null;

				if ((flags & POSITION_NONE) == 0)
				{
					int toLine = line;

					if ((flags & POSITION_SAMELINE) == 0)
					{
						line += br.ReadInt32();
						toLine = line + br.ReadInt32();
					}

					int fromChar = br.ReadInt32();
					source = new SourceRef(sourceID, fromChar, fromChar + br.ReadInt32(), line, toLine, (flags & POSITION_STEPSTOP) != 0);

					if ((flags & POSITION_NOBREAKPOINT) != 0)
						source.SetNoBreakPoint();
				}

				chunk.AppendSource(source);
			}

			return first;
		}

		/// <summary>
		/// Reads what <see cref="WriteRegisterCode"/> wrote. What is read here can neither ask for more memory than a few times the length of
		/// the dump nor point out of the function; <see cref="RegisterCheck"/> looks at what the instructions do, before any of it runs.
		/// </summary>
		private void ReadRegisterCode(BinDumpBinaryReader br, ByteCode chunk, int sourceID, bool locations, bool hasUpvalues, RegisterCheck check)
		{
			int count = Count(br), first = chunk.Count;

			// Of each function that was named: what its upvalues are called.
			var upvalues = new DataStructs.GrowingArray<SymbolRef[]>();
			upvalues.Add(hasUpvalues ? new[] { SymbolRef.Upvalue(WellKnownSymbols.ENV, 0) } : DataStructs.NoItems<SymbolRef>.Array);

			int nowhere = chunk.NextSource;

			if (!locations)
				chunk.AppendSource(new SourceRef(sourceID, 0, 0, 0, 0, false));

			for (int k = 0; k < count; k++)
			{
				if (k == upvalues.Count)
					throw InvalidRegisterCode();

				RegisterProto p = ReadRegisterFunction(br, chunk, sourceID, locations ? -1 : nowhere, first, upvalues, upvalues[k]);

				if (p.IsChunk && (k > 0 || !hasUpvalues))
					throw InvalidRegisterCode();

				if (check != null)
					check.Check(p, k, upvalues[k].Length);

				chunk.AddRegisterCode(p);
				m_Script.CountCode(chunk);
			}

			if (count == 0 || count != upvalues.Count)
				throw InvalidRegisterCode();

			chunk.SealRegisters();
		}

		private RegisterProto ReadRegisterFunction(BinDumpBinaryReader br, ByteCode chunk, int sourceID, int nowhere, int firstAddress,
			DataStructs.GrowingArray<SymbolRef[]> allUpvalues, SymbolRef[] upvalues)
		{
			RegisterProto p = new RegisterProto();
			int has = br.ReadByte();
			p.Parameters = br.ReadInt32();
			p.Locals = Count(br);
			p.FrameSize = br.ReadInt32();
			int length = Count(br), statements = Count(br), scopes = Count(br);
			p.VarArgs = (has & HAS_VARARGS) != 0 ? Within(br.ReadInt32(), p.Locals - 1) : -1;
			p.IsChunk = (has & IS_CHUNK) != 0;
			int caches = (has & HAS_CACHES) != 0 ? Within(Count(br), short.MaxValue + 1) : 0;
			int constants = (has & HAS_CONSTANTS) != 0 ? Count(br) : 0;
			int names = (has & HAS_NAMES) != 0 ? Count(br) : 0;
			int functions = (has & HAS_FUNCTIONS) != 0 ? Count(br) : 0;

			if (length == 0 || p.Parameters < 0 || p.Parameters > p.Locals || p.FrameSize < p.Locals || p.FrameSize > short.MaxValue || (p.IsChunk && p.Locals == 0))
				throw InvalidRegisterCode();

			// Before the arrays are made: each is as long as the dump at most, all of them together are not.
			m_Script.ChargeLoad(12L * length + 12L * statements + 24L * scopes + 16L * caches + (long)MemoryMeter.ValueBytes * constants
				+ 80L * names + 24L * functions + (long)MemoryMeter.SymbolBytes * p.Locals);

			p.Code = p.Run = new RInstr[length];
			p.Sources = new int[length];
			p.Statements = new RStatement[statements];
			p.Scopes = new RScope[scopes];
			p.Caches = new FieldCache[caches];
			p.Keys = new string[caches];
			p.K = new LuaValue[constants];
			p.Names = new RNames[names];
			p.Functions = functions != 0 ? new RFunction[functions] : null;
			p.Name = (has & HAS_NAME) != 0 ? br.ReadString() : null;
			chunk.AddString(p.Name);

			SymbolRef[] symbols = new SymbolRef[p.Locals];

			for (int k = 0; k < symbols.Length; k++)
			{
				symbols[k] = SymbolRef.Local(br.ReadString(), k);
				symbols[k].i_VarArgs = k == p.VarArgs;
				chunk.AddKey(symbols[k].i_Name);
			}

			p.SymbolList = chunk.AddSymbolList(symbols);

			for (int f = 0; f < functions; f++)
			{
				SymbolRef[] taken = new SymbolRef[Count(br)];

				for (int k = 0; k < taken.Length; k++)
				{
					int variable = br.ReadInt32();
					int index = Within(variable >> 1, ((variable & 1) != 0 ? upvalues : symbols).Length - 1);

					if ((variable & 1) != 0)
						taken[k] = SymbolRef.Upvalue(upvalues[index].i_Name, index);
					else if (index != p.VarArgs) // which does not outlive its function
						taken[k] = symbols[index];
					else
						throw InvalidRegisterCode();
				}

				p.Functions[f] = new RFunction() { Address = firstAddress + allUpvalues.Count, Upvalues = taken };
				allUpvalues.Add(taken);
			}

			int firstPosition = nowhere, positions = 1;
			p.FirstSource = p.LastSource = nowhere;

			if (nowhere < 0)
				firstPosition = ReadPositions(br, chunk, p, sourceID, out positions);

			p.NameSource = p.Name == null && !p.IsChunk ? p.FirstSource : -1;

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
					case K_STRING: p.K[i] = LuaValue.FromString(br.ReadString()); chunk.AddKey((string)p.K[i].Object); break;
					default: throw InvalidRegisterCode();
				}
			}

			for (int i = 0; i < p.Keys.Length; i++)
			{
				p.Keys[i] = br.ReadString();
				chunk.AddKey(p.Keys[i]);
			}

			int position = 0;

			for (int i = 0; i < p.Code.Length; i++)
			{
				ref RInstr ins = ref p.Code[i];
				int op = br.ReadByte();
				ins.Op = (ROp)(op & ~FLAGGED);
				int packed = br.ReadByte();
				int step = packed & 15, a = packed >> 4;
				int operands = OperandsOf(ins.Op);

				position = Within(position + (step == FAR_STEP ? br.ReadInt32() : step + LEAST_STEP), positions - 1);
				p.Sources[i] = (op & FLAGGED) != 0 ? ~(firstPosition + position) : firstPosition + position;
				ins.A = (short)(a == FAR_A ? br.ReadInt32() : a);

				if ((operands & OPERAND_N) != 0)
					ins.N = br.ReadSByte();

				if ((operands & OPERAND_B) != 0)
					ins.B = (short)br.ReadInt32();

				if ((operands & OPERAND_C) != 0)
					ins.C = (short)br.ReadInt32();
			}

			RStatement s = new RStatement() { Source = firstPosition };

			for (int i = 0; i < p.Statements.Length; i++)
			{
				int packed = br.ReadByte();
				int pc = packed & 7, step = packed >> 3 & 15;

				s.Pc += pc == FAR_PC ? br.ReadInt32() : pc;
				s.Source += pc == FAR_PC ? br.ReadInt32() : step;

				if ((packed & TEMPORARIES) != 0)
					s.Temporaries = br.ReadInt32();

				Within(s.Source - firstPosition, positions - 1);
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
					FromStatement = StatementBefore(last, from),
					ToStatement = to == int.MaxValue ? 0 : StatementBefore(last, to),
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
					chunk.AddKey(n.Keys[k]);
				}

				p.Names[i] = n;
			}

			return p;
		}

		/// <summary>
		/// For each instruction the last statement that starts before it or with it, -1 for none: the compiler notes for
		/// a scope the statement that had started when it wrote the first and the last instruction of the scope
		/// (RScope.FromStatement, ToStatement), for a debugger at a statement without code, and a dump does not hold that.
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

		private static int StatementBefore(int[] last, int pc)
		{
			return pc <= 0 ? -1 : last[Math.Min(pc, last.Length) - 1];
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
