using System;
using System.Collections.Generic;
using System.IO;

namespace MoonSharp.Interpreter.Execution.VM
{
	// The register code in a dump, after everything else: a dump holds it when the functions had it, and a Script without
	// ScriptOptions.RegisterVm reads over it.
	sealed partial class Processor
	{
		// Added to the version of a dump with register code. A change of ROp or of RInstr needs another one.
		const int DUMP_CHUNK_REGISTERS = 0x100;
		const int FAR_STEP = 15;

		private bool HasRegisterCode(int first, int length)
		{
			for (int i = first; i <= first + length; i++)
			{
				if (m_RootChunk.RegisterCodeAt(i) != null)
					return true;
			}

			return false;
		}

		private void WriteRegisterCode(BinaryWriter bw, int baseAddress, int length)
		{
			for (int meta = baseAddress; meta <= baseAddress + length; meta++)
			{
				RegisterProto p = m_RootChunk.RegisterCodeAt(meta);

				if (p == null)
					continue;

				bw.Write(meta - baseAddress);
				bw.Write(p.Parameters);
				bw.Write(p.Locals);
				bw.Write(p.FrameSize);
				bw.Write(p.VarArgs);
				bw.Write(p.IsChunk);
				bw.Write(p.Caches.Length);
				bw.Write(p.K.Length);

				foreach (LuaValue k in p.K)
				{
					bw.Write((byte)k.Type);

					if (k.Type == DataType.Boolean)
					{
						bw.Write(k.Number != 0);
					}
					else if (k.Type == DataType.Number)
					{
						// Most are small integers. -0 is not one.
						bool isInteger = k.Number == (int)k.Number && !double.IsNegativeInfinity(1 / k.Number);
						bw.Write(isInteger);

						if (isInteger)
							bw.Write((int)k.Number);
						else
							bw.Write(k.Number);
					}
					else if (k.Type == LuaValue.IntegerType)
						bw.Write(k.Integer);
					else if (k.Type == DataType.String)
						bw.Write((string)k.Object);
				}

				bw.Write(p.Code.Length);
				int previous = meta;

				for (int i = 0; i < p.Code.Length; i++)
				{
					ref RInstr ins = ref p.Code[i];
					int step = p.Stack[i] - previous;
					previous = p.Stack[i];
					bool near = step >= 0 && step < FAR_STEP;

					// Which operands follow, and how far the stack instruction is from the last one.
					bw.Write((byte)ins.Op);
					bw.Write((byte)((ins.N != 0 ? 1 : 0) | (ins.A != 0 ? 2 : 0) | (ins.B != 0 ? 4 : 0) | (ins.C != 0 ? 8 : 0) | (near ? step : FAR_STEP) << 4));

					if (ins.N != 0) bw.Write(ins.N);
					if (ins.A != 0) bw.Write((int)ins.A);
					if (ins.B != 0) bw.Write((int)ins.B);
					if (ins.C != 0) bw.Write((int)ins.C);
					if (!near) bw.Write(step);
				}

				bw.Write(p.Statements.Length);
				int pc = 0;
				previous = meta;

				foreach (RStatement s in p.Statements)
				{
					bw.Write(s.Pc - pc);
					bw.Write(s.Address - previous);
					bw.Write(s.Temporaries);
					pc = s.Pc;
					previous = s.Address;
				}

				bw.Write(p.Scopes.Length);

				foreach (RScope s in p.Scopes)
				{
					bw.Write(s.Local);
					bw.Write(s.From);
					bw.Write(s.To - s.From);
					bw.Write(s.Written - s.From);
				}

				bw.Write(p.Names.Length);

				foreach (RNames n in p.Names)
				{
					bw.Write(n.Positional);
					bw.Write(n.Keys.Length);

					foreach (string key in n.Keys)
						bw.Write(key);
				}
			}

			bw.Write(-1);
		}

		/// <summary>
		/// Reads what <see cref="WriteRegisterCode"/> wrote: the functions by the address of their Meta. Like the rest of a
		/// dump it is not verified, but what is read here can neither ask for more memory than the dump has bytes nor
		/// point out of the chunk.
		/// </summary>
		private static List<KeyValuePair<int, RegisterProto>> ReadRegisterCode(BinaryReader br, ByteCode bytecode, int baseAddress, int length)
		{
			var functions = new List<KeyValuePair<int, RegisterProto>>();

			for (int offset = br.ReadInt32(); offset != -1; offset = br.ReadInt32())
			{
				int meta = baseAddress + Within(offset, length);

				if (bytecode.Code[meta].OpCode != OpCode.Meta || bytecode.Code[meta + 1].OpCode != OpCode.BeginFn)
					throw new ArgumentException("Invalid register code");

				RegisterProto p = new RegisterProto();
				p.SymbolList = bytecode.Code[meta + 1].Ref;
				p.Parameters = br.ReadInt32();
				p.Locals = br.ReadInt32();
				p.FrameSize = br.ReadInt32();
				p.VarArgs = br.ReadInt32();
				p.IsChunk = br.ReadBoolean();

				if (p.Locals != bytecode.SymbolLists[p.SymbolList].Length || p.Parameters < 0 || p.Parameters > p.Locals || p.VarArgs < -1
					|| p.VarArgs >= p.Locals || p.FrameSize < p.Locals || p.FrameSize > short.MaxValue || (p.IsChunk && p.Locals == 0))
					throw new ArgumentException("Invalid register code");

				p.Caches = new FieldCache[Within(br.ReadInt32(), short.MaxValue)];
				p.K = new LuaValue[Count(br)];

				for (int i = 0; i < p.K.Length; i++)
				{
					DataType type = (DataType)br.ReadByte();

					if (type == DataType.Boolean)
						p.K[i] = LuaValue.FromBoolean(br.ReadBoolean());
					else if (type == DataType.Number)
						p.K[i] = LuaValue.FromNumber(br.ReadBoolean() ? br.ReadInt32() : br.ReadDouble());
					else if (type == LuaValue.IntegerType)
						p.K[i] = LuaValue.FromInteger(br.ReadInt64());
					else if (type == DataType.String)
						p.K[i] = LuaValue.FromString(br.ReadString());
					else if (type != DataType.Nil)
						throw new ArgumentException("Invalid register code");
				}

				p.Code = new RInstr[Count(br)];
				p.Stack = new int[p.Code.Length];
				int previous = meta;

				for (int i = 0; i < p.Code.Length; i++)
				{
					ref RInstr ins = ref p.Code[i];
					ins.Op = (ROp)br.ReadByte();
					int follows = br.ReadByte();

					if ((follows & 1) != 0) ins.N = br.ReadSByte();
					if ((follows & 2) != 0) ins.A = (short)br.ReadInt32();
					if ((follows & 4) != 0) ins.B = (short)br.ReadInt32();
					if ((follows & 8) != 0) ins.C = (short)br.ReadInt32();

					int step = follows >> 4 == FAR_STEP ? br.ReadInt32() : follows >> 4;
					p.Stack[i] = previous = baseAddress + Within(previous + step - baseAddress, length);
				}

				p.Statements = new RStatement[Count(br)];
				int pc = 0;
				previous = meta;

				for (int i = 0; i < p.Statements.Length; i++)
				{
					pc += br.ReadInt32();
					previous = baseAddress + Within(previous + br.ReadInt32() - baseAddress, length);
					p.Statements[i] = new RStatement() { Pc = pc, Address = previous, Temporaries = Within(br.ReadInt32(), p.FrameSize - p.Locals) };
				}

				p.Scopes = new RScope[Count(br)];

				for (int i = 0; i < p.Scopes.Length; i++)
				{
					int local = Within(br.ReadInt32(), p.Locals - 1);
					int from = br.ReadInt32();
					p.Scopes[i] = new RScope() { Local = local, From = from, To = from + br.ReadInt32(), Written = from + br.ReadInt32() };
				}

				p.Names = new RNames[Count(br)];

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

				functions.Add(new KeyValuePair<int, RegisterProto>(meta, p));
			}

			return functions;
		}

		private static int Within(int value, int last)
		{
			if (value < 0 || value > last)
				throw new ArgumentException("Invalid register code");

			return value;
		}

		/// <summary>
		/// The length of an array that follows. Each element takes a byte or more.
		/// </summary>
		private static int Count(BinaryReader br)
		{
			return Within(br.ReadInt32(), (int)Math.Min(br.BaseStream.Length - br.BaseStream.Position, int.MaxValue));
		}
	}
}
